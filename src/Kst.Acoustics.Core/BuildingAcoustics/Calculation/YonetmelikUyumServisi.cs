using System.Linq;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.BuildingAcoustics.Calculation;

public enum UyumDurumu
{
    Gecti,
    Kaldi,
    VeriEksik
}

/// EK-3 değerlendirmesinde tanımlı komşuluklar için önce 3.4/3.5, diğerleri için 3.2/3.3 kullanılır.
public class YonetmelikUyumServisi
{
    public const double KapiToleransiDb = 14;

    public UyumDurumu KontrolEt(BinaSinifi sinif, Bolme bolme, double disGurultuLgag = 0) =>
        KontrolEt(sinif, AkustikPerformansSinifi.C, bolme, disGurultuLgag);

    public UyumDurumu KontrolEt(BinaSinifi sinif, AkustikPerformansSinifi performansSinifi,
        Bolme bolme, double disGurultuLgag = 0) =>
        KontrolEtDetayli(sinif, performansSinifi, bolme, disGurultuLgag).Durum;

    public UyumDurumu KontrolEt(BinaProje proje, Bolme bolme, BolmeTipi? tur = null,
        AkustikPerformansSinifi? performans = null) => KontrolEtDetayli(proje, bolme, tur, performans).Durum;

    public double HesaplaMarjDb(BinaSinifi sinif, Bolme bolme, double disGurultuLgag = 0) =>
        HesaplaMarjDb(sinif, AkustikPerformansSinifi.C, bolme, disGurultuLgag);

    public double HesaplaMarjDb(BinaSinifi sinif, AkustikPerformansSinifi performansSinifi,
        Bolme bolme, double disGurultuLgag = 0) =>
        Marj(bolme, KontrolEtDetayli(sinif, performansSinifi, bolme, disGurultuLgag).Limit);

    public double HesaplaMarjDb(BinaProje proje, Bolme bolme, BolmeTipi? tur = null,
        AkustikPerformansSinifi? performans = null) => Marj(bolme, KontrolEtDetayli(proje, bolme, tur, performans).Limit);

    public (UyumDurumu Durum, AkustikLimit Limit) KontrolEtDetayli(BinaSinifi sinif, Bolme bolme,
        double disGurultuLgag = 0) => KontrolEtDetayli(sinif, AkustikPerformansSinifi.C, bolme, disGurultuLgag);

    public (UyumDurumu Durum, AkustikLimit Limit) KontrolEtDetayli(BinaSinifi sinif,
        AkustikPerformansSinifi performansSinifi, Bolme bolme, double disGurultuLgag = 0) =>
        Degerlendir(null, sinif == BinaSinifi.S1 ? BinaIslevi.Konut : BinaIslevi.Tanimsiz,
            performansSinifi, bolme, BolmeTipiBelirle(bolme), disGurultuLgag);

    public (UyumDurumu Durum, AkustikLimit Limit) KontrolEtDetayli(BinaProje proje, Bolme bolme,
        BolmeTipi? tur = null, AkustikPerformansSinifi? performans = null) =>
        Degerlendir(proje, proje.BinaIslevi, performans ?? proje.AkustikPerformansSinifi, bolme,
            tur ?? BolmeTipiBelirle(bolme), proje.DisGurultuDb);

    private (UyumDurumu Durum, AkustikLimit Limit) Degerlendir(BinaProje? proje, BinaIslevi islev,
        AkustikPerformansSinifi performans, Bolme bolme, BolmeTipi tip, double lgag)
    {
        if (bolme.YapiElemani == null)
            return (UyumDurumu.VeriEksik, new AkustikLimit { Aciklama = "Yapı elemanı atanmamış" });
        var limit = SecLimit(proje, islev, performans, tip, bolme, lgag);
        var marj = Marj(bolme, limit);
        return (!double.IsFinite(marj) ? UyumDurumu.VeriEksik :
            marj >= 0 ? UyumDurumu.Gecti : UyumDurumu.Kaldi, limit);
    }

