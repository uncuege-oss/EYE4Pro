using Kst.Acoustics.Core.BuildingAcoustics.Models;

namespace Kst.Acoustics.Core.BuildingAcoustics.Calculation;

internal static class Ek3KomsulukTablosu
{
    // Her iki tabloda da C sütununa göre sınıf farkı aynı tablo içindeki bütün satırlarda sabittir.
    private static readonly int[] HavaSinifFarki = [10, 6, 0, -4, -8, -12];
    private static readonly int[] DarbeSinifFarki = [-8, -4, 0, 4, 8, 12];

    internal static AkustikLimit? LimitBul(BinaProje? proje, BinaIslevi islev, AkustikPerformansSinifi sinif,
        Bolme bolme, BolmeTipi tip)
    {
        if (tip == BolmeTipi.DisCephe || bolme.KaynakMekan is not { } kaynak || bolme.AliciMekan is not { } alici)
            return null;
        var darbe = tip == BolmeTipi.Doseme;
        var k = OdaSatiri(islev, kaynak);
        var a = OdaSatiri(islev, alici);
        int? c = islev == BinaIslevi.Konut
            ? Konut(proje, bolme, k, a, darbe)
            : darbe ? Darbe(islev, k) : Hava(islev, k, a);
        if (!c.HasValue) return null;
        return new AkustikLimit
        {
            HedefDeger = c.Value + (darbe ? DarbeSinifFarki : HavaSinifFarki)[(int)sinif],
            Birim = darbe ? "dB L'nT,w" : "dB DnT,A",
            Aciklama = $"Tablo {(darbe ? "3.5" : "3.4")}: {BinaIsleviHelper.BilgiAl(islev).Ad}, " +
                       $"{kaynak.Ad} → {alici.Ad}, {bolme.KomsulukTipiEtiketi}, sınıf {sinif}"
        };
    }

    private static int? Konut(BinaProje? proje, Bolme b, string k, string a, bool darbe)
    {
        var kay = b.KaynakMekan!;
        var alc = b.AliciMekan!;
        var kayTip = proje?.BagimsizBolumler.FirstOrDefault(t => t.Id == kay.BagimsizBolumId)?.Tip;
        var alcTip = proje?.BagimsizBolumler.FirstOrDefault(t => t.Id == alc.BagimsizBolumId)?.Tip;
        bool teknik = k is "Teknik" or "Ticari" || (darbe && k == "Çatı ekipmanı") ||
                      kayTip is BagimsizBolumTipi.TeknikHacim or BagimsizBolumTipi.Ticari;
        bool aliciBirim = alc.BagimsizBolumId.HasValue && alcTip != BagimsizBolumTipi.OrtakAlan;
        if (teknik && (darbe || aliciBirim)) return darbe ? 48 : 58;
        if (b.KomsulukTipi == BolmeKomsulukTipi.AyniBagimsizBolumIci && kayTip != BagimsizBolumTipi.OrtakAlan)
        {
            if (darbe) return 62;
            bool kaynakTabloda = k is "Yatak Odaları" or "Yaşam Alanları" or "Banyo";
            bool aliciTabloda = a is "Yatak Odaları" or "Yaşam Alanları";
            return kaynakTabloda && aliciTabloda ? 44 : null;
        }
        // Bir daire içindeki koridor da sirkülasyondur. Bağımsız bölüm atanmamış olması
        // onu binanın ortak alanı yapmaz. Açık "ortak alan" beyanı veya bölüm kimliği gerekir.
        static bool BirimVeyaOrtak(Mekan m) => m.BagimsizBolumId.HasValue ||
            EK2SiniflandirmaServisi.Normalize(m.KullanimTipi + " " + m.Ad).Contains("ORTAK ALAN");
        bool kaynakTanimli = BirimVeyaOrtak(kay);
        bool aliciTanimli = BirimVeyaOrtak(alc);
        return kaynakTanimli && (darbe || aliciTanimli) ? (darbe ? 54 : 52) : null;
    }

