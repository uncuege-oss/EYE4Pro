using Kst.Acoustics.App.BuildingAcoustics.ViewModels;
using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Reports;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M08UsabilityRepairTests
{
    [Fact]
    public void PreflightNavigatesToSpecificOpeningAndSharesAssignmentOnlyOnItsFloor()
    {
        using var vm = new BinaProjesiViewModel();
        var kat = new Kat { KatNo = 1, Ad = "Zemin" };
        var oda = new Mekan { Ad = "Salon" };
        var komsu = new Mekan { Ad = "Hol" };
        kat.Mekanlar.Add(oda);
        kat.Mekanlar.Add(komsu);
        var duvar = new Bolme { Ad = "Ortak duvar", KaynakMekan = oda, AliciMekan = komsu };
        var digerDuvar = new Bolme { Ad = "Hol duvarı", KaynakMekan = komsu, AliciMekan = oda };
        var kapi = new BolmeAcikligi { Tip = BolmeAcikligiTipi.Kapi, AciklikId = "ortak-kapi" };
        var es = new BolmeAcikligi { Tip = BolmeAcikligiTipi.Kapi, AciklikId = "ortak-kapi" };
        duvar.Acikliklar.Add(kapi);
        digerDuvar.Acikliklar.Add(es);
        oda.Bolmeler.Add(duvar);
        komsu.Bolmeler.Add(digerDuvar);
        vm.Proje.Katlar.Add(kat);
        vm.Katlar.Add(kat);
        vm.GuncelleDogrulamaUyarisi();

        var eksik = Assert.Single(vm.DogrulamaSatirlari.Where(x => x.Hedef?.Hedef == KontrolHedefi.Aciklik));
        Assert.Equal(2, eksik.Sayi);
        Assert.Equal(2, vm.AtamaBekleyenler.Count(x => x.Hedef == KontrolHedefi.Aciklik));
        vm.KontrolSatirinaGit(eksik);
        Assert.Same(oda, vm.SeciliMekan);
        Assert.Same(kapi, vm.SeciliAciklikPaneli);
        Assert.Same(duvar, vm.SeciliBolmePaneli);
        kapi.YapiElemani = new YapiElemani { Ad = "Kapı", Tip = YapiElemaniTipi.Kapi };
        vm.AciklikAtamasiniEsle(kapi);
        Assert.Same(kapi.YapiElemani, es.YapiElemani);
        vm.GuncelleDogrulamaUyarisi();
        Assert.DoesNotContain(vm.AtamaBekleyenler, x => x.Hedef == KontrolHedefi.Aciklik);
    }

    [Fact]
    public void PastedSpectrumPreservesZerosPeriodAndPreviouslyCommittedDataOnError()
    {
        using var vm = new BinaProjesiViewModel();
        var frekanslar = DisGurultuServisi.ExtendedThirdOctaveFreqler;
        var metin = string.Join("\n", frekanslar.Select((f, i) => $"{f}\t{(i == 0 ? "0" : "50,5")}"));
        Assert.True(DisSpektrumTaslagi.MetniOku(metin, out var bantlar, out _));
        Assert.Equal(0, bantlar[0]);
        Assert.Equal(50.5, bantlar[1]);
        vm.SpektrumUygula(bantlar, SpektrumVeriKaynagi.Olcum, DisSpektrumAgirligi.Z, DisSpektrumDonemi.Gece);
        Assert.False(vm.DisGurultuDogrulandi);
        Assert.True(DisGurultuServisi.TamDisGurultuSpektrumuVar(vm.Proje));
        Assert.Contains("Gece", vm.DisSpektrumOzeti);
        Assert.DoesNotContain("Lgag farkı", vm.DisSpektrumOzeti);
        vm.TemizIsaretle();
        vm.DisGurultuSpektrumMetni = "50; 51";
        Assert.False(vm.IsDirty);
        Assert.Equal(bantlar, vm.Proje.DisGurultuThirdOctave);
        Assert.Equal(SpektrumVeriKaynagi.Olcum, vm.Proje.DisGurultuSpektrumKaynagi);
        Assert.False(DisSpektrumTaslagi.MetniOku(metin.Replace("125\t", "126\t"), out _, out _));
    }

    [Fact]
    public void ResultUnitsUnknownCriteriaAndReportEquipmentTypesAreDistinct()
    {
        var rt = new SonucSatiriViewModel { HesapTuru = "Çınlama", Birim = "s T", Limit = 0.8, MarjDb = -0.1, Deger = 0.9 };
        Assert.Contains("0.8", rt.LimitEtiketi.Replace(',', '.'));
        Assert.EndsWith(" s", rt.MarjEtiketi);
        Assert.DoesNotContain("±", rt.DegerBelirsizlik);
        rt.VeriEksik = true;
        rt.Limit = 0;
        Assert.Equal("—", rt.LimitEtiketi);
        Assert.Equal("—", rt.MarjEtiketi);
        var cephe = new SonucSatiriViewModel { HesapTuru = "Cephe", Mekan = "Salon", Deger = 45, Limit = 40,
            IcGurultuDb = 38, IcHedefDb = 35, IcGurultuKarariVerilebilir = true };
        Assert.Contains("+5", cephe.CepheYalitimOzeti);
        Assert.Contains("-3", cephe.CepheIcGurultuOzeti);
        cephe.IcGurultuKarariVerilebilir = false;
        Assert.DoesNotContain("-3", cephe.CepheIcGurultuOzeti);
        var proje = new BinaProje();
        Assert.NotEqual(
            RaporSatiriViewModel.FromRapor(new RaporSatiri { SonucTuru = AkustikRaporSonucTuru.TesisatSurekli }, proje).HesapTuru,
            RaporSatiriViewModel.FromRapor(new RaporSatiri { SonucTuru = AkustikRaporSonucTuru.TesisatKesikli }, proje).HesapTuru);
    }
}
