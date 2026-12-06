using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Database;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Tests;

public class M08CalculationRepairTests
{
    public static void Run()
    {
        var tests = new M08CalculationRepairTests();
        tests.OzelTabloGenelTablodanOnceGelir();
        tests.AyiriciKendiYanYoluOlamaz();
        tests.YatayAyiriciGercekDuvarlariKullanir();
        tests.KijElleGirildigindeUzunlukEtkinKalir();
        tests.DarbeAlaniVeKaplama();
        tests.CepheGostergesiVeIcDuzey();
    }

    [Xunit.Fact]
    public void OzelTabloGenelTablodanOnceGelir()
    {
        var proje = new BinaProje { BinaIslevi = BinaIslevi.Konut };
        var b = Duvar();
        b.KaynakMekan!.Ad = b.AliciMekan!.Ad = "Salon";
        b.KaynakMekan.BagimsizBolumId = Guid.NewGuid();
        b.AliciMekan.BagimsizBolumId = Guid.NewGuid();
        b.KaynakMekan.KaynakDerecesi = "OG";
        b.AliciMekan.AliciSinifi = "II";
        b.Dntw = 50;
        var servis = new YonetmelikUyumServisi();
        var deger = servis.KontrolEtDetayli(proje, b);
        Yakin(52, deger.Limit.HedefDeger);
        if (deger.Durum != UyumDurumu.Kaldi) throw new Exception("Ayrı daire salonları için 50 dB yetersiz.");
        b.AliciMekan.BagimsizBolumId = b.KaynakMekan.BagimsizBolumId;
        Yakin(44, servis.KontrolEtDetayli(proje, b).Limit.HedefDeger);
        b.AliciMekan.Ad = "Banyo";
        Yakin(49, servis.KontrolEtDetayli(proje, b).Limit.HedefDeger);
        proje.BinaIslevi = BinaIslevi.EgitimTesisleri;
        b.KaynakMekan.Ad = "Spor salonu";
        b.AliciMekan.Ad = "Derslik";
        Yakin(58, servis.KontrolEtDetayli(proje, b).Limit.HedefDeger);
        Yakin(48, servis.KontrolEtDetayli(proje, b, BolmeTipi.Doseme).Limit.HedefDeger);
        (BinaIslevi Islev, string Kaynak, string Alici, double Hava, double Darbe)[] ornekler =
        [
            (BinaIslevi.EgitimTesisleri, "Kreş yatak odası", "Kreş yatak odası", 46, 58),
            (BinaIslevi.SaglikVeYasliEvleri, "Teknik merkez", "Muayene odası", 55, 48),
            (BinaIslevi.BuroIdari, "Açık planlı ofis", "Toplantı odası", 52, 54),
            (BinaIslevi.Konaklama, "Lokanta", "Misafir odası", 58, 48),
            (BinaIslevi.Yurt, "Yemekhane", "Etüd odası", 58, 48),
        ];
        foreach (var satir in ornekler)
        {
            proje.BinaIslevi = satir.Islev;
            b.KaynakMekan.KullanimTipi = satir.Kaynak;
            b.AliciMekan.KullanimTipi = satir.Alici;
            var hava = servis.KontrolEtDetayli(proje, b);
            Yakin(satir.Hava, hava.Limit.HedefDeger);
            if (!hava.Limit.Aciklama.StartsWith("Tablo 3.4")) throw new Exception("Genel tabloya yanlış geçiş.");
            Yakin(satir.Darbe, servis.KontrolEtDetayli(proje, b, BolmeTipi.Doseme).Limit.HedefDeger);
        }
    }

    [Xunit.Fact]
    public void AyiriciKendiYanYoluOlamaz()
    {
        var b = Duvar();
        b.KaynakMekan!.Bolmeler.Add(b);
        b.AliciMekan!.Bolmeler.Add(new Bolme
        {
            Alan = b.Alan, KaynakMekan = b.AliciMekan, AliciMekan = b.KaynakMekan,
            Baslangic = b.Bitis, Bitis = b.Baslangic, YapiElemani = b.YapiElemani
        });
        if (HavaSesiHesapServisi.GetOnUcYolFlankingYollari(b).Count != 0)
            throw new Exception("Ortak duvarın karşı yüzü yan iletim yoluna katıldı.");
        Yakin(45, new HavaSesiHesapServisi().HesaplaApparentRw(b));
    }

