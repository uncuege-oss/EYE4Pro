using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Kst.Acoustics.App.BuildingAcoustics.ViewModels;
using Kst.Acoustics.App.BuildingAcoustics.Views;
using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Reports;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M08WorkflowRepairTests
{
    [Fact]
    public async Task SaveKeepsChangesMadeAfterTheSnapshotDirty()
    {
        string path = TemporaryProject(new BinaProje());
        using var vm = new BinaProjesiViewModel();
        try
        {
            await vm.ProjeDosyasiniAc(path, () => Task.FromResult(OnaySonucu.Tamam));
            vm.ProjeAdiMetni = "Kaydedilecek sürüm";
            var queue = (SemaphoreSlim)typeof(BinaProjesiViewModel).GetField("_yazmaKilidi",
                BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vm)!;
            await queue.WaitAsync();
            Task saving;
            try
            {
                saving = vm.KaydetCommand.ExecuteAsync(null);
                vm.ProjeAdiMetni = "Yeni düzenleme";
            }
            finally { queue.Release(); }
            await saving;
            using var file = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("Kaydedilecek sürüm", file.RootElement.GetProperty("ProjeAdi").GetString());
            Assert.True(vm.IsDirty);
            await vm.KaydetCommand.ExecuteAsync(null);
            Assert.False(vm.IsDirty);
            using var newest = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("Yeni düzenleme", newest.RootElement.GetProperty("ProjeAdi").GetString());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task OpeningAnotherDocumentClearsScenarioAndPreservesUndoOnOpen()
    {
        var joined = new BinaProje { ProjeKilitli = true, BinaGeometriKopya = new() };
        joined.DuseyMekanBirlesimleri.Add(new DuseyMekanBirlesimi { AktifMi = true });
        var path = TemporaryProject(joined);
        using var vm = new BinaProjesiViewModel();
        try
        {
            vm.SonucSatirlari.Add(new SonucSatiriViewModel { SonucId = Guid.NewGuid(), Mekan = "Salon", Deger = 5, MarjDb = 2 });
            vm.SenaryoAnlikGoruntuAlCommand.Execute(null);
            Assert.True(vm.BaselineAktif);
            await vm.ProjeDosyasiniAc(path, () => Task.FromResult(OnaySonucu.GeriAlVeAc));
            Assert.False(vm.BaselineAktif);
            Assert.False(vm.Proje.PatlatilmisDosemeVar);
            Assert.False(vm.ProjeKilitli);
            Assert.True(vm.IsDirty);
            await vm.KaydetCommand.ExecuteAsync(null);
            await vm.ProjeDosyasiniAc(path, () => throw new InvalidOperationException("Geri alınmış birleşim tekrar soruldu."));
            Assert.False(vm.IsDirty);
            Assert.False(vm.Proje.PatlatilmisDosemeVar);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void IdenticallyNamedRoomsHaveIndependentFacadeRowsAndSelections()
    {
        using var vm = new BinaProjesiViewModel();
        var project = vm.Proje;
        var kat = new Kat { KatNo = 1, Ad = "Zemin" };
        project.Katlar.Add(kat);
        vm.Katlar.Add(kat);
        project.DisGurultuKullaniciTarafindanDogrulandi = true;
        foreach (var rw in new[] { 45, 55 })
        {
            var unit = new BagimsizBolum { Ad = $"Daire {rw}" };
            vm.BagimsizBolumler.Add(unit);
            var oda = Bedroom(rw);
            oda.BagimsizBolumId = unit.Id;
            kat.Mekanlar.Add(oda);
        }
        vm.HesaplaCommand.Execute(null);
        var rows = vm.SonucSatirlari.Where(s => s.HesapTuru == "Cephe").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows.Select(s => s.SonucId).Distinct().Count());
        Assert.Equal(2, rows.Select(s => s.BagimsizBolum).Distinct().Count());
        vm.SeciliSonucSatiri = rows[1];
        vm.RaporSeciliSatiriToggleCommand.Execute(null);
        Assert.Equal(new[] { rows[1].SonucId }, vm.RaporHaricTutulanBolmeIdleri.ToArray());
    }

    [Fact]
    public void HidingTheWeakestWallKeepsTheBuildingClass()
    {
        var p = new BinaProje();
        var level = new Kat { KatNo = 1 };
        p.Katlar.Add(level);
        var a = new Mekan { Ad = "Salon A", KaynakDerecesi = "OG", BagimsizBolumId = Guid.NewGuid() };
        var b = new Mekan { Ad = "Salon B", AliciSinifi = "II", BagimsizBolumId = Guid.NewGuid() };
        level.Mekanlar.Add(a);
        level.Mekanlar.Add(b);
        foreach (var db in new[] { 50, 65 })
            a.Bolmeler.Add(new Bolme { KaynakMekan = a, AliciMekan = b, Dntw = db, Alan = 12,
                Ad = $"Duvar {db}", YapiElemani = new() { Rw = db, Tip = YapiElemaniTipi.Duvar } });
        var report = new MimariAkustikRaporServisi();
        var full = report.HtmlOlustur(p);
        var filtered = report.HtmlOlustur(p, new HashSet<Guid> { a.Bolmeler[0].Id });
        static string Class(string html) => Regex.Match(html, @"Bina geneli ön değerlendirme sınıfı[^<]*<span[^>]+>([^<]+)").Groups[1].Value;
        Assert.NotEmpty(Class(full));
        Assert.DoesNotContain("Duvar 50", filtered);
        Assert.Equal(Class(full), Class(filtered));
        Assert.NotEqual("A", Class(filtered));
    }

    [Fact]
    public void IndoorNoiseFailureAppearsInHtmlRecommendations()
    {
        var room = Bedroom(55);
        room.RT60 = 1;
        var p = new BinaProje { DisGurultuDb = 65, DisGurultuDonemi = DisSpektrumDonemi.Gece,
            DisGurultuThirdOctave = Enumerable.Repeat(83.0, 19).ToList() };
        var level = new Kat { KatNo = 1 };
        level.Mekanlar.Add(room);
        p.Katlar.Add(level);
        var row = new BinaAkustikRaporServisi().TabloVerisiOlustur(p).Single(r => r.SonucTuru == AkustikRaporSonucTuru.DisCephe);
        Assert.True(row.Deger >= row.LimitDeger);
        Assert.True(row.IcGurultuDb > row.IcHedefDb);
        Assert.Equal(nameof(UyumDurumu.Kaldi), row.Durum);
        var html = new MimariAkustikRaporServisi().HtmlOlustur(p);
        Assert.Contains("İç gürültü hedefi", html[html.IndexOf("14. Çözüm Önerileri", StringComparison.Ordinal)..]);
        Assert.DoesNotContain("ek önlem önerisi gerekmemiştir", html);
    }

    private static Mekan Bedroom(int rw)
    {
        var room = new Mekan { Ad = "Yatak Odası", KullanimTipi = "Yatak Odaları", AliciSinifi = "I",
            KaynakDerecesi = "OG", Alan = 20, Yukseklik = 3, EmilimAlani = 16,
            ZeminYapiElemani = new() { Tip = YapiElemaniTipi.Doseme, Lnw = 60, Rw = 55 },
            TavanYapiElemani = new() { Tip = YapiElemaniTipi.Tavan, Rw = 55 },
            Poligon = [new(0,0), new(5,0), new(5,4), new(0,4)] };
        room.Bolmeler.Add(new Bolme { KaynakMekan = room, Ad = "Cephe", HasGeometry = true, Alan = 12,
            Baslangic = new(0,0), Bitis = new(4,0), YapiElemani = new() { Tip = YapiElemaniTipi.Duvar, Rw = rw,
                RThirdOctave = Enumerable.Repeat((double)rw,16).ToList() } });
        return room;
    }

    private static string TemporaryProject(BinaProje project)
    {
        var path = Path.Combine(Path.GetTempPath(), $"m08-{Guid.NewGuid():N}.e4p08");
        File.WriteAllText(path, JsonSerializer.Serialize(project, new JsonSerializerOptions { ReferenceHandler = ReferenceHandler.Preserve }));
        return path;
    }
}
