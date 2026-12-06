using System;
using System.Collections.Generic;
using System.Linq;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.BuildingAcoustics.Calculation;

public class DisGurultuServisi
{
    public static readonly int[] ExtendedThirdOctaveFreqler =
        [50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150];

    // ISO 717-1 Ek B, Tablo B.1, 50–3150 Hz karayolu spektrumu.
    private static readonly double[] TrafikReferansi =
        [-25, -23, -21, -20, -20, -18, -16, -15, -14, -13, -12, -11, -9, -8, -9, -10, -11, -13, -15];
    // IEC 61672, bant merkezlerindeki nominal A düzeltmeleri.
    private static readonly double[] ADuzeltmesi =
        [-30.2, -26.2, -22.5, -19.1, -16.1, -13.4, -10.9, -8.6, -6.6, -4.8, -3.2, -1.9, -0.8, 0, 0.6, 1, 1.2, 1.3, 1.2];

    public static bool GecerliDisGurultuSpektrumu(IReadOnlyList<double>? bantlar) =>
        bantlar?.Count == ExtendedThirdOctaveFreqler.Length && bantlar.All(double.IsFinite);

    public static bool TamDisGurultuSpektrumuVar(BinaProje proje) => GecerliDisGurultuSpektrumu(proje.DisGurultuThirdOctave);

    public static double DisSpektrumToplamiDbA(IReadOnlyList<double> bantlar, DisSpektrumAgirligi agirlik) =>
        GecerliDisGurultuSpektrumu(bantlar)
            ? EnerjiToplam(bantlar.Select((v, i) => v + (agirlik == DisSpektrumAgirligi.Z ? ADuzeltmesi[i] : 0)))
            : double.NaN;

    /// <summary>
    /// EN 12354-3:2000 Annex C, Figure C.2 — cephe form düzeltmesi ΔL_fs (dB).
    /// Standart formül: D_2m,nT = R' + ΔL_fs + 10·log10(V/(6·T₀·S)).  ΔL_fs EKLENİR.
    /// İşaret: pozitif = cephe formu korumayı ARTIRIR (D_2m,nT yükselir).
    /// Değerler Figure C.2'nin (1,5–2,5)m görüş mesafesi satırından alınmıştır (standart
    /// metniyle doğrulandı, 2026-06-10); tam tablo için <see cref="DeltaLfsTam"/> kullanılır.
    /// </summary>
    public static double DeltaLfs(CepheMaruziyet maruziyet) => maruziyet switch
    {
        CepheMaruziyet.SerbestAlan            =>  0.0,   // form 1 (düz cephe) — her koşulda 0
        CepheMaruziyet.TrafikCephesi          => -3.0,   // Figure C.2 dışı: Lgag yansıma-hariç tanımlandığından
                                                         // yansıtıcı karşı cephe/sokak kanyonu maruziyeti artırır
        CepheMaruziyet.BalkonYansiticiTavanli =>  0.0,   // form 7, α≤0,3, (1,5–2,5)m → 0
        CepheMaruziyet.BalkonYutucuTavanli    =>  4.0,   // form 7, α≥0,9, (1,5–2,5)m → +4
        CepheMaruziyet.Loggia                 =>  2.0,   // form 8 (gömme balkon/loggia), α≥0,9 → +2
        _                                     =>  0.0,
    };

    // ── EN 12354-3 Figure C.2 — tam ΔL_fs (form × tavan soğurması × görüş mesafesi) ──

    public enum CepheFormu { DuzCephe, Galeri, Balkon, Teras }
    public enum CatiSogurmasi { Az, Orta, Yuksek }     // α_w: ≤0,3 | 0,6 | ≥0,9
    public enum GorusMesafesi { Yakin, Orta, Uzak }    // cephede görüş hattı: <1,5 | 1,5–2,5 | >2,5 m

    /// <summary>
    /// EN 12354-3:2000 Figure C.2 tam ΔL_fs (dB) — standart metniyle hücre hücre doğrulandı
    /// (2026-06-10). Temsili formlar: düz cephe (form 1), galeri (form 3), balkon (form 7),
    /// teras (form 9, açık çit). Değer = D_2m,nT'ye EKLENİR.
    /// </summary>
    public static double DeltaLfsTam(CepheFormu form, CatiSogurmasi cati, GorusMesafesi gorus)
    {
        // [cati 0=Az,1=Orta,2=Yuksek][gorus 0=Yakin,1=Orta,2=Uzak]
        int c = (int)cati, g = (int)gorus;
        return form switch
        {
            CepheFormu.DuzCephe => 0.0,                              // form 1 — her koşulda 0
            CepheFormu.Galeri => new[,] {                            // form 3
                { -1.0, -1.0,  1.0 },   // α≤0,3
                { -1.0,  0.0,  1.0 },   // α=0,6
                {  0.0,  2.0,  2.0 },   // α≥0,9
            }[c, g],
            CepheFormu.Balkon => new[,] {                           // form 7
                {  0.0,  0.0,  2.0 },   // α≤0,3 (yansıtıcı)
                {  0.0,  2.0,  3.0 },   // α=0,6
                {  1.0,  4.0,  4.0 },   // α≥0,9 (yutucu)
            }[c, g],
            CepheFormu.Teras => new[,] {                            // form 9, açık çit
                {  1.0,  4.0,  4.0 },   // α≤0,3
                {  1.0,  4.0,  4.0 },   // α=0,6
                {  1.0,  5.0,  6.0 },   // α≥0,9
            }[c, g],
            _ => 0.0,
        };
    }

