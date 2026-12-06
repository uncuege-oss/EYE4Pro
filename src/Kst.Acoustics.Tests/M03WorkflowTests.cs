using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M03WorkflowTests
{
    [Fact]
    public async Task ComparisonCompositeAndReportUseTheSameFreshSnapshot()
    {
        using var vm = new SoundInsulationViewModel();
        var layer = Assert.Single(vm.Layers);
        layer.ThicknessMm = 25;
        var initial = await vm.CalculateCurrentAsync();
        layer.ThicknessMm = 200;
        vm.Name = "Deneme duvarı";

        await vm.AddComparisonCommand.ExecuteAsync(null);
        await vm.AddCompositeElementCommand.ExecuteAsync(null);
        var result = Assert.IsType<SoundInsulationResult>(vm.CalculationResult);
        var row = Assert.Single(vm.ComparisonRows);
        var component = Assert.Single(vm.CompositeElements);
        var capture = SoundInsulationViewModel.BuildReport(result, vm.CompositeResult);
        vm.Name = "Başka sistem";
        layer.ThicknessMm = 25;

        Assert.NotEqual(initial?.RwRating?.Rw, result.RwRating?.Rw);
        Assert.Equal(.200, row.Assembly.TotalThickness, 6);
        Assert.Equal(.200, component.Assembly.TotalThickness, 6);
        Assert.Equal(row.Rw, result.RwRating!.Rw);
        Assert.Equal("Rapor_Deneme duvarı.txt", capture.Name);
        Assert.Contains("Deneme duvarı", capture.Text);
        Assert.DoesNotContain("Başka sistem", capture.Text);
    }

    [Fact]
    public void FavoriteAndSearchFiltersPreserveTheSelectedProjectMaterial()
    {
        using var vm = new SoundInsulationViewModel();
        var layer = Assert.Single(vm.Layers);
        var material = layer.SelectedMaterial;
        vm.ShowOnlyFavorites = true;
        vm.MaterialSearch = "eşleşme yok";
        layer.SelectedMaterial = null;

        Assert.Same(material, layer.SelectedMaterial);
        Assert.Same(material, Assert.Single(layer.MaterialOptions));
        Assert.Equal(material!.Id, vm.CaptureAssembly().Layers[0].Material.Id);
    }

    [Fact]
    public async Task CatalogAndProjectMaterialChangesDoNotChangeSavedResults()
    {
        using var vm = new SoundInsulationViewModel();
        var layer = Assert.Single(vm.Layers);
        await vm.AddCompositeElementCommand.ExecuteAsync(null);
        var element = Assert.Single(vm.CompositeElements);
        var originalMass = element.Assembly.TotalSurfaceMass;
        var originalSpectrum = element.Spectrum;

        vm.BeginLibraryEdit();
        var draft = vm.Catalog.First(m => m.Id == layer.Material.Id);
        draft.Density *= 2;
        layer.Material.Density *= 3;
        element.AreaM2 = 5;

        Assert.Equal(originalMass, element.Assembly.TotalSurfaceMass);
        Assert.Same(originalSpectrum, element.Spectrum);
        Assert.Equal(5, vm.CompositeTotalArea);
        Assert.Contains("%", element.ShareSummary);
    }

    [Fact]
    public async Task EditedDesignCancelsAnInFlightCalculationAndUndoRestoresInput()
    {
        using var vm = new SoundInsulationViewModel();
        var layer = Assert.Single(vm.Layers);
        vm.SelectedMethod = CalculationMethod.TMM;
        layer.ThicknessMm = 150;
        var stale = vm.CalculateCurrentAsync();
        layer.ThicknessMm = 220;

        Assert.Null(await stale);
        var current = await vm.CalculateCurrentAsync();
        Assert.Equal(.22, current!.Assembly.TotalThickness, 6);
        Assert.True(vm.IsDirty);
        vm.UndoCommand.Execute(null);
        Assert.Equal(150, Assert.Single(vm.Layers).ThicknessMm);
        vm.RedoCommand.Execute(null);
        Assert.Equal(220, Assert.Single(vm.Layers).ThicknessMm);
    }

    [Fact]
    public async Task ProjectRoundTripIncludesWallAlternativesAndMeasuredComponents()
    {
        using var vm = new SoundInsulationViewModel();
        await vm.AddComparisonCommand.ExecuteAsync(null);
        var root = Path.Combine(Path.GetTempPath(), $"m03-project-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "Duvar.e4p03");
            var file = vm.CaptureProject() with
            {
                Components = [new(new WallAssembly("glass", "Ölçüm", []), 2, CompositeElementViewModel.Window,
                    new Dictionary<int, double> { [500] = 42 })],
                ShowTmmOverlay = true,
                UseGrossWallArea = true,
                GrossWallAreaM2 = 14
            };

            await SoundInsulationViewModel.WriteProjectFileAsync(path, file);
            await SoundInsulationViewModel.WriteProjectFileAsync(path, file with { Wall = file.Wall with { Name = "Yeni" } });
            var backup = await SoundInsulationViewModel.ReadProjectFileAsync(path + ".bak");
            var reopened = await SoundInsulationViewModel.ReadProjectFileAsync(path);

            Assert.Equal(file.Wall.Name, backup.Wall.Name);
            Assert.Equal("Yeni", reopened.Wall.Name);
            Assert.Equal(file.Wall.Layers[0].Material.Id, reopened.Wall.Layers[0].Material.Id);
            Assert.Single(reopened.Alternatives);
            Assert.Equal(42, Assert.Single(reopened.Components).MeasuredSpectrum![500]);
            Assert.True(reopened.UseGrossWallArea);
            Assert.Equal(14, reopened.GrossWallAreaM2);
        }
        finally
        {
            var path = Path.Combine(root, "Duvar.e4p03");
            File.Delete(path);
            File.Delete(path + ".bak");
            Directory.Delete(root);
        }
    }

    [Fact]
    public async Task AlternativeComparisonShowsThicknessRatingAndBandDifference()
    {
        using var vm = new SoundInsulationViewModel();
        vm.Name = "A ince";
        vm.Layers[0].ThicknessMm = 25;
        await vm.AddComparisonCommand.ExecuteAsync(null);
        vm.Name = "B kalın";
        vm.Layers[0].ThicknessMm = 50;
        await vm.AddComparisonCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.ComparisonCurves.Count);
        Assert.Contains("A ince", vm.ComparisonDifferenceText);
        Assert.Contains("B kalın", vm.ComparisonDifferenceText);
        Assert.Contains("Ctr", vm.ComparisonDifferenceText);
        Assert.Contains("25", vm.ComparisonDifferenceText);
        Assert.Contains("En büyük bant farkı", vm.ComparisonDifferenceText);
    }

    [Fact]
    public void GrossWallTemplateSubtractsOpeningsOnceAndOpensAsOneUndoStep()
    {
        using var vm = new SoundInsulationViewModel();
        var template = Assert.Single(vm.TemplateOptions.Where(entry => entry.Components is not null));
        vm.ApplyTemplateCommand.Execute(template);

        Assert.True(vm.UseGrossWallArea);
        Assert.Equal(10, vm.GrossWallAreaM2);
        Assert.Equal(3, vm.CompositeElements.Count);
        var wall = Assert.Single(vm.CompositeElements.Where(row => row.Role == CompositeElementViewModel.Wall));
        Assert.False(wall.IsAreaEditable);
        Assert.Contains($"{6.5:F2}", wall.ShareSummary);
        vm.UndoCommand.Execute(null);
        Assert.Empty(vm.CompositeElements);
        Assert.Single(vm.Layers);
    }

    [Fact]
    public void MeasuredSpectrumAcceptsTurkishDecimalsAndRejectsInvalidFrequencies()
    {
        var spectrum = SoundInsulationViewModel.ReadMeasuredSpectrum(["Frekans;R", "100;28,4", "500;42.2"]);
        Assert.Equal(28.4, spectrum[100], 8);
        Assert.Equal(42.2, spectrum[500], 8);
        var exception = Assert.Throws<InvalidDataException>(() =>
            SoundInsulationViewModel.ReadMeasuredSpectrum(["Frekans;R", "99;28,4"]));
        Assert.Contains("Satır 2", exception.Message);
    }
}
