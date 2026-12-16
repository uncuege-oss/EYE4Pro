using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using netDxf;
using netDxf.Blocks;
using netDxf.Units;

namespace Kst.Acoustics.Core.Bina.Services;

public sealed class CizimOzetiAyarlari
{
    public int MaksOdaAdayi { get; init; } = 1200;
    public int MaksKatmanBasinaOdaAdayi { get; init; } = 300;
    public int MaksEtiket { get; init; } = 1500;
    /// <summary>Aynı katmanda aynı metin bundan fazla tekrar ediyorsa (ör. malzeme notu) fazlası listelenmez.</summary>
    public int MaksAyniMetin { get; init; } = 6;
    public int MaksAciklik { get; init; } = 1200;
    public int MaksYay { get; init; } = 600;
    public int MaksBlok { get; init; } = 150;
    public int MaksBaslik { get; init; } = 80;
    public int MaksCerceve { get; init; } = 60;
    public int MaksKume { get; init; } = 40;
    public int KatmanMetinOrnegi { get; init; } = 5;
    public double MinOdaAlaniM2 { get; init; } = 0.8;
    public double MaksOdaAlaniM2 { get; init; } = 5000;
    public double MinCerceveAlaniM2 { get; init; } = 150;
}

/// <summary>
/// DXF'ten yapay zekâ yorumuna gidecek çizim özetini üretir (m50 akıllı içe aktarma planı §4.1).
/// Geometri üretmez ve oda kararı vermez; yalnız kanıtları ve kimlikli adayları listeler.
/// </summary>
public static partial class CizimOzetiServisi
{
    private static readonly (string Ad, double M)[] OlcekAdaylari =
        [("mm", 0.001), ("cm", 0.01), ("m", 1.0), ("inç", 0.0254), ("ft", 0.3048)];

    private static readonly Regex AlanDeseni = new(@"(\d+(?:[.,]\d+)?)\s*M(?:²|2|\^2)(?![A-Z0-9])", RegexOptions.Compiled);
    private static readonly Regex KotDeseni = new(
        @"^(?:(?:TABAN|DOSEME|KAT)\s+)?KOT(?:U)?\s*[:=]?\s*[+\-±]?\s*\d|^[+\-±]\s*\d+(?:[.,]\d+)?\s*M?$", RegexOptions.Compiled);
    private static readonly Regex DogramaDeseni = new(
        @"^(?:K|P|D|W|LK|AK|CK|KP|PK|SK|YK|M|C)\s*-?\s*\d{1,3}[A-Z]?$|^\d+(?:[.,]\d+)?\s*[/X×*]\s*\d+(?:[.,]\d+)?$", RegexOptions.Compiled);
    private static readonly Regex DogramaEtiketAdi = new(@"^(?:KOD|EN|BOY|GENISLIK|YUKSEKLIK|TIP|WIDTH|HEIGHT|TYPE)$", RegexOptions.Compiled);
    private static readonly Regex AciklikAdi = new(
        @"KAPI|DOOR|PENCERE|WINDOW|DOGRAMA|PEKA|VASISTAS|CAMEKAN|GLAZ|\bWIN|(?:^|[^A-Z])PK(?:[^A-Z]|$)|^DR\b|^[KP]\d", RegexOptions.Compiled);
    private static readonly Regex DonatiKatmani = new(
        @"TEFR|FURN|ESYA|MOBIL|EQP|MCH|DIM|TEXT|YAZI|AKS|KOT|TARAMA|HATCH|VITRIF|SIHHI|ARMATUR|AGAC|PEYZAJ|BITKI|ARAC|TESISAT|ELEKTRIK|MEKANIK", RegexOptions.Compiled);

    public static CizimOzeti Olustur(string dxfYolu, CizimOzetiAyarlari? ayar = null)
        => Olustur(DxfKatPlaniParser.GeometriBelgesiniOku(dxfYolu), ayar);

    public static CizimOzeti Olustur(DxfDocument dxf, CizimOzetiAyarlari? ayar = null) => Olustur(dxf, ayar, out _);

