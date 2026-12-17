using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using netDxf;
using netDxf.Blocks;
using HamInsert = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.HamInsert;
using HamPoligon = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.HamPoligon;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;
using Toplayici = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.Toplayici;

namespace Kst.Acoustics.Core.Bina.Services;

/// Bir kat planının motor tarafından nasıl kurulduğunun sayısal dökümü (Faz 3 ölçütleri).
public sealed class MotorKatRaporu
{
    public required string Bina { get; init; }
    public required string KatAdi { get; init; }
    public required string Kaynak { get; init; }
    public int KatSirasi { get; init; }
    public double? TabanKotuM { get; init; }
    public double KatYuksekligiM { get; set; }
    public string KatYuksekligiKaniti { get; set; } = "";
    /// "poligon", "duvar_boslugu" ya da "yok".
    public string OdaYontemi { get; set; } = "yok";
    public int Oda { get; set; }
    public int AdliOda { get; set; }
    public int MetinAdliOda { get; set; }
    public int BirdenCokMahalliOda { get; set; }
    /// Oda katmanında poligonu olmayıp duvar boşluğundan tamamlanan mahal odası.
    public int TamamlananOda { get; set; }
    public int MahalEtiketi { get; set; }
    public int YerlesmeyenMahalEtiketi { get; set; }
    public int AlanFarkli { get; set; }
    public int Kapi { get; set; }
    public int Pencere { get; set; }
    public int YayKapisi { get; set; }
    public int YerlesmeyenAciklik { get; set; }
    /// Duvara oturmayan serbest yaylar: çoğu oda içindeki kabin kapısıdır; hata sayılmaz.
    public int YerlesmeyenYay { get; set; }
    public int TekrarAciklik { get; set; }
    public int Yansima { get; set; }
    public int DogramaEtiketi { get; set; }
    public int EslesenDogramaEtiketi { get; set; }
    public List<string> Notlar { get; } = new();
    /// Ayrıntılı tanı satırları (oturtulamayan blok, eşleşmeyen etiket); ölçüm ve hata ayıklama için.
    public List<string> Tani { get; } = new();
    /// KONTROL çağrısı için: duvara oturtulamayan blokların gevşek toleranslı yerleşim önerileri (kat yerel çerçevesinde).
    public List<KontrolAdayi> Adaylar { get; } = new();
    /// KONTROL çağrısı için: kattaki bütün mahal etiketleri, konumları ve düştükleri oda.
    public List<KontrolMahalEtiketi> MahalEtiketleri { get; } = new();
}

public sealed record MotorBinasi(string Ad, BinaGeometri Geometri, List<MotorKatRaporu> Katlar);

/// Ozet: motorun çizimden yeniden ürettiği özet; yorumun C/F kimlikleri buna göre çözüldü.
public sealed record MotorSonucu(double MetreBirim, List<MotorBinasi> Binalar, List<string> Notlar, CizimOzeti Ozet);

/// <summary>
/// m50 akıllı içe aktarma §4.3 (Faz 3): Claude'un YORUM kararlarını uygulayıp `BinaGeometri` kurar.
/// Yorum yalnız kaynakları seçer; geometri burada, çizimin kendisinden üretilir. Bölme yöntemi ve
/// `.e4bina` biçimi değişmez: odalar net iç poligon, açıklıklar oda kenarına yapıştırılmış segmenttir.
/// </summary>
public static partial class CizimYorumuMotoru
{
    private const double MinOdaM2 = 0.8, MaksOdaM2 = 5000;
    /// Açıklık orta noktasının duvar yüzüne en çok uzaklığı (m): duvar kalınlığı + blok ekseni payı.
    private const double YapismaToleransi = 0.6;
    /// Oturtulamayan blok için KONTROL adayı aranırken kullanılan gevşek tolerans (m).
    private const double AdayToleransi = 1.5;
    private const double MinAciklikM = 0.3, MaksAciklikM = 8;
    private const double EtiketMesafesiM = 3.0;

