using Kst.Acoustics.Core.NoiseBarrier;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M04LineConvergenceTests
{
    [Fact]
    public void FullPointCalculationKeepsTheSinglePassResult()
    {
        var project = Project(new NoiseSource { Y = -1, Z = 2, OverallLw = 100, Lw = new() { [1000] = 100 } });
        var engine = new NoiseBarrierEngine(project, []);
        var receiver = Assert.Single(project.Receivers);
        engine.RunSimulation();
        double baseline = receiver.TotalDbANoBarrier;
        var convergence = engine.RunConvergedSimulation();

        Assert.Equal(NoiseBarrierLineConvergenceStatus.NotRequired, convergence.Status);
        Assert.Equal(baseline, receiver.TotalDbANoBarrier);
        Assert.Equal(88.99534, receiver.TotalDbANoBarrier, 4);
        Assert.DoesNotContain(project.ValidationWarnings, warning => warning.Contains("yakınsama", StringComparison.Ordinal));
    }

    [Fact]
    public void FullCalculationRefinesASupportedTwentyKilometreLine()
    {
        var project = Project(Line(-10_000, 10_000, -20));
        var engine = new NoiseBarrierEngine(project, []);
        var receiver = Assert.Single(project.Receivers);
        engine.RunSimulation();
        double baseline = receiver.TotalDbANoBarrier;
        var convergence = engine.RunConvergedSimulation();

        Assert.Equal(NoiseBarrierLineConvergenceStatus.Converged, convergence.Status);
        Assert.Equal(1, convergence.MaximumSegmentLength);
        Assert.InRange(convergence.MaximumChangeDb!.Value, 0, .2);
        Assert.True(receiver.HasResult);
        Assert.NotEqual(baseline, receiver.TotalDbANoBarrier);
        Assert.DoesNotContain(project.ValidationWarnings, warning => warning.Contains("hesap aralığı dışında", StringComparison.Ordinal));
    }

    [Fact]
    public void SameSegmentCountDoesNotGiveFalseConvergenceAndAvailabilityChangeIsReported()
    {
        var project = Project(Line(-.45, .45, -.05));
        var engine = new NoiseBarrierEngine(project, []);
        var receiver = Assert.Single(project.Receivers);
        engine.RunSimulation();
        Assert.False(receiver.HasResult);

        // A 0.9 m near-field line still uses one cell at the 1 m step. The 0.5 m pass is then tested.
        var outcome = engine.RunConvergedSimulation();
        Assert.Equal(.5, outcome.MaximumSegmentLength);
        Assert.Equal(NoiseBarrierLineConvergenceStatus.NoComparableResults, outcome.Status);
        Assert.False(outcome.AvailabilityChanged);

        project.Sources[0] = Line(-.9, .9, -.05);
        outcome = engine.RunConvergedSimulation();
        Assert.Equal(.5, outcome.MaximumSegmentLength);
        Assert.Equal(NoiseBarrierLineConvergenceStatus.ResolutionLimit, outcome.Status);
        Assert.True(outcome.AvailabilityChanged);
        Assert.True(receiver.HasResult);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("hesaplanabilirliği değişti", StringComparison.Ordinal));
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("adım sınırında", StringComparison.Ordinal));
    }

    [Fact]
    public void WorkLimitKeepsTheCompletedBaselineAndReportsTheReason()
    {
        var project = Project(Line(-10_000, 10_000, -20));
        project.Receivers = Enumerable.Range(1, 76).Select(id => new ReceiverPoint { Id = id, Z = 2 }).ToList();
        var outcome = new NoiseBarrierEngine(project, []).RunConvergedSimulation();

        Assert.Equal(NoiseBarrierLineConvergenceStatus.WorkLimit, outcome.Status);
        Assert.Equal(2, outcome.MaximumSegmentLength);
        Assert.Null(outcome.MaximumChangeDb);
        Assert.All(project.Receivers, receiver => Assert.True(receiver.HasResult));
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("ek hesap iş sınırı", StringComparison.Ordinal));
    }

    [Fact]
    public void FullCalculationHonoursCancellationBeforeWork()
    {
        var project = Project(Line(-10_000, 10_000, -20));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var engine = new NoiseBarrierEngine(project, []);

        Assert.Throws<OperationCanceledException>(() => engine.RunConvergedSimulation(cancelled.Token));
    }

    private static NoiseSource Line(double start, double end, double y) => new()
    {
        Type = SourceType.Line, X = start, XEnd = end, Y = y, YEnd = y, Z = 2,
        OverallLw = 100, Lw = new() { [1000] = 100 }
    };

    private static NoiseBarrierProject Project(NoiseSource source) => new()
    {
        Sources = [source], Receivers = [new ReceiverPoint { Id = 1, Z = 2 }], Barriers = [],
        EnableFacadeReflections = false, GroundAbsorption = 0
    };
}