    /// Yorum motoru özetin C/F kimliklerini ve aynı ham toplamayı kullanır; çizim bir kez gezilir.
    internal static CizimOzeti Olustur(DxfDocument dxf, CizimOzetiAyarlari? ayar, out Toplayici toplayici)
    {
        ArgumentNullException.ThrowIfNull(dxf);
        ayar ??= new CizimOzetiAyarlari();
        var t = toplayici = new Toplayici();
        t.Gez(dxf.Entities.All, null, null, -1, 0, null);
        var kesintiler = new List<string>();
        if (t.PatlatmaHatasi > 0) kesintiler.Add($"{t.PatlatmaHatasi} blok açılamadı; içerikleri özete girmedi.");

        var etiketler = EtiketleriTopla(t);
        var birim = BirimKanitiniHesapla(dxf.DrawingVariables.InsUnits, t, etiketler);
        double s = birim.OnerilenMetreBirim, alanCarpani = s * s;
        int ondalik = Math.Max(0, (int)Math.Ceiling(Math.Log10(s / 0.01) - 1e-9));
        double R(double v) => Math.Round(v, ondalik);
        double[] Nokta(P p) => [R(p.X), R(p.Y)];
        static double M(double v) => Math.Round(v, 2);

        // 1. Kapalı poligonlar: oda adayları ve büyük dikdörtgen çerçeveler.
        var gorulen = new HashSet<string>(StringComparer.Ordinal);
        var odaHam = new List<(HamPoligon P, List<int> Etiketler, bool Etiketli)>();
        var cerceveHam = new List<HamPoligon>();
        foreach (var p in t.Poligonlar)
        {
            double alanM2 = p.AlanHam * alanCarpani;
            string anahtar = string.Create(CultureInfo.InvariantCulture,
                $"{p.Katman}|{R(p.MinX)}|{R(p.MinY)}|{R(p.MaxX)}|{R(p.MaxY)}|{M(alanM2)}");
            if (!gorulen.Add(anahtar)) continue;
            double bboxAlan = (p.MaxX - p.MinX) * (p.MaxY - p.MinY);
            if (alanM2 >= ayar.MinCerceveAlaniM2 && p.Noktalar.Length <= 8 && bboxAlan > 0 && p.AlanHam / bboxAlan >= 0.9)
                cerceveHam.Add(p);
            if (alanM2 < ayar.MinOdaAlaniM2 || alanM2 > ayar.MaksOdaAlaniM2) continue;
            var icindekiler = new List<int>();
            for (int i = 0; i < etiketler.Count; i++)
                if (Icinde(p, etiketler[i].Konum)) icindekiler.Add(i);
            odaHam.Add((p, icindekiler, icindekiler.Any(i => etiketler[i].Tur is "mahal" or "alan" or "ad")));
        }
        cerceveHam = cerceveHam.OrderByDescending(c => c.AlanHam).ToList();

        // 2. Mekânsal kümeler: çerçeve kenarları bütün paftaları tek kümeye bağlamasın.
        var haric = new bool[t.Segmentler.Count];
        foreach (var c in cerceveHam.Where(c => c.SegBas >= 0))
            for (int i = c.SegBas; i < c.SegSon; i++) haric[i] = true;
        var kumeler = KatKumelemeServisi.Kumele(
            t.Segmentler.Where((_, i) => !haric[i])
                .Select(g => (new Point2D(g.A.X * s, g.A.Y * s), new Point2D(g.B.X * s, g.B.Y * s))).ToList(),
            etiketler.Select(e => (new Point2D(e.Konum.X * s, e.Konum.Y * s), e.Deger)).ToList(),
            []);
        var planKumeleri = KatKumelemeServisi.PlanFiltrele(kumeler).Planlar.ToHashSet();
        int KumeBul(P p)
        {
            for (int i = 0; i < kumeler.Count; i++)
            {
                var k = kumeler[i];
                if (p.X * s >= k.MinX && p.X * s <= k.MaxX && p.Y * s >= k.MinY && p.Y * s <= k.MaxY) return i;
            }
            return -1;
        }
        bool PlanIcinde(P p) => KumeBul(p) is int i and >= 0 && planKumeleri.Contains(kumeler[i]);

        // 3. Oda katmanları: adaylar yalnız etiket taşıyan katmanlar için listelenir.
        var odaGruplari = odaHam.GroupBy(x => x.P.Katman, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Katman: g.Key, Liste: g.ToList(), Etiketli: g.Count(x => x.Etiketli)))
            .OrderByDescending(g => g.Etiketli).ThenByDescending(g => g.Liste.Count).ToList();
        var listelenecek = odaGruplari
            .Where((g, sira) => g.Etiketli >= 3 && g.Etiketli >= 0.3 * g.Liste.Count || sira < 2 && g.Etiketli > 0)
            .Select(g => g.Katman).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var secilenOdalar = new List<(HamPoligon P, List<int> Etiketler, bool Etiketli)>();
        foreach (var g in odaGruplari.Where(g => listelenecek.Contains(g.Katman)))
        {
            var sirali = g.Liste.OrderByDescending(x => x.Etiketli).ThenByDescending(x => x.P.AlanHam).ToList();
            if (sirali.Count > ayar.MaksKatmanBasinaOdaAdayi)
            {
                kesintiler.Add($"'{g.Katman}' katmanındaki {sirali.Count} oda adayından etiketliler ve en büyükleri öncelikli {ayar.MaksKatmanBasinaOdaAdayi} tanesi listelendi.");
                sirali = sirali.Take(ayar.MaksKatmanBasinaOdaAdayi).ToList();
            }
            secilenOdalar.AddRange(sirali);
        }
        if (secilenOdalar.Count > ayar.MaksOdaAdayi)
        {
            kesintiler.Add($"Oda adayı sınırı: {secilenOdalar.Count} adaydan {ayar.MaksOdaAdayi} tanesi listelendi.");
            secilenOdalar = secilenOdalar.OrderByDescending(x => x.Etiketli).ThenByDescending(x => PlanIcinde(Agirlik(x.P.Noktalar)))
                .ThenByDescending(x => x.P.AlanHam).Take(ayar.MaksOdaAdayi).ToList();
        }
        int ozetlenenKatman = odaGruplari.Count(g => !listelenecek.Contains(g.Katman));
        if (ozetlenenKatman > 0)
            kesintiler.Add($"Etiket taşımayan {ozetlenenKatman} katmanın poligonları yalnız sayı ve alan dağılımıyla özetlendi (aday satırı yok).");

