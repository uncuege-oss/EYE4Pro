using System.Reflection;
using System.Text.Json;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.PanelDesign;
using Kst.Acoustics.Core.Projects;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M02ReportsAndLibraryTests
{
    [Fact]
    public void ConcurrentLibraryInstancesKeepIndependentChangesAndFavorites()
    {
        var dir = Directory.CreateTempSubdirectory("M02-kutuphane-");
        try
        {
            using var a = new MaterialDatabase(dir.FullName);
            using var b = new MaterialDatabase(dir.FullName);
            Assert.True(a.TryAdd(Material("bir"), out var error), error);
            Assert.True(b.TryAdd(Material("iki"), out error), error);
            Assert.True(a.TrySetFavorite("bir", true, out error), error);
            Assert.True(b.TrySetFavorite("iki", true, out error), error);
            Assert.True(a.TryUpdate(Material("bir") with { DisplayName = "revize" }, out error), error);
            using var fresh = new MaterialDatabase(dir.FullName);
            Assert.Equal(2, fresh.Custom.Count);
            Assert.Equal("revize", fresh.FindById("bir")?.DisplayName);
            Assert.True(fresh.IsFavorite("bir"));
            Assert.True(fresh.IsFavorite("iki"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void FailedWritesDoNotModifyMaterialOrReplaceInvalidFiles()
    {
        var dir = Directory.CreateTempSubdirectory("M02-kilit-");
        try
        {
            using var db = new MaterialDatabase(dir.FullName);
            Assert.True(db.Add(Material("ilk")));
            using (var locked = new FileStream(db.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.False(db.TryAdd(Material("kilitli"), out var error));
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Single(db.Custom);
            }
            using (var content = JsonDocument.Parse(File.ReadAllText(db.FilePath)))
                Assert.Equal("ilk", content.RootElement[0].GetProperty("id").GetString());
            File.WriteAllText(db.FilePath, "yarım kalmış dosya");
            Assert.False(db.TryAdd(Material("ikinci"), out _));
            Assert.Equal("yarım kalmış dosya", File.ReadAllText(db.FilePath));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void RenamingAMaterialInTheSharedEditorKeepsItsFrequencyDependentScattering()
    {
        var dir = Directory.CreateTempSubdirectory("M02-kutuphane-editor-");
        try
        {
            using var db = new MaterialDatabase(dir.FullName);
            double[] bands = [0.01, 0.02, 0.04, 0.08, 0.16, 0.32, 0.45, 0.55];
            Assert.True(db.Add(Material("panel") with { Scattering = bands, ScatteringDataType = "Kullanıcı verisi" }));
            var editor = new MaterialLibraryWindowViewModel(db);
            editor.SelectedRow = editor.Rows.Single(row => row.Id == "panel");
            editor.EditName = "Yeni panel adı";
            editor.EditCategory = "Kabin";
            editor.SaveCurrent();
            Assert.Equal(bands, db.FindById("panel")!.Scattering);
            Assert.Equal("Yeni panel adı", db.FindById("panel")!.DisplayName);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task SaveCommandCreatesSeparateDesignsAndOnlyUpdatesWhenSelected()
    {
        var dir = Directory.CreateTempSubdirectory("M02-kayit-");
        try
        {
            using var db = new MaterialDatabase(dir.FullName);
            var vm = new PanelDesignViewModel(db) { DesignName = "", UseMeasuredScattering = true,
                ScatteringBandsText = "0,01 0,02 0,03 0,04 0,05 0,06 0,07 0,08", ScatteringSource = "R-17" };
            vm.Layers[0].IsIncludedInCalculation = false;
            vm.Layers[1].Name = "Etkin katman";
            await vm.SaveToLibraryCommand.ExecuteAsync(null);
            var first = Assert.Single(db.Custom);
            Assert.Equal("Etkin katman Tasarımı", first.DisplayName);
            Assert.Equal("R-17", first.Reference);
            Assert.Equal("Kullanıcı verisi", first.ScatteringDataType);
            Assert.Equal(0.08, first.Scattering[7]);
            vm.DesignName = "İkinci tasarım";
            await vm.SaveToLibraryCommand.ExecuteAsync(null);
            var secondId = vm.LibraryMaterialId;
            Assert.NotEqual(first.Id, secondId);
            vm.UpdateExistingLibraryEntry = true;
            vm.DesignName = "İkinci tasarım güncel";
            await vm.SaveToLibraryCommand.ExecuteAsync(null);
            Assert.Equal(2, db.Custom.Count);
            Assert.Equal("İkinci tasarım güncel", db.FindById(secondId)?.DisplayName);
            Assert.Contains(db.FilePath, vm.StatusMessage);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void AllReportFormatsUseCurrentModelAndCarryGeometryAndScatteringSources()
    {
        var vm = new PanelDesignViewModel { DesignName = "Yeni tasarım" };
        vm.Layers[0].IsIncludedInCalculation = false;
        vm.AddFabricLayerCommand.Execute(null);
        var cloth = vm.Layers.Last();
        cloth.FabricMeasurementSource = "Kumaş test raporu 24";
        var expected = TmmCalculator.CalculateNRC(vm.Layers.Where(l => l.IsIncludedInCalculation).Select(l => l.Model));
        vm.UseMeasuredScattering = true;
        vm.ScatteringBandsText = "0,01; 0,02; 0,03; 0,04; 0,05; 0,06; 0,07; 0,08";
        vm.ScatteringSource = "Üreticinin O-42 ölçümü";
        foreach (var format in new[] { "BuildTextReport", "BuildMarkdownReport", "BuildHtmlReport" })
        {
            var report = System.Net.WebUtility.HtmlDecode(Report(vm, format));
            Assert.Contains("Yeni tasarım", report);
            Assert.Contains(expected.ToString("F2"), report);
            Assert.Contains("Helmholtz rezonansı", report);
            Assert.Contains("Yutuculuk kaynağı", report);
            Assert.Contains("Üreticinin O-42 ölçümü", report);
            Assert.Contains("Parametrik katman", report);
            Assert.Contains(vm.Layers[1].PorousModelName, report);
            Assert.Contains(cloth.FabricMountName, report);
            Assert.Contains("Kumaş test raporu 24", report);
        }
    }

    [Fact]
    public void TextReportDoesNotInventPitchForCustomOpenings()
    {
        var vm = new PanelDesignViewModel();
        vm.Layers[0].ApplyDxfImport([], [new PerforationOpening(0.03, 0.024, 1, 1, "Dairesel")]);
        var text = Report(vm, "BuildTextReport");
        Assert.Contains("Özel DXF, 1 açıklık", text);
        Assert.DoesNotContain("mm aks", text);
        Assert.Contains("Varsayım", text);
    }

    [Theory]
    [InlineData("0;0;0;0;0;0;0", "Kaynak")]
    [InlineData("0;0;0;0;0;0;0;1,1", "Kaynak")]
    [InlineData("0;0;0;0;0;0;0;NaN", "Kaynak")]
    [InlineData("0;0;0;0;0;0;0;0", "")]
    public void CustomScatteringRequiresEightFiniteBandsAndASource(string bands, string source)
    {
        var vm = new PanelDesignViewModel { UseMeasuredScattering = true, ScatteringBandsText = bands, ScatteringSource = source };
        Assert.IsType<InvalidDataException>(Assert.Throws<TargetInvocationException>(() => Report(vm, "BuildTextReport")).InnerException);
    }

    private static string Report(PanelDesignViewModel vm, string format) =>
        (string)typeof(PanelDesignViewModel).GetMethod(format, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, null)!;

    private static AcousticMaterial Material(string id) => new(id, id, new double[8], 0.1);
}

