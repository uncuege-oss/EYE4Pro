using System.Globalization;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Geometry;
using Kst.Acoustics.Core.BuildingAcoustics.Models;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// <summary>
/// m50 akıllı içe aktarma Faz 6 (plan §6 ölçütleri), bir yapı için: adlı mahal oranı, mahal alanı hatası,
/// açıklık ve doğrama etiketi eşleşmesi, M08 eşleşmeyen açıklık. Kontrol düzeltmeleri uygulandıktan sonraki modelden ölçülür.
/// </summary>
public sealed record AkilliBinaOlcutu
{
    public string Bina { get; init; } = "";
    public int Kat { get; init; }
    public int Oda { get; init; }
    /// Adı kattaki bir mahal etiketiyle aynı olan oda.
    public int AdliOda { get; init; }
    public int MahalEtiketi { get; init; }
    /// Hiçbir odaya düşmeyen mahal etiketi (eksik oda belirtisi).
    public int DusmeyenEtiket { get; init; }
    /// Yazılı alanı olan ve adı o etikette olan oda sayısı ve net zemin alanının yazılı alandan bağıl sapmasının medyanı (%).
    public int AlanOlculenOda { get; init; }
    public double AlanHatasiMedyanYuzde { get; init; }
    /// Yazılı alandan %15'ten fazla sapan oda.
    public int AlanSapanOda { get; init; }
    public int Kapi { get; init; }
    public int Pencere { get; init; }
    public int DogramaEtiketi { get; init; }
    public int EslesenDogramaEtiketi { get; init; }
    public int M08Aciklik { get; init; }
    public int M08Eslesmeyen { get; init; }
    /// Faz 7: oda başına yazılı alandan bağıl sapma; anahtar "kat|etiket#sıra". Karşılaştırma ortak odalarda yapılır
    /// (yeni bulunan oda, var olan odanın bozulması sayılmaz). Eski kayıtlarda boştur.
    public Dictionary<string, double> OdaAlanSapmalari { get; init; } = [];

    public double AdliOran => Oda == 0 ? 0 : (double)AdliOda / Oda;
    public double DogramaOrani => DogramaEtiketi == 0 ? 0 : (double)EslesenDogramaEtiketi / DogramaEtiketi;
}

/// Bir yüklemenin bütün ölçütleri (yapılar + kontrol ve çağrı ölçüleri).
public sealed record AkilliOlcutler
{
    public List<AkilliBinaOlcutu> Binalar { get; init; } = [];
    public int KontrolMaddesi { get; init; }
    public int YerelUyari { get; init; }
    public int UygulananDuzeltme { get; init; }
    public int ReddedilenOneri { get; init; }
    /// Bu yüklemede ödenen tutar (önbellekten gelen çağrılar 0).
    public double TutarUsd { get; init; }
    public double SureSn { get; init; }
}

/// Karşılaştırmanın tek satırı: ölçüt adı, önceki ve yeni değer, kötüleşti mi.
public sealed record OlcutFarki(string Bina, string Olcut, string Onceki, string Yeni, bool Kotulesti, bool Iyilesti);