        // 4. Etiket seçimi ve kimlikler (attribute'lu bloklar, sınıflı metinler, oda içi metinler, adlar).
        var odaIcindeki = secilenOdalar.SelectMany(x => x.Etiketler).ToHashSet();
        int Oncelik(int i) => etiketler[i] switch {
            { AttributeMi: true } => 0,
            { Tur: "alan" or "kot" or "dograma" or "baslik" } => 1,
            _ when odaIcindeki.Contains(i) => 2,
            { Tur: "ad" } => 3,
            _ => 9
        };
        var tekrar = new Dictionary<(string, string), int>();
        int tekrarKesintisi = 0;
        var etiketSirasi = new List<int>();
        foreach (int i in Enumerable.Range(0, etiketler.Count).Where(i => Oncelik(i) < 9).OrderBy(Oncelik).ThenBy(i => i))
        {
            var e = etiketler[i];
            if (!e.AttributeMi && e.Tur != "baslik")
            {
                var anahtar = (e.Katman.ToUpperInvariant(), e.Deger);
                int n = tekrar[anahtar] = tekrar.GetValueOrDefault(anahtar) + 1;
                if (n > ayar.MaksAyniMetin && !odaIcindeki.Contains(i)) { tekrarKesintisi++; continue; }
            }
            etiketSirasi.Add(i);
        }
        if (tekrarKesintisi > 0)
            kesintiler.Add($"Aynı katmanda {ayar.MaksAyniMetin} kereden fazla tekrar eden {tekrarKesintisi} metin (oda adayı dışında) listelenmedi.");
        if (etiketSirasi.Count > ayar.MaksEtiket)
        {
            kesintiler.Add($"Etiket sınırı: {etiketSirasi.Count} etiketten {ayar.MaksEtiket} tanesi listelendi (önce attribute'lu bloklar, alan/kot/doğrama/başlık, sonra oda içi metinler).");
            etiketSirasi = etiketSirasi.Take(ayar.MaksEtiket).ToList();
        }
        var etiketId = new Dictionary<int, string>();
        var etiketGruplari = new List<EtiketGrubu>();
        foreach (var g in etiketSirasi.GroupBy(i => (etiketler[i].Tur, etiketler[i].Katman, etiketler[i].Blok))
                     .OrderBy(g => Oncelik(g.First())).ThenBy(g => g.Key.Tur).ThenBy(g => g.Key.Katman, StringComparer.OrdinalIgnoreCase))
        {
            var ilk = etiketler[g.First()];
            string? sira = ilk.AttributeMi ? string.Join(" | ", ilk.AttributeAdlari) : null;
            var grup = new EtiketGrubu { Tur = g.Key.Tur, Katman = g.Key.Katman, Blok = g.Key.Blok, AttributeSirasi = sira };
            foreach (int i in g)
            {
                var e = etiketler[i];
                string id = "E" + (etiketId.Count + 1);
                etiketId[i] = id;
                string deger = !e.AttributeMi ? e.Deger
                    : string.Join(" | ", e.AttributeAdlari) == sira ? string.Join(" | ", e.AttributeDegerleri) : e.Deger;
                grup.Ogeler.Add(new EtiketAdayi { Id = id, Tur = e.Tur, Konum = Nokta(e.Konum), Deger = Kisalt(deger, 90) });
            }
            etiketGruplari.Add(grup);
        }

