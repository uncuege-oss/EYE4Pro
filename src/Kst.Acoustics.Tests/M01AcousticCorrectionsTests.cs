using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.Projects;
using Kst.Acoustics.Core.Simulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M01AcousticCorrectionsTests
{
    private static EchogramArrival Arrival(double time, double energy, double x = 1, double y = 0) =>
        new(time, energy, energy, energy, energy, energy, energy, energy, energy, x, y, 0);

    private static AcousticParameters Metrics(params EchogramArrival[] arrivals) =>
        AcousticParameterCalculator.Compute(new EchogramData(1, 2, "K", "A", arrivals));

    [Theory]
    [InlineData(0.020)]
    [InlineData(0.021)]
    public void SparseDecayCannotProduceReverberation(double delay)
    {
        var band = Metrics(Arrival(0, 1), Arrival(delay, 1)).Bands[3];
        Assert.Equal(-3.0103, band.DynamicRangeDb, 4);
        Assert.True(double.IsNaN(band.T30) && double.IsNaN(band.T20) && double.IsNaN(band.EDT));
        var deep = Metrics(Arrival(0, 1), Arrival(0.25, 0.00001)).Bands[3];
        Assert.True(double.IsNaN(deep.RT60));
    }

    [Fact]
    public void ExponentialDecayStillRecoversKnownRt()
    {
        var arrivals = Enumerable.Range(0, 400).Select(i => Arrival(i * 0.006,
            Math.Pow(10, -6 * i * 0.006 / 0.8))).ToArray();
        var band = Metrics(arrivals).Bands[3];
        Assert.InRange(band.T30, 0.79, 0.81);
        Assert.InRange(band.T20, 0.79, 0.81);
        Assert.InRange(band.EDT, 0.79, 0.81);
    }

    [Fact]
    public void DirectSoundCountsForTotalLateralEnergyAndSupportWindowsDoNotOverlap()
    {
        var band = Metrics(Arrival(0, 9), Arrival(0.02, 1, 0, 1)).Bands[3];
        Assert.Equal(0.1, band.LF, 8);
        Assert.Equal(0.1, band.LFC, 8);
        var edge = Metrics(Arrival(0, 1), Arrival(0.100, 1)).Bands[3];
        Assert.True(double.IsNaN(edge.STearly));
        Assert.Equal(0, edge.STlate, 8);
        Assert.True(double.IsNaN(Metrics(Arrival(0, 1)).Bands[3].STlate));
    }

    [Fact]
    public void SpeechAndTonalRatiosRequireFullCoverage()
    {
        Assert.True(double.IsNaN(Metrics(new EchogramArrival(0,0,1,0,0,0,0,0,0,1,0,0)).STI));
        Assert.Equal(1, Metrics(Arrival(0,1)).STI, 8);
        Assert.True(double.IsNaN(Metrics().BR) && double.IsNaN(Metrics().TR));
    }

    [Fact]
    public void OrdinaryEnergyMetricsMatchHandCalculation()
    {
        var band = Metrics(Arrival(0.1,1), Arrival(0,4), Arrival(0.04,2)).Bands[3];
        Assert.Equal(180.0 / 7, band.Ts, 6);
        Assert.Equal(10 * Math.Log10(6), band.C50, 6);
        Assert.Equal(band.C50, band.C80);
        Assert.Equal(6.0 / 7, band.D50, 8);
    }

    [Fact]
    public void OppositeSeatChangesAndMissingSeatCannotConverge()
    {
        var first = new SimulationConvergenceMetrics(1, 1, 0.7, 1, 1);
        var second = first with { Rt60Mid = 2 };
        var low = new Dictionary<(int, int), SimulationConvergenceMetrics> { [(1, 1)] = first, [(1, 2)] = second };
        var high = new Dictionary<(int, int), SimulationConvergenceMetrics> { [(1, 1)] = second, [(1, 2)] = first };
        var comparison = SimulationConvergenceEvaluator.ComparePairs(low, high);
        Assert.False(comparison.Stable);
        Assert.Equal(1, comparison.Worst.Rt60Mid, 8);
        Assert.Equal(2, comparison.Affected.Count);
        high.Remove((1, 2));
        Assert.Equal(1, SimulationConvergenceEvaluator.ComparePairs(low, high).Covered);
        Assert.True(SimulationConvergenceEvaluator.ComparePairs(low, low).Stable);
    }

    private static AcousticsProject Room() => ProjectFactory.CreateEmpty("Salon") with
    {
        RoomVolume = 100,
        Surfaces = [
            new(1,"Sol","Duvar",[new(0,0,0),new(10,0,0),new(0,10,0)]),
            new(2,"Sağ","Duvar",[new(0,0,1),new(10,0,1),new(0,10,1)])],
        Sources = [new(1,"K",AcousticPointType.Source,new(0,0,0))],
        Receivers = [new(2,"A",AcousticPointType.Receiver,new(0,0,0.3))]
    };

    [Fact]
    public void SelectedOverrideUpdatesAllEstimatesRegardlessOfTableFilter()
    {
        var room = Room();
        using var vm = new ProjectWindowViewModel(room);
        vm.SurfaceMaterialSearchText = "yok";
        vm.SelectedSurfaceIds = [1];
        vm.SelectedSurfaceMaterialChoice = MaterialResolver.Find("carpet_thick");
        vm.AssignMaterialToViewportSelection();
        Assert.Equal($"{0.546:F2}s",vm.SabineBands[3].ValueText);
        Assert.Equal($"{0.461:F2}s",vm.EyringBands[3].ValueText);
        Assert.Equal("carpet_thick",vm.BuildCurrentProject().SurfaceMaterials["1"]);

        vm.SelectedSurfaceIds = [2];
        vm.AssignMaterialToViewportSelection();
        var saved = vm.BuildCurrentProject();
        Assert.True(vm.AllMaterialsAssigned);
        var reliability = SimulationReliabilityAnalyzer.Analyze(saved, saved.CategoryMaterials, new SimulationResult());
        Assert.Equal(1, reliability.Metrics["Materyal atama oranı"], 8);
    }

    [Fact]
    public void UnknownOverrideShowsWhichMaterialTheEngineWillUse()
    {
        var room = Room() with { SurfaceMaterials = new Dictionary<string,string> { ["1"]="olmayan" },
            CategoryMaterials = new Dictionary<string,string> { ["Duvar"]="glass" } };
        using var vm = new ProjectWindowViewModel(room);
        var assignment = MaterialResolver.Resolve(room.Surfaces[0], room.SurfaceMaterials, room.CategoryMaterials);
        Assert.Equal("glass", assignment.Material.Id);
        var row = vm.SurfaceMaterialRows.Single(r => r.Id == 1);
        Assert.Equal(assignment.Material, row.AssignedMaterial);
        Assert.Contains("olmayan", row.MaterialDisplay);
        Assert.Equal("olmayan", vm.BuildCurrentProject().SurfaceMaterials["1"]);
    }

    private static AcousticsProject WithResult(AcousticsProject room, double rt1k, bool preview = false)
    {
        var options = new SimulationParameters(IsPreview: preview);
        options = options with { InputFingerprint = SimulationInputFingerprint.Compute(room, options) };
        var source = new EchogramData(1,2,"K","A");
        var raw = Metrics(Arrival(0,1));
        var bands = raw.Bands.Select(b => b with { RT60 = b.FrequencyHz == 1000 ? rt1k : 1, T30 = 1 }).ToArray();
        var calculated = new AcousticParameters(1,2,"K","A",bands);
        var result = new SimulationResult([source],options,TimeSpan.Zero) { ComputedParameters = [calculated] };
        return room with { SimulationSettings = options, LastResult = result };
    }

    [Fact]
    public void SavedPreviewUsesReducedSettingsAndKeepsFullReportAccessible()
    {
        var room = Room();
        var fullSettings = new SimulationParameters(RayCount: 24000, ReceiverGrid: new ReceiverGrid(1,0,4,0,4,0.5));
        var previewSettings = fullSettings.AsPreview();
        Assert.Equal(4800, previewSettings.RayCount);
        Assert.Equal(1, previewSettings.ReceiverGrid!.CellSize);
        SimulationResult Result(SimulationParameters settings)
        {
            var parameters = settings with { InputFingerprint = SimulationInputFingerprint.Compute(room, settings) };
            return new SimulationResult([new EchogramData(1,2,"K","A")],parameters,TimeSpan.Zero)
                { ComputedParameters = WithResult(room,1).LastResult!.ComputedParameters };
        }
        var project = room with { LastResult = Result(previewSettings), SimulationSettings = fullSettings,
            AlternateSimulationResult = Result(fullSettings) };
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.e4p01");
        try
        {
            var files = new ProjectFileService();
            files.Save(path, project);
            using var vm = new ProjectWindowViewModel(files.Load(path));
            Assert.False(vm.IsSimulationResultStale);
            Assert.True(vm.HasAlternateResult);
            Assert.False(vm.ExportReportCommand.CanExecute(null));
            vm.SwitchResultModeCommand.Execute(null);
            Assert.False(vm.LastResult!.Parameters.IsPreview);
            Assert.True(vm.ExportReportCommand.CanExecute(null));
            vm.SwitchResultModeCommand.Execute(null);
            Assert.True(vm.LastResult!.Parameters.IsPreview);
            vm.RoomVolume = 120;
            vm.SwitchResultModeCommand.Execute(null);
            Assert.True(vm.IsSimulationResultStale);
            Assert.False(vm.ExportReportCommand.CanExecute(null));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void MissingOrUnorderedStoredBandsAreDisplayedAtTheirActualFrequency()
    {
        var project = WithResult(Room(), 1);
        var result = project.LastResult!;
        var band = result.ComputedParameters![0].Bands.Single(b => b.FrequencyHz == 500);
        var partial = new AcousticParameters(1,2,"K","A",[band]);
        var partialResult = new SimulationResult(result.Echograms, result.Parameters, TimeSpan.Zero)
            { ComputedParameters = [partial] };
        using var vm = new ProjectWindowViewModel(project with { LastResult = partialResult });
        Assert.Equal("1.00", vm.ParameterRows[0].V500Hz);
        Assert.Equal("—", vm.ParameterRows[0].V1kHz);
        Assert.Contains("1000", vm.SelectedPairQualityText);
        Assert.False(vm.ExportReportCommand.CanExecute(null));
    }

    [Fact]
    public void OnlyCurrentFullCoverageReportCanBeExported()
    {
        var room = Room();
        using var empty = new ProjectWindowViewModel(room);
        Assert.False(empty.ExportReportCommand.CanExecute(null));
        using var incomplete = new ProjectWindowViewModel(WithResult(room,double.NaN));
        Assert.Contains("DURUM: VERİ EKSİK", incomplete.ReportFullText);
        Assert.False(incomplete.ExportReportCommand.CanExecute(null));
        using var preview = new ProjectWindowViewModel(WithResult(room,1,true));
        Assert.Contains("ÖNİZLEME", preview.ReportFullText);
        Assert.False(preview.ExportReportCommand.CanExecute(null));
        using var ready = new ProjectWindowViewModel(WithResult(room,1));
        Assert.True(ready.ExportReportCommand.CanExecute(null));
        ready.RoomVolume = 125;
        Assert.Contains("ESKİ", ready.ReportFullText);
        Assert.DoesNotContain("DURUM: UYGUN", ready.ReportFullText);
        Assert.False(ready.ExportReportCommand.CanExecute(null));
        var extraSeat = room with { Receivers = [..room.Receivers,new(3,"A2",AcousticPointType.Receiver,new(0,0,0.5))] };
        using var missingPair = new ProjectWindowViewModel(WithResult(extraSeat,1));
        Assert.Contains("1/2", missingPair.ReportFullText);
        Assert.False(missingPair.ExportReportCommand.CanExecute(null));
    }
}