    private static int? Hava(BinaIslevi islev, string k, string a) => (islev, k, a) switch
    {
        (BinaIslevi.EgitimTesisleri, "Derslikler" or "İdari Odalar" or "Ortak",
            "Derslikler" or "Okuma Odaları" or "Kreş Yatak Odaları") => 52,
        (BinaIslevi.EgitimTesisleri, "Özel Derslikler" or "Spor Salonu" or "Kreş Oyun-Yemek Alanları" or "Teknik",
            "Derslikler" or "Okuma Odaları" or "Kreş Yatak Odaları") => 58,
        (BinaIslevi.EgitimTesisleri, "Özel Derslikler" or "Spor Salonu" or "Kreş Oyun-Yemek Alanları" or "Teknik",
            "Özel Derslikler" or "Kreş Oyun-Yemek Alanları") => 55,
        (BinaIslevi.EgitimTesisleri, "Kreş Yatak Odaları", "Kreş Yatak Odaları") => 46,
        (BinaIslevi.SaglikVeYasliEvleri, "Hasta" or "Muayene-Tedavi Odaları" or "Ortak", "Hasta" or "Ameliyathaneler") => 52,
        (BinaIslevi.SaglikVeYasliEvleri, "Hasta" or "Muayene-Tedavi Odaları" or "Ortak", "Muayene-Tedavi Odaları" or "Laboratuvarlar") => 49,
        (BinaIslevi.SaglikVeYasliEvleri, "Teknik", "Hasta" or "Ameliyathaneler") => 58,
        (BinaIslevi.SaglikVeYasliEvleri, "Teknik", "Muayene-Tedavi Odaları" or "Laboratuvarlar") => 55,
        (BinaIslevi.BuroIdari, "Özel Odalar" or "Açık Planlı Alanlar" or "Toplantı Odaları" or "Dinlenme Alanları" or "Ortak",
            "Özel Odalar" or "Toplantı Odaları") => 52,
        (BinaIslevi.BuroIdari, "Özel Odalar" or "Açık Planlı Alanlar" or "Toplantı Odaları" or "Dinlenme Alanları" or "Ortak",
            "Açık Planlı Alanlar" or "Dinlenme Alanları") => 49,
        (BinaIslevi.BuroIdari, "Teknik", "Özel Odalar" or "Toplantı Odaları") => 58,
        (BinaIslevi.BuroIdari, "Teknik", "Açık Planlı Alanlar" or "Dinlenme Alanları") => 55,
        (BinaIslevi.Konaklama, "Yatak Odaları" or "Ortak", "Yatak Odaları") => 52,
        (BinaIslevi.Konaklama, "Lokantalar" or "Hizmet Destek Alanları" or "Teknik", "Yatak Odaları") => 58,
        (BinaIslevi.Yurt, "Yatakhane" or "Etüd Odası" or "Ortak", "Yatakhane" or "Etüd Odası") => 52,
        (BinaIslevi.Yurt, "Yemekhane" or "Teknik", "Yatakhane" or "Etüd Odası") => 58,
        _ => null
    };

    private static int? Darbe(BinaIslevi islev, string k) => (islev, k) switch
    {
        (BinaIslevi.EgitimTesisleri, "Derslikler" or "İdari Odalar" or "Ortak") => 54,
        (BinaIslevi.EgitimTesisleri, "Okuma Odaları" or "Kreş Yatak Odaları") => 58,
        (BinaIslevi.EgitimTesisleri, "Özel Derslikler" or "Spor Salonu" or "Kreş Oyun-Yemek Alanları" or "Teknik") => 48,
        (BinaIslevi.SaglikVeYasliEvleri, "Hasta" or "Muayene-Tedavi Odaları" or "Ortak") => 54,
        (BinaIslevi.SaglikVeYasliEvleri, "Ameliyathaneler" or "Laboratuvarlar") => 58,
        (BinaIslevi.BuroIdari, "Özel Odalar" or "Açık Planlı Alanlar" or "Toplantı Odaları" or "Dinlenme Alanları" or "Ortak") => 54,
        (BinaIslevi.Konaklama, "Yatak Odaları" or "Ortak") => 54,
        (BinaIslevi.Konaklama, "Lokantalar" or "Hizmet Destek Alanları") => 48,
        (BinaIslevi.Yurt, "Yatakhane" or "Etüd Odası" or "Ortak") => 54,
        (BinaIslevi.Yurt, "Yemekhane") => 48,
        (BinaIslevi.SaglikVeYasliEvleri or BinaIslevi.BuroIdari or BinaIslevi.Konaklama or BinaIslevi.Yurt, "Teknik") => 48,
        (BinaIslevi.EgitimTesisleri or BinaIslevi.BuroIdari or BinaIslevi.Konaklama or BinaIslevi.Yurt, "Çatı ekipmanı") => 48,
        _ => null
    };