    private static readonly Regex Sayi = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);
    private static readonly Regex Harf = new(@"\p{L}", RegexOptions.Compiled);
    private static readonly Regex OlcuMetni = new(@"^[+\-±]?\s*\d+(?:[.,]\d+)?\s*(?:M2|M²|M|CM|MM)?$|^KOT|M²$|M2$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static MotorSonucu Uygula(string dxfYolu, CizimYorumu yorum)
        => Uygula(DxfKatPlaniParser.GeometriBelgesiniOku(dxfYolu), yorum, dxfYolu);

    public static MotorSonucu Uygula(DxfDocument dxf, CizimYorumu yorum, string? kaynakYolu = null)
    {
        ArgumentNullException.ThrowIfNull(dxf);
        ArgumentNullException.ThrowIfNull(yorum);
        var ozet = CizimOzetiServisi.Olustur(dxf, null, out var t);
        double s = yorum.Birim.Secim switch { "mm" => 0.001, "cm" => 0.01, "m" => 1.0, _ => ozet.Birim.OnerilenMetreBirim };
        var notlar = new List<string>();
        if (Math.Abs(s - ozet.Birim.OnerilenMetreBirim) > 1e-12)
            notlar.Add($"Birim yorumdan alındı ({yorum.Birim.Secim}); yerel kanıt {ozet.Birim.OnerilenMetreBirim} m/birim diyordu.");

        var sinirlar = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var c in ozet.Cerceveler) sinirlar[c.Id] = c.Sinirlar;
        foreach (var f in ozet.Kumeler) sinirlar[f.Id] = f.Sinirlar;

        var bolgeler = new List<Bolge>();
        foreach (var p in yorum.Paftalar.Where(p => p.Tur == "kat_plani"))
        {
            if (!sinirlar.TryGetValue(p.Kaynak, out var c) || c.Length != 4)
            {
                notlar.Add($"{p.Kaynak} ({p.KatAdi}): pafta özette yok; atlandı.");
                continue;
            }
            double[] b = p.Bolge is { Count: 4 } x && x[0] < x[2] && x[1] < x[3] ? x.ToArray() : c;
            var merkez = new P((b[0] + b[2]) / 2, (b[1] + b[3]) / 2);
            // Katlar arası hizalama: bölgeyi taşıyan en dış pafta çerçevesinin köşesi.
            var dis = ozet.Cerceveler.Where(f => f.Sinirlar.Length == 4 && Icerir(f.Sinirlar, merkez))
                .OrderByDescending(f => (f.Sinirlar[2] - f.Sinirlar[0]) * (f.Sinirlar[3] - f.Sinirlar[1]))
                .Select(f => f.Sinirlar).FirstOrDefault() ?? c;
            bolgeler.Add(new Bolge(p, b, new P(dis[0], dis[1])));
        }
        if (bolgeler.Count == 0)
            return new MotorSonucu(s, [], [.. notlar, "Yorumda uygulanabilir kat planı yok."], ozet);

        KesitleriUygula(bolgeler, KesitleriOku(t, yorum, sinirlar, s), notlar);
        var ctx = new Baglam(t, s, yorum, bolgeler);
        TekrarlananDuvarlarlaHizala(ctx);
        var katlar = bolgeler.Select((_, i) => KatKur(ctx, i, kaynakYolu)).ToList();

        // Kat yüksekliği her kısmın (yorumdaki "Bina") kendi ardışık kotlarından.
        var kisimlar = katlar.GroupBy(k => k.Rapor.Bina).OrderBy(g => g.Key, StringComparer.CurrentCulture).ToList();
        foreach (var g in kisimlar)
            KatYukseklikleriniBelirle(g.OrderBy(k => k.Rapor.KatSirasi).ThenBy(k => k.Rapor.TabanKotuM ?? 0).ToList());

        // m50 Faz 7 (kullanıcı kararı 2026-12-17): proje tek bina olarak açılır. Yorumun ayırdığı kısımlar (Yeşilova:
        // Kütüphane ve Spor Kompleksi) aynı kat sırasında tek M50 katında birleşir; farklı kottaki kısmın odaları kendi
        // kotunu ve yüksekliğini oda başı değer olarak taşır (TabanKotuOverrideM / YukseklikOverrideM; format değişmez).
        HavuzlariHizala(katlar);
        var sirali = KisimlariBirlestir(katlar, kisimlar.Count > 1).OrderBy(k => k.Rapor.KatSirasi).ThenBy(k => k.Rapor.TabanKotuM ?? 0).ToList();
        foreach (var adGrubu in sirali.GroupBy(k => k.Kat.Ad, StringComparer.CurrentCultureIgnoreCase).Where(x => x.Count() > 1))
            foreach (var k in adGrubu) k.Kat.Ad = $"{k.Kat.Ad} ({k.Rapor.Kaynak})";
        string binaAdi = kisimlar.Count == 1 ? kisimlar[0].Key : "";
        var geo = BinaGeometriServisi.YeniOlustur(binaAdi);
        // M50 düzeni: listedeki ilk kat en üstte, son kat tabanda.
        sirali.Reverse();
        for (int i = 0; i < sirali.Count; i++)
        {
            sirali[i].Kat.KatNo = i + 1;
            geo.Katlar.Add(sirali[i].Kat);
        }
        if (kisimlar.Count > 1)
            notlar.Add($"Yorum çizimde {kisimlar.Count} kısım ayırdı ({string.Join(", ", kisimlar.Select(g => g.Key))}); tek bina olarak birleştirildi, farklı kottaki kısımlar oda başı kot taşır.");
        return new MotorSonucu(s, [new MotorBinasi(binaAdi, geo, sirali.Select(k => k.Rapor).ToList())], notlar, ozet);
    }

    // ── Kısımların tek binada birleşmesi ───────────────────────────────────────

    /// <summary>
    /// Aynı kat sırasındaki farklı kısımların katlarını tek M50 katında birleştirir. Odası (alanı) en büyük kısım katın
    /// kotunu, yüksekliğini ve adını verir; diğer kısımların öğeleri pafta hizasıyla aynı çerçeveye taşınır, odaları kot ya da
    /// yükseklik farklıysa kendi değerlerini oda başı taşır. Bir kısımda aynı sırada iki kat varsa ikincisi ayrı kat kalır.
    /// </summary>
    private static List<KurulanKat> KisimlariBirlestir(List<KurulanKat> katlar, bool birdenCokKisim)
    {
        if (!birdenCokKisim) return katlar;
        var sonuc = new List<KurulanKat>();
        foreach (var grup in katlar.GroupBy(k => k.Rapor.KatSirasi))
        {
            var kalan = grup.OrderByDescending(k => k.Kat.Odalar.Sum(o => o.AlanM2)).ToList();
            while (kalan.Count > 0)
            {
                var ana = kalan[0];
                kalan.RemoveAt(0);
                var eklenenler = new List<KurulanKat>();
                foreach (var k in kalan.ToList())
                {
                    if (k.Rapor.Bina == ana.Rapor.Bina || eklenenler.Any(e => e.Rapor.Bina == k.Rapor.Bina)) continue;
                    KatEkle(ana, k);
                    eklenenler.Add(k);
                    kalan.Remove(k);
                }
                if (eklenenler.Count > 0)
                {
                    string Kisim(KurulanKat k) =>
                        $"{k.Rapor.Bina} {k.Rapor.KatAdi} (pafta {k.Rapor.Kaynak}, kot {k.Rapor.TabanKotuM?.ToString("+0.00;-0.00;±0.00", CultureInfo.InvariantCulture) ?? "?"}, h {k.Kat.KatYuksekligiM:0.00} m)";
                    ana.Kat.IceriAktarimNotlari.Insert(0,
                        $"Bu kat birden çok kısımdan birleşti: {string.Join("; ", eklenenler.Prepend(ana).Select(Kisim))}. Kotu farklı kısmın odaları kendi taban kotunu ve yüksekliğini taşır.");
                }
                sonuc.Add(ana);
            }
        }
        return sonuc;
    }

    /// <paramref name="ek"/> katın odalarını, açıklıklarını, arka planını ve kontrol kayıtlarını <paramref name="ana"/> kata taşır.
    private static void KatEkle(KurulanKat ana, KurulanKat ek)
    {
        var a = ana.Kat; var k = ek.Kat;
        // Her kat kendi odalarının sol alt köşesine sıfırlanmış; OriginOffset pafta hizasına göre konumdur.
        double dx = k.OriginOffset.X - a.OriginOffset.X, dy = k.OriginOffset.Y - a.OriginOffset.Y;
        Point2D T(Point2D q) => new(q.X + dx, q.Y + dy);
        double? kot = ek.Rapor.TabanKotuM is { } ekKot && (ana.Rapor.TabanKotuM is not { } anaKot || Math.Abs(ekKot - anaKot) > 0.02) ? ekKot : null;
        bool yukseklikFarkli = kot is not null || Math.Abs(k.KatYuksekligiM - a.KatYuksekligiM) > 0.02;
        foreach (var oda in k.Odalar)
        {
            oda.SinirlariTasi(T);
            oda.TabanKotuOverrideM ??= kot;
            if (yukseklikFarkli) oda.YukseklikOverrideM ??= k.KatYuksekligiM;
            a.Odalar.Add(oda);
        }
        foreach (var su in k.SuYuzeyleri) { su.Poligon = su.Poligon.Select(T).ToList(); a.SuYuzeyleri.Add(su); }
        a.OzelDogramalar.AddRange(k.OzelDogramalar.Select(d => d.Tasi(T)));
        foreach (var ac in k.IcBolmeKapilari) { ac.Bas = T(ac.Bas); ac.Bit = T(ac.Bit); a.IcBolmeKapilari.Add(ac); }
        foreach (var ac in k.Acikliklar)
        {
            ac.Bas = T(ac.Bas); ac.Bit = T(ac.Bit);
            a.Acikliklar.Add(ac);
        }
        foreach (var yay in k.DxfArclar) { yay.Merkez = T(yay.Merkez); a.DxfArclar.Add(yay); }
        foreach (var s in k.DxfSegmentler) { s.A = T(s.A); s.B = T(s.B); a.DxfSegmentler.Add(s); }
        foreach (var s in k.KayitliTespitSegmentleri ?? []) { s.A = T(s.A); s.B = T(s.B); (a.KayitliTespitSegmentleri ??= []).Add(s); }
        a.HamSegmentler.AddRange(k.HamSegmentler.Select(s => (T(s.A), T(s.B))));
        a.HamTespitSegmentler.AddRange(k.HamTespitSegmentler.Select(s => (T(s.A), T(s.B))));
        a.HamMetinler.AddRange(k.HamMetinler.Select(m => (T(m.Pos), m.Value)));
        a.KaynakKatmanlari = (a.KaynakKatmanlari ?? []).Union(k.KaynakKatmanlari ?? [], StringComparer.OrdinalIgnoreCase).ToList();
        a.IceriAktarimNotlari.AddRange(k.IceriAktarimNotlari.Select(n => $"{ek.Rapor.Bina}: {n}"));

        var r = ana.Rapor; var e = ek.Rapor;
        r.Oda += e.Oda; r.AdliOda += e.AdliOda; r.MetinAdliOda += e.MetinAdliOda; r.BirdenCokMahalliOda += e.BirdenCokMahalliOda;
        r.TamamlananOda += e.TamamlananOda; r.MahalEtiketi += e.MahalEtiketi; r.YerlesmeyenMahalEtiketi += e.YerlesmeyenMahalEtiketi;
        r.AlanFarkli += e.AlanFarkli; r.Kapi += e.Kapi; r.Pencere += e.Pencere; r.YayKapisi += e.YayKapisi;
        r.YerlesmeyenAciklik += e.YerlesmeyenAciklik; r.YerlesmeyenYay += e.YerlesmeyenYay; r.TekrarAciklik += e.TekrarAciklik;
        r.Yansima += e.Yansima; r.DogramaEtiketi += e.DogramaEtiketi; r.EslesenDogramaEtiketi += e.EslesenDogramaEtiketi;
        r.Notlar.AddRange(e.Notlar.Select(n => $"{e.Bina}: {n}"));
        r.Tani.AddRange(e.Tani.Select(n => $"{e.Bina}: {n}"));
        r.Adaylar.AddRange(e.Adaylar.Select(d => d with { Bas = T(d.Bas), Bit = T(d.Bit) }));
        r.MahalEtiketleri.AddRange(e.MahalEtiketleri.Select(m => m with { Konum = T(m.Konum) }));

        // Birleşen kat yine sol alt köşesi sıfırda olmalı (M50 kanvası ve hizalama bunu varsayar).
        var noktalar = a.Odalar.SelectMany(o => o.Poligon).ToList();
        double mx = noktalar.Min(q => q.X), my = noktalar.Min(q => q.Y);
        if (mx < -1e-9 || my < -1e-9)
        {
            double ox = Math.Min(0, mx), oy = Math.Min(0, my);
            Point2D U(Point2D q) => new(q.X - ox, q.Y - oy);
            foreach (var oda in a.Odalar) oda.SinirlariTasi(U);
            foreach (var su in a.SuYuzeyleri) su.Poligon = su.Poligon.Select(U).ToList();
            a.OzelDogramalar = a.OzelDogramalar.Select(d => d.Tasi(U)).ToList();
            foreach (var ac in a.Acikliklar.Concat(a.IcBolmeKapilari)) { ac.Bas = U(ac.Bas); ac.Bit = U(ac.Bit); }
            foreach (var yay in a.DxfArclar) yay.Merkez = U(yay.Merkez);
            foreach (var s in a.DxfSegmentler) { s.A = U(s.A); s.B = U(s.B); }
            foreach (var s in a.KayitliTespitSegmentleri ?? []) { s.A = U(s.A); s.B = U(s.B); }
            a.HamSegmentler = a.HamSegmentler.Select(s => (U(s.A), U(s.B))).ToList();
            a.HamTespitSegmentler = a.HamTespitSegmentler.Select(s => (U(s.A), U(s.B))).ToList();
            a.HamMetinler = a.HamMetinler.Select(m => (U(m.Pos), m.Value)).ToList();
            var adaylar = r.Adaylar.Select(d => d with { Bas = U(d.Bas), Bit = U(d.Bit) }).ToList();
            var etiketler = r.MahalEtiketleri.Select(m => m with { Konum = U(m.Konum) }).ToList();
            r.Adaylar.Clear(); r.Adaylar.AddRange(adaylar);
            r.MahalEtiketleri.Clear(); r.MahalEtiketleri.AddRange(etiketler);
            a.OriginOffset = new Point2D(a.OriginOffset.X + ox, a.OriginOffset.Y + oy);
        }
        a.SayilariYenile();
    }

    // ── Kat kurulumu ───────────────────────────────────────────────────────────

    private sealed record Bolge(YorumPafta Pafta, double[] Sinir, P HizaKosesi, string? KesitNotu = null, double? KesitYuksekligi = null, string? HizaNotu = null)
    {
        public double Alan => (Sinir[2] - Sinir[0]) * (Sinir[3] - Sinir[1]);
    }

    private sealed record KurulanKat(BinaKat Kat, MotorKatRaporu Rapor);

    private sealed record Mahal(string Ad, string No, double? YaziliAlanM2, P Konum, IReadOnlyList<P> Yedekler)
    {
        public string Etiket => string.Join(" ", new[] { No, Ad }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private sealed class OdaTaslagi(List<Point2D> poligon)
    {
        public List<Point2D> Poligon { get; } = poligon;
        public double AlanM2 { get; } = Math.Abs(PoligonYardimci.Alan(poligon));
        public List<Mahal> Mahaller { get; } = new();
    }

    /// Bir kattaki bütün öğeler bu bölgeye, onu içeren en küçük kat bölgesi kuralıyla atanır.
    private sealed class Baglam
    {
        public readonly Toplayici T;
        public readonly double S;
        public readonly CizimYorumu Yorum;
        public readonly List<Bolge> Bolgeler;
        private readonly Dictionary<Block, CizimOzetiServisi.BlokOzelligi> _blok = new();

        public Baglam(Toplayici t, double s, CizimYorumu yorum, List<Bolge> bolgeler)
        {
            T = t; S = s; Yorum = yorum; Bolgeler = bolgeler;
        }

        public int BolgeBul(P p)
        {
            int secilen = -1;
            for (int i = 0; i < Bolgeler.Count; i++)
                if (Icerir(Bolgeler[i].Sinir, p) && (secilen < 0 || Bolgeler[i].Alan < Bolgeler[secilen].Alan)) secilen = i;
            return secilen;
        }

        public Point2D M(P p) => new(p.X * S, p.Y * S);

        public CizimOzetiServisi.BlokOzelligi Ozellik(Block b)
        {
            if (!_blok.TryGetValue(b, out var o)) _blok[b] = o = CizimOzetiServisi.BlokOzelliginiHesapla(b);
            return o;
        }
    }

    private static KurulanKat KatKur(Baglam ctx, int bolgeNo, string? kaynakYolu)
    {
        var bolge = ctx.Bolgeler[bolgeNo];
        var p = bolge.Pafta;
        var y = ctx.Yorum;
        var rapor = new MotorKatRaporu
        {
            Bina = p.Bina, KatAdi = p.KatAdi, Kaynak = p.Kaynak, KatSirasi = p.KatSirasi, TabanKotuM = p.TabanKotuM
        };
        if (bolge.HizaNotu != null) rapor.Notlar.Add(bolge.HizaNotu);
        if (bolge.KesitNotu != null) rapor.Notlar.Add(bolge.KesitNotu);
        if (bolge.KesitYuksekligi is double h)
        {
            rapor.KatYuksekligiM = h;
            rapor.KatYuksekligiKaniti = "kesitlerde doğrulanan üst kot farkı";
        }
        bool Bende(P q) => ctx.BolgeBul(q) == bolgeNo;
        var es = StringComparer.OrdinalIgnoreCase;

        // 1. Odalar: seçilen katmanın kapalı poligonları; yoksa duvar boşluğu.
        var odaKatmanlari = y.OdaKaynagi.Katmanlar.ToHashSet(es);
        var duvarKatmanlari = y.OdaKaynagi.DuvarKatmanlari.ToHashSet(es);
        var odalar = new List<OdaTaslagi>();
        if (y.OdaKaynagi.Strateji != "duvar_boslugu")
        {
            var gorulen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hp in ctx.T.Poligonlar.Where(x => odaKatmanlari.Contains(x.Katman)))
            {
                if (!Bende(CizimOzetiServisi.Agirlik(hp.Noktalar))) continue;
                var poligon = Temizle(hp.Noktalar.Select(ctx.M).ToList());
                if (poligon.Count < 3) continue;
                var oda = new OdaTaslagi(poligon);
                if (oda.AlanM2 is < MinOdaM2 or > MaksOdaM2) continue;
                string anahtar = string.Create(CultureInfo.InvariantCulture,
                    $"{Math.Round(poligon.Min(q => q.X), 2)}|{Math.Round(poligon.Min(q => q.Y), 2)}|{Math.Round(poligon.Max(q => q.X), 2)}|{Math.Round(poligon.Max(q => q.Y), 2)}|{Math.Round(oda.AlanM2, 1)}");
                if (gorulen.Add(anahtar)) odalar.Add(oda);
            }
            if (odalar.Count > 0) rapor.OdaYontemi = "poligon";
        }

        var mahaller = MahalleriOku(ctx, Bende);
        rapor.MahalEtiketi = mahaller.Count;

        if (odalar.Count == 0 && duvarKatmanlari.Count > 0)
        {
            var bulunan = DuvarBoslugundanOdalar(ctx, Bende, duvarKatmanlari, mahaller, anaTarama: true);
            odalar.AddRange(bulunan.Select(x => new OdaTaslagi(x)).Where(o => o.AlanM2 is >= MinOdaM2 and <= MaksOdaM2));
            int cerceve = CerceveHucreleriniAt(odalar, mahaller.Select(m => ctx.M(m.Konum)).ToList());
            if (cerceve > 0) rapor.Notlar.Add($"{cerceve} duvar boşluğu hücresi pafta çerçevesi ya da antet olarak ayıklandı.");
            int govde = DuvarGovdeleriniAt(odalar);
            if (govde > 0) rapor.Notlar.Add($"{govde} ince duvar boşluğu hücresi duvar gövdesi olarak ayıklandı.");
            if (odalar.Count > 0)
            {
                rapor.OdaYontemi = "duvar_boslugu";
                if (y.OdaKaynagi.Strateji != "duvar_boslugu")
                    rapor.Notlar.Add($"Seçilen oda katmanında bu katta poligon yok; odalar duvar boşluğundan ({string.Join(", ", duvarKatmanlari)}) üretildi. Kontrol edin.");
            }
        }
        if (odalar.Count == 0) rapor.Notlar.Add("Bu katta oda üretilemedi.");
        int ic = OdalariAyikla(odalar, ctx, mahaller, rapor.OdaYontemi == "poligon");
        if (ic > 0) rapor.Notlar.Add($"{ic} oda poligonu başka bir odanın içinde kaldığı için çıkarıldı.");

        if (odalar.Count > 0 && duvarKatmanlari.Count > 0 && mahaller.Count > 0)
            EksikSinirlariTamamla(ctx, bolgeNo, odalar, mahaller, duvarKatmanlari, rapor);

        if (duvarKatmanlari.Count > 0 && mahaller.Count > 0)
            YerelSinirlariTamamla(ctx, Bende, odalar, mahaller, duvarKatmanlari, rapor);

        // 2. Mahal adları. Poligonu çizilmemiş mahaller (merdiven, asansör, teknik oda) duvar boşluğundan tamamlanır.
        var dusmeyen = new List<Mahal>();
        List<OdaTaslagi>? hucreler = null;
        foreach (var m in mahaller)
        {
            var oda = MahalOdasi(ctx, m, odalar, yakinlik: false);
            if (oda is null) dusmeyen.Add(m);
            else if (!oda.Mahaller.Any(x => x.Etiket == m.Etiket)) oda.Mahaller.Add(m);
        }
        if (rapor.OdaYontemi == "poligon" && duvarKatmanlari.Count > 0 && dusmeyen.Any(m => m.YaziliAlanM2 is not null))
        {
            int oncekiOda = odalar.Count;
            hucreler = DuvarBoslugundanOdalar(ctx, Bende, duvarKatmanlari, mahaller).Select(x => new OdaTaslagi(x)).ToList();
            foreach (var m in dusmeyen.ToList())
            {
                if (m.YaziliAlanM2 is not { } yazili) continue;
                var q = ctx.M(m.Konum);
                var hucre = hucreler.Where(h => PoligonYardimci.IsPointInside(q, h.Poligon)).MinBy(h => h.AlanM2);
                if (hucre is null || hucre.AlanM2 < yazili * 0.5 || hucre.AlanM2 > yazili * 1.6) continue;
                if (!odalar.Contains(hucre))
                {
                    // Mevcut bir odayla örtüşen hücre (kaçak taşma) alınmaz.
                    var merkez = PoligonYardimci.Centroid(hucre.Poligon);
                    if (odalar.Any(o => PoligonYardimci.IsPointInside(merkez, o.Poligon) ||
                                        o.Poligon.Any(v => PoligonYardimci.IsPointInside(v, hucre.Poligon) && !KenardaMi(v, hucre.Poligon))))
                        continue;
                    odalar.Add(hucre);
                }
                if (!hucre.Mahaller.Any(x => x.Etiket == m.Etiket)) hucre.Mahaller.Add(m);
                dusmeyen.Remove(m);
            }
            rapor.TamamlananOda += odalar.Count - oncekiOda;
            if (odalar.Count > oncekiOda)
                rapor.Notlar.Add($"Oda katmanında poligonu olmayan {odalar.Count - oncekiOda} mahal duvar boşluğundan tamamlandı (yazılı alanla uyumlu hücreler); kontrol edin.");
        }
        // Etiket dışarıdaysa önce duvar hücresi aranır. Yakındaki farklı, adı bilinen
        // bir odaya sırf 1 m içinde diye etiket eklemek eksik mahali gizler.
        foreach (var m in dusmeyen.ToList())
        {
            var yakin = MahalOdasi(ctx, m, odalar, yakinlik: true);
            if (yakin == null || yakin.Mahaller.Count != 0 && !yakin.Mahaller.Any(e => e.Etiket == m.Etiket)) continue;
            if (m.YaziliAlanM2 is double alan && Math.Abs(yakin.AlanM2-alan) > .30*alan) continue;
            if (yakin.Mahaller.Count == 0) yakin.Mahaller.Add(m);
            dusmeyen.Remove(m);
        }
        if (y.AdKaynagi.Bloklar.Count == 0 && rapor.OdaYontemi == "poligon")
        {
            // Metin etiketleri: oda sınırları poligondan geldiyse odaların kapladığı alanın 2 m dışındaki yazılar (mahal listesi
            // tablosu, aynı paftadaki başka bir çizim) etiket sayılmaz. Duvar boşluğunda süzülmez: orada dışarıda kalan etiket
            // çoğunlukla gerçekten eksik bir odadır ve kontrol listesinde görünmelidir.
            double x0 = odalar.Min(o => o.Poligon.Min(q => q.X)) - 2, x1 = odalar.Max(o => o.Poligon.Max(q => q.X)) + 2;
            double y0 = odalar.Min(o => o.Poligon.Min(q => q.Y)) - 2, y1 = odalar.Max(o => o.Poligon.Max(q => q.Y)) + 2;
            int disarida = dusmeyen.RemoveAll(m => ctx.M(m.Konum) is var q && (q.X < x0 || q.X > x1 || q.Y < y0 || q.Y > y1));
            rapor.MahalEtiketi -= disarida;
            if (disarida > 0) rapor.Tani.Add($"{disarida} metin etiketi odaların dışında kaldığı için sayılmadı.");
        }
        foreach (var m in dusmeyen)
        {
            rapor.YerlesmeyenMahalEtiketi++;
            var q = ctx.M(m.Konum);
            rapor.MahalEtiketleri.Add(new KontrolMahalEtiketi(m.Etiket, m.YaziliAlanM2, q, null));
            double d = odalar.Count == 0 ? double.PositiveInfinity : odalar.Min(o => KenarUzakligi(q, o.Poligon));
            var hucre = hucreler?.Where(h => PoligonYardimci.IsPointInside(q, h.Poligon)).MinBy(h => h.AlanM2);
            rapor.Tani.Add($"mahal {m.Etiket} ({m.YaziliAlanM2:0.##} m²) @{m.Konum.X:0},{m.Konum.Y:0}: en yakın oda kenarı {d:0.00} m" +
                (hucreler is null ? "" : hucre is null ? $", duvar boşluğu hücresi yok ({hucreler.Count} hücre)" : $", duvar boşluğu hücresi {hucre.AlanM2:0.#} m²"));
        }
        if (odalar.Any(o => o.Mahaller.Count > 1) && duvarKatmanlari.Count > 0)
        {
            hucreler ??= DuvarBoslugundanOdalar(ctx, Bende, duvarKatmanlari, mahaller).Select(x => new OdaTaslagi(x)).ToList();
            MahalleriAyir(ctx, odalar, hucreler, rapor);
        }
        var yuzeyler = DuseySinirlariBul(ctx, bolgeNo, odalar, mahaller, duvarKatmanlari, rapor);
        var modeller = odalar.ToDictionary(o => o, o => new BinaOda
            { Poligon = o.Poligon, AlanM2 = Math.Round(o.AlanM2, 2) });
        int halkali = IcAlanServisi.Uygula(modeller.Values.ToList());
        if (halkali > 0) rapor.Notlar.Add($"{halkali} mahallin içindeki bağımsız odalar net alandan düşüldü.");
        var binaOdalari = new List<BinaOda>();
        var alanOrnekleri = new List<string>();
        var metinKatmanlari = y.AdKaynagi.MetinKatmanlari.ToHashSet(es);
        int adsiz = 0;
        foreach (var oda in odalar.OrderBy(o => o.Poligon.Min(q => q.Y)).ThenBy(o => o.Poligon.Min(q => q.X)))
        {
            var bo = modeller[oda];
            foreach (var m in oda.Mahaller)
                rapor.MahalEtiketleri.Add(new KontrolMahalEtiketi(m.Etiket, m.YaziliAlanM2, ctx.M(m.Konum), bo.Id));
            if (oda.Mahaller.Count > 0)
            {
                rapor.AdliOda++;
                if (oda.Mahaller.Count > 1)
                {
                    rapor.BirdenCokMahalliOda++;
                    bo.KaynakMahalAdlari = oda.Mahaller.Select(m => m.Etiket).ToList();
                }
                double net = BinaKat.NetZeminAlaniM2(bo, yuzeyler);
                var ana = oda.Mahaller.OrderBy(m => net < bo.AlanM2 && yuzeyler.Any(s => s.Ad == m.Etiket))
                    .ThenBy(m => m.YaziliAlanM2 is { } a ? Math.Abs(a - net) : double.MaxValue).First();
                bo.Ad = ana.Etiket;
                if (net < bo.AlanM2)
                    rapor.Notlar.Add($"{bo.Ad} toplam {bo.AlanM2:0.##} m², su yüzeyi {bo.AlanM2-net:0.##} m², net zemin {net:0.##} m².");
                if (ana.YaziliAlanM2 is { } yazili && Math.Abs(yazili - net) > Math.Max(1.0, yazili * 0.10))
                {
                    rapor.AlanFarkli++;
                    if (alanOrnekleri.Count < 5) alanOrnekleri.Add($"{ana.Etiket}: yazılı {yazili:0.##} m², net {net:0.##} m²");
                }
            }
            else if (metinKatmanlari.Count > 0 && (y.AdKaynagi.Bloklar.Count > 0 || mahaller.Count == 0) && MetindenAd(ctx, oda, metinKatmanlari) is { } metin)
            {
                bo.Ad = metin;
                rapor.MetinAdliOda++;
            }
            else bo.Ad = $"Oda {++adsiz}";
            binaOdalari.Add(bo);
        }
        HavuzCevresiniTamamla(ctx, Bende, duvarKatmanlari, binaOdalari, rapor);
        rapor.Oda = binaOdalari.Count;
        if (rapor.AlanFarkli > 0)
            rapor.Notlar.Add($"{rapor.AlanFarkli} odada yazılı alan net zeminden %10'dan fazla farklı (ör. {string.Join("; ", alanOrnekleri)}).");
        if (rapor.YerlesmeyenMahalEtiketi > 0)
            rapor.Notlar.Add($"{rapor.YerlesmeyenMahalEtiketi} mahal etiketi hiçbir odaya düşmedi; bu mahallerin oda sınırı eksik olabilir.");

        // 3. Açıklıklar ve doğrama etiketleri.
        var kat = new BinaKat
        {
            Ad = string.IsNullOrWhiteSpace(p.KatAdi) ? p.Kaynak : p.KatAdi.Trim(),
            TabanKotuM = p.TabanKotuM,
            DxfFilePath = kaynakYolu ?? "",
            SuYuzeyleri = yuzeyler,
            Odalar = new ObservableCollection<BinaOda>(binaOdalari),
        };
        var yayKaynaklari = new Dictionary<Point2D, List<BinaAciklik>>();
        kat.Acikliklar = AciklikleriKur(ctx, Bende, binaOdalari, rapor, yayKaynaklari);
        int cam = CamPencereleri(ctx, Bende, binaOdalari.SelectMany(o => o.Sinirlar()).ToList(), duvarKatmanlari, kat.Acikliklar);
        if (cam > 0)
        {
            rapor.Pencere += cam;
            rapor.Notlar.Add($"{cam} pencere cam katmanındaki çizgilerden okundu (pencere bloğu yok); konum ve genişliği kontrol edin.");
        }
        DogramaEtiketleriniUygula(ctx, Bende, kat, rapor, yayKaynaklari); // cam pencereleri de etiketlensin diye sonra
        int once = kat.Acikliklar.Count;
        AciklikYardimci.KomsuDuvarlariTamamla(kat);
        rapor.Yansima = kat.Acikliklar.Count - once;

        // 4. Arka plan ve yeniden tarama için çizgiler; katın yerel çerçevesine taşıma.
        var yoksay = y.Yoksay.Katmanlar.ToHashSet(es);
        var tespit = odaKatmanlari.Concat(duvarKatmanlari).ToHashSet(es);
        foreach (var (ad, sayac) in ctx.T.Katmanlar)
        {
            if (yoksay.Contains(ad)) continue;
            bool tespitKatmani = tespit.Contains(ad);
            foreach (var (a, b) in sayac.Segmentler)
            {
                if (!Bende(new P((a.X + b.X) / 2, (a.Y + b.Y) / 2))) continue;
                var seg = (ctx.M(a), ctx.M(b));
                kat.HamSegmentler.Add(seg);
                if (tespitKatmani) kat.HamTespitSegmentler.Add(seg);
            }
        }
        kat.DxfArclar = ctx.T.Yaylar.Where(a => Bende(a.Merkez))
            .Select(a => new BinaDxfArc { Merkez = ctx.M(a.Merkez), R = a.R * ctx.S, BasAciDeg = a.Bas, BitAciDeg = a.Bit }).ToList();
        if (binaOdalari.Count > 0)
        {
            var kose = new Point2D(binaOdalari.SelectMany(o => o.Poligon).Min(q => q.X), binaOdalari.SelectMany(o => o.Poligon).Min(q => q.Y));
            DxfKatPlaniParser.NormalizeOrigin(kat);
            // NormalizeOrigin odaların en küçük köşesini sıfıra taşır; kontrol kayıtları da aynı çerçeveye alınır.
            Point2D Kaydir(Point2D q) => new(q.X - kose.X, q.Y - kose.Y);
            var adaylar = rapor.Adaylar.Select(a => a with { Bas = Kaydir(a.Bas), Bit = Kaydir(a.Bit) }).ToList();
            var etiketler = rapor.MahalEtiketleri.Select(e => e with { Konum = Kaydir(e.Konum) }).ToList();
            rapor.Adaylar.Clear(); rapor.Adaylar.AddRange(adaylar);
            rapor.MahalEtiketleri.Clear(); rapor.MahalEtiketleri.AddRange(etiketler);
            var hiza = ctx.M(bolge.HizaKosesi);
            kat.OriginOffset = new Point2D(Math.Round(kose.X - hiza.X, 4), Math.Round(kose.Y - hiza.Y, 4));
        }
        kat.KaynakKatmanlari = tespit.Order(StringComparer.Ordinal).ToList();
        kat.KayitliTespitSegmentleri = kat.HamTespitSegmentler.Select(q => new BinaDxfSegment { A = q.A, B = q.B }).ToList();
        kat.DxfSegmentler = DxfSegmentYardimci.Sadelestir(kat.HamSegmentler).Select(q => new BinaDxfSegment { A = q.A, B = q.B }).ToList();

        kat.IceriAktarimNotlari =
        [
            $"Akıllı içe aktarma (yorum sürüm {CizimYorumuSozlesmesi.Surum}): pafta {p.Kaynak}{(p.Bolge is null ? "" : " (bölge)")}, kat güveni {p.Guven}.",
            $"{rapor.Oda} oda ({rapor.OdaYontemi}), {rapor.AdliOda} mahal adlı; {kat.Acikliklar.Count(a => !a.IptalEdildi)} açıklık, {rapor.EslesenDogramaEtiketi}/{rapor.DogramaEtiketi} doğrama etiketi eşleşti.",
            .. rapor.Notlar,
            "Katlar pafta çerçevesine göre hizalandı; akslarla kontrol edin."
        ];
        return new KurulanKat(kat, rapor);
    }

    /// Kapalı poligonlarda son noktayı tekrarlamaz, art arda aynı noktaları atar.
    private static List<Point2D> Temizle(List<Point2D> p)
    {
        var sonuc = new List<Point2D>(p.Count);
        foreach (var q in p)
            if (sonuc.Count == 0 || Uzaklik(sonuc[^1], q) > 1e-4) sonuc.Add(q);
        while (sonuc.Count > 3 && Uzaklik(sonuc[0], sonuc[^1]) <= 1e-4) sonuc.RemoveAt(sonuc.Count - 1);
        return sonuc;
    }

    /// <summary>
    /// m50 Faz 7: duvar boşluğu taraması pafta çerçevesini ve antet bölmelerini de kapalı hücre olarak bulur
    /// (berecik: 1.266 m²'lik çerçeve hücresi binanın bütün odalarını "içinde kalan" diye sildiriyordu).
    /// İçinde mahal etiketli en az iki başka hücrenin merkezi olan hücre kap sayılır ve atılır (oda içindeki tefriş
    /// hücrelerinde mahal etiketi olmaz, bu yüzden gerçek oda kap sayılmaz); kabın sınırına en az iki köşesiyle
    /// oturan hücreler (antet bölmeleri, çerçeve şeritleri) de atılır. İçerideki gerçek odalar kalır.
    /// </summary>
    private static int CerceveHucreleriniAt(List<OdaTaslagi> odalar, List<Point2D> etiketler)
    {
        bool Etiketli(OdaTaslagi o) => etiketler.Any(e => PoligonYardimci.IsPointInside(e, o.Poligon));
        bool KendiEtiketiVar(OdaTaslagi b) => etiketler.Any(e => PoligonYardimci.IsPointInside(e,b.Poligon) &&
            !odalar.Any(k => k.AlanM2 < b.AlanM2 && PoligonYardimci.IsPointInside(e,k.Poligon)));
        bool AntetVar(OdaTaslagi b) => odalar.Any(k => k != b && k.Poligon.Count(q => KenardaMi(q,b.Poligon)) >= 2);
        var kaplar = odalar.Where(b => (!KendiEtiketiVar(b) || AntetVar(b)) && odalar.Count(k => !ReferenceEquals(k, b) && k.AlanM2 < b.AlanM2 && Etiketli(k) &&
                                                         PoligonYardimci.IsPointInside(PoligonYardimci.Centroid(k.Poligon), b.Poligon)) >= 2).ToList();
        if (kaplar.Count == 0) return 0;
        var atilan = kaplar.ToHashSet();
        foreach (var o in odalar.Where(o => !atilan.Contains(o)).ToList())
            if (kaplar.Any(k => o.Poligon.Count(q => KenardaMi(q, k.Poligon)) >= 2))
                atilan.Add(o);
        odalar.RemoveAll(atilan.Contains);
        return atilan.Count;
    }

    /// m50 Faz 7: iki duvar çizgisi arasındaki ince hücre (duvar gövdesi) oda değildir. Ortalama kalınlık 2·alan/çevre;
    /// 0,3 m altı duvar sayılır (en dar koridor bile ≈0,8 m verir).
    private static int DuvarGovdeleriniAt(List<OdaTaslagi> odalar) =>
        odalar.RemoveAll(o => 2 * o.AlanM2 / Math.Max(1e-9, Enumerable.Range(0, o.Poligon.Count)
            .Sum(i => Uzaklik(o.Poligon[i], o.Poligon[(i + 1) % o.Poligon.Count]))) < 0.3);

    private static int OdalariAyikla(List<OdaTaslagi> odalar, Baglam ctx, List<Mahal> mahaller, bool netKatman)
    {
        var cikan = new HashSet<OdaTaslagi>();
        foreach (var kucuk in odalar)
            foreach (var buyuk in odalar)
            {
                if (ReferenceEquals(kucuk, buyuk) || buyuk.AlanM2 <= kucuk.AlanM2 || cikan.Contains(buyuk)) continue;
                var merkez = PoligonYardimci.Centroid(kucuk.Poligon);
                if (!PoligonYardimci.IsPointInside(merkez, buyuk.Poligon)) continue;
                if (kucuk.Poligon.Count(q => PoligonYardimci.IsPointInside(q, buyuk.Poligon) || KenardaMi(q, buyuk.Poligon)) < kucuk.Poligon.Count) continue;
                // Net mahal sınırları veya bağımsız etiketler varsa iki bölgeyi de koru.
                // Aynı hacimdeki su yüzeyi ise ayrı bir oda değildir.
                var etiketler = mahaller.Where(m => PoligonYardimci.IsPointInside(ctx.M(m.Konum), kucuk.Poligon)).ToList();
                if ((netKatman || etiketler.Count > 0) &&
                    !etiketler.Any(m => m.Ad.Contains("HAVUZ",StringComparison.OrdinalIgnoreCase)) &&
                    IcAlanServisi.TamIcinde(buyuk.Poligon,kucuk.Poligon)) continue;
                cikan.Add(kucuk);
                break;
            }
        odalar.RemoveAll(cikan.Contains);
        return cikan.Count;
    }

    private static HashSet<(Point2D,Point2D)> KasaAraliklariniBul(Baglam ctx, Func<P,bool> bende, List<Point2D> noktalar)
    {
        var kasaAraliklari = new HashSet<(Point2D,Point2D)>();
        foreach (var ins in ctx.T.Insertler.Where(i => bende(i.Konum) &&
            ctx.Yorum.Aciklik.Bloklar.Any(b => b.Tip is "kapi" or "pencere" &&
                b.Blok.Equals(i.Blok.Name,StringComparison.OrdinalIgnoreCase))))
        {
            var k = ctx.M(ins.Konum);
            var blok = ctx.Ozellik(ins.Blok);
            // Karşılıklı iki menteşenin doğrultusu kimi bloklarda yerel Y eksenidir.
            bool yEkseni = blok.Yaylar.Count == 2 &&
                Math.Abs(blok.Yaylar[0].Y-blok.Yaylar[1].Y) > Math.Abs(blok.Yaylar[0].X-blok.Yaylar[1].X);
            double en = yEkseni ? blok.Derinlik * Math.Abs(ins.Sy) * ctx.S : blok.Genislik * Math.Abs(ins.Sx) * ctx.S;
            if (en is < .45 or > 2.7) continue;
            double aci = (ins.Donus + (yEkseni ? 90 : 0)) * Math.PI / 180;
            foreach (var a in noktalar.Where(p => Uzaklik(p,k) < .21))
            foreach (var b in noktalar.Where(p => Math.Abs(Uzaklik(p,a) - en) < .15 &&
                Math.Abs((p.X-a.X)*Math.Sin(aci) - (p.Y-a.Y)*Math.Cos(aci)) < .015))
                kasaAraliklari.Add((a,b));
        }
        return kasaAraliklari;
    }

    private static bool KenardaMi(Point2D q, IReadOnlyList<Point2D> poligon)
    {
        for (int i = 0; i < poligon.Count; i++)
            if (PoligonYardimci.SegmentMesafesi(q, poligon[i], poligon[(i + 1) % poligon.Count]) < 0.02) return true;
        return false;
    }

    /// <summary>
    /// Duvar katmanlarından oda hücreleri. m50 Faz 7: eski yerel hattın taraması (<c>OdalariBosluklardanYenidenTara</c>)
    /// yaydan kapı bulunca boşluk kapatmayı 0,20 m'ye indirir; yaysız geçitler ve 0,9–1,2 m'lik kapılar açık kalır, odalar
    /// birleşir ya da hiç kapanmaz. Tek bir büyük eşik de (0,60 m) 1,2 m'den dar alanları (WC kabini, dar koridor) yok eder.
    /// Akıllı hat aynı servisi iki ölçekte çağırır ve seçimi mahal etiketleriyle yapar (<see cref="EtiketleSec"/>).
    /// Yaylardan bulunan kapılar iki ölçekte de sanal duvardır. Eski hat değişmez.
    /// </summary>
    private static List<List<Point2D>> DuvarBoslugundanOdalar(Baglam ctx, Func<P, bool> bende, HashSet<string> duvarKatmanlari,
        List<Mahal> mahaller, bool anaTarama = false)
    {
        // Açıklık (cam, kapı) katmanları da sınırdır: cephe ve iç bölmelerdeki doğrama çizgileri yoksa oda duvar boşluğundan
        // kapanmaz (Beylerbeyi 1. kat: CAM eklenince 7 → 14 oda, alanlar yazılı alanın %90–105'i).
        var kapilar = ctx.Yorum.Aciklik.Bloklar.Where(b => b.Tip == "kapi").Select(b => b.Blok).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kasalar = ctx.T.Insertler.Where(i => kapilar.Contains(i.Blok.Name) && bende(i.Konum)).Select(i => ctx.M(i.Konum)).ToList();
        var yollar = ctx.T.AcikDuvarAdaylari.Where(u => anaTarama && duvarKatmanlari.Contains(u.Katman) &&
            bende(u.Noktalar[0]) && bende(u.Noktalar[^1])).ToList();
        var uclar = yollar.Where(u => u.Noktalar.Count >= 4)
            .Select(u => (A:ctx.M(u.Noktalar[0]), B:ctx.M(u.Noktalar[^1]))).ToList();
        var kopruler = uclar.Where(u => Uzaklik(u.A,u.B) is >= .65 and <= 2.5 &&
                kasalar.Any(k => Math.Min(Uzaklik(k,u.A),Uzaklik(k,u.B)) < .2)).ToList();
        // Kapı yaylarının katmanı basamak veya izdüşüm de içerebilir. Kapı uçları
        // gerçek duvar çizgileriyle doğrulanmışsa bu çizgileri oda sınırı yapma.
        bool duvarYeterli = anaTarama && kopruler.Count(k => Uzaklik(k.A,k.B) > 1.45) >= 2 &&
            mahaller.GroupBy(m => m.Etiket).Any(g => g.Count() > 1 && g.First().YaziliAlanM2 > 100);
        var sinirKatmanlari = duvarYeterli ? duvarKatmanlari :
            duvarKatmanlari.Concat(ctx.Yorum.Aciklik.YayKatmanlari).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var segmentler = new List<(Point2D A, Point2D B)>();
        foreach (var (ad, sayac) in ctx.T.Katmanlar)
        {
            if (!sinirKatmanlari.Contains(ad)) continue;
            foreach (var (a, b) in sayac.Segmentler)
                if (bende(new P((a.X + b.X) / 2, (a.Y + b.Y) / 2))) segmentler.Add((ctx.M(a), ctx.M(b)));
        }
        if (segmentler.Count == 0) return [];
        var yaylar = ctx.T.Yaylar.Where(a => bende(a.Merkez)).Select(a => (ctx.M(a.Merkez), a.R * ctx.S, a.Bas, a.Bit)).ToList();
        var sanal = AciklikTespitServisi.Bul(segmentler, yaylar, Array.Empty<BinaAciklik>())
            .Where(a => !a.IptalEdildi).Select(a => (a.Bas, a.Bit)).ToList();
        var kasaAraliklari = new HashSet<(Point2D, Point2D)>();
        if (anaTarama)
        {
            if (duvarYeterli) sanal.AddRange(kopruler);
            // İki ayrı açık polilinin uçları, kasanın karşılıklı iki yanında
            // kalabiliyor. Yalnız bloğun ekseni, eni ve konumu da tutarsa birleştir.
            if (!duvarYeterli) yollar.RemoveAll(yol => yol.Noktalar.Count < 4);
            var noktalar = yollar.SelectMany(u => new[] { ctx.M(u.Noktalar[0]), ctx.M(u.Noktalar[^1]) }).Distinct().ToList();
            kasaAraliklari = KasaAraliklariniBul(ctx,bende,noktalar);
            sanal.AddRange(kasaAraliklari);
            // Asansörün kapı bloğu çizilmemişse iki söve ucuyla doğrulanan
            // geçidi kapat. Daha geniş bir kapatma eşiği, yan holleri yutabilir.
            foreach (var m in mahaller.Where(m => m.Ad.Contains("ASANSÖR",StringComparison.OrdinalIgnoreCase) &&
                         m.YaziliAlanM2 is >= 2 and <= 9))
            {
                var q = ctx.M(m.Konum);
                var yakin = noktalar.Where(p => Uzaklik(p,q) < 2).ToList();
                var aday = (from a in yakin from b in yakin
                            where b.X-a.X is >= .85 and <= 1.8 && Math.Abs(a.Y-b.Y) < .01 &&
                                  Math.Abs(Orta(a,b).X-q.X) < .25 && Math.Abs(a.Y-q.Y) is >= .6 and <= 1.6 &&
                                  yakin.Count(p => Math.Abs(p.Y-a.Y)<.01 && p.X>a.X && p.X<b.X)==0
                            select (a,b)).ToList();
                if (aday.Count == 1)
                {
                    sanal.Add(aday[0]);
                    kasaAraliklari.Add(aday[0]);
                }
            }
            // Sahanlığı ortak hole katmadan önce basamakların gerçek dış sınırını kapat.
            foreach (var m in mahaller.Where(m => MerdivenMi(m) && m.YaziliAlanM2 is >= 2 and <= 60))
            {
                var p = BasamakSiniri(ctx, ctx.M(m.Konum), segmentler);
                if (p == null || Math.Abs(Math.Abs(PoligonYardimci.Alan(p)) / m.YaziliAlanM2!.Value - 1) > .2 ||
                    mahaller.Any(e => e != m && PoligonYardimci.IsPointInside(ctx.M(e.Konum),p))) continue;
                segmentler.RemoveAll(s => PoligonYardimci.IsPointInside(Orta(s.A,s.B),p) &&
                    Uzaklik(s.A,s.B) <= 2.5 && Math.Abs(s.A.Y-s.B.Y) < .005 &&
                    Math.Min(s.A.X,s.B.X) >= p[0].X - .01 && Math.Max(s.A.X,s.B.X) <= p[2].X + .01);
                for (int j = 0; j < p.Count; j++) sanal.Add((p[j],p[(j+1)%p.Count]));
            }
        }
        List<List<Point2D>> Tara(double kapatma) =>
            BosluktanOdaTespitServisi.OdalariBul(segmentler, new BosluktanOdaTespitServisi.Ayarlar { KapiKapatmaM = kapatma }, sanal)
                .Select(o => Temizle(o)).Where(o => o.Count >= 3).ToList();
        var ince = Tara(InceKapatmaM);
        var etiketler = mahaller.Select(m => (Konum: ctx.M(m.Konum), m.YaziliAlanM2)).ToList();
        var secilen = mahaller.Count == 0 ? ince : EtiketleSec(ince, Tara(KabaKapatmaM), etiketler);
        if (duvarYeterli && etiketler.Any(e => !secilen.Any(p => PoligonYardimci.IsPointInside(e.Konum,p) &&
                etiketler.Count(t => PoligonYardimci.IsPointInside(t.Konum,p)) == 1)))
        {
            // Çift kapı genişliğinde kalan geçitleri yalnız eksik veya birleşmiş
            // hücrelerde kapat. Başka bir etiket kayboluyorsa bölmeyi uygulama.
            double esik = Math.Min(1.05, kopruler.Max(k => Uzaklik(k.A,k.B)) / 2 + .05);
            var genis = Tara(esik);
            var tamamlanan = new List<List<Point2D>>();
            foreach (var p in secilen)
            {
                var ic = etiketler.Where(e => PoligonYardimci.IsPointInside(e.Konum,p)).ToList();
                if (ic.Count > 1)
                {
                    var bolumler = genis.Where(h => ic.Any(e => PoligonYardimci.IsPointInside(e.Konum,h)) &&
                        etiketler.Count(e => PoligonYardimci.IsPointInside(e.Konum,h)) == 1).ToList();
                    if (bolumler.Count == ic.Count && bolumler.All(h => !secilen.Any(o => o != p && OrtakAlan(h,o) > .01)))
                    {
                        tamamlanan.AddRange(bolumler);
                        continue;
                    }
                }
                tamamlanan.Add(p);
            }
            foreach (var p in genis)
                if (etiketler.Count(e => PoligonYardimci.IsPointInside(e.Konum,p)) == 1 &&
                    !tamamlanan.Any(o => OrtakAlan(p,o) > .01)) tamamlanan.Add(p);
            secilen = tamamlanan;
        }
        if (kasaAraliklari.Count > 0)
            KasaSinirlariniUygula(ctx, yollar, kasaAraliklari, secilen, mahaller);
        return secilen;
    }

    /// Duvar boşluğu taramasında kapatılan boşluğun yarısı (m): ince ölçek eski hatla aynı, kaba ölçek 1,2 m'ye kadar kapatır.
    internal const double InceKapatmaM = 0.20, KabaKapatmaM = 0.60;

    /// <summary>
    /// İki ölçekli taramadan etiketle seçim. Her etiket için: ince hücresinde başka etiket yoksa ince hücre (yazılı alan
    /// biliniyor ve tek etiketli kaba hücre ona daha yakınsa kaba hücre); değilse (ince hücre birden çok mahali birleştiriyor
    /// ya da etiket hiçbir ince hücrede değil) yalnız bu etiketi taşıyan kaba hücre.
    /// Kaba hücreyle bölünen birleşik ince hücre atılır; etiketsiz ince hücreler, seçilen bir kaba hücrenin içinde değilse kalır.
    /// </summary>
    private static List<List<Point2D>> EtiketleSec(List<List<Point2D>> ince, List<List<Point2D>> kaba, List<(Point2D Konum, double? Yazili)> mahaller)
    {
        var etiketler = mahaller.Select(m => m.Konum).ToList();
        List<Point2D>? Hucre(List<List<Point2D>> hucreler, Point2D q) =>
            hucreler.Where(h => PoligonYardimci.IsPointInside(q, h)).MinBy(h => Math.Abs(PoligonYardimci.Alan(h)));
        int EtiketSayisi(List<Point2D> h) => etiketler.Count(e => PoligonYardimci.IsPointInside(e, h));
        double Uzaklik(List<Point2D> h, double yazili) => Math.Abs(Math.Log(Math.Max(1e-6, Math.Abs(PoligonYardimci.Alan(h))) / yazili));

        var secilenKaba = new List<List<Point2D>>();
        var bolunenInce = new HashSet<List<Point2D>>(ReferenceEqualityComparer.Instance);
        foreach (var (e, yazili) in mahaller)
        {
            var i = Hucre(ince, e);
            var k = Hucre(kaba, e);
            if (k is null || EtiketSayisi(k) != 1) continue;
            if (i is not null && EtiketSayisi(i) == 1 && (yazili is not { } y || Uzaklik(i, y) <= Uzaklik(k, y))) continue;
            if (!secilenKaba.Contains(k)) secilenKaba.Add(k);
            if (i is not null) bolunenInce.Add(i);
        }
        var sonuc = new List<List<Point2D>>(secilenKaba);
        foreach (var i in ince)
        {
            if (bolunenInce.Contains(i)) continue;
            var m = PoligonYardimci.Centroid(i);
            if (secilenKaba.Any(k => PoligonYardimci.IsPointInside(m, k))) continue;
            sonuc.Add(i);
        }
        return sonuc;
    }

    // ── Mahal adları ───────────────────────────────────────────────────────────

    private static List<Mahal> MahalleriOku(Baglam ctx, Func<P, bool> bende)
    {
        var bloklar = new Dictionary<string, YorumMahalBlogu>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in ctx.Yorum.AdKaynagi.Bloklar) bloklar.TryAdd(b.Blok, b);
        var sonuc = new List<Mahal>();
        if (bloklar.Count == 0)
        {
            var metinKatmanlari = ctx.Yorum.AdKaynagi.MetinKatmanlari.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return metinKatmanlari.Count == 0 ? sonuc : MetinMahalleri(ctx, bende, metinKatmanlari);
        }
        foreach (var ins in ctx.T.Insertler)
        {
            if (!bloklar.TryGetValue(ins.Blok.Name, out var tanim) || !bende(ins.Konum)) continue;
            string ad = Attribute(ins, tanim.AdEtiketi) ?? "", no = Attribute(ins, tanim.NoEtiketi) ?? "";
            if (ad.Length == 0 && no.Length == 0) continue;
            double? alan = Attribute(ins, tanim.AlanEtiketi) is { } a && Sayi.Match(a) is { Success: true } m &&
                           double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
            sonuc.Add(new Mahal(ad, no, alan, ins.Konum, ins.Attributeler.Select(x => x.Konum).ToList()));
        }
        return sonuc;
    }

    private static readonly Regex KodMetni = new(@"^\p{L}{1,4}\s*[-.]?\s*\d+[\p{L}\d\-./]*\s*:?$", RegexOptions.Compiled);
    private static readonly Regex UcHarf = new(@"\p{L}{3,}", RegexOptions.Compiled);
    private static readonly Regex TemizAd = new(@"^[\p{Lu}][\p{Lu}\s.&'-]*$", RegexOptions.Compiled);
    private static readonly Regex AlanMetni = new(@"(\d+(?:[.,]\d+)?)\s*m(?:²|2)(?![\p{L}\d])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly string[] PaftaSozcukleri =
        ["PLANI", "ÖLÇEK", "OLCEK", "PAFTA", "PROJE", "ÇİZEN", "CIZEN", "KESİT", "KESIT", "GÖRÜNÜŞ", "GORUNUS", "TARİH", "TARIH", "DANIŞMAN", "TASARIM", "KONTROL"];

    /// <summary>
    /// m50 Faz 7: ad kaynağı metin katmanı olan çizimlerde (mahal bloğu yok) mahal etiketlerini düz yazılardan kurar.
    /// Ad gibi görünen yazılar (en az üç harflik sözcük; kod, ölçü, alan, pafta yazısı değil) arasında en baskın yazı
    /// yüksekliği (sayı × yükseklik) mahal adı sayılır; tefriş notu ve antet çoğunlukla başka yükseklikte yazılır.
    /// Alt alta yazılmış iki satır ("BAY TAZİYE" / "GİRİŞİ") birleştirilir; yakındaki "… m2" yazısı yazılı alan olur.
    /// </summary>
    private static List<Mahal> MetinMahalleri(Baglam ctx, Func<P, bool> bende, HashSet<string> katmanlar)
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var metinler = ctx.T.Metinler.Where(m => katmanlar.Contains(m.Katman) && m.Yukseklik > 0 && bende(m.Konum)).ToList();
        bool AdGibi(string d)
        {
            d = d.Trim();
            if (d.Length is < 2 or > 40 || !(UcHarf.IsMatch(d) || TemizAd.IsMatch(d)) || KodMetni.IsMatch(d) || OlcuMetni.IsMatch(d.ToUpperInvariant()) || AlanMetni.IsMatch(d) || d.Contains('/'))
                return false;
            if (d.Count(char.IsDigit) > d.Length * 0.25) return false;
            string b = d.ToUpper(tr);
            return !PaftaSozcukleri.Any(s => b.Contains(s, StringComparison.Ordinal));
        }
        // Yazı sınıfı "temiz" adlarla seçilir: büyük harf, rakamsız, parantezsiz, en çok dört sözcük (notlar çoğunlukla öyle değildir).
        bool Temiz(string d) => TemizAd.IsMatch(d.Trim()) && d.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4;
        var adaylar = metinler.Where(m => AdGibi(m.Deger)).ToList();
        var sinif = adaylar.GroupBy(m => Math.Round(m.Yukseklik, 1)).Where(g => g.Count(m => Temiz(m.Deger)) >= 3)
            .OrderByDescending(g => g.Count(m => Temiz(m.Deger)) * g.Key).ThenByDescending(g => g.Key).FirstOrDefault();
        if (sinif is null) return [];
        double h = sinif.Key;
        var secilen = adaylar.Where(m => Math.Abs(m.Yukseklik - h) <= h * 0.05)
            .GroupBy(m => (m.Deger.Trim(), Math.Round(m.Konum.X / h), Math.Round(m.Konum.Y / h))).Select(g => g.First()) // üst üste kopyalar
            .OrderByDescending(m => m.Konum.Y).ThenBy(m => m.Konum.X).ToList();
        var alanlar = metinler.Select(m => (m.Konum, E: AlanMetni.Match(m.Deger))).Where(x => x.E.Success).ToList();
        var kullanildi = new bool[secilen.Count];
        var sonuc = new List<Mahal>();
        for (int i = 0; i < secilen.Count; i++)
        {
            if (kullanildi[i]) continue;
            kullanildi[i] = true;
            var ilk = secilen[i];
            string ad = ilk.Deger.Trim();
            var noktalar = new List<P> { ilk.Konum };
            var son = ilk;
            for (int j = i + 1; j < secilen.Count; j++)
            {
                var m = secilen[j];
                if (kullanildi[j]) continue;
                double dy = son.Konum.Y - m.Konum.Y;
                if (dy > 1.9 * h) break;
                double genislik = Math.Max(son.Deger.Trim().Length, m.Deger.Trim().Length) * h * 0.6;
                if (dy < 0.5 * h || Math.Abs(m.Konum.X - son.Konum.X) > Math.Max(genislik * 0.5, 2 * h)) continue;
                kullanildi[j] = true;
                ad += " " + m.Deger.Trim();
                noktalar.Add(m.Konum);
                son = m;
            }
            double? alan = null;
            var yakin = alanlar.Select(a => (a.E, D: noktalar.Min(n => Math.Sqrt((a.Konum.X - n.X) * (a.Konum.X - n.X) + (a.Konum.Y - n.Y) * (a.Konum.Y - n.Y)))))
                .Where(a => a.D <= 5 * h).OrderBy(a => a.D).FirstOrDefault();
            if (yakin.E is { } e && double.TryParse(e.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is > 0.5 and < 20000)
                alan = v;
            sonuc.Add(new Mahal(ad, "", alan, ilk.Konum, noktalar.Skip(1).ToList()));
        }
        return sonuc;
    }

    /// "MAHAL#2" → ikinci MAHAL attribute'u.
    private static string? Attribute(HamInsert ins, string etiket)
    {
        if (string.IsNullOrWhiteSpace(etiket)) return null;
        var parca = etiket.Split('#');
        int sira = parca.Length > 1 && int.TryParse(parca[1], out var n) && n > 0 ? n : 1;
        return ins.Attributeler.Where(a => string.Equals(a.Etiket, parca[0], StringComparison.OrdinalIgnoreCase))
            .Skip(sira - 1).FirstOrDefault()?.Deger.Trim();
    }

    private static OdaTaslagi? MahalOdasi(Baglam ctx, Mahal m, List<OdaTaslagi> odalar, bool yakinlik)
    {
        foreach (var konum in m.Yedekler.Prepend(m.Konum))
        {
            var q = ctx.M(konum);
            var icinde = odalar.Where(o => PoligonYardimci.IsPointInside(q, o.Poligon)).MinBy(o => o.AlanM2);
            if (icinde is not null) return icinde;
        }
        if (!yakinlik) return null;
        // Küçük mahallerde etiket dışarıya, kılavuz çizgisiyle yazılır.
        var nokta = ctx.M(m.Konum);
        return odalar.Select(o => (Oda: o, D: KenarUzakligi(nokta, o.Poligon))).Where(x => x.D <= 1.0).OrderBy(x => x.D).Select(x => x.Oda).FirstOrDefault();
    }

    private static string? MetindenAd(Baglam ctx, OdaTaslagi oda, HashSet<string> katmanlar)
    {
        var merkez = PoligonYardimci.Centroid(oda.Poligon);
        return ctx.T.Metinler.Where(m => katmanlar.Contains(m.Katman))
            .Select(m => (m.Deger, Q: ctx.M(m.Konum)))
            .Where(m => m.Deger.Length is >= 2 and <= 40 && Harf.IsMatch(m.Deger) && !OlcuMetni.IsMatch(m.Deger.Trim()) &&
                        PoligonYardimci.IsPointInside(m.Q, oda.Poligon))
            .OrderBy(m => Uzaklik(m.Q, merkez)).Select(m => m.Deger).FirstOrDefault();
    }

    // ── Açıklıklar ─────────────────────────────────────────────────────────────

    private static List<BinaAciklik> AciklikleriKur(Baglam ctx, Func<P, bool> bende, List<BinaOda> odalar, MotorKatRaporu rapor,
        Dictionary<Point2D, List<BinaAciklik>> yayKaynaklari)
    {
        var sonuc = new List<BinaAciklik>();
        var tipler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in ctx.Yorum.Aciklik.Bloklar.Where(b => b.Tip != "diger")) tipler.TryAdd(b.Blok, b.Tip);
        var secili = new bool[ctx.T.Insertler.Count];
        var poligonlar = odalar.SelectMany(o => o.Sinirlar()).ToList();

        void Ekle((Point2D Bas, Point2D Bit)? yer, BinaAciklikTipi tip, string kaynak)
        {
            bool yay = kaynak == "yorum-yay";
            if (yer is not { } y) { if (yay) rapor.YerlesmeyenYay++; else rapor.YerlesmeyenAciklik++; return; }
            double w = Uzaklik(y.Bas, y.Bit);
            if (w < MinAciklikM) { if (yay) rapor.YerlesmeyenYay++; else rapor.YerlesmeyenAciklik++; return; }
            var orta = Orta(y.Bas, y.Bit);
            if (sonuc.Any(a => Uzaklik(Orta(a.Bas, a.Bit), orta) < 0.25)) { rapor.TekrarAciklik++; return; }
            sonuc.Add(new BinaAciklik { Bas = y.Bas, Bit = y.Bit, Tip = tip, GenislikM = Math.Round(w, 3), Kaynak = kaynak });
            if (tip == BinaAciklikTipi.Kapi) rapor.Kapi++; else rapor.Pencere++;
        }

        for (int i = 0; i < ctx.T.Insertler.Count; i++)
        {
            var ins = ctx.T.Insertler[i];
            bool ustSecili = ins.Ebeveyn >= 0 && secili[ins.Ebeveyn];
            if (!tipler.TryGetValue(ins.Blok.Name, out var tipAdi))
            {
                secili[i] = ustSecili; // seçili bloğun içindeki alt bloklar ayrı açıklık sayılmaz
                continue;
            }
            secili[i] = true;
            if (ustSecili) continue;
            var o = ctx.Ozellik(ins.Blok);
            bool gecerli = o.MaxX >= o.MinX && o.MaxY >= o.MinY;
            // Hangi kata ait olduğu bloğun geometrisinin dünyadaki merkezinden belirlenir. m50 Faz 7 (berecik): bazı bloklar
            // geometrisi uzakta tanımlanıp ters yönde uzak bir noktaya eklenir; ekleme noktası kat bölgesinin dışında kalır.
            P Dunya(double x, double yy)
            {
                double rad = ins.Donus * Math.PI / 180, lx = x * ins.Sx, ly = yy * ins.Sy;
                return new P(ins.Konum.X + lx * Math.Cos(rad) - ly * Math.Sin(rad), ins.Konum.Y + lx * Math.Sin(rad) + ly * Math.Cos(rad));
            }
            if (!bende(gecerli ? Dunya((o.MinX + o.MaxX) / 2, (o.MinY + o.MaxY) / 2) : ins.Konum)) continue;
            if (!gecerli) { rapor.YerlesmeyenAciklik++; continue; }
            bool kapi = tipAdi is "kapi" or "kapi_pencere";
            Point2D W(double x, double yy)
            {
                double rad = ins.Donus * Math.PI / 180, lx = x * ins.Sx, ly = yy * ins.Sy;
                return ctx.M(new P(ins.Konum.X + lx * Math.Cos(rad) - ly * Math.Sin(rad), ins.Konum.Y + lx * Math.Sin(rad) + ly * Math.Cos(rad)));
            }
            // Kapı genişliği sınır kutusundan değil kanat yayından okunur: kutu yayı ve kasayı da içerir.
            double olcek = Math.Max(Math.Abs(ins.Sx), Math.Abs(ins.Sy)) * ctx.S;
            var kanatlar = kapi ? o.Yaylar.Where(a => a.R * olcek is >= 0.45 and <= 1.6).ToList() : [];
            var adaylar = new List<(Point2D, Point2D)>();
            for (int k = 0; k < kanatlar.Count; k++)
                for (int m = k + 1; m < kanatlar.Count; m++)
                {
                    // Çift kanat: menteşeler karşılıklı kasalarda, aralarındaki uzaklık iki kanadın toplamı.
                    double r = kanatlar[k].R + kanatlar[m].R;
                    double d = Math.Sqrt(Math.Pow(kanatlar[k].X - kanatlar[m].X, 2) + Math.Pow(kanatlar[k].Y - kanatlar[m].Y, 2));
                    if (Math.Abs(d - r) <= 0.15 * r) adaylar.Add((W(kanatlar[k].X, kanatlar[k].Y), W(kanatlar[m].X, kanatlar[m].Y)));
                }
            if (adaylar.Count == 0 && kanatlar.Count > 0)
            {
                // Tek kanat: menteşeden kapalı kanat ucuna; yayın hangi ucu duvarda olduğu yapıştırmayla seçilir.
                var a = kanatlar.MaxBy(x => x.R);
                foreach (double aci in new[] { a.Bas, a.Bit })
                    adaylar.Add((W(a.X, a.Y), W(a.X + a.R * Math.Cos(aci * Math.PI / 180), a.Y + a.R * Math.Sin(aci * Math.PI / 180))));
            }
            (Point2D Bas, Point2D Bit, double Mesafe)? yer;
            if (adaylar.Count > 0)
                yer = adaylar.Select(a => Yapistir(a.Item1, a.Item2, poligonlar)).Where(x => x is not null).MinBy(x => x!.Value.Mesafe);
            else
            {
                // Yaysız blok: kapıda duvar yerel X ekseni boyunca (menteşe başlangıçta); pencerede uzun eksen.
                double y0 = kapi ? Math.Clamp(0, o.MinY, o.MaxY) : (o.MinY + o.MaxY) / 2;
                double x0 = kapi ? Math.Clamp(0, o.MinX, o.MaxX) : (o.MinX + o.MaxX) / 2;
                var xEkseni = (W(o.MinX, y0), W(o.MaxX, y0));
                var yEkseni = (W(x0, o.MinY), W(x0, o.MaxY));
                adaylar.AddRange(kapi || o.Genislik >= o.Derinlik ? [xEkseni, yEkseni] : [yEkseni, xEkseni]);
                yer = adaylar.Select(a => Yapistir(a.Item1, a.Item2, poligonlar)).FirstOrDefault(x => x is not null);
            }
            if (yer is null && adaylar.Select(a => Yapistir(a.Item1, a.Item2, poligonlar, AdayToleransi)).Where(x => x is not null)
                    .MinBy(x => x!.Value.Mesafe) is { } gevsek && Uzaklik(gevsek.Bas, gevsek.Bit) >= MinAciklikM)
                rapor.Adaylar.Add(new KontrolAdayi(kapi ? BinaAciklikTipi.Kapi : BinaAciklikTipi.Pencere, gevsek.Bas, gevsek.Bit,
                    Math.Round(gevsek.Mesafe, 2), ins.Blok.Name));
            if (yer is null)
                rapor.Tani.Add($"açıklık {ins.Blok.Name} @{ins.Konum.X:0},{ins.Konum.Y:0} dönüş {ins.Donus:0} ölçek {ins.Sx:0.##}/{ins.Sy:0.##} " +
                    $"blok {o.Genislik * ctx.S:0.00}×{o.Derinlik * ctx.S:0.00} m: " + string.Join(" | ", adaylar.Select(a => KenarTanisi(a.Item1, a.Item2, poligonlar))));
            Ekle(yer is { } z ? (z.Bas, z.Bit) : null, kapi ? BinaAciklikTipi.Kapi : BinaAciklikTipi.Pencere, "yorum");
        }

        // Serbest kapı yayları: menteşeden iki yaprak konumu; duvara oturan kapıdır.
        var yayKatmanlari = ctx.Yorum.Aciklik.YayKatmanlari.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var yay in ctx.T.Yaylar)
        {
            if (!yayKatmanlari.Contains(yay.Katman) || yay.Ebeveyn >= 0 && secili[yay.Ebeveyn] || !bende(yay.Merkez)) continue;
            double r = yay.R * ctx.S;
            if (r is < 0.45 or > 1.6) continue;
            var merkez = ctx.M(yay.Merkez);
            Point2D Uc(double derece) => new(merkez.X + r * Math.Cos(derece * Math.PI / 180), merkez.Y + r * Math.Sin(derece * Math.PI / 180));
            var yer = new[] { Yapistir(merkez, Uc(yay.Bas), poligonlar), Yapistir(merkez, Uc(yay.Bit), poligonlar) }
                .Where(x => x is not null).MinBy(x => x!.Value.Mesafe);
            int once = sonuc.Count;
            Ekle(yer is { } z ? (z.Bas, z.Bit) : null, BinaAciklikTipi.Kapi, "yorum-yay");
            if (sonuc.Count > once)
            {
                rapor.YayKapisi++;
                if (!yayKaynaklari.TryGetValue(merkez, out var kayitlar)) yayKaynaklari[merkez] = kayitlar = [];
                kayitlar.Add(sonuc[^1]);
            }
        }
        if (rapor.YerlesmeyenAciklik > 0)
            rapor.Notlar.Add($"{rapor.YerlesmeyenAciklik} kapı/pencere bloğu bir oda duvarına oturtulamadı; modele alınmadı.");
        return sonuc;
    }

    private static string KenarTanisi(Point2D a, Point2D b, List<List<Point2D>> poligonlar)
    {
        double uzunluk = Uzaklik(a, b);
        if (uzunluk < 1e-6) return "eksen boş";
        double ux = (b.X - a.X) / uzunluk, uy = (b.Y - a.Y) / uzunluk;
        var orta = Orta(a, b);
        double paralel = double.PositiveInfinity, herhangi = double.PositiveInfinity;
        foreach (var poligon in poligonlar)
            for (int i = 0; i < poligon.Count; i++)
            {
                var p = poligon[i];
                var q = poligon[(i + 1) % poligon.Count];
                double kenar = Uzaklik(p, q);
                if (kenar < 1e-6) continue;
                double d = PoligonYardimci.SegmentMesafesi(orta, p, q);
                herhangi = Math.Min(herhangi, d);
                double ex = (q.X - p.X) / kenar, ey = (q.Y - p.Y) / kenar;
                if (Math.Abs(ux * ey - uy * ex) <= 0.15) paralel = Math.Min(paralel, d);
            }
        bool icinde = poligonlar.Any(p => PoligonYardimci.IsPointInside(orta, p));
        return $"eksen {uzunluk:0.00} m, paralel kenar {paralel:0.00} m, herhangi kenar {herhangi:0.00} m{(icinde ? ", oda içinde" : "")}";
    }

    private static readonly Regex CamKatmani = new(@"CAM|PENCERE|WINDOW|GLAS|GLAZ|DO[GĞ]RAMA", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// m50 Faz 7: pencere bloğu olmayan çizimlerde (berecik, Beylerbeyi) camlar adı cam/pencere/doğrama olan katmanda düz
    /// çizgidir. Bu çizgiler (4 m'lik parçalar halinde) en yakın paralel oda kenarına yapıştırılır, aynı doğrudaki parçalar
    /// birleşir; mevcut açıklıkların (kapı) kapladığı kısım çıkarılır ve 0,4 m'den uzun kalan aralık pencere olur.
    /// Duvarın iki yüzüne ayrı ayrı oturan paralel cam çizgilerinden yalnız uzunu kalır (komşu yüz yansıması ayrıca kurulur).
    /// </summary>
    private static int CamPencereleri(Baglam ctx, Func<P, bool> bende, List<List<Point2D>> poligonlar, HashSet<string> duvarKatmanlari,
        List<BinaAciklik> acikliklar)
    {
        if (poligonlar.Count == 0) return 0;
        var parcalar = new List<(Point2D A, Point2D B)>();
        foreach (var (ad, sayac) in ctx.T.Katmanlar)
        {
            if (duvarKatmanlari.Contains(ad) || !CamKatmani.IsMatch(ad)) continue;
            foreach (var (ha, hb) in sayac.Segmentler)
            {
                if (!bende(new P((ha.X + hb.X) / 2, (ha.Y + hb.Y) / 2))) continue;
                Point2D a = ctx.M(ha), b = ctx.M(hb);
                double l = Uzaklik(a, b);
                if (l < 0.2) continue;
                int n = (int)Math.Ceiling(l / 4.0);
                for (int i = 0; i < n; i++)
                {
                    var p0 = new Point2D(a.X + (b.X - a.X) * i / n, a.Y + (b.Y - a.Y) * i / n);
                    var p1 = new Point2D(a.X + (b.X - a.X) * (i + 1) / n, a.Y + (b.Y - a.Y) * (i + 1) / n);
                    if (Yapistir(p0, p1, poligonlar, 0.4) is { } y) parcalar.Add((y.Bas, y.Bit));
                }
            }
        }
        if (parcalar.Count == 0) return 0;

        // Aynı doğrudaki parçalar birleşir: doğru (yön + dik uzaklık) başına 1B aralık birleştirme.
        var dogrular = new List<(Point2D O, double Ux, double Uy, List<(double T0, double T1)> Araliklar)>();
        foreach (var (a, b) in parcalar)
        {
            double l = Uzaklik(a, b);
            if (l < 1e-6) continue;
            double ux = (b.X - a.X) / l, uy = (b.Y - a.Y) / l;
            int k = dogrular.FindIndex(d => Math.Abs(d.Ux * uy - d.Uy * ux) < 0.05 && Math.Abs((a.X - d.O.X) * -d.Uy + (a.Y - d.O.Y) * d.Ux) < 0.03);
            if (k < 0) { dogrular.Add((a, ux, uy, [])); k = dogrular.Count - 1; }
            var dg = dogrular[k];
            double t0 = (a.X - dg.O.X) * dg.Ux + (a.Y - dg.O.Y) * dg.Uy, t1 = (b.X - dg.O.X) * dg.Ux + (b.Y - dg.O.Y) * dg.Uy;
            dg.Araliklar.Add((Math.Min(t0, t1), Math.Max(t0, t1)));
        }
        var adaylar = new List<(Point2D A, Point2D B)>();
        foreach (var dg in dogrular)
        {
            var sirali = dg.Araliklar.OrderBy(x => x.T0).ToList();
            var birlesik = new List<(double T0, double T1)>();
            foreach (var x in sirali)
                if (birlesik.Count > 0 && x.T0 <= birlesik[^1].T1 + 0.15) birlesik[^1] = (birlesik[^1].T0, Math.Max(birlesik[^1].T1, x.T1));
                else birlesik.Add(x);
            // Bu doğrudaki mevcut açıklıklar (kapılar) çıkarılır.
            var kesik = new List<(double T0, double T1)>();
            foreach (var (t0, t1) in birlesik)
            {
                var parca = new List<(double, double)> { (t0, t1) };
                foreach (var ac in acikliklar)
                {
                    double l = Uzaklik(ac.Bas, ac.Bit);
                    if (l < 1e-6 || Math.Abs(dg.Ux * (ac.Bit.Y - ac.Bas.Y) / l - dg.Uy * (ac.Bit.X - ac.Bas.X) / l) > 0.05 ||
                        Math.Abs((ac.Bas.X - dg.O.X) * -dg.Uy + (ac.Bas.Y - dg.O.Y) * dg.Ux) > 0.4) continue;
                    double a0 = (ac.Bas.X - dg.O.X) * dg.Ux + (ac.Bas.Y - dg.O.Y) * dg.Uy, a1 = (ac.Bit.X - dg.O.X) * dg.Ux + (ac.Bit.Y - dg.O.Y) * dg.Uy;
                    (a0, a1) = (Math.Min(a0, a1), Math.Max(a0, a1));
                    parca = parca.SelectMany(p => a1 <= p.Item1 || a0 >= p.Item2 ? new[] { p } : new[] { (p.Item1, a0), (a1, p.Item2) })
                        .Where(p => p.Item2 - p.Item1 > 0).ToList();
                }
                kesik.AddRange(parca);
            }
            foreach (var (t0, t1) in kesik.Where(x => x.T1 - x.T0 >= 0.4))
                adaylar.Add((new Point2D(dg.O.X + dg.Ux * t0, dg.O.Y + dg.Uy * t0), new Point2D(dg.O.X + dg.Ux * t1, dg.O.Y + dg.Uy * t1)));
        }
        // Duvarın karşı yüzünde paralel ve örtüşen ikinci aday atılır (uzun olan kalır).
        int eklenen = 0;
        foreach (var (a, b) in adaylar.OrderByDescending(x => Uzaklik(x.A, x.B)))
        {
            var orta = Orta(a, b);
            if (acikliklar.Any(x => Uzaklik(Orta(x.Bas, x.Bit), orta) < Math.Max(0.6, Uzaklik(a, b) / 2) &&
                                    PoligonYardimci.SegmentMesafesi(orta, x.Bas, x.Bit) < 0.6))
                continue;
            acikliklar.Add(new BinaAciklik
            {
                Bas = a, Bit = b, Tip = BinaAciklikTipi.Pencere, GenislikM = Math.Round(Uzaklik(a, b), 3),
                YukseklikM = BinaAciklik.VarsayilanYukseklik(BinaAciklikTipi.Pencere), Kaynak = "cam",
            });
            eklenen++;
        }
        return eklenen;
    }

    /// Açıklığı en yakın paralel oda kenarına yapıştırır; uçlar kenar üzerine izdüşer. M08 eşleşmesi kenara göre yapılır.
    private static (Point2D Bas, Point2D Bit, double Mesafe)? Yapistir(Point2D a, Point2D b, List<List<Point2D>> poligonlar,
        double tolerans = YapismaToleransi)
    {
        double uzunluk = Uzaklik(a, b);
        if (uzunluk < MinAciklikM || uzunluk > MaksAciklikM) return null;
        double ux = (b.X - a.X) / uzunluk, uy = (b.Y - a.Y) / uzunluk;
        var orta = Orta(a, b);
        (Point2D, Point2D, double)? en = null;
        foreach (var poligon in poligonlar)
            for (int i = 0; i < poligon.Count; i++)
            {
                var p = poligon[i];
                var q = poligon[(i + 1) % poligon.Count];
                double kenar = Uzaklik(p, q);
                if (kenar < MinAciklikM) continue;
                double ex = (q.X - p.X) / kenar, ey = (q.Y - p.Y) / kenar;
                if (Math.Abs(ux * ey - uy * ex) > 0.15) continue;
                double t = (orta.X - p.X) * ex + (orta.Y - p.Y) * ey;
                if (t < 0 || t > kenar) continue;
                double d = PoligonYardimci.SegmentMesafesi(orta, p, q);
                if (d > tolerans || en is { } e && d >= e.Item3) continue;
                en = (PoligonYardimci.SegmentProje(a, p, q), PoligonYardimci.SegmentProje(b, p, q), d);
            }
        return en;
    }

    // ── Doğrama etiketleri ─────────────────────────────────────────────────────

    private static void DogramaEtiketleriniUygula(Baglam ctx, Func<P, bool> bende, BinaKat kat, MotorKatRaporu rapor,
        Dictionary<Point2D, List<BinaAciklik>> yayKaynaklari)
    {
        var acikliklar = kat.Acikliklar;
        var tanimlar = new Dictionary<string, YorumDogramaEtiketi>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in ctx.Yorum.Aciklik.DogramaEtiketleri.Where(d => d.Kaynak == "blok_attribute")) tanimlar.TryAdd(d.Blok, d);
        var metinKatmanlari = ctx.Yorum.Aciklik.DogramaEtiketleri.Where(d => d.Kaynak == "metin" && d.Katman.Length > 0)
            .Select(d => d.Katman).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (tanimlar.Count == 0 && metinKatmanlari.Count == 0) return;
        var etiketler = new List<(string Kod, double? En, double? Boy, Point2D Konum)>();
        // m50 Faz 7: düz yazı doğrama etiketleri ("K3 90/220", "P1", "K101"): kod ve varsa EN/BOY.
        foreach (var m in ctx.T.Metinler)
        {
            if (!metinKatmanlari.Contains(m.Katman) || !bende(m.Konum) || DogramaMetni.Match(m.Deger.Trim()) is not { Success: true } e) continue;
            etiketler.Add((e.Groups[1].Value.ToUpperInvariant().Replace(" ", "").Replace("-", ""),
                SayiOku(e.Groups[2].Value), SayiOku(e.Groups[3].Value), ctx.M(m.Konum)));
        }
        foreach (var ins in ctx.T.Insertler)
        {
            if (!tanimlar.TryGetValue(ins.Blok.Name, out var d) || !bende(ins.Konum)) continue;
            etiketler.Add((Attribute(ins, d.KodEtiketi) ?? "", SayiOku(Attribute(ins, d.EnEtiketi)), SayiOku(Attribute(ins, d.BoyEtiketi)),
                ctx.M(ins.Konum)));
        }
        rapor.DogramaEtiketi = etiketler.Count;

        // Ölçü birimi etiketten etikete değişebilir (90 / 900 / 0.90): genişliğe en yakın yorum seçilir.
        static double? Metre(double? deger, double genislik) => deger is not { } v || v <= 0 ? null
            : new[] { v * 0.01, v * 0.001, v }.MinBy(x => Math.Abs(x - genislik));
        var kullanilan = new HashSet<int>();
        var dolu = new HashSet<BinaAciklik>();
        IcKapilariBul(ctx, bende, kat, etiketler, kullanilan, dolu, rapor, yayKaynaklari);
        CiftKanatlariBirlestir(ctx, bende, kat, etiketler, kullanilan, dolu, rapor);
        OzelDogramalariBul(ctx, bende, kat, etiketler, kullanilan, dolu, rapor);
        var adaylar = new List<(int E, BinaAciklik A, double D, double Carpan)>();
        for (int e = 0; e < etiketler.Count; e++)
            foreach (var a in acikliklar)
            {
                if (kullanilan.Contains(e) || dolu.Contains(a) || OzelDogramaKodu(etiketler[e].Kod)) continue;
                if (etiketler[e].Kod.StartsWith("LK", StringComparison.OrdinalIgnoreCase) && a.Tip != BinaAciklikTipi.Kapi) continue;
                if ((etiketler[e].Kod.StartsWith('P') || etiketler[e].Kod.StartsWith('W')) && a.Tip != BinaAciklikTipi.Pencere) continue;
                double d = Uzaklik(etiketler[e].Konum, Orta(a.Bas, a.Bit));
                if (d > EtiketMesafesiM) continue;
                if (etiketler[e].En is null)
                {
                    // Ölçüsüz kod (P1, K101): yalnız yakınlıkla, daha sıkı mesafede.
                    if (d <= EtiketMesafesiM / 2) adaylar.Add((e, a, d, 0));
                    continue;
                }
                if (Metre(etiketler[e].En, a.GenislikM) is not { } en) continue;
                if (Math.Abs(en - a.GenislikM) > Math.Max(0.25, a.GenislikM * 0.25)) continue;
                adaylar.Add((e, a, d, en / etiketler[e].En!.Value));
            }
        int tipFarki = 0;
        foreach (var (e, a, _, carpan) in adaylar.OrderBy(x => x.D))
        {
            if (kullanilan.Contains(e) || dolu.Contains(a)) continue;
            kullanilan.Add(e); dolu.Add(a);
            var et = etiketler[e];
            if (et.Boy is { } boy && boy * carpan is var h && h is >= 0.3 and <= 6) a.YukseklikM = Math.Round(h, 3);
            if (et.Kod.Length > 0) a.Kaynak = $"yorum:{et.Kod}";
            bool pencereKodu = et.Kod.StartsWith('P') || et.Kod.StartsWith('W');
            if (pencereKodu == (a.Tip == BinaAciklikTipi.Kapi)) tipFarki++;
        }
        BosluktanKapilariTamamla(ctx, bende, kat, etiketler, kullanilan, rapor);
        CizgidenPencereleriTamamla(ctx,bende,kat,etiketler,kullanilan,rapor);
        rapor.EslesenDogramaEtiketi = kullanilan.Count;
        for (int e = 0; e < etiketler.Count; e++)
        {
            if (kullanilan.Contains(e)) continue;
            var et = etiketler[e];
            var yakin = acikliklar.OrderBy(a => Uzaklik(et.Konum, Orta(a.Bas, a.Bit))).FirstOrDefault();
            rapor.Tani.Add($"etiket {et.Kod} EN {et.En} BOY {et.Boy}: " + (yakin is null ? "katta açıklık yok"
                : $"en yakın açıklık {Uzaklik(et.Konum, Orta(yakin.Bas, yakin.Bit)):0.00} m, genişlik {yakin.GenislikM:0.00} m{(dolu.Contains(yakin) ? " (dolu)" : "")}"));
        }
        if (etiketler.Count > kullanilan.Count)
            rapor.Notlar.Add($"{etiketler.Count - kullanilan.Count}/{etiketler.Count} doğrama etiketi bir açıklıkla eşleşmedi (≤{EtiketMesafesiM:0} m ve genişlik uyumu).");
        if (tipFarki > 0)
            rapor.Notlar.Add($"{tipFarki} açıklığın tipi doğrama koduyla çelişiyor (P/W kodlu kapı ya da K kodlu pencere); kontrol edin.");
    }

    /// K = kapı, P/W = pencere; D bilerek yok (berecik'te "D-1" duvar dekoru kodu).
    private static readonly Regex DogramaMetni = new(@"^(LK[0-9]*|[KPW][- ]?\d{1,3}[A-Za-z]?)-?(?:\s*[-:]?\s*(\d{2,4})\s*[/xX]\s*(\d{2,4}))?$", RegexOptions.Compiled);

    private static double? SayiOku(string? s) => s is not null && Sayi.Match(s) is { Success: true } m &&
        double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    // ── Kat yükseklikleri ──────────────────────────────────────────────────────

    /// Aynı yapının ardışık kat kotları farkı; okunamazsa komşu kat yüksekliği ya da 3,00 m geçici değer.
    private static void KatYukseklikleriniBelirle(List<KurulanKat> sirali)
    {
        for (int i = 0; i < sirali.Count; i++)
        {
            var r = sirali[i].Rapor;
            if (i + 1 < sirali.Count && r.TabanKotuM is { } alt && sirali[i + 1].Rapor.TabanKotuM is { } ust &&
                ust - alt is var h && h is >= 2 and <= 15)
            {
                r.KatYuksekligiM = Math.Round(h, 3);
                r.KatYuksekligiKaniti = "ardışık kat kotları farkı";
            }
        }
        for (int i = 0; i < sirali.Count; i++)
        {
            var r = sirali[i].Rapor;
            if (r.KatYuksekligiM > 0) continue;
            var komsu = sirali.Take(i).Reverse().Concat(sirali.Skip(i + 1)).Select(k => k.Rapor.KatYuksekligiKaniti == "ardışık kat kotları farkı" ? k.Rapor.KatYuksekligiM : 0)
                .FirstOrDefault(h => h > 0);
            r.KatYuksekligiM = komsu > 0 ? komsu : 3.0;
            r.KatYuksekligiKaniti = komsu > 0 ? "komşu kat yüksekliği; kontrol gerekli" : "okunamadı, 3,00 m geçici değer; kontrol gerekli";
        }
        foreach (var k in sirali)
        {
            k.Kat.KatYuksekligiM = k.Rapor.KatYuksekligiM;
            k.Kat.IceriAktarimNotlari.Insert(1, $"Kat yüksekliği {k.Rapor.KatYuksekligiM:0.##} m ({k.Rapor.KatYuksekligiKaniti}).");
        }
    }

    // ── Geometri yardımcıları ──────────────────────────────────────────────────

    private static bool Icerir(IReadOnlyList<double> s, P p) => p.X >= s[0] && p.X <= s[2] && p.Y >= s[1] && p.Y <= s[3];

    private static double Uzaklik(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Point2D Orta(Point2D a, Point2D b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static double KenarUzakligi(Point2D q, IReadOnlyList<Point2D> poligon)
    {
        double en = double.PositiveInfinity;
        for (int i = 0; i < poligon.Count; i++)
            en = Math.Min(en, PoligonYardimci.SegmentMesafesi(q, poligon[i], poligon[(i + 1) % poligon.Count]));
        return en;
    }
}
