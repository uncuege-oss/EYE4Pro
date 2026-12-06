using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M04WorkflowTests
{
    [Fact]
    public void SourceAndBarrierRowsStayInSyncAfterEdits()
    {
        using var vm = new NoiseBarrierViewModel();
        var firstSource = Assert.Single(vm.SourceRows);
        var firstBarrier = Assert.Single(vm.BarrierRows);

        vm.AddSourceCommand.Execute(null);
        vm.AddBarrierCommand.Execute(null);
        Assert.Equal(2, vm.SourceRows.Count);
        Assert.Equal(2, vm.BarrierRows.Count);

        vm.RemoveSourceCommand.Execute(firstSource);
        vm.RemoveBarrierCommand.Execute(firstBarrier);
        Assert.NotSame(firstSource, Assert.Single(vm.SourceRows));
        Assert.NotSame(firstBarrier, Assert.Single(vm.BarrierRows));
        Assert.Same(Assert.Single(vm.Project.Sources), Assert.Single(vm.SourceRows));
        Assert.Same(Assert.Single(vm.Project.Barriers), Assert.Single(vm.BarrierRows));
        Assert.True(vm.IsDirty);
    }

    [Fact]
    public async Task LineGeometrySurvivesCalculationAndUndoRestoresItAsOneEdit()
    {
        using var vm = new NoiseBarrierViewModel();
        var source = Assert.Single(vm.SourceRows);
        vm.UpdateSimulation();
        vm.BeginPlanEdit();
        source.Type = SourceType.Line;
        source.X = 0;
        source.Y = -35;
        source.XEnd = 2;
        source.YEnd = -10;
        Assert.False(vm.HasFullResult);
        Assert.Null(await vm.EnsureFullResultAsync());
        Assert.Empty(vm.DisplayedReceivers);
        vm.CommitPlanEdit();

        var result = Assert.IsType<NoiseBarrierProject>(await vm.EnsureFullResultAsync());
        var calculated = Assert.Single(result.Sources);
        Assert.Contains("Çizgisel kaynak", vm.CalculationStatus, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((0d, -35d, 2d, -10d), (calculated.X, calculated.Y, calculated.XEnd, calculated.YEnd));
        Assert.Equal((0d, -35d, 2d, -10d), (source.X, source.Y, source.XEnd, source.YEnd));

        vm.UndoCommand.Execute(null);
        Assert.Equal(SourceType.Point, Assert.Single(vm.Project.Sources).Type);
        Assert.False(vm.IsDirty);
        vm.RedoCommand.Execute(null);
        Assert.Equal(-35, Assert.Single(vm.SourceRows).Y);
    }

    [Fact]
    public void SuggestedLineEndRequiresExplicitActionAndCanBeUndone()
    {
        using var vm = new NoiseBarrierViewModel();
        var source = Assert.IsType<NoiseSource>(vm.AddSourceAt(-3, -28, SourceType.Line, 5, -5));
        vm.SuggestLineEndCommand.Execute(source);
        Assert.Equal((-3d, -28d, 22d, -28d), (source.X, source.Y, source.XEnd, source.YEnd));
        vm.UndoCommand.Execute(null);
        var restored = vm.SourceRows[1];
        Assert.Equal((5d, -5d), (restored.XEnd, restored.YEnd));
    }

    [Fact]
    public void MaterialSelectionOnlyChangesAssignmentOnApply()
    {
        using var vm = new NoiseBarrierViewModel();
        var barrier = Assert.Single(vm.BarrierRows);
        var initial = barrier.MaterialId;
        var material = vm.Materials.First(candidate => candidate.Id != initial);
        vm.SelectedMaterial = material;
        Assert.Equal(initial, barrier.MaterialId);
        vm.ApplyMaterialToBarrierCommand.Execute(barrier);
        Assert.Equal(material.Id, barrier.MaterialId);
        Assert.True(vm.IsDirty);
    }

    [Fact]
    public async Task MixedCaseMaterialIdUsesTheAssignedCatalogEntry()
    {
        using var vm = new NoiseBarrierViewModel();
        var baseline = Assert.IsType<NoiseBarrierProject>(await vm.EnsureFullResultAsync());
        var assigned = Assert.Single(baseline.EmbeddedMaterials);
        vm.BarrierRows[0].MaterialId = assigned.Id.ToUpperInvariant();
        var result = Assert.IsType<NoiseBarrierProject>(await vm.EnsureFullResultAsync());

        Assert.Equal(assigned.Id, Assert.Single(vm.CaptureProjectInputs().EmbeddedMaterials).Id);
        Assert.Equal(baseline.Receivers.Select(row => row.TotalDbAWithBarrier),
            result.Receivers.Select(row => row.TotalDbAWithBarrier));
    }

    [Fact]
    public void MaterialBandFillCopiesTheRequestedOverallValues()
    {
        using var vm = new NoiseBarrierViewModel();
        vm.NewMaterialRw = 39;
        vm.NewMaterialNrc = 0.61;
        vm.FillManualBandsCommand.Execute(null);
        Assert.True(vm.ManualUseBandValues);
        Assert.Equal(39, vm.NewMaterialTl63);
        Assert.Equal(39, vm.NewMaterialTl8k);
        Assert.Equal(.61, vm.NewMaterialAlpha63);
        Assert.Equal(.61, vm.NewMaterialAlpha8k);
    }

    [Fact]
    public void ReceiverEnablementAndIdentifierFollowPhysicalPositionAcrossGridChange()
    {
        using var vm = new NoiseBarrierViewModel();
        vm.Project.Building.FacadeGridColumns = 5;
        vm.Project.Building.FacadeGridRows = 1;
        vm.UpdateSimulation();
        var middle = Assert.Single(vm.DisplayedReceivers.Where(receiver => receiver.X == 0));
        vm.SelectedReceiver = middle;
        vm.SetReceiverEnabledCommand.Execute(middle);

        vm.Project.Building.FacadeGridColumns = 3;
        vm.UpdateSimulation();
        var samePlace = Assert.Single(vm.DisplayedReceivers.Where(receiver => receiver.X == 0));
        Assert.Equal(middle.Id, samePlace.Id);
        Assert.False(samePlace.IsEnabled);
        Assert.False(samePlace.HasResult);
        Assert.Same(samePlace, vm.SelectedReceiver);
        Assert.Empty(vm.SelectedReceiverBands);
        Assert.Contains(vm.CaptureProjectInputs().Receivers, receiver => !receiver.IsEnabled && receiver.X == 0);

        vm.Project.Building.FacadeGridColumns = 2;
        vm.UpdateSimulation();
        Assert.Null(vm.SelectedReceiver);
        Assert.DoesNotContain(vm.DisplayedReceivers, receiver => receiver.X == 0);

        vm.Project.Building.FacadeGridColumns = 3;
        vm.UpdateSimulation();
        var restored = Assert.Single(vm.DisplayedReceivers.Where(receiver => receiver.X == 0));
        Assert.Equal(middle.Id, restored.Id);
        Assert.False(restored.IsEnabled);
    }

    [Fact]
    public async Task NewEditClearsObsoleteResultAndCurrentCaptureUsesLatestInput()
    {
        using var vm = new NoiseBarrierViewModel();
        vm.UpdateSimulation();
        Assert.True(vm.HasFullResult);
        Assert.NotEmpty(vm.DisplayedReceivers);

        vm.Project.Building.FacadeGridColumns = 40;
        vm.Project.Building.FacadeGridRows = 30;
        vm.AddSourceAt(-180, -35, SourceType.Traffic, 180, -35);
        var prior = vm.EnsureFullResultAsync();
        vm.Project.Building.FacadeGridColumns = 7;
        vm.Project.Building.FacadeGridRows = 3;
        vm.Project.Barriers[0].Height = 6;
        Assert.Empty(vm.DisplayedReceivers);
        Assert.False(vm.HasFullResult);
        Assert.All(vm.Project.Receivers, receiver => Assert.False(receiver.HasResult));

        Assert.Null(await prior);
        var current = Assert.IsType<NoiseBarrierProject>(await vm.EnsureFullResultAsync());
        Assert.Equal(21, current.Receivers.Count);
        Assert.Equal(6, Assert.Single(current.Barriers).Height);
        Assert.True(vm.HasFullResult);
    }

    [Fact]
    public async Task ScenarioComparisonRetainsResultAndRestoresOnlyBarrierLayout()
    {
        using var vm = new NoiseBarrierViewModel();
        var preset = Assert.Single(vm.TemplateOptions.Where(template => template.Id == "series"));
        vm.ApplyTemplateCommand.Execute(preset);
        Assert.Equal(2, vm.BarrierRows.Count);

        vm.ComparisonName = "Çift perde";
        await vm.CaptureComparisonCommand.ExecuteAsync(null);
        var comparison = Assert.Single(vm.ComparisonRows);
        Assert.Equal("Çift perde", comparison.Name);
        Assert.Equal(2, comparison.BarrierCount);

        vm.Project.Building.Width = 37;
        vm.RemoveBarrier(vm.BarrierRows[1]);
        vm.RestoreComparisonCommand.Execute(comparison);

        Assert.Equal(2, vm.Project.Barriers.Count);
        Assert.Equal(37, vm.Project.Building.Width);
        Assert.Equal(2, comparison.BarrierCount);
    }

    [Fact]
    public void SourceSpectrumAcceptsLocalDecimalsAndReportsInvalidRows()
    {
        var spectrum = NoiseBarrierViewModel.ReadSourceSpectrum(["Frekans (Hz);Lw (dB)", "63;70,45", "125;80.2"]);
        Assert.Equal(70.45, spectrum[63], 8);
        Assert.Equal(80.2, spectrum[125], 8);
        Assert.Contains("Satır 2", Assert.Throws<InvalidDataException>(() =>
            NoiseBarrierViewModel.ReadSourceSpectrum(["Hz;Lw", "999;50"])).Message);
        Assert.Contains("Satır 3", Assert.Throws<InvalidDataException>(() =>
            NoiseBarrierViewModel.ReadSourceSpectrum(["Hz;Lw", "1000;50", "1000;51"])).Message);
    }
}
