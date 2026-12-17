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
    /// Yazılı alanı olan ve adı o etikette olan oda sayısı ve poligon alanının yazılı alandan bağıl sapmasının medyanı (%).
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
                    double h = Math.Abs(oda.AlanM2 - y) / y;
                    hatalar.Add(h);
                    if (h > 0.15) sapan++;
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
    /// daha çok düşmeyen etiket, M08 eşleşmeyen açıklık ya da yazılı alandan sapan oda; alan hatası medyanında 1 puandan fazla artış.
    /// Yapı adı ile eşleşir; bir yapının kaybolması da kötüleşmedir.
    /// </summary>
    public static List<OlcutFarki> Karsilastir(AkilliOlcutler onceki, AkilliOlcutler yeni)
    {
        var c = CultureInfo.GetCultureInfo("tr-TR");
        var sonuc = new List<OlcutFarki>();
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
            Sayi("alanı sapan oda", o.AlanSapanOda, y.AlanSapanOda, false);
            if (Math.Abs(o.AlanHatasiMedyanYuzde - y.AlanHatasiMedyanYuzde) >= 0.1)
            {
                double d = y.AlanHatasiMedyanYuzde - o.AlanHatasiMedyanYuzde;
                sonuc.Add(new(ad, "alan hatası medyanı %", o.AlanHatasiMedyanYuzde.ToString("0.0", c), y.AlanHatasiMedyanYuzde.ToString("0.0", c), d > 1, d < -1));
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