        var odaKatmanlari = new List<OdaKatmani>();
        int odaNo = 0;
        foreach (var g in odaGruplari)
        {
            var alanlar = g.Liste.Select(x => x.P.AlanHam * alanCarpani).Order().ToList();
            var adaylar = secilenOdalar.Where(x => string.Equals(x.P.Katman, g.Katman, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.P.AlanHam)
                .Select(x => new OdaAdayi {
                    Id = "P" + (++odaNo), AlanM2 = M(x.P.AlanHam * alanCarpani), Merkez = Nokta(Agirlik(x.P.Noktalar)),
                    GenislikM = M((x.P.MaxX - x.P.MinX) * s), DerinlikM = M((x.P.MaxY - x.P.MinY) * s),
                    KoseSayisi = x.P.Noktalar.Length,
                    Etiketler = x.Etiketler.Where(etiketId.ContainsKey).Select(i => etiketId[i]).ToList()
                }).ToList();
            odaKatmanlari.Add(new OdaKatmani {
                Katman = g.Katman, Kaynak = string.Join("+", g.Liste.Select(x => x.P.Kaynak).Distinct()),
                Sayi = g.Liste.Count, Etiketli = g.Etiketli,
                AlanM2 = [M(alanlar[0]), M(alanlar[alanlar.Count / 2]), M(alanlar[^1])], Adaylar = adaylar
            });
        }

        // 5. Açıklık adayları (blok) ve serbest kapı yayları.
        var ozellikler = new Dictionary<Block, BlokOzelligi>();
        BlokOzelligi Ozellik(Block b)
        {
            if (!ozellikler.TryGetValue(b, out var o)) ozellikler[b] = o = BlokOzelliginiHesapla(b);
            return o;
        }
        var adayMi = new bool[t.Insertler.Count];
        var altinda = new bool[t.Insertler.Count];
        var aciklikHam = new List<(int Index, string Neden, double Gm, double Dm, P Merkez)>();
        for (int i = 0; i < t.Insertler.Count; i++)
        {
            var ins = t.Insertler[i];
            altinda[i] = ins.Ebeveyn >= 0 && (adayMi[ins.Ebeveyn] || altinda[ins.Ebeveyn]);
            if (altinda[i]) continue;
            var o = Ozellik(ins.Blok);
            double sx = Math.Abs(ins.Sx), sy = Math.Abs(ins.Sy);
            double gm = o.Genislik * sx * s, dm = o.Derinlik * sy * s;
            if (gm <= 0 && dm <= 0 || Math.Max(gm, dm) > 8) continue;
            bool etiketBlogu = ins.Attributeler.Count > 0;
            string ad = Normal(ins.Blok.Name), katman = Normal(ins.Katman);
            string? neden = null;
            if (o.Yay90R.Any(r => r * Math.Max(sx, sy) * s is >= 0.45 and <= 1.6)) neden = "kapı yayı";
            else if (!etiketBlogu && (AciklikAdi.IsMatch(ad) || AciklikAdi.IsMatch(katman))) neden = "ad";
            else if (!etiketBlogu && Math.Min(gm, dm) <= 0.45 && Math.Max(gm, dm) is >= 0.5 and <= 6 && o.Cizgi >= 3 &&
                     !DonatiKatmani.IsMatch(katman) && !DonatiKatmani.IsMatch(ad)) neden = "ince";
            if (neden is null) continue;
            adayMi[i] = true;
            double cx = (o.MinX + o.MaxX) / 2 * ins.Sx, cy = (o.MinY + o.MaxY) / 2 * ins.Sy;
            double rad = ins.Donus * Math.PI / 180;
            var merkez = new P(ins.Konum.X + cx * Math.Cos(rad) - cy * Math.Sin(rad), ins.Konum.Y + cx * Math.Sin(rad) + cy * Math.Cos(rad));
            aciklikHam.Add((i, neden, gm, dm, merkez));
        }
        if (aciklikHam.Count > ayar.MaksAciklik)
        {
            kesintiler.Add($"Açıklık adayı sınırı: {aciklikHam.Count} adaydan {ayar.MaksAciklik} tanesi (önce kapı yaylı ve plan içindekiler) listelendi.");
            aciklikHam = aciklikHam.OrderBy(a => a.Neden == "kapı yayı" ? 0 : a.Neden == "ad" ? 1 : 2)
                .ThenByDescending(a => PlanIcinde(a.Merkez)).Take(ayar.MaksAciklik).OrderBy(a => a.Index).ToList();
        }
        int aciklikNo = 0;
        var aciklikGruplari = aciklikHam
            .GroupBy(a => (Blok: t.Insertler[a.Index].Blok.Name, Katman: t.Insertler[a.Index].Katman, a.Neden))
            .OrderByDescending(g => g.Count())
            .Select(g => new AciklikGrubu {
                Blok = g.Key.Blok, Katman = g.Key.Katman, Neden = g.Key.Neden,
                Ogeler = g.Select(a => new AciklikAdayi {
                    Id = "A" + (++aciklikNo), Konum = Nokta(a.Merkez),
                    Donus = Math.Round(((t.Insertler[a.Index].Donus % 360) + 360) % 360, 1),
                    GenislikM = M(a.Gm), DerinlikM = M(a.Dm), Aynali = t.Insertler[a.Index].Sx * t.Insertler[a.Index].Sy < 0
                }).ToList()
            }).ToList();

        var yayHam = t.Yaylar
            .Where(y => y.R * s is >= 0.45 and <= 1.6 && !(y.Ebeveyn >= 0 && (adayMi[y.Ebeveyn] || altinda[y.Ebeveyn])))
            .ToList();
        if (yayHam.Count > ayar.MaksYay)
        {
            kesintiler.Add($"Kapı yayı sınırı: {yayHam.Count} serbest yaydan {ayar.MaksYay} tanesi (önce plan içindekiler) listelendi.");
            yayHam = yayHam.OrderByDescending(y => PlanIcinde(y.Merkez)).Take(ayar.MaksYay).ToList();
        }
        int yayNo = 0;
        var yayGruplari = yayHam.GroupBy(y => (y.Katman, y.Blok)).OrderByDescending(g => g.Count())
            .Select(g => new YayGrubu {
                Katman = g.Key.Katman, Blok = g.Key.Blok,
                Ogeler = g.Select(y => new YayAdayi {
                    Id = "Y" + (++yayNo), Merkez = Nokta(y.Merkez), YaricapM = M(y.R * s),
                    AciDeg = [Math.Round(y.Bas, 1), Math.Round(y.Bit, 1)]
                }).ToList()
            }).ToList();

        // 6. Blok ve katman özetleri.
        var blokCikti = t.Insertler.GroupBy(i => i.Blok)
            .Select(g =>
            {
                var o = Ozellik(g.Key);
                var ozellik = new List<string>();
                if (o.Yay90R.Any(r => r * s is >= 0.45 and <= 1.6)) ozellik.Add("kapı yayı");
                if (AciklikAdi.IsMatch(Normal(g.Key.Name))) ozellik.Add("açıklık adı");
                if (g.Any(i => i.Attributeler.Count > 0)) ozellik.Add("attribute");
                if (Math.Max(o.Genislik, o.Derinlik) * s > 8) ozellik.Add("büyük");
                var attr = g.SelectMany(i => i.Attributeler).GroupBy(a => a.Etiket, StringComparer.OrdinalIgnoreCase)
                    .Select(a => $"{a.Key}: {string.Join(" / ", a.Select(x => Kisalt(x.Deger, 30)).Distinct().Take(3))}").Take(6).ToList();
                return new BlokOzeti {
                    Ad = g.Key.Name, Adet = g.Count(),
                    Katmanlar = g.GroupBy(i => i.Katman, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count())
                        .Take(3).Select(x => x.Key).ToList(),
                    BoyutM = [M(o.Genislik * s), M(o.Derinlik * s)], Cizgi = o.Cizgi, Yay90 = o.Yaylar.Count,
                    Attributeler = attr.Count == 0 ? null : attr, Ozellik = ozellik.Count == 0 ? null : ozellik
                };
            })
            .OrderByDescending(b => b.Adet).ThenBy(b => b.Ad, StringComparer.OrdinalIgnoreCase).ToList();
        if (blokCikti.Count > ayar.MaksBlok)
        {
            kesintiler.Add($"Blok listesi: {blokCikti.Count} kullanılan bloktan en sık {ayar.MaksBlok} tanesi listelendi.");
            blokCikti = blokCikti.Take(ayar.MaksBlok).ToList();
        }

        var katmanDurumu = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in dxf.Layers) katmanDurumu[l.Name] = l.IsVisible && !l.IsFrozen;
        var katmanCikti = t.Katmanlar.Where(k => k.Value.Nesne > 0).OrderByDescending(k => k.Value.Nesne).Select(k =>
        {
            var v = k.Value;
            return new KatmanOzeti {
                Ad = k.Key, Acik = katmanDurumu.GetValueOrDefault(k.Key, true), Nesne = v.Nesne,
                Tipler = v.Tipler.OrderByDescending(x => x.Value).ToDictionary(x => x.Key, x => x.Value),
                KapaliPoligon = v.PoligonAlanHam.Count, Metin = v.Metin,
                MetinOrnekleri = v.Ornekler.Count == 0 ? null : v.Ornekler.Take(ayar.KatmanMetinOrnegi).ToList(),
                Bloklar = v.Bloklar.Count == 0 ? null : v.Bloklar.OrderByDescending(x => x.Value).Take(3)
                    .Select(x => $"{x.Key} ×{x.Value}").ToList(),
                Yay90 = v.Yay90,
                TaramaDeseni = v.Desenler.Count == 0 ? null : string.Join(", ", v.Desenler),
                ParalelAralikCm = ParalelAraliklar(v.Segmentler, s)
            };
        }).ToList();