    /// <summary>
    /// TS EN 12354-3 — Dış cephe bileşik ses azaltma indisi ve standartize D_2m,nT.
    /// R_composite = -10·log10(Σ(Si·τi) / Stotal)
    /// D_2m,nT = R_composite + ΔL_fs + 10·log10(V/(6·T₀·S))   [ΔL_fs EKLENİR — ISO 12354-3]
    /// </summary>
    public double HesaplaDisCepheYalitimi(Mekan mekan, List<Bolme> cepheElemanlari,
        CepheMaruziyet maruziyet = CepheMaruziyet.SerbestAlan)
    {
        if (mekan.Hacim <= 0 || cepheElemanlari == null || !cepheElemanlari.Any() ||
            !CepheGirdileriTam(cepheElemanlari))
            return 0;

        double totalArea = cepheElemanlari.Sum(e => e.Alan);
        if (totalArea <= 0) return 0;

        double weightedTau = 0;
        foreach (var eleman in cepheElemanlari)
        {
            // Bileşik Rw (pencere/kapı açıklıkları dahil)
            double rw = HavaSesiHesapServisi.CalculateCompositeRw(eleman);
            if (rw <= 0) return 0;

            weightedTau += eleman.Alan * Math.Pow(10, -rw / 10.0);
        }

        if (weightedTau <= 0) return 0;

        // Bileşik cephe ses azaltma indisi
        double rComposite = -10 * Math.Log10(weightedTau / totalArea);

        // Cephe şekli düzeltmesi ΔL_fs (TS EN 12354-3 Tablo 1) — D_2m,nT'ye EKLENİR.
        double deltaLfs = DeltaLfs(maruziyet);

        // EN 12354-3: D_2m,nT,w = R'_composite + ΔL_fs + 10·log10(V/(6·T₀·S))   [T₀ = 0.5 s]
        double volumeNorm = FacadeVolumeNormalization(mekan, totalArea);

        return rComposite + deltaLfs + volumeNorm;
    }

    /// EN 12354-3 cephe hacim normalizasyonu: 10·log10(V / (6·T₀·S)), T₀ = 0.5 s.
    /// Eksik girdi varsa 0 döner (eski davranışla uyumlu fallback).
    public static double FacadeVolumeNormalization(Mekan? mekan, double facadeArea)
    {
        if (mekan == null || mekan.Hacim <= 0 || facadeArea <= 0) return 0;
        const double t0 = 0.5;
        return 10.0 * Math.Log10(mekan.Hacim / (6.0 * t0 * facadeArea));
    }

    public void UygulaDisCepheYalitimi(Mekan mekan, List<Bolme> cepheElemanlari,
        CepheMaruziyet maruziyet = CepheMaruziyet.SerbestAlan)
    {
        var dntw = HesaplaDisCepheYalitimi(mekan, cepheElemanlari, maruziyet);
        foreach (var eleman in cepheElemanlari)
        {
            eleman.Dntw = dntw;
            if (dntw <= 0)
                eleman.DisCepheSpektralSonuc = null;
        }
    }

    /// İç gürültü seviyesi: L_int = L_ext − Dnt,w
    public double HesaplaIcGurultu(double disGurultuLden, double dntw) =>
        disGurultuLden - dntw;

    public double[] GetDisGurultuSpektrumu(BinaProje proje)
    {
        if (TamDisGurultuSpektrumuVar(proje))
            return proje.DisGurultuThirdOctave.Take(ExtendedThirdOctaveFreqler.Length).ToArray();

        // Trafik kaynaklı dış gürültü için normalize 1/3 oktav şekli.
        // Spektrumun enerjetik toplamı proje Lgag/Lden değerine eşitlenir.
        double[] trafikOffset =
            [-5, -4, -4, -5, -5, -6, -7, -8, -9, -10, -11, -12, -13, -15, -17, -19, -22, -25, -28];
        var toplamOffset = EnerjiToplam(trafikOffset);
        var shift = proje.DisGurultuDb - toplamOffset;
        return trafikOffset.Select(v => v + shift).ToArray();
    }