    private double Marj(Bolme bolme, AkustikLimit limit)
    {
        if (limit.HedefDeger <= 0) return double.NaN;
        var darbe = limit.BolmeTipi == BolmeTipi.Doseme;
        var deger = darbe ? bolme.ApparentLnTw : HesaplaOlcumDegeri(bolme, limit);
        if (!double.IsFinite(deger) || deger <= 0) return double.NaN;
        return darbe ? limit.HedefDeger - deger : deger - limit.HedefDeger;
    }

    private static BolmeTipi BolmeTipiBelirle(Bolme bolme) => bolme.DarbeYolu ? BolmeTipi.Doseme :
        bolme.IsDisCephe ? BolmeTipi.DisCephe : BolmeTipi.OrtakDuvar;

    private static AkustikLimit SecLimit(BinaProje? proje, BinaIslevi islev, AkustikPerformansSinifi performans,
        BolmeTipi tip, Bolme bolme, double lgag)
    {
        var limit = Ek3KomsulukTablosu.LimitBul(proje, islev, performans, bolme, tip) ?? (tip switch
        {
            BolmeTipi.Doseme => YonetmelikLimitleri.GetTablo33Limit(performans, bolme.KaynakMekan?.KaynakDerecesi ?? ""),
            BolmeTipi.DisCephe => YonetmelikLimitleri.GetTablo31Limit(performans, bolme.KaynakMekan?.AliciSinifi ?? "", lgag),
            _ => YonetmelikLimitleri.GetTablo32Limit(performans, bolme.KaynakMekan?.KaynakDerecesi ?? "",
                bolme.AliciMekan?.AliciSinifi ?? ""),
        });
        limit.BolmeTipi = tip;

        // U5 — Madde 11(3) / Tablo 3.2-3.4 dipnotu: kapı içeren iç bölme elemanlarında
        // sınır değerden en fazla 14 dB düşük yalıtıma izin verilir.
        if (tip == BolmeTipi.OrtakDuvar && limit.HedefDeger > 0 &&
            bolme.Acikliklar.Any(a => a.Tip == BolmeAcikligiTipi.Kapi))
        {
            limit.HedefDeger -= KapiToleransiDb;
            limit.Aciklama += $" — kapılı eleman: −{KapiToleransiDb:F0} dB toleransı (Madde 11/3)";
        }

        return limit;
    }

    /// M3 — Limit birimine göre uygun ölçüm değerini döndür.
    /// DnT,A birimi → DnT,w + (Ctr|C); diğer (eski R'w yolu) → ApparentRw.
    /// Fix #4 — Adaptasyon terimi (C/Ctr), elemanın lab değeri yerine GÖRÜNÜR (apparent)
    /// composite spektrumdan (açıklıklar + flanking dahil) alınır; mevcutsa
    /// <see cref="Bolme.UcuncuOktavHavaSesiSonucu"/>.CHesap/CtrHesap kullanılır.
    public double HesaplaOlcumDegeri(Bolme bolme, AkustikLimit limit)
    {
        bool dntBased = limit.Birim.Contains("DnT", System.StringComparison.OrdinalIgnoreCase);

        if (!dntBased)
            return bolme.IsDisCephe ? bolme.Dntw : bolme.ApparentRw;

        // Dış cephe uygunluğu tek tek duvar parçalarından değil, aynı mekana ait
        // tüm opak/açıklıklı cephelerin enerjetik birleşik DnT,A,tr sonucundan yapılır.
        // DisGurultuServisi aynı sonuç nesnesini odadaki tüm cephe parçalarına bağlar.
        if (bolme.IsDisCephe && bolme.DisCepheSpektralSonuc is { DnTATr: > 0 } cepheSonucu)
            return cepheSonucu.DnTATr;

        if (bolme.Dntw <= 0)
            return 0;

        // Görünür spektrumun C/Ctr'si (varsa) — lab değerinden daha doğru, çünkü açıklık/flanking yansır.
        var spektrum = bolme.UcuncuOktavHavaSesiSonucu;
        double adapt = bolme.IsDisCephe
            ? (spektrum?.CtrHesap ?? bolme.YapiElemani?.Ctr ?? 0)
            : (spektrum?.CHesap  ?? bolme.YapiElemani?.C   ?? 0);
        return bolme.Dntw + adapt;
    }
}