    private static string OdaSatiri(BinaIslevi islev, Mekan m)
    {
        // Tanımlanmış kullanım bilgisi otomatik DXF oda adından önce gelir.
        return EtikettenSatir(islev, m.KullanimTipi) ?? EtikettenSatir(islev, m.Ad) ?? "";
    }

    private static string? EtikettenSatir(BinaIslevi islev, string? etiket)
    {
        var ad = EK2SiniflandirmaServisi.Normalize(etiket);
        if (string.IsNullOrWhiteSpace(ad)) return null;
        bool Var(params string[] ifadeler) => ifadeler.Any(ad.Contains);
        if (Var("CATI USTU EKIPMAN")) return "Çatı ekipmanı";
        if (Var("TEKNIK", "MAKINE DAIRESI", "KAZAN DAIRESI", "JENERATOR")) return "Teknik";
        if (Var("ORTAK ALAN", "SIRKULASYON", "KORIDOR", "MERDIVEN", "BEKLEME HOL", "GIRIS HOL", "LOBI")) return "Ortak";
        switch (islev)
        {
            case BinaIslevi.Konut:
                if (Var("TICARI", "DUKKAN", "MAGAZA")) return "Ticari";
                if (Var("BANYO", "MUTFAK", "TUVALET") || ad == "WC") return "Banyo";
                if (Var("YATAK", "EBEVEYN", "COCUK ODA", "UYKU")) return "Yatak Odaları";
                if (Var("SALON", "YASAM", "OTURMA", "MISAFIR ODA")) return "Yaşam Alanları";
                break;
            case BinaIslevi.EgitimTesisleri:
                if (Var("YATAK", "UYKU")) return "Kreş Yatak Odaları";
                if (Var("OYUN", "KRES YEMEK")) return "Kreş Oyun-Yemek Alanları";
                if (Var("OZEL DERSLIK", "MUZIK", "DANS", "RESIM", "EL ISI", "COK AMACLI SALON")) return "Özel Derslikler";
                if (Var("SPOR SALON")) return "Spor Salonu";
                if (Var("DERSLIK", "SINIF")) return "Derslikler";
                if (Var("OKUMA", "KUTUPHANE", "ETUT")) return "Okuma Odaları";
                if (Var("IDARI", "OFIS", "OGRETMEN", "MUDUR")) return "İdari Odalar";
                break;
            case BinaIslevi.SaglikVeYasliEvleri:
                if (Var("BEKLEME")) return "Ortak";
                if (Var("HASTA ODA", "HASTA /", "YASLI ODA", "COK YATAKLI", "KOGUS")) return "Hasta";
                if (Var("AMELIYAT")) return "Ameliyathaneler";
                if (Var("MUAYENE", "TEDAVI", "POLIKLINIK")) return "Muayene-Tedavi Odaları";
                if (Var("LABORATUVAR")) return "Laboratuvarlar";
                break;
            case BinaIslevi.BuroIdari:
                if (Var("DINLENME")) return "Dinlenme Alanları";
                if (Var("ACIK OFIS", "ACIK BURO", "ACIK PLAN", "OPEN OFFICE")) return "Açık Planlı Alanlar";
                if (Var("TOPLANTI")) return "Toplantı Odaları";
                if (Var("OZEL ODA", "BIREYSEL OFIS", "YONETICI", "MUDUR")) return "Özel Odalar";
                break;
            case BinaIslevi.Konaklama:
                if (Var("YATAK", "MISAFIR ODA", "STANDART ODA", "SUIT", "OTEL ODA")) return "Yatak Odaları";
                if (Var("LOKANTA", "RESTORAN", "YEME ICME", "YEME-ICME")) return "Lokantalar";
                if (Var("HIZMET DESTEK", "CAMASIR", "SERVIS ALAN")) return "Hizmet Destek Alanları";
                break;
            case BinaIslevi.Yurt:
                if (Var("YATAK", "YATMA")) return "Yatakhane";
                if (Var("ETUT", "ETUD", "CALISMA ODA")) return "Etüd Odası";
                if (Var("YEMEKHANE")) return "Yemekhane";
                break;
        }
        return null;
    }
}