    public DisCepheSpektralSonuc? HesaplaSpektralDisCephe(BinaProje proje, Bolme bolme)
    {
        if (!bolme.IsDisCephe)
            return null;

        var cepheler = bolme.KaynakMekan?.Bolmeler
            .Where(b => b.IsDisCephe)
            .ToList();
        if (cepheler is null || cepheler.Count == 0)
            cepheler = [bolme];

        // Bir odanın tek bir malzemesiz cephe parçası bile birleşik sonucu tanımsız
        // yapar. Eksik parçayı toplam alana katıp enerji toplamından atlamak, onu
        // sonsuz yalıtımlı kabul ederek iyimser ve tehlikeli sonuç üretiyordu.
        if (bolme.KaynakMekan is not { Hacim: > 0 } mekan || !CepheGirdileriTam(cepheler))
        {
            GecersizKil(cepheler);
            return null;
        }

        double totalArea = cepheler.Sum(b => b.Alan);
        if (totalArea <= 0)
            return null;

        var enerjiAlan = new double[ExtendedThirdOctaveFreqler.Length];
        bool dusukBantTahmini = false;
        foreach (var cephe in cepheler)
        {
            var malzeme = cephe.YapiElemani!;
            var opakR = OktavBantElemanServisi.GetRUcuncuOktavDizisi(malzeme);
            var bolmeR = HavaSesiHesapServisi.CalculateCompositeRThirdOctave(cephe, opakR);
            for (int i = 0; i < bolmeR.Length; i++)
                enerjiAlan[3 + i] += cephe.Alan * Math.Pow(10, -bolmeR[i] / 10);
            DusukBantEkle(enerjiAlan, cephe.NetOpakAlan, malzeme.RDusukFrekans,
                opakR[0], ref dusukBantTahmini);
            foreach (var aciklik in cephe.Acikliklar.Where(a => a.Alan > 0))
            {
                var e = aciklik.YapiElemani!;
                DusukBantEkle(enerjiAlan, aciklik.Alan, e.RDusukFrekans,
                    OktavBantElemanServisi.GetRUcuncuOktavDizisi(e)[0], ref dusukBantTahmini);
            }
            foreach (var menfez in cephe.Menfezler)
                DusukBantEkle(enerjiAlan, MenfezVarsayilan.A0, menfez.DneDusukFrekans,
                    menfez.HasSpectrum ? menfez.DneThirdOctave[0] : menfez.DneDb, ref dusukBantTahmini);
        }

        var deltaLfs = DeltaLfs(proje.DisGurultuCepheMaruziyeti);

        // EN 12354-3: D_2m,nT(f) = R'(f) + ΔL_fs + 10·log10(V/(6·T₀·S)) — Vnorm sabit per band offset.
        var volumeNorm = FacadeVolumeNormalization(bolme.KaynakMekan, totalArea);

        var dntSpectrum = enerjiAlan.Select(e => -10 * Math.Log10(e / totalArea) + deltaLfs + volumeNorm).ToArray();

        var dis = GetDisGurultuSpektrumu(proje);
        bool girisVar = TamDisGurultuSpektrumuVar(proje);
        var agirlik = girisVar ? proje.DisGurultuAgirligi : DisSpektrumAgirligi.A;
        var donem = girisVar ? proje.DisGurultuDonemi : DisSpektrumDonemi.Lgag;
        bool rtVar = double.IsFinite(mekan.RT60) && mekan.RT60 > 0;
        bool emilimVar = double.IsFinite(mekan.EmilimAlani) && mekan.EmilimAlani > 0;
        double t = rtVar ? mekan.RT60 : emilimVar ? EK6ReverberasyonServisi.SabineRt(mekan) : 0.5;
        double rtDuzeltmesi = 10 * Math.Log10(t / 0.5);
        var ic = new double[dis.Length];
        for (int i = 0; i < dis.Length; i++)
            ic[i] = dis[i] - dntSpectrum[i] + rtDuzeltmesi + (agirlik == DisSpektrumAgirligi.Z ? ADuzeltmesi[i] : 0);

        // DnT,A,tr için Ctr'yi opak duvarın tek sayısından değil, açıklıklar dahil
        // BİLEŞİK cephe spektrumundan türet (ISO 717-1, doğrulanmış rutin).
        var (dntw, _, ctr, _) = new HavaSesiHesapServisi().CalculateSingleValue(dntSpectrum[3..]);
        double dntAtr = dntw + ctr;
        double d2mNt50 = Math.Round(-EnerjiToplam(TrafikReferansi.Select((v, i) => v - dntSpectrum[i])),
            MidpointRounding.AwayFromZero);
        var hedefDonem = EK4IcGurultuServisi.SatirBul(proje.BinaIslevi, mekan.Ad, mekan.KullanimTipi)?.ZamanDilimi;
        var zaman = DonemEtiketi(donem);

        var sonuc = new DisCepheSpektralSonuc(
            ExtendedThirdOctaveFreqler.Select(f => (double)f).ToArray(),
            dis,
            dntSpectrum,
            ic,
            dntAtr,
            d2mNt50,
            EnerjiToplam(ic),
            DisSpektrumKaynagiEtiketi(proje))
        {
            DusukFrekansKaynagi = dusukBantTahmini
                ? "50/63/80 Hz: en az bir bileşen 100 Hz'den tahmin edildi" : "50/63/80 Hz: tüm bileşen bantları beyan edilmiş",
            CinlamaSuresiSn = t,
            IcGurultuKarariVerilebilir = girisVar && (rtVar || emilimVar) && zaman == hedefDonem,
            IcGurultuKosullari = $"Dış spektrum: {zaman} ({agirlik}, {(girisVar ? "girilen bantlar" : "Lgag'dan tahmin")}). " +
                $"EK-4 dönemi: {hedefDonem ?? "tanımsız"}. Tüm bantlarda T={t:F2} s " +
                $"({(rtVar ? "oda RT60 değeri" : emilimVar ? "Sabine, girilen emilim alanı" : "RT ve emilim verisi eksik, referans varsayımı")})."
        };

        foreach (var cephe in cepheler)
        {
            cephe.Dntw = dntw;
            cephe.DisCepheSpektralSonuc = sonuc;
        }
        return sonuc;
    }