        // 7. Başlıklar, çerçeveler ve kümeler: içerik sayıları kat/pafta kararına kanıt verir.
        var basliklar = etiketler.Where(e => e.Tur == "baslik").GroupBy(e => e.Deger)
            .Select(g => new BaslikMetni {
                Metin = Kisalt(g.Key, 80), Adet = g.Count(), Konumlar = g.Take(4).Select(e => Nokta(e.Konum)).ToList(),
                Katman = g.First().Katman, Olcekli = KatEtiketServisi.OlcekliBaslikMi(g.Key),
                PlanDisi = KatEtiketServisi.PlanDisiBasligiMi(g.Key)
            }).OrderByDescending(b => b.Olcekli).ThenBy(b => b.Konumlar[0][1]).ThenBy(b => b.Konumlar[0][0]).ToList();
        if (basliklar.Count > ayar.MaksBaslik)
        {
            kesintiler.Add($"Başlık listesi: {basliklar.Count} farklı başlıktan {ayar.MaksBaslik} tanesi (önce ölçekli olanlar) listelendi.");
            basliklar = basliklar.Take(ayar.MaksBaslik).ToList();
        }

        var odaMerkezleri = odaKatmanlari.SelectMany(k => k.Adaylar).Select(o => new P(o.Merkez[0], o.Merkez[1])).ToList();
        var aciklikMerkezleri = aciklikGruplari.SelectMany(g => g.Ogeler).Select(a => new P(a.Konum[0], a.Konum[1])).ToList();
        var secilenEtiketler = etiketSirasi.Select(i => etiketler[i]).ToList();
        static string AttrDegeri(Etiket e, int sira) => e.AttributeDegerleri.Count > sira ? e.AttributeDegerleri[sira] : e.Deger;
        (int Oda, int Mahal, int Ad, int Dograma, int Aciklik, List<string> Kotlar, List<string> Basliklar, List<string> Ornekler)
            Icerik(Func<P, bool> icinde)
        {
            var ic = secilenEtiketler.Where(e => icinde(e.Konum)).ToList();
            return (odaMerkezleri.Count(icinde), ic.Count(e => e.Tur == "mahal"), ic.Count(e => e.Tur == "ad"),
                ic.Count(e => e.Tur == "dograma"), aciklikMerkezleri.Count(icinde),
                ic.Where(e => e.Tur == "kot").Select(e => Kisalt(e.AttributeMi ? string.Join(" ", e.AttributeDegerleri) : e.Deger, 30))
                    .Distinct().Take(6).ToList(),
                ic.Where(e => e.Tur == "baslik").Select(e => Kisalt(e.Deger, 60)).Distinct().Take(4).ToList(),
                ic.Where(e => e.Tur is "mahal" or "ad").Select(e => Kisalt(e.AttributeMi ? AttrDegeri(e, 0) : e.Deger, 30))
                    .Distinct().Take(5).ToList());
        }
        static List<string>? Bos(List<string> l) => l.Count == 0 ? null : l;
        // Boş çerçeveler (antet, lejant) ve aynı içeriği taşıyan dış çerçeve çizgileri elenir; iç çerçeve kalır.
        var cerceveIcerik = cerceveHam.Select(c => (C: c, Ic: Icerik(p => Icinde(c, p)))).Where(x =>
            x.Ic.Oda + x.Ic.Mahal + x.Ic.Ad + x.Ic.Dograma + x.Ic.Aciklik > 0 || x.Ic.Basliklar.Count > 0).ToList();
        cerceveIcerik = cerceveIcerik.Where(x => !cerceveIcerik.Any(y => !ReferenceEquals(x.C, y.C) && y.C.AlanHam < x.C.AlanHam &&
            y.C.MinX >= x.C.MinX && y.C.MaxX <= x.C.MaxX && y.C.MinY >= x.C.MinY && y.C.MaxY <= x.C.MaxY &&
            (y.Ic.Oda, y.Ic.Mahal, y.Ic.Ad, y.Ic.Dograma, y.Ic.Aciklik) == (x.Ic.Oda, x.Ic.Mahal, x.Ic.Ad, x.Ic.Dograma, x.Ic.Aciklik))).ToList();
        if (cerceveIcerik.Count > ayar.MaksCerceve)
        {
            kesintiler.Add($"Çerçeve listesi: {cerceveIcerik.Count} dolu çerçeveden en büyük {ayar.MaksCerceve} tanesi listelendi.");
            cerceveIcerik = cerceveIcerik.Take(ayar.MaksCerceve).ToList();
        }
        var cerceveCikti = cerceveIcerik.OrderBy(x => x.C.MinX).ThenBy(x => x.C.MinY).Select((x, n) => new CerceveOzeti {
            Id = "C" + (n + 1), Katman = x.C.Katman, AlanM2 = M(x.C.AlanHam * alanCarpani),
            Sinirlar = [R(x.C.MinX), R(x.C.MinY), R(x.C.MaxX), R(x.C.MaxY)],
            Basliklar = Bos(x.Ic.Basliklar), OdaAdayi = x.Ic.Oda, MahalEtiketi = x.Ic.Mahal, AdEtiketi = x.Ic.Ad,
            DogramaEtiketi = x.Ic.Dograma, AciklikAdayi = x.Ic.Aciklik, Kotlar = Bos(x.Ic.Kotlar), Ornekler = Bos(x.Ic.Ornekler)
        }).ToList();

