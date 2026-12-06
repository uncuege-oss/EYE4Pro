using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

public sealed record MimariCizimKatmani(string Ad, int NesneSayisi, bool VarsayilanAcik)
{
    /// Katmanı kapatırken ölçü kanıtının da gizleneceğini önizlemede belirtir.
    public int KotYukseklikEtiketiSayisi { get; init; }
}

/// <summary>Bir kez açılmış CAD çizimi; katman düğmeleri yalnız bu veriyi süzer, oda üretmez.</summary>
public sealed class MimariKatmanliCizim
{
    public IReadOnlyList<MimariCizimKatmani> Katmanlar { get; }
    public string? UnitWarning { get; }
    public string KaynakYolu { get; }
    private readonly IReadOnlyList<KatmanliOge> _ogeler;

    private readonly double _kaynakOlcegi;
    public double OtomatikMetreBirim { get; }

    internal MimariKatmanliCizim(string kaynak, string? uyari,
        IReadOnlyList<MimariCizimKatmani> katmanlar, IReadOnlyList<KatmanliOge> ogeler, bool milimetreBildirildi, double kaynakOlcegi)
    {
        KaynakYolu = kaynak;
        Katmanlar = katmanlar;
        _ogeler = ogeler;
        _kaynakOlcegi = OtomatikMetreBirim = kaynakOlcegi;
        UnitWarning = uyari;
        if (!milimetreBildirildi) return;

        var acik = katmanlar.Where(k => k.VarsayilanAcik).Select(k => k.Ad).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gorunen = ogeler.Where(o => o.GerekliKatmanlar.All(acik.Contains)).ToList();
        var eslesen = KapiKanitiSay(gorunen.Where(o => o.TespitIcin).SelectMany(o => o.Arclar),
            gorunen.SelectMany(o => o.Metinler));
        if (eslesen >= 3)
        {
            OtomatikMetreBirim = kaynakOlcegi * 10;
            UnitWarning = OlcekAciklamasi(eslesen);
        }
    }

    /// <summary>Önizleme ve Üret aynı seçili veri kümesini kullanır. Dönüş nesnesi bağımsızdır.</summary>
    public BinaKat HamKatOlustur(IEnumerable<string> acikKatmanlar, double? metreBirim = null)
    {
        ArgumentNullException.ThrowIfNull(acikKatmanlar);
        if (metreBirim.HasValue && (!double.IsFinite(metreBirim.Value) || metreBirim.Value <= 0))
            throw new ArgumentOutOfRangeException(nameof(metreBirim));
        var selected = new HashSet<string>(acikKatmanlar, StringComparer.OrdinalIgnoreCase);
        var kat = new BinaKat {
            DxfFilePath = KaynakYolu, UnitWarning = UnitWarning,
            KaynakKatmanlari = Katmanlar.Where(k => selected.Contains(k.Ad)).Select(k => k.Ad).ToList()
        };
        foreach (var oge in _ogeler)
        {
            if (!oge.GerekliKatmanlar.All(selected.Contains)) continue;
            kat.HamSegmentler.AddRange(oge.Segmentler);
            if (oge.TespitIcin) kat.HamTespitSegmentler.AddRange(oge.Segmentler);
            kat.HamMetinler.AddRange(oge.Metinler);
            // Yaylar önizlemede Segmentler üzerinden zaten çizilir. Tespit için
            // çizgilerden elenen tefriş/ölçü yayı sanal kapı duvarı üretemez.
            if (oge.TespitIcin)
                kat.DxfArclar.AddRange(oge.Arclar.Select(a => new BinaDxfArc {
                    Merkez = a.Merkez, R = a.R, BasAciDeg = a.BasAciDeg, BitAciDeg = a.BitAciDeg }));
        }
        Olcekle(kat, (metreBirim ?? OtomatikMetreBirim) / _kaynakOlcegi);
        if (metreBirim.HasValue) kat.UnitWarning = $"Elle ayarlanan ölçek: 1 çizim birimi = {metreBirim:G8} m.";
        // Önizlemede küçük geometriler de korunur. Üret sonrası gösterim sadeleştirilir.
        kat.DxfSegmentler = kat.HamSegmentler.Select(s => new BinaDxfSegment { A = s.A, B = s.B }).ToList();
        return kat;
    }

    // Bazı paftalar INSUNITS=mm bildirir, fakat uzunlukları cm cinsinden çizer.
    internal static void KapiOlceginiDogrula(BinaKat kat)
    {
        int eslesen = KapiKanitiSay(kat.DxfArclar, kat.HamMetinler);
        if (eslesen < 3) return;
        Olcekle(kat, 10);
        kat.UnitWarning = OlcekAciklamasi(eslesen);
    }

    private static string OlcekAciklamasi(int eslesen) =>
        $"Çizim milimetre bildiriyor. {eslesen} ayrı kapıda yay ve yazılı genişlik santimetre ölçeğini doğruladı. 1 çizim birimi = 0,01 m uygulandı.";

    private static int KapiKanitiSay(IEnumerable<BinaDxfArc> arclar, IEnumerable<(Point2D Pos, string Value)> metinler)
    {
        var yaylar = arclar.Where(a => (a.BitAciDeg - a.BasAciDeg + 360) % 360 is >= 75 and <= 105)
            .Where(a => a.R is >= .045 and <= .21 or >= .45 and <= 2.1).ToList();
        if (yaylar.Count < 3) return 0;

        var menteseler = new List<Point2D>();
        foreach (var (pos, metin) in metinler)
        {
            if (MimariProjeMetinServisi.KapiEtiketiGenisligi(metin) is not double genislik) continue;
            bool Uyar(BinaDxfArc a, double carpan) =>
                Math.Abs(a.R * carpan - genislik) <= .12 * genislik &&
                double.Hypot(pos.X - a.Merkez.X, pos.Y - a.Merkez.Y) * carpan <= 1.5;
            // Bildirilen ölçekte de kanıt varsa bütün paftanın ölçeğini değiştirme.
            if (yaylar.Any(a => Uyar(a, 1))) return 0;
            var yakin = yaylar.Where(a => Uyar(a, 10))
                .MinBy(a => double.Hypot(pos.X - a.Merkez.X, pos.Y - a.Merkez.Y));
            if (yakin is not null && menteseler.All(p => double.Hypot(p.X - yakin.Merkez.X, p.Y - yakin.Merkez.Y) > .05))
                menteseler.Add(yakin.Merkez);
        }
        return menteseler.Count;
    }

    private static void Olcekle(BinaKat kat, double carpan)
    {
        if (carpan == 1) return;
        Point2D Buyut(Point2D p) => new(carpan * p.X, carpan * p.Y);
        kat.HamSegmentler = kat.HamSegmentler.Select(s => (Buyut(s.A), Buyut(s.B))).ToList();
        kat.HamTespitSegmentler = kat.HamTespitSegmentler.Select(s => (Buyut(s.A), Buyut(s.B))).ToList();
        kat.HamMetinler = kat.HamMetinler.Select(t => (Buyut(t.Pos), t.Value)).ToList();
        foreach (var yay in kat.DxfArclar)
        {
            yay.Merkez = Buyut(yay.Merkez);
            yay.R *= carpan;
        }
    }

    internal sealed class KatmanliOge
    {
        public required string[] GerekliKatmanlar { get; init; }
        public bool TespitIcin { get; init; }
        public List<(Point2D A, Point2D B)> Segmentler { get; } = new();
        public List<(Point2D Pos, string Value)> Metinler { get; } = new();
        public List<BinaDxfArc> Arclar { get; } = new();
    }
}