    public static string DonemEtiketi(DisSpektrumDonemi donem) => donem switch
    {
        DisSpektrumDonemi.Gunduz => "Gündüz", DisSpektrumDonemi.Aksam => "Akşam",
        DisSpektrumDonemi.Gece => "Gece", DisSpektrumDonemi.GunduzAksam => "Gündüz-Akşam",
        DisSpektrumDonemi.TumGun => "24 saat", _ => "Lgag"
    };

    private static void DusukBantEkle(double[] enerji, double alan, IReadOnlyList<double> dusuk,
        double bant100, ref bool tahmin)
    {
        if (alan <= 0) return;
        bool beyan = dusuk.Count == 3 && dusuk.All(double.IsFinite);
        tahmin |= !beyan;
        for (int i = 0; i < 3; i++)
        {
            double yalitim = beyan ? dusuk[i] : bant100 + 20 * Math.Log10(ExtendedThirdOctaveFreqler[i] / 100.0);
            enerji[i] += alan * Math.Pow(10, -yalitim / 10);
        }
    }

    private static bool CepheGirdileriTam(IEnumerable<Bolme> cepheler)
    {
        foreach (var cephe in cepheler)
        {
            if (cephe.Alan <= 0 || cephe.YapiElemani == null || cephe.YapiElemani.EffectiveRw <= 0)
                return false;

            // Açıklık için varsayılan 28/32 dB bir tasarım varsayımı olabilir; resmî
            // cephe uygunluğunda ise atanmış eleman olmadan sonuç üretilemez.
            if (cephe.Acikliklar.Any(a => a.Alan > 0 &&
                    (a.YapiElemani == null || a.YapiElemani.EffectiveRw <= 0)))
                return false;

            if (cephe.Menfezler.Any(m => !m.HasSpectrum && m.DneDb <= 0))
                return false;
        }
        return true;
    }

    private static void GecersizKil(IEnumerable<Bolme> cepheler)
    {
        foreach (var cephe in cepheler)
        {
            cephe.Dntw = 0;
            cephe.DisCepheSpektralSonuc = null;
        }
    }

    private static string DisSpektrumKaynagiEtiketi(BinaProje proje)
    {
        if (!TamDisGurultuSpektrumuVar(proje))
            return "Varsayilan-NormalizeTrafik";

        return proje.DisGurultuSpektrumKaynagi switch
        {
            SpektrumVeriKaynagi.Olcum => "Olcum",
            SpektrumVeriKaynagi.Uretici => "Uretici",
            SpektrumVeriKaynagi.Model => "Model",
            SpektrumVeriKaynagi.Varsayilan => "Varsayilan",
            _ => "Belirsiz-KullaniciSpektrumu",
        };
    }

    private static double EnerjiToplam(IEnumerable<double> levels)
    {
        var bantlar = levels.ToArray();
        if (bantlar.Length == 0) return double.NegativeInfinity;
        var max = bantlar.Max();
        return max + 10 * Math.Log10(bantlar.Sum(l => Math.Pow(10.0, (l - max) / 10.0)));
    }
}