    [Xunit.Fact]
    public void YatayAyiriciGercekDuvarlariKullanir()
    {
        var b = Duvar();
        b.YatayHavaYolu = true;
        b.YapiElemani!.Tip = YapiElemaniTipi.Doseme;
        b.KaynakMekan!.ZeminYapiElemani = b.YapiElemani;
        b.AliciMekan!.TavanYapiElemani = b.YapiElemani;
        b.AliciKatOfset = new(10, 0);
        b.KaynakMekan.Poligon = [new(10, 0), new(14, 0), new(14, 3), new(10, 3)];
        b.AliciMekan.Poligon = [new(0, 0), new(4, 0), new(4, 3), new(0, 3)];
        if (HavaSesiHesapServisi.GetOnUcYolFlankingYollari(b).Count != 0)
            throw new Exception("Döşeme ve karşı tavan sentetik yan yol oluşturdu.");
        b.AliciMekan.Bolmeler.Add(new Bolme
        {
            Alan = 9, Baslangic = new(4, 0), Bitis = new(4, 3), YapiElemani = new() { Rw = 44 }
        });
        var yol = HavaSesiHesapServisi.GetOnUcYolFlankingYollari(b).Single();
        if (yol.YolTipi != "Df") throw new Exception("Alıcı düşey duvarı Df yoluna katılmadı.");
    }

    [Xunit.Fact]
    public void KijElleGirildigindeUzunlukEtkinKalir()
    {
        var b = Duvar();
        b.AliciMekan!.ZeminYapiElemani = new() { Rw = 45 };
        HavaSesiHesapServisi.EnsureDefaultJunctions(b);
        var j = b.Junctions.Single(k => k.Kenar == JunctionKenarTipi.Alt);
        j.KijOverrideDb = 25;
        j.Uzunluk = 2;
        var ilk = HavaSesiHesapServisi.GetOnUcYolFlankingYollari(b).Single().Rij;
        j.Uzunluk = 4;
        var ikinci = HavaSesiHesapServisi.GetOnUcYolFlankingYollari(b).Single().Rij;
        Yakin(10 * Math.Log10(2), ilk - ikinci);
    }