public static class AkilliOlcum
{
    public static AkilliBinaOlcutu Olc(MotorBinasi bina)
    {
        var geo = bina.Geometri;
        int adli = 0, dusmeyen = 0, etiket = 0, sapan = 0, kapi = 0, pencere = 0, dograma = 0, eslesen = 0;
        var hatalar = new List<double>();
        var sapmalar = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < geo.Katlar.Count; i++)
        {
            var kat = geo.Katlar[i];
            var rapor = i < bina.Katlar.Count ? bina.Katlar[i] : null;
            var etiketler = rapor?.MahalEtiketleri ?? [];
            var odaIdleri = kat.Odalar.Select(o => o.Id).ToHashSet();
            var adlar = etiketler.Select(e => e.Etiket.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            etiket += etiketler.Count;
            dusmeyen += etiketler.Count(e => e.OdaId is null || !odaIdleri.Contains(e.OdaId));
            foreach (var oda in kat.Odalar)
            {
                if (adlar.Contains(oda.Ad.Trim())) adli++;
                var yazili = etiketler.FirstOrDefault(e => e.OdaId == oda.Id && e.YaziliAlanM2 is > 0 &&
                                                         string.Equals(e.Etiket.Trim(), oda.Ad.Trim(), StringComparison.OrdinalIgnoreCase))?.YaziliAlanM2;
                if (yazili is { } y)
                {
                    double h = Math.Abs(kat.NetZeminAlaniM2(oda) - y) / y;
                    hatalar.Add(h);
                    if (h > 0.15) sapan++;
                    string anahtar = $"{kat.Ad}|{oda.Ad.Trim()}";
                    for (int n = 2; sapmalar.ContainsKey(anahtar); n++) anahtar = $"{kat.Ad}|{oda.Ad.Trim()}#{n}";
                    sapmalar[anahtar] = Math.Round(h, 4);
                }
            }
            kapi += kat.Acikliklar.Count(a => Asil(a) && a.Tip == BinaAciklikTipi.Kapi);
            pencere += kat.Acikliklar.Count(a => Asil(a) && a.Tip == BinaAciklikTipi.Pencere);
            dograma += rapor?.DogramaEtiketi ?? 0;
            eslesen += rapor?.EslesenDogramaEtiketi ?? 0;
        }
        var proje = new BinaProje();
        var m08 = BinaGeometriMekanAdapteri.Uygula(proje, geo);
        hatalar.Sort();
        return new AkilliBinaOlcutu
        {
            Bina = bina.Ad, Kat = geo.Katlar.Count, Oda = geo.Katlar.Sum(k => k.Odalar.Count), AdliOda = adli,
            MahalEtiketi = etiket, DusmeyenEtiket = dusmeyen,
            AlanOlculenOda = hatalar.Count, AlanHatasiMedyanYuzde = hatalar.Count == 0 ? 0 : Math.Round(Medyan(hatalar) * 100, 1), AlanSapanOda = sapan,
            Kapi = kapi, Pencere = pencere, DogramaEtiketi = dograma, EslesenDogramaEtiketi = eslesen,
            M08Aciklik = m08.AtananAciklik + m08.EslesmeyenAciklik, M08Eslesmeyen = m08.EslesmeyenAciklik,
            OdaAlanSapmalari = sapmalar,
        };
    }

    public static AkilliOlcutler Olc(IEnumerable<MotorBinasi> binalar, IReadOnlyCollection<AkilliKontrolOgesi> liste, double tutar, TimeSpan sure) => new()
    {
        Binalar = binalar.Select(Olc).ToList(),
        KontrolMaddesi = liste.Count(k => k.Tur == KontrolOgesiTuru.KontrolMaddesi),
        YerelUyari = liste.Count(k => k.Tur == KontrolOgesiTuru.Uyari),
        UygulananDuzeltme = liste.Count(k => k.Tur == KontrolOgesiTuru.Uygulandi),
        ReddedilenOneri = liste.Count(k => k.Tur == KontrolOgesiTuru.Reddedildi),
        TutarUsd = Math.Round(tutar, 4), SureSn = Math.Round(sure.TotalSeconds, 1),
    };

    /// İptal edilmemiş ve komşu yüz yansıması olmayan açıklık (yansıma `Kaynak`ı "-yansima" ile biter).
    public static bool Asil(BinaAciklik a) => !a.IptalEdildi && !(a.Kaynak?.EndsWith("-yansima", StringComparison.Ordinal) ?? false);

    private static double Medyan(List<double> s) => s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;

