using System.Globalization;
using System.Text;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

/// KONTROL paketindeki bir kat: kısa kodlar (R…, A…, D…) model nesnelerine bağlanır.
public sealed class KontrolKati
{
    public required string Kod { get; init; }
    public required string BinaAdi { get; init; }
    public required BinaGeometri Geometri { get; init; }
    public required BinaKat Kat { get; init; }
    public required MotorKatRaporu Rapor { get; init; }
    public Dictionary<string, BinaOda> Odalar { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// Yalnız kaynak açıklıklar; komşu yüz yansımaları kaynaklarıyla birlikte işlenir.
    public Dictionary<string, BinaAciklik> Acikliklar { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, KontrolAdayi> Adaylar { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? OdaKodu(string odaId) => Odalar.FirstOrDefault(x => x.Value.Id == odaId).Key;
}

/// <summary>
/// m50 akıllı içe aktarma §4.4 (Faz 4): motor sonucundan KONTROL çağrısının metin paketini kurar.
/// Görüntüler <see cref="CizimKontrolGorseli"/> ile aynı kodlarla çizilir.
/// </summary>
public sealed class CizimKontrolPaketi
{
    public List<KontrolKati> Katlar { get; } = new();

    public static CizimKontrolPaketi Olustur(MotorSonucu sonuc)
    {
        var paket = new CizimKontrolPaketi();
        foreach (var bina in sonuc.Binalar)
            for (int i = 0; i < bina.Geometri.Katlar.Count; i++)
            {
                var kat = bina.Geometri.Katlar[i];
                var rapor = bina.Katlar[i]; // motor raporları geometri katlarıyla aynı sırada (üstten alta)
                var kk = new KontrolKati
                {
                    Kod = "K" + (paket.Katlar.Count + 1), BinaAdi = bina.Ad, Geometri = bina.Geometri, Kat = kat, Rapor = rapor
                };
                int n = 0;
                foreach (var o in kat.Odalar) kk.Odalar["R" + ++n] = o;
                n = 0;
                foreach (var a in kat.Acikliklar.Where(a => !a.IptalEdildi && !Yansima(a))) kk.Acikliklar["A" + ++n] = a;
                n = 0;
                foreach (var d in rapor.Adaylar) kk.Adaylar["D" + ++n] = d;
                paket.Katlar.Add(kk);
            }
        return paket;
    }

    public static bool Yansima(BinaAciklik a) => a.Kaynak?.EndsWith("-yansima", StringComparison.Ordinal) == true;

    /// Açıklığın kaynağından okunan doğrama kodu ("yorum:K1" → "K1").
    public static string? DogramaKodu(BinaAciklik a)
    {
        var k = a.Kaynak ?? "";
        if (k.EndsWith("-yansima", StringComparison.Ordinal)) k = k[..^"-yansima".Length];
        return k.StartsWith("yorum:", StringComparison.Ordinal) ? k["yorum:".Length..] : null;
    }

    /// Açıklık orta noktasına 0,25 m içinde paralel kenarı olan odaların kodları.
    public static IEnumerable<string> KomsuOdalar(KontrolKati k, Point2D bas, Point2D bit)
    {
        var orta = new Point2D((bas.X + bit.X) / 2, (bas.Y + bit.Y) / 2);
        double ux = bit.X - bas.X, uy = bit.Y - bas.Y, u = Math.Sqrt(ux * ux + uy * uy);
        if (u < 1e-9) yield break;
        foreach (var (kod, oda) in k.Odalar)
        foreach (var p in oda.Sinirlar())
        {
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count];
                double ex = b.X - a.X, ey = b.Y - a.Y, e = Math.Sqrt(ex * ex + ey * ey);
                if (e < 1e-9 || Math.Abs(ux * ey - uy * ex) > 0.15 * u * e) continue;
                if (PoligonYardimci.SegmentMesafesi(orta, a, b) <= 0.25) { yield return kod; break; }
            }
        }
    }

    public string Metin()
    {
        var c = CultureInfo.InvariantCulture;
        var s = new StringBuilder();
        foreach (var k in Katlar)
        {
            var r = k.Rapor;
            s.AppendLine($"## {k.Kod} · {(k.BinaAdi is "" ? "" : k.BinaAdi + " · ")}{k.Kat.Ad} (pafta {r.Kaynak}, kot {r.TabanKotuM?.ToString("+0.00;-0.00;±0.00", c) ?? "?"}, oda yöntemi {r.OdaYontemi})");
            s.AppendLine($"{k.Odalar.Count} oda, {k.Acikliklar.Count} açıklık, {k.Adaylar.Count} aday. Koordinatlar metre, katın yerel çerçevesi (sol alt = 0,0).");
            s.AppendLine("ODALAR: kod | ad | alan m² | yazılı alan m² | içindeki etiketler");
            foreach (var (kod, o) in k.Odalar)
            {
                var etiketler = r.MahalEtiketleri.Where(e => e.OdaId == o.Id).ToList();
                var ana = etiketler.FirstOrDefault(e => e.Etiket == o.Ad);
                string yazili = ana?.YaziliAlanM2 is { } y ? y.ToString("0.##", c) : "-";
                s.AppendLine($"{kod} | {o.Ad} | {o.AlanM2.ToString("0.##", c)} | {yazili} | {(etiketler.Count == 0 ? "-" : string.Join("; ", etiketler.Select(e => e.Etiket)))}");
                double net = k.Kat.NetZeminAlaniM2(o);
                if (o.IcSinirlar.Count > 0)
                    s.AppendLine($"{kod} için {o.IcSinirlar.Count} iç sınır net alandan düşüldü. Bu boşluklar odanın parçası değildir.");
                if (net < o.AlanM2)
                    s.AppendLine($"{kod} ortak hacimde su yüzeyi {(o.AlanM2-net).ToString("0.##", c)} m². Yazılı alanı su hariç {net.ToString("0.##", c)} m² ile karşılaştır.");
            }
            var dusmeyen = r.MahalEtiketleri.Where(e => e.OdaId is null).ToList();
            if (dusmeyen.Count > 0)
            {
                s.AppendLine("ODAYA DÜŞMEYEN ETİKETLER: etiket | yazılı alan | konum x,y | en yakın oda");
                foreach (var e in dusmeyen)
                {
                    var yakin = k.Odalar.Select(x => (x.Key, D: KenarUzakligi(e.Konum, x.Value))).OrderBy(x => x.D).FirstOrDefault();
                    s.AppendLine($"{e.Etiket} | {e.YaziliAlanM2?.ToString("0.##", c) ?? "-"} | {e.Konum.X.ToString("0.0", c)},{e.Konum.Y.ToString("0.0", c)} | " +
                                 (yakin.Key is null ? "-" : $"{yakin.Key} {yakin.D.ToString("0.0", c)} m"));
                }
            }
            s.AppendLine("AÇIKLIKLAR: kod | tip | genişlik m | doğrama kodu | komşu odalar");
            foreach (var (kod, a) in k.Acikliklar)
                s.AppendLine($"{kod} | {(a.Tip == BinaAciklikTipi.Kapi ? "kapi" : "pencere")} | {a.GenislikM.ToString("0.00", c)} | {DogramaKodu(a) ?? "-"} | {string.Join("/", KomsuOdalar(k, a.Bas, a.Bit))}");
            foreach (var d in k.Kat.OzelDogramalar)
            {
                var parcalar = k.Acikliklar.Where(x => d.AciklikIdleri.Contains(x.Value.Id)).Select(x => x.Key);
                s.AppendLine($"Doğrama {d.Kod} ({d.Tur}) toplam {d.GenislikM.ToString("0.##",c)} × {d.YukseklikM.ToString("0.##",c)} m. {string.Join(", ",parcalar)}");
            }
            if (k.Adaylar.Count > 0)
            {
                s.AppendLine("ADAYLAR: kod | tip | genişlik m | blok | duvara uzaklık m | yakın odalar");
                foreach (var (kod, d) in k.Adaylar)
                {
                    double w = Math.Sqrt(Math.Pow(d.Bit.X - d.Bas.X, 2) + Math.Pow(d.Bit.Y - d.Bas.Y, 2));
                    s.AppendLine($"{kod} | {(d.Tip == BinaAciklikTipi.Kapi ? "kapi" : "pencere")} | {w.ToString("0.00", c)} | {d.Blok} | {d.MesafeM.ToString("0.00", c)} | {string.Join("/", KomsuOdalar(k, d.Bas, d.Bit))}");
                }
            }
            s.AppendLine();
        }
        return s.ToString();
    }

    /// Noktanın poligona uzaklığı; içindeyse 0.
    internal static double KenarUzakligi(Point2D q, BinaOda oda) =>
        oda.Icerir(q) ? 0 : oda.Sinirlar().Min(h => KenarUzakligiSinir(q, h));

    /// Noktanın poligon sınırına uzaklığı (içte de olsa).
    internal static double KenarUzakligiSinir(Point2D q, IReadOnlyList<Point2D> p)
    {
        double d = double.PositiveInfinity;
        for (int i = 0; i < p.Count; i++) d = Math.Min(d, PoligonYardimci.SegmentMesafesi(q, p[i], p[(i + 1) % p.Count]));
        return d;
    }
}
