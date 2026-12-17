using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Models;

public enum DogramaTuru { Menfez, SabitCam, CamKapiGrubu }

/// Bir ölçü etiketi birden fazla açıklığı kapsayabilir. Menfezler için
/// kapı veya pencere oluşturulmaz. Ölçüler ve konum katın yerel metre birimindedir.
public sealed record BinaDograma(string Kod, DogramaTuru Tur, Point2D Bas, Point2D Bit,
    double GenislikM, double YukseklikM, List<string> AciklikIdleri)
{
    public BinaDograma Tasi(Func<Point2D, Point2D> donusum) =>
        this with { Bas = donusum(Bas), Bit = donusum(Bit) };
}

public class BinaKat : IBinaKat, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public string Id { get; set; } = Guid.NewGuid().ToString();

    private string _ad = "";
    public string Ad
    {
        get => _ad;
        set => Set(ref _ad, value);
    }

    private int _katNo;
    public int KatNo
    {
        get => _katNo;
        set => Set(ref _katNo, value);
    }

    private double _katYuksekligiM = 3.0;
    public double KatYuksekligiM
    {
        get => _katYuksekligiM;
        set => Set(ref _katYuksekligiM, value);
    }

    private double? _tabanKotuM;
    /// Proje kotuna göre mutlak kat tabanı (m). null ise eski dosyalardaki
    /// davranış korunur: bir alttaki katın yüksekliği üzerinden istiflenir.
    public double? TabanKotuM
    {
        get => _tabanKotuM;
        set => Set(ref _tabanKotuM, value);
    }

    public string DxfFilePath { get; set; } = "";
    public string? UnitWarning { get; set; }
    public List<string> IceriAktarimNotlari { get; set; } = new();

    /// Üretimde kullanılan kaynak CAD katmanları. null = eski, katman seçimsiz kayıt.
    public List<string>? KaynakKatmanlari { get; set; }

    /// Seçili katmanlardan kalan, katın yerel koordinatındaki tam tespit çizgileri.
    /// Yeniden açıp Tara yapıldığında kapalı katmanların geri gelmesini önler.
    public List<BinaDxfSegment>? KayitliTespitSegmentleri { get; set; }

    /// Farklı DXF orijinleri için manuel hizalama ofseti (m).
    public Point2D OriginOffset { get; set; } = new(0, 0);

    private bool _dxfGoster = true;
    private bool _bloklariGoster = true;

    public bool DxfGoster
    {
        get => _dxfGoster;
        set => Set(ref _dxfGoster, value);
    }

    public bool BloklariGoster
    {
        get => _bloklariGoster;
        set => Set(ref _bloklariGoster, value);
    }

    public ObservableCollection<BinaOda> Odalar { get; set; } = new();
    public List<BinaAciklik> Acikliklar { get; set; } = new();

    // İç bölme kapıları akustik oda sınırında değildir. Su yüzeyleri de ayrı hava hacmi oluşturmaz.
    public List<BinaAciklik> IcBolmeKapilari { get; set; } = new();
    public List<BinaOda> SuYuzeyleri { get; set; } = new();
    public List<BinaDograma> OzelDogramalar { get; set; } = new();

    /// Ortak hacmi değiştirmeden, bu odanın kendi su yüzeylerini dolaşım alanından düşer.
    /// Geometri düzenlenirse yalnız hâlâ odanın içinde kalan birleşik yüzey kullanılır.
    public double NetZeminAlaniM2(BinaOda oda) => NetZeminAlaniM2(oda, SuYuzeyleri);

    internal static double NetZeminAlaniM2(BinaOda oda, List<BinaOda> yuzeyler)
    {
        if (yuzeyler.Count == 0 || oda.KaynakMahalAdlari.Count < 2) return oda.AlanM2;
        var su = yuzeyler.Where(s => oda.KaynakMahalAdlari.Contains(s.Ad) && s.Poligon.Count >= 3)
            .Select(s => s.Poligon).ToList();
        if (su.Count == 0) return oda.AlanM2;
        var ortak = ClipperAdaptor.Kesisim(oda.Sinirlar(), ClipperAdaptor.Birlestir(su));
        return Math.Max(0, Math.Round(oda.AlanM2 - ClipperAdaptor.NetAlan(ortak), 2));
    }

    public int OdaSayisi => Odalar.Count;
    public int AciklikSayisi => Acikliklar.Count;

    public void SayilariYenile()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OdaSayisi)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AciklikSayisi)));
    }

    /// Arka plan referansı için sadeleştirilmiş DXF segmentleri (5 cm altı elenmiş).
    public List<BinaDxfSegment> DxfSegmentler { get; set; } = new();

    /// Kapı yayı tespiti için DXF ARC entity'leri.
    public List<BinaDxfArc> DxfArclar { get; set; } = new();

    /// Flood-fill + oda tespiti için tam ham segment seti. JSON'a yazılmaz;
    /// yalnız yükleme sırasında parser tarafından doldurulur.
    [JsonIgnore]
    public List<(Point2D A, Point2D B)> HamSegmentler { get; set; } = new();

    /// Ölçü, tarama ve tefriş içermeyen oda sınırı adayları.
    [JsonIgnore]
    public List<(Point2D A, Point2D B)> HamTespitSegmentler { get; set; } = new();

    /// Ham TEXT/MTEXT etiketleri — oda ismi ataması için. JSON'a yazılmaz.
    [JsonIgnore]
    public List<(Point2D Pos, string Value)> HamMetinler { get; set; } = new();

    // IBinaKat read-only görünümleri
    IReadOnlyList<IBinaOda> IBinaKat.Odalar => Odalar;
    IReadOnlyList<IBinaAciklik> IBinaKat.Acikliklar => Acikliklar;

    public override string ToString() => $"{Ad} ({KatYuksekligiM:N2} m)";
}