        var kumeCikti = kumeler.Select((k, n) =>
        {
            var tahmin = KatEtiketServisi.TahminEt(k);
            var ic = Icerik(p => p.X * s >= k.MinX && p.X * s <= k.MaxX && p.Y * s >= k.MinY && p.Y * s <= k.MaxY);
            return new PaftaOzeti {
                Id = "F" + (n + 1), Sinirlar = [R(k.MinX / s), R(k.MinY / s), R(k.MaxX / s), R(k.MaxY / s)],
                GenislikM = M(k.GenislikM), DerinlikM = M(k.DerinlikM), SegmentSayisi = k.Segmentler.Count,
                TahminiKatAdi = tahmin.EtiketBulundu ? tahmin.OnerilenAd : null,
                TahminiSira = tahmin.EtiketBulundu ? tahmin.SiraDegeri : null,
                PlanDisiBaslik = k.Metinler.Any(m => KatEtiketServisi.PlanDisiBasligiMi(m.Value)),
                Basliklar = Bos(ic.Basliklar), OdaAdayi = ic.Oda, MahalEtiketi = ic.Mahal, AdEtiketi = ic.Ad,
                DogramaEtiketi = ic.Dograma, AciklikAdayi = ic.Aciklik, Kotlar = Bos(ic.Kotlar), Ornekler = Bos(ic.Ornekler)
            };
        }).Where(k => k.OdaAdayi + k.MahalEtiketi + k.AdEtiketi + k.AciklikAdayi > 0 || k.Basliklar is not null)
          .OrderByDescending(k => k.OdaAdayi + k.MahalEtiketi + k.AciklikAdayi).ToList();
        if (kumeCikti.Count > ayar.MaksKume)
        {
            kesintiler.Add($"Küme listesi: {kumeCikti.Count} kümeden en dolu {ayar.MaksKume} tanesi listelendi.");
            kumeCikti = kumeCikti.Take(ayar.MaksKume).ToList();
        }

