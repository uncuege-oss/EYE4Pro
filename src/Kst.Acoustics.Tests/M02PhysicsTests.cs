using System.Numerics;
using Kst.Acoustics.Core.PanelDesign;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M02PhysicsTests
{
    private static PerforatedLayer Plate(double thickness = 0.002, double diameter = 0.001, double ratio = 0.02) =>
        new() { Thickness = thickness, HoleDiameter = diameter, OpenAreaRatio = ratio };

    [Theory]
    [InlineData(200)]
    [InlineData(1000)]
    [InlineData(30000)]
    public void ReplicatingARegularArrayPreservesItsImpedanceAndResonance(int count)
    {
        var uniform = Plate();
        var custom = Plate();
        var raw = Enumerable.Repeat(new PerforationOpening(0.02 / count, 0.001, 1, 1, "circle"), count).ToArray();
        custom.CustomOpenings = raw;
        raw[0] = new(0.8, 0.1, 0.4, 3, "slot");
        var copy = (PerforatedLayer)custom.Snapshot();
        custom.CustomOpenings = null;
        Assert.Equal(count, copy.CustomOpenings!.Count);
        var expected = uniform.GetTransferMatrix(500).T12;
        var actual = copy.GetTransferMatrix(500).T12;
        Assert.Equal(expected.Real, actual.Real, 7);
        Assert.Equal(expected.Imaginary, actual.Imaginary, 7);
        Assert.Equal(uniform.EstimateHelmholtzResonance(.05), copy.EstimateHelmholtzResonance(.05), 7);
    }

    [Theory]
    [InlineData(HolePattern.Square)]
    [InlineData(HolePattern.Staggered)]
    public void VerySmallFractionsRoundTripToThePhysicalSpacing(HolePattern pattern)
    {
        var ratio = PerforatedLayer.CalculateOpenAreaRatio(.0001, .1, pattern);
        Assert.InRange(ratio, 0.00000078, 0.00000092);
        Assert.Equal(.1, PerforatedLayer.CalculateSpacingForOpenAreaRatio(.0001, ratio, pattern), 12);
    }

    [Theory]
    [InlineData(PorousModel.Miki, 500, .4839214)]
    [InlineData(PorousModel.Miki, 1000, .8827626)]
    [InlineData(PorousModel.DelanyBazley, 500, .5063889)]
    [InlineData(PorousModel.DelanyBazley, 1000, .8903033)]
    public void PorousBackedSlabMatchesOriginalEquations(PorousModel model, double hz, double expected)
    {
        var p = new PorousLayer { Thickness = .05, FlowResistivity = 10000, Model = model };
        Assert.Equal(expected, TmmCalculator.CalculateNormalAbsorption([p], hz), 6);
    }

    [Fact]
    public void ThickLossyStackRetainsTheSemiInfiniteImpedance()
    {
        var p = new PorousLayer { Thickness = .5, FlowResistivity = 100000 };
        var layers = Enumerable.Repeat<AcousticLayer>(p, 32).ToArray();
        var actual = TmmCalculator.CalculateNormalAbsorption(layers, 8000);
        Assert.Equal(.9310681, actual, 6);
        Assert.Equal(TmmCalculator.CalculateNormalAbsorption([p], 8000), actual, 12);
    }

    [Fact]
    public void SingleNeckEstimateRequiresTheBackingCavityInOrder()
    {
        var panel = Plate(.012, .006, .05);
        var first = new AirLayer { Thickness = .1 };
        Assert.Equal(panel.EstimateHelmholtzResonance(.2), TmmCalculator.EstimateResonance([panel, first, first])!.Value, 9);
        Assert.Null(TmmCalculator.EstimateResonance([first, panel]));
        Assert.Null(TmmCalculator.EstimateResonance([panel, first, panel]));
    }

    [Fact]
    public void DiffuseFieldModelsReproduceTheCavityLimits()
    {
        var fabric = new FabricLayer { SpecificFlowResistance = TmmCalculator.Z0 };
        var layers = new AcousticLayer[] { fabric, new AirLayer { Thickness = .343 } };
        Assert.InRange(TmmCalculator.CalculateRandomIncidenceAbsorption(layers, 500), 0, 1e-8);
        Assert.InRange(TmmCalculator.CalculateRandomIncidenceAbsorption(layers, 500, DiffuseFieldModel.ExtendedReaction), .5656, .5661);
        var response = TmmCalculator.CalculateDesign(layers);
        Assert.InRange(response.DiffuseOctaveBands[500], .550, .555);
        Assert.InRange(response.DiffuseThirdOctaveBands[500], .187, .194);
        Assert.Equal(12 - 16 * Math.Log(2),
            TmmCalculator.CalculateRandomIncidenceAbsorptionFromSurfaceImpedance(new Complex(TmmCalculator.Z0, 0)), 4);
    }

    [Theory]
    [InlineData(FabricMounting.Fixed, .9891026)]
    [InlineData(FabricMounting.FreelySuspended, .9837102)]
    public void FabricImpedanceReflectsItsMounting(FabricMounting mounting, double expected)
    {
        var cloth = new FabricLayer { SpecificFlowResistance = 500, SurfaceDensity = .06, Mounting = mounting };
        Assert.Equal(expected, TmmCalculator.CalculateNormalAbsorption([cloth, new AirLayer { Thickness = .02 }], 4000), 6);
    }

    [Theory]
    [InlineData(.005, .01, 875.37, .64)]
    [InlineData(.012, .05, 2590.82, .52)]
    public void ChartRetainsNarrowPeaks(double thickness, double ratio, double hz, double minimumPeak)
    {
        var layers = new AcousticLayer[] { Plate(thickness, .006, ratio), new AirLayer { Thickness = .2 } };
        var design = TmmCalculator.CalculateDesign(layers);
        Assert.Contains(design.Curve, p => Math.Abs(p.Frequency - hz) < .5 && p.Normal > minimumPeak);
        Assert.Equal(63, design.Curve[0].Frequency);
        Assert.Equal(8000, design.Curve[^1].Frequency);
        Assert.All(design.Curve, p => { Assert.InRange(p.Normal, 0, 1); Assert.InRange(p.Diffuse, 0, 1); });
    }

    [Fact]
    public void RatingRequiresEveryBandAndRetainsThresholdIndicator()
    {
        int[] hz = [200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000];
        double[] practical = [.25, .70, .45, .45, .35];
        var data = hz.Select((f, i) => (f, value: practical[i / 3])).ToDictionary(p => p.f, p => p.value);
        Assert.Equal(new TmmCalculator.AlphaWResult(.45, "M"), TmmCalculator.CalculateAlphaWResultFromThirdOctaves(data));
        data.Remove(630);
        Assert.Contains("630", Assert.Throws<ArgumentException>(() => TmmCalculator.CalculateAlphaWResultFromThirdOctaves(data)).Message);
    }

    [Fact]
    public void CancellationPrecedesTheSpectrumSweep()
    {
        Assert.Throws<OperationCanceledException>(() => TmmCalculator.CalculateDesign([Plate()], cancellationToken: new CancellationToken(true)));
    }

    [Fact]
    public async Task ConcurrentCalculationsKeepTheirInputsWhenOneIsCancelled()
    {
        using var entered = new CountdownEvent(2);
        using var release = new ManualResetEventSlim();
        using var stop = new CancellationTokenSource();
        var air = new AirLayer { Thickness = .343 };
        var fabric = new FabricLayer { SpecificFlowResistance = TmmCalculator.Z0 };
        AcousticLayer[] layers = [new GatedSheet(entered, release), fabric, air];
        var kept = Task.Run(() => TmmCalculator.CalculateDesign(layers));
        var cancelled = Task.Run(() => TmmCalculator.CalculateDesign(layers, cancellationToken: stop.Token));
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
            air.Thickness = .02;
            fabric.SpecificFlowResistance = 12;
            stop.Cancel();
        }
        finally { release.Set(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled);
        var result = await kept;
        Assert.InRange(result.DiffuseOctaveBands[500], .550, .555);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<int, double>)result.DiffuseOctaveBands)[500] = 0.1);
        Assert.Throws<NotSupportedException>(() => ((IList<PanelAbsorptionPoint>)result.Curve).Clear());
    }

    private sealed class GatedSheet(CountdownEvent entered, ManualResetEventSlim release) : AcousticLayer
    {
        private bool _started;
        public override TransferMatrix GetTransferMatrix(double frequency)
        {
            if (!_started)
            {
                _started = true;
                entered.Signal();
                if (!release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
            }
            return new(1, 0, 0, 1);
        }
    }
}
