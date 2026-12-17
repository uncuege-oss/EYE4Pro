using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Models;

public class BinaOda : IBinaOda, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public string Id { get; set; } = Guid.NewGuid().ToString();

    private string _ad = "Oda";
    public string Ad
    {
        get => _ad;
        set => Set(ref _ad, value);
    }

    private double _alanM2;
    public double AlanM2
    {
        get => _alanM2;
        set => Set(ref _alanM2, value);
    }

    /// Oda bazlı yükseklik override (m). null = kat yüksekliği kullanılır.
    /// M08 asma kat / düşey birleşim senaryoları için gerekli.
    public double? YukseklikOverrideM { get; set; }

    /// Kat içindeki kot farkları için mutlak proje kotu (m). null = kat tabanı.
    public double? TabanKotuOverrideM { get; set; }

    /// Aynı bağlı hacimde kalan kaynak mahal adları. Ayrı etiket, ayrı duvar kanıtı değildir.
    public List<string> KaynakMahalAdlari { get; set; } = new();
    [JsonIgnore]
    public string KaynakMahalOzeti => string.Join(" · ", KaynakMahalAdlari);
    IReadOnlyList<string> IBinaOda.KaynakMahalAdlari => KaynakMahalAdlari;

    public List<Point2D> Poligon { get; set; } = new();

    /// Dış sınırın içinde kalan, odaya ait olmayan kapalı bölgeler.
    /// Dış halka ile ters yönde tutulur. İçerideki odanın kendi sınırı duvarın öteki yüzü olabilir.
    public List<List<Point2D>> IcSinirlar { get; set; } = [];

    public IEnumerable<List<Point2D>> Sinirlar() => IcSinirlar.Prepend(Poligon);

    public bool Icerir(Point2D nokta) => PoligonYardimci.IsPointInside(nokta, Poligon) &&
        !IcSinirlar.Any(h => PoligonYardimci.IsPointInside(nokta, h));

    public double NetPoligonAlani() => Math.Abs(ClipperAdaptor.IsaretliAlan(Poligon)) -
        IcSinirlar.Sum(h => Math.Abs(ClipperAdaptor.IsaretliAlan(h)));

    public void SinirlariTasi(Func<Point2D,Point2D> tasi)
    {
        Poligon = Poligon.Select(tasi).ToList();
        IcSinirlar = IcSinirlar.Select(h => h.Select(tasi).ToList()).ToList();
    }

    /// Seçilen tutamacı ve aynı konumdaki ardışık CAD noktalarını çıkarır.
    /// Düzenleme uygulanana kadar özgün mahal sınırı korunur.
    public List<Point2D>? NoktaSilinmisSinir(int index)
    {
        int n = Poligon.Count;
        if (n <= 3 || index < 0 || index >= n) return null;

        var silinecek = new HashSet<int> { index };
        foreach (int yon in new[] { -1, 1 })
        {
            int i = (index + yon + n) % n;
            while (Poligon[i] == Poligon[index] && silinecek.Add(i))
                i = (i + yon + n) % n;
        }

        var kalan = Poligon.Where((_, i) => !silinecek.Contains(i)).ToList();
        return kalan.Count >= 3 && PoligonYardimci.Alan(kalan) > 0 ? kalan : null;
    }

    public Point2D Merkez
    {
        get
        {
            if (Poligon.Count == 0) return new Point2D();
            var orta = new Point2D(Poligon.Average(p => p.X), Poligon.Average(p => p.Y));
            if (IcSinirlar.Count == 0 || Icerir(orta)) return orta;
            // Halka biçimli bir odanın ağırlık merkezi boşlukta kalabilir.
            var parca = ClipperAdaptor.YatayParcalar(Poligon, IcSinirlar)
                .MaxBy(p => Math.Abs(ClipperAdaptor.IsaretliAlan(p)));
            return parca == null ? orta : PoligonYardimci.Centroid(parca);
        }
    }

    public override string ToString() => $"{Ad} ({AlanM2:N1} m²)";
}