    /// <summary>
    /// İki koşunun ölçütlerini yapı yapı karşılaştırır. Kötüleşme: daha az kat, adlı oda ya da eşleşen doğrama etiketi;
    /// daha çok düşmeyen etiket ya da M08 eşleşmeyen açıklık; ortak odalarda alanın bozulması ya da ölçülü odanın kaybolması
    /// (oda başı sapma yoksa: sapan oda sayısı ve alan hatası medyanında 1 puandan fazla artış).
    /// Yapı adı ile eşleşir; bir yapının kaybolması da kötüleşmedir.
    /// </summary>
    public static List<OlcutFarki> Karsilastir(AkilliOlcutler onceki, AkilliOlcutler yeni)
    {
        var c = CultureInfo.GetCultureInfo("tr-TR");
        var sonuc = new List<OlcutFarki>();
        if (onceki.Binalar.Count > 1 && yeni.Binalar.Count == 1 && !onceki.Binalar.Any(b => string.Equals(b.Bina, yeni.Binalar[0].Bina, StringComparison.OrdinalIgnoreCase)))
        {
            // m50 Faz 7: kısımlar tek binada birleşti; önceki yapıların toplamı karşılaştırılır (kat adları değiştiği için
            // oda başı alan sapması kullanılmaz, sayısal karşılaştırmaya düşülür).
            var t = onceki.Binalar;
            var toplam = new AkilliBinaOlcutu
            {
                Bina = yeni.Binalar[0].Bina, Kat = t.Sum(b => b.Kat), Oda = t.Sum(b => b.Oda), AdliOda = t.Sum(b => b.AdliOda),
                MahalEtiketi = t.Sum(b => b.MahalEtiketi), DusmeyenEtiket = t.Sum(b => b.DusmeyenEtiket), AlanOlculenOda = t.Sum(b => b.AlanOlculenOda),
                AlanSapanOda = t.Sum(b => b.AlanSapanOda), AlanHatasiMedyanYuzde = yeni.Binalar[0].AlanHatasiMedyanYuzde,
                Kapi = t.Sum(b => b.Kapi), Pencere = t.Sum(b => b.Pencere), DogramaEtiketi = t.Sum(b => b.DogramaEtiketi),
                EslesenDogramaEtiketi = t.Sum(b => b.EslesenDogramaEtiketi), M08Aciklik = t.Sum(b => b.M08Aciklik), M08Eslesmeyen = t.Sum(b => b.M08Eslesmeyen),
            };
            sonuc.Add(new(yeni.Binalar[0].Bina is "" ? "(yapı)" : yeni.Binalar[0].Bina, "yapılar birleşti",
                string.Join(" + ", t.Select(b => b.Bina)), "tek bina", false, false));
            var tek = yeni.Binalar[0] with { OdaAlanSapmalari = [] };
            // Kat sayısı birleşmede doğal olarak azalır; tarafsız raporlanır.
            return [.. sonuc, .. Karsilastir(onceki with { Binalar = [toplam with { Kat = tek.Kat }] }, yeni with { Binalar = [tek] })];
        }
        foreach (var o in onceki.Binalar)
        {
            var y = yeni.Binalar.FirstOrDefault(b => string.Equals(b.Bina, o.Bina, StringComparison.OrdinalIgnoreCase));
            string ad = o.Bina is "" ? "(yapı)" : o.Bina;
            if (y is null) { sonuc.Add(new(ad, "yapı", "var", "yok", true, false)); continue; }
            void Sayi(string olcut, int a, int b, bool cokIyi)
            {
                if (a == b) return;
                bool iyi = cokIyi ? b > a : b < a;
                sonuc.Add(new(ad, olcut, a.ToString(c), b.ToString(c), !iyi, iyi));
            }
            Sayi("kat", o.Kat, y.Kat, true);
            if (o.Oda != y.Oda) sonuc.Add(new(ad, "oda", o.Oda.ToString(c), y.Oda.ToString(c), false, false));
            Sayi("adlı oda", o.AdliOda, y.AdliOda, true);
            Sayi("düşmeyen etiket", o.DusmeyenEtiket, y.DusmeyenEtiket, false);
            if (o.OdaAlanSapmalari.Count > 0 && y.OdaAlanSapmalari.Count > 0)
            {
                // Faz 7: alan doğruluğu ortak odalarda karşılaştırılır. Yeni bulunan odalar tarafsız raporlanır; ölçülen bir odanın
                // kaybolması ya da alanının belirgin bozulması (>%15 ve 5 puandan fazla artış) kötüleşmedir.
                var ortak = o.OdaAlanSapmalari.Keys.Where(y.OdaAlanSapmalari.ContainsKey).ToList();
                var bozulanlar = ortak.Where(k => y.OdaAlanSapmalari[k] > 0.15 && y.OdaAlanSapmalari[k] - o.OdaAlanSapmalari[k] > 0.05).ToList();
                var duzelenler = ortak.Where(k => o.OdaAlanSapmalari[k] > 0.15 && o.OdaAlanSapmalari[k] - y.OdaAlanSapmalari[k] > 0.05).ToList();
                var kaybolanlar = o.OdaAlanSapmalari.Keys.Where(k => !y.OdaAlanSapmalari.ContainsKey(k)).ToList();
                int bozulan = bozulanlar.Count, duzelen = duzelenler.Count, kaybolan = kaybolanlar.Count;
                string Ornek(List<string> ks, bool ikisi) => string.Join("; ", ks.Take(4).Select(k => ikisi
                    ? $"{k} %{o.OdaAlanSapmalari[k] * 100:0}→%{y.OdaAlanSapmalari[k] * 100:0}" : $"{k} %{o.OdaAlanSapmalari[k] * 100:0}")) + (ks.Count > 4 ? " …" : "");
                var yeniler = y.OdaAlanSapmalari.Keys.Where(k => !o.OdaAlanSapmalari.ContainsKey(k)).ToList();
                if (bozulan > 0) sonuc.Add(new(ad, "alanı bozulan oda (ortak)", "0", $"{bozulan}: {Ornek(bozulanlar, true)}", true, false));
                if (duzelen > 0) sonuc.Add(new(ad, "alanı düzelen oda (ortak)", "0", $"{duzelen}: {Ornek(duzelenler, true)}", false, true));
                if (kaybolan > 0) sonuc.Add(new(ad, "kaybolan alanı ölçülü oda", "0", $"{kaybolan}: {Ornek(kaybolanlar, false)}", true, false));
                if (yeniler.Count > 0)
                    sonuc.Add(new(ad, "yeni alanı ölçülü oda (>%15 sapan)", "0",
                        $"{yeniler.Count} ({yeniler.Count(k => y.OdaAlanSapmalari[k] > 0.15)})", false, false));
            }
            else
            {
                Sayi("alanı sapan oda", o.AlanSapanOda, y.AlanSapanOda, false);
                if (Math.Abs(o.AlanHatasiMedyanYuzde - y.AlanHatasiMedyanYuzde) >= 0.1)
                {
                    double d = y.AlanHatasiMedyanYuzde - o.AlanHatasiMedyanYuzde;
                    sonuc.Add(new(ad, "alan hatası medyanı %", o.AlanHatasiMedyanYuzde.ToString("0.0", c), y.AlanHatasiMedyanYuzde.ToString("0.0", c), d > 1, d < -1));
                }
            }
            if (o.Kapi != y.Kapi) sonuc.Add(new(ad, "kapı", o.Kapi.ToString(c), y.Kapi.ToString(c), false, false));
            if (o.Pencere != y.Pencere) sonuc.Add(new(ad, "pencere", o.Pencere.ToString(c), y.Pencere.ToString(c), false, false));
            Sayi("eşleşen doğrama etiketi", o.EslesenDogramaEtiketi, y.EslesenDogramaEtiketi, true);
            Sayi("M08 eşleşmeyen açıklık", o.M08Eslesmeyen, y.M08Eslesmeyen, false);
        }
        foreach (var y in yeni.Binalar.Where(y => !onceki.Binalar.Any(o => string.Equals(o.Bina, y.Bina, StringComparison.OrdinalIgnoreCase))))
            sonuc.Add(new(y.Bina is "" ? "(yapı)" : y.Bina, "yapı", "yok", "var", false, false));
        return sonuc;
    }

    public static string Satir(AkilliBinaOlcutu b)
    {
        var c = CultureInfo.GetCultureInfo("tr-TR");
        return $"{(b.Bina is "" ? "(yapı)" : b.Bina)}: {b.Kat} kat, {b.Oda} oda ({b.AdliOda} adlı, %{(b.AdliOran * 100).ToString("0", c)}), " +
               $"düşmeyen etiket {b.DusmeyenEtiket}/{b.MahalEtiketi}, alan hatası medyanı %{b.AlanHatasiMedyanYuzde.ToString("0.0", c)} " +
               $"({b.AlanSapanOda}/{b.AlanOlculenOda} oda >%15), {b.Kapi} kapı, {b.Pencere} pencere, " +
               $"doğrama {b.EslesenDogramaEtiketi}/{b.DogramaEtiketi}, M08 eşleşmeyen {b.M08Eslesmeyen}/{b.M08Aciklik}";
    }
}