        var genel = new CizimGenelBilgi {
            BildirilenBirim = birim.BildirilenBirim, KatmanSayisi = dxf.Layers.Count, BlokTanimSayisi = dxf.Blocks.Count,
            UstDuzeyNesne = dxf.Entities.All.Count(), AcilmisNesne = t.AcilmisNesne,
            Sinirlar = double.IsFinite(t.MinX) ? [R(t.MinX), R(t.MinY), R(t.MaxX), R(t.MaxY)] : []
        };
        return new CizimOzeti {
            Genel = genel, Birim = birim, Cerceveler = cerceveCikti, Kumeler = kumeCikti, Basliklar = basliklar,
            Katmanlar = katmanCikti, Bloklar = blokCikti, OdaKatmanlari = odaKatmanlari, EtiketGruplari = etiketGruplari,
            AciklikGruplari = aciklikGruplari, YayGruplari = yayGruplari, Kesintiler = kesintiler
        };
    }

    public static string Json(CizimOzeti ozet, bool girintili = false)
        => JsonSerializer.Serialize(ozet, new JsonSerializerOptions {
            WriteIndented = girintili,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });

    private sealed record Etiket(string Tur, string Katman, P Konum, string Deger, string? Blok, bool AttributeMi,
        IReadOnlyList<string> AttributeAdlari, IReadOnlyList<string> AttributeDegerleri);

    private static List<Etiket> EtiketleriTopla(Toplayici t)
    {
        var sonuc = new List<Etiket>();
        foreach (var ins in t.Insertler.Where(i => i.Attributeler.Count > 0))
        {
            var konum = new P(ins.Attributeler.Average(a => a.Konum.X), ins.Attributeler.Average(a => a.Konum.Y));
            var degerler = ins.Attributeler.Select(a => Normal(a.Deger)).ToList();
            var adlar = ins.Attributeler.Select(a => Normal(a.Etiket)).ToList();
            string tur = degerler.Any(d => AlanDeseni.IsMatch(d)) ? "mahal"
                : adlar.Count(e => DogramaEtiketAdi.IsMatch(e)) >= 2 || degerler.Any(d => DogramaDeseni.IsMatch(d)) ? "dograma"
                : adlar.Any(e => e.Contains("KOT")) || degerler.Any(d => KotDeseni.IsMatch(d)) ? "kot"
                : "attr";
            string deger = string.Join(" | ", ins.Attributeler.Select(a => $"{a.Etiket}={a.Deger}"));
            sonuc.Add(new Etiket(tur, ins.Katman, konum, deger, ins.Blok.Name, true,
                ins.Attributeler.Select(a => a.Etiket).ToList(), ins.Attributeler.Select(a => a.Deger).ToList()));
        }
        var gorulen = new HashSet<(string, long, long)>();
        foreach (var m in t.Metinler)
        {
            if (!gorulen.Add((m.Deger, (long)Math.Round(m.Konum.X * 10), (long)Math.Round(m.Konum.Y * 10)))) continue;
            sonuc.Add(new Etiket(MetinTuru(m.Deger), m.Katman, m.Konum, m.Deger, m.Blok, false, [], []));
        }
        return sonuc;
    }

    private static string MetinTuru(string deger)
    {
        string n = Normal(deger);
        if (AlanDeseni.IsMatch(n)) return "alan";
        if (KotDeseni.IsMatch(n)) return "kot";
        if (DogramaDeseni.IsMatch(n) || MimariProjeMetinServisi.KapiEtiketiGenisligi(deger) is not null) return "dograma";
        if (KatEtiketServisi.CizimBasligiMi(deger)) return "baslik";
        int harf = deger.Count(char.IsLetter);
        return harf >= 2 && harf * 2 >= deger.Count(c => !char.IsWhiteSpace(c)) && deger.Length <= 60 ? "ad" : "diger";
    }

    private static BirimKaniti BirimKanitiniHesapla(DrawingUnits bildirilen, Toplayici t, List<Etiket> etiketler)
    {
        double? bildirilenM = bildirilen switch {
            DrawingUnits.Millimeters => 0.001, DrawingUnits.Centimeters => 0.01, DrawingUnits.Decimeters => 0.1,
            DrawingUnits.Meters => 1.0, DrawingUnits.Inches => 0.0254, DrawingUnits.Feet => 0.3048, _ => null
        };
        // Yazılı alanı içeren kapalı poligonlar: alan oranı ölçeğin karesidir. Etiket bir tefriş
        // poligonunun üstüne düşebileceği için içeren en küçük birkaç poligonun herhangi biri yeterlidir.
        var alanCiftleri = new List<(double[] Ham, double M2)>();
        foreach (var e in etiketler.Where(e => e.Tur is "mahal" or "alan"))
        {
            var mt = AlanDeseni.Match(Normal(e.Deger));
            if (!mt.Success || !double.TryParse(mt.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double m2) || m2 <= 0)
                continue;
            var icerenler = t.Poligonlar.Where(p => Icinde(p, e.Konum)).Select(p => p.AlanHam).Order().Take(6).ToArray();
            if (icerenler.Length > 0) alanCiftleri.Add((icerenler, m2));
        }
        // Tefriş/donatı yayları (sandalye, masa, lavabo) kapı kanadı sayılmaz.
        var kapiYaylari = t.Yaylar.Where(y => !DonatiKatmani.IsMatch(Normal(y.Katman))).ToList();
        var kapiEtiketleri = KapiEtiketleri(etiketler);
        var duvarAraliklari = HamDuvarAraliklari(t);
        var yukseklikler = t.MetinYukseklikleri.Order().ToList();
        double medyanYazi = yukseklikler.Count >= 10 ? yukseklikler[yukseklikler.Count / 2] : 0;
        var adaylar = OlcekAdaylari.Select(o =>
        {
            int alan = alanCiftleri.Count(c => c.Ham.Any(h => Math.Abs(h * o.M * o.M - c.M2) <= 0.05 * c.M2));
            int kapi = kapiYaylari.Count(y => y.R * o.M is >= 0.6 and <= 1.3);
            int etiketli = kapiEtiketleri.Count(e => kapiYaylari.Any(y =>
                Math.Abs(y.R * o.M - e.GenislikM) <= Math.Max(0.12 * e.GenislikM, 0.08) &&
                double.Hypot(y.Merkez.X - e.Konum.X, y.Merkez.Y - e.Konum.Y) * o.M <= 2.0));
            // Duvar çifti sayısı bilgi içindir: ölçek ×10 değişince başka boşluklar aynı aralığa düştüğü için puana katılmaz.
            int duvar = duvarAraliklari.Count(d => d * o.M is >= 0.08 and <= 0.6);
            bool yazi = medyanYazi * o.M is >= 0.08 and <= 0.8;
            double puan = 3 * alan + 3 * etiketli + 0.5 * Math.Min(kapi, 100) + (yazi ? 15 : 0) +
                (bildirilenM is double b && Math.Abs(b - o.M) < 1e-12 ? 1 : 0);
            return new BirimAdayi { Birim = o.Ad, MetreBirim = o.M, AlanEslesmesi = alan, KapiYayi = kapi,
                EtiketliKapi = etiketli, DuvarCifti = duvar, YaziYuksekligiMakul = yazi, Puan = Math.Round(puan, 1) };
        }).OrderByDescending(a => a.Puan).ToList();

        var en = adaylar[0];
        double secilen = en.Puan > 1 ? en.MetreBirim : bildirilenM ?? 0.001;
        string bildirilenAd = bildirilenM is null ? $"belirsiz ({bildirilen})"
            : OlcekAdaylari.FirstOrDefault(o => Math.Abs(o.M - bildirilenM.Value) < 1e-12).Ad ?? bildirilen.ToString();
        string secilenAd = OlcekAdaylari.FirstOrDefault(o => Math.Abs(o.M - secilen) < 1e-12).Ad ?? secilen.ToString(CultureInfo.InvariantCulture);
        string gerekce = en.Puan <= 1
            ? $"Ölçek kanıtı yok; {(bildirilenM is null ? "varsayılan mm" : "bildirilen birim")} kullanıldı."
            : $"Başlıkta {bildirilenAd} bildirilmiş. {en.AlanEslesmesi}/{alanCiftleri.Count} yazılı alan eşleşmesi, " +
              $"{en.EtiketliKapi}/{kapiEtiketleri.Count} kapı etiketi-yay eşleşmesi, {en.KapiYayi} kapı yayı" +
              (en.YaziYuksekligiMakul ? " ve makul yazı yüksekliği" : "") + $" {secilenAd} ölçeğini destekliyor" +
              (adaylar.Count > 1 && adaylar[1].Puan > 0.5 * en.Puan ? $"; ikinci aday {adaylar[1].Birim} (puan {adaylar[1].Puan}) yakın, kontrol edin." : ".");
        return new BirimKaniti {
            BildirilenBirim = bildirilenAd, BildirilenMetreBirim = bildirilenM ?? 0, OnerilenMetreBirim = secilen,
            Gerekce = gerekce, MedyanYaziYuksekligi = Math.Round(medyanYazi, 3), Adaylar = adaylar
        };
    }

    /// Kapı etiketleri: "K3 90/220" metinleri ve KOD/EN attribute'lu doğrama blokları (P ile başlayan pencereler hariç).
    private static List<(P Konum, double GenislikM)> KapiEtiketleri(List<Etiket> etiketler)
    {
        var sonuc = new List<(P, double)>();
        foreach (var e in etiketler.Where(e => e.Tur == "dograma"))
        {
            if (!e.AttributeMi)
            {
                if (MimariProjeMetinServisi.KapiEtiketiGenisligi(e.Deger) is double g) sonuc.Add((e.Konum, g));
                continue;
            }
            string kod = "", en = "";
            for (int i = 0; i < e.AttributeAdlari.Count; i++)
            {
                string ad = Normal(e.AttributeAdlari[i]);
                if (ad is "KOD" or "TIP" or "TYPE") kod = Normal(e.AttributeDegerleri[i]);
                else if (ad is "EN" or "GENISLIK" or "WIDTH") en = e.AttributeDegerleri[i];
            }
            if (kod.StartsWith('P') || !double.TryParse(en.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v <= 0)
                continue;
            double m = v >= 10 ? v / 100 : v;
            if (m is >= 0.55 and <= 1.8) sonuc.Add((e.Konum, m));
        }
        return sonuc;
    }

    /// Ölçekten bağımsız duvar kalınlığı kanıtı: tefriş dışı uzun ve paralel çizgi çiftlerinin ham aralıkları.
    /// Aralık, kısa çizginin dörtte birinden küçük ve örtüşme yarısından büyük olmalıdır.
    private static List<double> HamDuvarAraliklari(Toplayici t)
    {
        var secilen = t.Katmanlar.Where(k => !DonatiKatmani.IsMatch(Normal(k.Key))).SelectMany(k => k.Value.Segmentler)
            .Select(g => (g.A, g.B, L: double.Hypot(g.B.X - g.A.X, g.B.Y - g.A.Y))).Where(g => g.L > 0)
            .OrderByDescending(g => g.L).Take(3000)
            .Select(g =>
            {
                double ux = (g.B.X - g.A.X) / g.L, uy = (g.B.Y - g.A.Y) / g.L;
                if (ux < 0 || (ux == 0 && uy < 0)) { ux = -ux; uy = -uy; }
                int aci = ((int)Math.Floor(Math.Atan2(uy, ux) * 180 / Math.PI) + 180) % 180;
                return (g.A, g.B, g.L, Ux: ux, Uy: uy, Aci: aci);
            }).ToList();
        var kovalar = secilen.Select((g, i) => (g, i)).GroupBy(x => x.g.Aci).ToDictionary(x => x.Key, x => x.Select(y => y.i).ToList());
        var sonuc = new List<double>();
        for (int i = 0; i < secilen.Count; i++)
        {
            var a = secilen[i];
            foreach (int kova in new[] { (a.Aci + 179) % 180, a.Aci, (a.Aci + 1) % 180 }.Distinct())
            {
                if (!kovalar.TryGetValue(kova, out var liste)) continue;
                foreach (int j in liste)
                {
                    if (j <= i) continue;
                    var b = secilen[j];
                    if (Math.Abs(a.Ux * b.Ux + a.Uy * b.Uy) < 0.9994) continue;
                    double kisa = Math.Min(a.L, b.L);
                    double mx = (b.A.X + b.B.X) / 2 - a.A.X, my = (b.A.Y + b.B.Y) / 2 - a.A.Y;
                    double d = Math.Abs(mx * -a.Uy + my * a.Ux);
                    if (d <= kisa * 1e-6 || d > kisa / 4) continue;
                    double b0 = (b.A.X - a.A.X) * a.Ux + (b.A.Y - a.A.Y) * a.Uy;
                    double b1 = (b.B.X - a.A.X) * a.Ux + (b.B.Y - a.A.Y) * a.Uy;
                    double ortusme = Math.Min(a.L, Math.Max(b0, b1)) - Math.Max(0, Math.Min(b0, b1));
                    if (ortusme >= kisa / 2) sonuc.Add(d);
                }
            }
        }
        return sonuc;
    }

    /// Paralel çizgi çiftleri arasındaki dik uzaklığın histogramı (3–60 cm). Duvar kalınlığı ipucu verir.
    private static List<int[]>? ParalelAraliklar(List<(P A, P B)> segmentler, double s)
    {
        var secilen = segmentler
            .Select(g => (g.A, g.B, L: Math.Sqrt((g.B.X - g.A.X) * (g.B.X - g.A.X) + (g.B.Y - g.A.Y) * (g.B.Y - g.A.Y))))
            .Where(g => g.L * s >= 0.3).OrderByDescending(g => g.L).Take(1500)
            .Select(g =>
            {
                double ux = (g.B.X - g.A.X) / g.L, uy = (g.B.Y - g.A.Y) / g.L;
                if (ux < 0 || (ux == 0 && uy < 0)) { ux = -ux; uy = -uy; }
                int aci = ((int)Math.Floor(Math.Atan2(uy, ux) * 180 / Math.PI) + 180) % 180;
                return (g.A, g.B, Ux: ux, Uy: uy, Aci: aci);
            }).ToList();
        if (secilen.Count < 4) return null;
        var kovalar = secilen.Select((g, i) => (g, i)).GroupBy(x => x.g.Aci).ToDictionary(x => x.Key, x => x.Select(y => y.i).ToList());
        var histogram = new Dictionary<int, int>();
        for (int i = 0; i < secilen.Count; i++)
        {
            var a = secilen[i];
            foreach (int kova in new[] { (a.Aci + 179) % 180, a.Aci, (a.Aci + 1) % 180 }.Distinct())
            {
                if (!kovalar.TryGetValue(kova, out var liste)) continue;
                foreach (int j in liste)
                {
                    if (j <= i) continue;
                    var b = secilen[j];
                    if (Math.Abs(a.Ux * b.Ux + a.Uy * b.Uy) < 0.9994) continue;
                    double mx = (b.A.X + b.B.X) / 2 - a.A.X, my = (b.A.Y + b.B.Y) / 2 - a.A.Y;
                    double d = Math.Abs(mx * -a.Uy + my * a.Ux) * s;
                    if (d < 0.03 || d > 0.6) continue;
                    double a1 = (a.B.X - a.A.X) * a.Ux + (a.B.Y - a.A.Y) * a.Uy;
                    double b0 = (b.A.X - a.A.X) * a.Ux + (b.A.Y - a.A.Y) * a.Uy;
                    double b1 = (b.B.X - a.A.X) * a.Ux + (b.B.Y - a.A.Y) * a.Uy;
                    double ortusme = Math.Min(a1, Math.Max(b0, b1)) - Math.Max(0, Math.Min(b0, b1));
                    if (ortusme * s < 0.2) continue;
                    int cm = (int)Math.Round(d * 100);
                    histogram[cm] = histogram.GetValueOrDefault(cm) + 1;
                }
            }
        }
        var enSik = histogram.Where(h => h.Value >= 3).OrderByDescending(h => h.Value).Take(3).Select(h => new[] { h.Key, h.Value }).ToList();
        return enSik.Count == 0 ? null : enSik;
    }

    private static string Normal(string s) => s.ToUpperInvariant()
        .Replace('İ', 'I').Replace('Ş', 'S').Replace('Ö', 'O').Replace('Ü', 'U').Replace('Ç', 'C').Replace('Ğ', 'G');
}