    [Xunit.Fact]
    public void DarbeAlaniVeKaplama()
    {
        var b = Duvar();
        b.Alan = 40;
        var d = new YapiElemani { Tip = YapiElemaniTipi.Doseme, Rw = 50, Lnw = 70, DeltaLw = 20,
            L63 = 70, L125 = 70, L250 = 70, L500 = 70, L1k = 70, L2k = 70, L4k = 70, YapisalRtSn = .5 };
        b.YapiElemani = d;
        var servis = new DarbeSesiHesapServisi();
        Yakin(50, servis.HesaplaApparentLnw(b));
        foreach (var ln in OktavBantElemanServisi.GetLnDizisi(d)) Yakin(50, ln);
        if (!OktavBantElemanServisi.DarbeSpektrumKaynagiEtiketi(d).Contains("tahmin", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Kaplama bant varsayımı belirtilmedi.");
        var katalog = new YapiElemani { Tip = YapiElemaniTipi.Doseme, Lnw = 70, DeltaLw = 20 };
        var oncesi = OktavBantElemanServisi.GetLnDizisi(katalog);
        YapiElemaniKutuphanesi.TamamlaOktavVerisi(katalog);
        Yakin(70, katalog.L500);
        Yakin(oncesi[3], OktavBantElemanServisi.GetLnDizisi(katalog)[3]);
        (katalog.L63, katalog.L125, katalog.L250, katalog.L500, katalog.L1k, katalog.L2k, katalog.L4k) =
            (54, 53, 52, 50, 49, 46, 43);
        Yakin(50, OktavBantElemanServisi.GetLnDizisi(katalog)[3]);
        const double uzunluk = 4, sj = 10;
        var flank = new YapiElemani { Rw = 50, YapisalRtSn = .5 };
        b.AliciMekan!.Bolmeler.Add(new Bolme { Alan = sj, Baslangic = new(0, 0), Bitis = new(uzunluk, 0), YapiElemani = flank });
        var ai = AnnexEKijServisi.EquivalentAbsorptionLength(b.Alan, .5);
        var aj = AnnexEKijServisi.EquivalentAbsorptionLength(sj, .5);
        var k = AnnexEKijServisi.RigidKij(JunctionGeometriTipi.T, AnnexEYolTipi.Branch, 0);
        var dv = Math.Max(0, k - 10 * Math.Log10(uzunluk / Math.Sqrt(ai * aj)));
        var lnDf = 50 - dv - 10 * Math.Log10(Math.Sqrt(b.Alan / sj));
        Yakin(10 * Math.Log10(Math.Pow(10, 5) + Math.Pow(10, lnDf / 10)), servis.HesaplaApparentLnw(b));
    }

    [Xunit.Fact]
    public void CepheGostergesiVeIcDuzey()
    {
        var b = Duvar();
        b.AliciMekan = null;
        b.KaynakMekan!.Ad = "Salon";
        b.KaynakMekan.Bolmeler.Add(b);
        b.KaynakMekan.RT60 = .5;
        var proje = new BinaProje { DisGurultuDonemi = DisSpektrumDonemi.TumGun,
            DisGurultuThirdOctave = Enumerable.Repeat(65.0, 19).ToList() };
        var servis = new DisGurultuServisi();
        DisCepheSpektralSonuc Hesapla() => servis.HesaplaSpektralDisCephe(proje, b)!;
        var ilk = Hesapla();
        if (!ilk.IcGurultuKarariVerilebilir || !ilk.DusukFrekansKaynagi.Contains("tahmin"))
            throw new Exception("Cephe raporu varsayımı veya EK4 dönemi eksik.");
        b.YapiElemani!.RDusukFrekans = [45, 45, 45];
        var sabit = Hesapla();
        Yakin(45, sabit.D2mNt50);
        b.YapiElemani.RThirdOctave = [45, .. Enumerable.Repeat(65.0, 15)];
        var genis = Hesapla();
        if (genis.D2mNt50 <= sabit.D2mNt50 + 10) throw new Exception("Genişletilmiş gösterge üst bantlara tepki vermedi.");
        proje.DisGurultuThirdOctave[0] = -2;
        proje.DisGurultuThirdOctave[1] = 0;
        if (!DisGurultuServisi.TamDisGurultuSpektrumuVar(proje)) throw new Exception("Geçerli negatif ve sıfır dB reddedildi.");
        var dusukDis = Hesapla();
        Yakin(genis.D2mNt50, dusukDis.D2mNt50);
        b.KaynakMekan.RT60 = 1;
        Yakin(10 * Math.Log10(2), Hesapla().IcToplam - dusukDis.IcToplam);
        proje.DisGurultuDonemi = DisSpektrumDonemi.Lgag;
        if (Hesapla().IcGurultuKarariVerilebilir) throw new Exception("Lgag ile LAeq/24 saat kararı verildi.");
        proje.DisGurultuThirdOctave.Add(0);
        if (DisGurultuServisi.TamDisGurultuSpektrumuVar(proje)) throw new Exception("20 bant kabul edildi.");
        b.KaynakMekan.RT60 = 0;
        var eski = servis.HesaplaSpektralDisCephe(new BinaProje(), b)!;
        Yakin(.5, eski.CinlamaSuresiSn);
        Yakin(65, DisGurultuServisi.DisSpektrumToplamiDbA(eski.DisSpektrum, DisSpektrumAgirligi.A));
        if (eski.IcGurultuKarariVerilebilir || !eski.IcGurultuKosullari.Contains("verisi eksik"))
            throw new Exception("Eski 65 dBA gürültü ve eksik RT varsayımı bildirilmedi.");
        var tekBant = Enumerable.Repeat(-100.0, 19).ToArray();
        tekBant[0] = 65;
        Yakin(34.8, DisGurultuServisi.DisSpektrumToplamiDbA(tekBant, DisSpektrumAgirligi.Z));
    }

    private static Bolme Duvar() => new()
    {
        Alan = 12, Baslangic = new Point2D(0, 0), Bitis = new Point2D(4, 0),
        KaynakMekan = new() { Alan = 12, Yukseklik = 3 }, AliciMekan = new() { Alan = 12, Yukseklik = 3 },
        YapiElemani = new() { Rw = 45, RThirdOctave = Enumerable.Repeat(45.0, 16).ToList() }
    };

    private static void Yakin(double beklenen, double gercek)
    {
        if (!double.IsFinite(gercek) || Math.Abs(gercek - beklenen) > .00001)
            throw new InvalidOperationException($"Beklenen {beklenen}, alınan {gercek}.");
    }
}
