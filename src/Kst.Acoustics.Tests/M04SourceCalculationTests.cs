using Kst.Acoustics.Core.NoiseBarrier;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M04SourceCalculationTests
{
    [Fact]
    public void SingleBandPowerIsConservedWithoutInventingMissingBands()
    {
        var source = new NoiseSource { Y = -1, Z = 2, OverallLw = 100, Lw = new() { [1000] = 70 } };
        var (project, result) = Run(source);
        Assert.Single(result.LevelNoBarrier);
        Assert.Equal(88.99534, result.LevelNoBarrier[1000], 4);
        Assert.Equal(result.LevelNoBarrier[1000], result.TotalDbANoBarrier, 8);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("Eksik bantlara güç", StringComparison.Ordinal));
    }

    [Fact]
    public void UnsupportedBandsDoNotChangeUsableSpectrum()
    {
        var source = new NoiseSource { Y = -1, Z = 2 };
        double original = Run(source).Result.TotalDbANoBarrier;
        source.Lw.Add(999, 155);
        var (project, result) = Run(source);
        Assert.Equal(original, result.TotalDbANoBarrier, 8);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("desteklenmeyen", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptySpectrumDistributesTotalPowerExactlyOnce()
    {
        var source = new NoiseSource { Y = -1, Z = 2 };
        var reference = Run(source).Result.TotalDbANoBarrier;
        source.Lw.Clear();
        var (_, result) = Run(source);
        Assert.Equal(8, result.LevelNoBarrier.Count);
        Assert.Equal(reference, result.TotalDbANoBarrier, 9);
    }

    [Fact]
    public void ReportSpectrumUsesTheSameEmissionAsTheSolver()
    {
        var source = new NoiseSource { Y = -1, Z = 2, OverallLw = 100, Lw = new() { [1000] = 45 } };
        var levels = NoiseBarrierEngine.GetSourceEmissionBands(source);
        Assert.Single(levels);
        Assert.Equal(100, levels[1000], 8);
        Assert.Equal(levels[1000] - 11.00466, Run(source).Result.LevelNoBarrier[1000], 4);

        source.Type = SourceType.Traffic;
        source.XEnd = 20;
        source.YEnd = -1;
        Assert.Equal(8, NoiseBarrierEngine.GetSourceEmissionBands(source).Count);
        source.TrafficFlowVehiclesPerHour = 0;
        Assert.Empty(NoiseBarrierEngine.GetSourceEmissionBands(source));
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(1200, 0)]
    [InlineData(24000, 40)]
    public void ZeroOrInvalidTrafficDoesNotAddPower(double flow, double length)
    {
        var source = new NoiseSource
        {
            Type = SourceType.Traffic, X = 0, XEnd = length, Y = -20, YEnd = -20, Z = 2,
            TrafficFlowVehiclesPerHour = flow
        };
        var (project, result) = Run(source);
        Assert.False(result.HasResult);
        Assert.Empty(result.LevelNoBarrier);
        Assert.NotEmpty(project.ValidationWarnings);
    }

    [Fact]
    public void TrafficSpectralShapeUsesHeavyShareAndIgnoresManualBands()
    {
        var source = new NoiseSource
        {
            Type = SourceType.Traffic, X = -10, XEnd = 10, Y = -15, YEnd = -15, Z = 2, Lw = []
        };
        source.HeavyVehiclePercent = 0;
        var light = Run(source).Result;
        source.HeavyVehiclePercent = 100;
        var heavy = Run(source).Result;
        Assert.True(heavy.LevelNoBarrier[63] - heavy.LevelNoBarrier[1000] >
            light.LevelNoBarrier[63] - light.LevelNoBarrier[1000] + 3);
        var (project, _) = Run(source);
        Assert.DoesNotContain(project.ValidationWarnings, warning => warning.Contains("Eksik bant", StringComparison.Ordinal));
    }

    [Fact]
    public void FiniteLineMatchesIntegratedDivergenceAroundSegmentThreshold()
    {
        var source = new NoiseSource
        {
            Type = SourceType.Line, X = -1, XEnd = 1, Y = -.25, YEnd = -.25, Z = 2,
            OverallLw = 100, Lw = new() { [1000] = 100 }
        };
        var baseline = Run(source).Result.LevelNoBarrier[1000];
        source.X = -1.0005;
        source.XEnd = 1.0005;
        var after = Run(source).Result.LevelNoBarrier[1000];
        var exact = 100 - 11 + 10 * Math.Log10(Math.Atan(4) / .25);
        Assert.InRange(baseline, exact - .02, exact + .02);
        Assert.InRange(Math.Abs(baseline - after), 0, .02);
    }

    [Fact]
    public void DisabledReceiverAndSourceClearResults()
    {
        var source = new NoiseSource { Y = -1, Z = 2 };
        var (project, result) = Run(source);
        var engine = new NoiseBarrierEngine(project, []);
        Assert.True(result.HasResult);
        result.IsEnabled = false;
        engine.RunSimulation();
        Assert.Empty(result.LevelNoBarrier);
        Assert.Null(result.WithBarrierDisplay);
        result.IsEnabled = true;
        source.IsEnabled = false;
        engine.RunSimulation();
        Assert.Empty(result.LevelNoBarrier);
        Assert.Contains("Etkin kaynak bulunmuyor.", project.ValidationWarnings);
    }

    [Fact]
    public void ImpossibleAndNonFinitePowerDoNotPoisonOtherSources()
    {
        var bad = new NoiseSource { Name = "Sayı hatası", Y = -2, Z = 2, Lw = new() { [500] = double.NaN } };
        var huge = new NoiseSource { Name = "Aşırı", Y = -2, Z = 2, OverallLw = 4000 };
        var valid = new NoiseSource { Y = -1, Z = 2 };
        var (project, result) = Run(valid);
        double reference = result.TotalDbANoBarrier;
        project.Sources.AddRange([bad, huge]);
        new NoiseBarrierEngine(project, []).RunSimulation();
        Assert.Equal(reference, result.TotalDbANoBarrier, 8);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains(bad.Name, StringComparison.Ordinal));
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains(huge.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void IsoAtmosphericAbsorptionUsesHumidityAndFrequency()
    {
        var source = new NoiseSource { Y = -500, Z = 2, OverallLw = 100, Lw = new() { [4000] = 100 } };
        var (project, result) = Run(source);
        project.RelativeHumidity = 10;
        new NoiseBarrierEngine(project, []).RunSimulation();
        var atmosphericLoss = 100 - 11 - 20 * Math.Log10(500) - result.LevelNoBarrier[4000];
        Assert.Equal(54.91534, atmosphericLoss, 4);
    }

    [Fact]
    public void GridUsesFacadeCoordinateAndRetainsPhysicalReceiverIdentity()
    {
        var project = new NoiseBarrierProject { Building = new BuildingModel
            { CenterY = -12, CenterX = 8, FacadeGridRows = 1, FacadeGridColumns = 3 } };
        var engine = new NoiseBarrierEngine(project, []);
        engine.GenerateReceivers();
        var middle = project.Receivers[1];
        middle.IsEnabled = false;
        project.Building.FacadeGridColumns = 1;
        engine.GenerateReceivers();
        var remaining = Assert.Single(project.Receivers);
        Assert.Equal(-12.05, remaining.Y, 8);
        Assert.Equal(8, remaining.X, 8);
        Assert.Equal(middle.Id, remaining.Id);
        Assert.False(remaining.IsEnabled);
    }

    private static (NoiseBarrierProject Project, ReceiverPoint Result) Run(NoiseSource source)
    {
        var receiver = new ReceiverPoint { Id = 1, Z = 2 };
        var project = new NoiseBarrierProject
        {
            Sources = [source], Receivers = [receiver], Barriers = [],
            EnableFacadeReflections = false, GroundAbsorption = 0
        };
        new NoiseBarrierEngine(project, []).RunSimulation();
        return (project, receiver);
    }
}
