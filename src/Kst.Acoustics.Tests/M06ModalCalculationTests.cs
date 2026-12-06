using Kst.Acoustics.Core.RoomModes;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M06ModalCalculationTests
{
    [Theory]
    [InlineData(1.5, 1.5, false)]
    [InlineData(1.7, 2.1, true)]
    [InlineData(1.26, 1.59, true)]
    [InlineData(1.6, 2.5, false)]
    public void BoltContourMatchesPublishedCoordinates(double width, double length, bool inside)
    {
        var result = RoomModeCalculator.Calculate(new() { LengthX = 3 * length, LengthY = 3 * width, LengthZ = 3 });
        Assert.True(result.IsValid);
        Assert.Equal(inside, result.IsInBoltRegion);
        if (length == width) Assert.Contains("11 tanesinde", result.RatioAnalysis);
    }

    [Fact]
    public void DigitizedBoundaryIsLabelledAsAnEstimate()
    {
        var result = RoomModeCalculator.Calculate(new() { LengthX = 2.56, LengthY = 1.51, LengthZ = 1 });
        Assert.Contains("sınır bandında", result.RatioAnalysis);
    }

    [Fact]
    public void FrequencyLimitAndClosePairsUseFullPrecision()
    {
        var edge = RoomModeCalculator.Calculate(new() { LengthX = 1.11, LengthY = 1, LengthZ = 1, MaxFrequency = 773 });
        Assert.Equal(343.21462268256795, edge.SpeedOfSound, 10);
        Assert.DoesNotContain(edge.Modes, m => m.Nx == 5 && m.Ny == 0 && m.Nz == 0);
        var close = RoomModeCalculator.Calculate(new() { LengthX = 5.01, LengthY = 4.99, LengthZ = 3.15, MaxFrequency = 160 });
        var earlier = close.Modes.Single(m => (m.Nx, m.Ny, m.Nz) == (3, 1, 2));
        var later = close.Modes.Single(m => (m.Nx, m.Ny, m.Nz) == (2, 4, 0));
        Assert.Equal(153.66752046, earlier.Frequency, 7);
        Assert.Equal(153.67524467, later.Frequency, 7);
        Assert.True(close.Modes.IndexOf(earlier) < close.Modes.IndexOf(later));
        Assert.False(RoomModeCalculator.AreCoincident(earlier.Frequency, later.Frequency));
    }

    [Fact]
    public void BoundedSearchMatchesAnIndependentRectangularEnumeration()
    {
        var random = new Random(505);
        for (int k = 0; k < 20; k++)
        {
            var input = new RoomModeInput
            {
                LengthX = 2 + 8 * random.NextDouble(), LengthY = 2 + 7 * random.NextDouble(), LengthZ = 2 + 3 * random.NextDouble(),
                Temperature = 25 * random.NextDouble(), MaxFrequency = 50 + 300 * random.NextDouble()
            };
            double c = 331.3 * Math.Sqrt(1 + input.Temperature / 273.15);
            var expected = new Dictionary<(int, int, int), double>();
            for (int x = 0; x <= 2 * input.MaxFrequency * input.LengthX / c; x++)
                for (int y = 0; y <= 2 * input.MaxFrequency * input.LengthY / c; y++)
                    for (int z = 0; z <= 2 * input.MaxFrequency * input.LengthZ / c; z++)
                    {
                        if (x + y + z == 0) continue;
                        double f = c / 2 * double.Hypot(double.Hypot(x / input.LengthX, y / input.LengthY), z / input.LengthZ);
                        if (f <= input.MaxFrequency) expected.Add((x, y, z), f);
                    }
            var modes = RoomModeCalculator.Calculate(input).Modes;
            Assert.Equal(expected.Count, modes.Count);
            double previous = 0;
            foreach (var mode in modes)
            {
                Assert.InRange(Math.Abs(expected[(mode.Nx, mode.Ny, mode.Nz)] - mode.Frequency), 0, 1e-10);
                Assert.True(mode.Frequency >= previous);
                previous = mode.Frequency;
            }
        }
    }

    [Fact]
    public void BoundaryModeIncludedAndOnlyTheOutOfBandModeExcluded()
    {
        var input = new RoomModeInput { LengthX = 4, LengthY = 4, LengthZ = 4, MaxFrequency = 100 };
        var original = RoomModeCalculator.Calculate(input);
        var cutoff = original.Modes.Single(m => m.Nx == 1 && m.Ny == 1 && m.Nz == 0).Frequency;
        input.MaxFrequency = cutoff;
        var at = RoomModeCalculator.Calculate(input);
        Assert.Equal(6, at.Modes.Count);
        input.MaxFrequency = Math.BitDecrement(cutoff);
        Assert.Equal(3, RoomModeCalculator.Calculate(input).Modes.Count);
    }

    [Fact]
    public void RtUpdateReusesModesAndChecksGeometry()
    {
        var input = new RoomModeInput { RT60 = 0.6 };
        var first = RoomModeCalculator.Calculate(input);
        input.RT60 = 0.0049;
        var revised = RoomModeCalculator.UpdateReverberation(input, first);
        Assert.Same(first.Modes, revised.Modes);
        Assert.Equal(0.0049, revised.EffectiveRT60);
        Assert.Equal(2000 * Math.Sqrt(0.0049 / 60), revised.SchroederFrequency!.Value, 10);
        Assert.Equal(0.6, first.EffectiveRT60);
        input.LengthX = 3.5;
        Assert.NotSame(first.Modes, RoomModeCalculator.UpdateReverberation(input, first).Modes);
        input.RT60 = double.NaN;
        Assert.False(RoomModeCalculator.UpdateReverberation(input, first).IsValid);
    }

    [Fact]
    public void RtEstimateIsContinuousAcrossLegacyVolumeBoundary()
    {
        var input = new RoomModeInput { LengthX = 4.99, LengthY = 4, LengthZ = 2 };
        var first = RoomModeCalculator.Calculate(input);
        input.LengthX = 5;
        var next = RoomModeCalculator.Calculate(input);
        Assert.True(next.IsRT60Estimated);
        Assert.InRange(Math.Abs(first.SchroederFrequency!.Value - next.SchroederFrequency!.Value), 0, .2);
        Assert.Contains(next.Warnings, w => w.Contains("±%20"));
    }

    [Fact]
    public void ExtremesInDecayFormulaStayFiniteOrAreRejected()
    {
        var input = new RoomModeInput { LengthX = 0.1, LengthY = 0.1, LengthZ = 0.1, RT60 = double.MaxValue };
        var value = RoomModeCalculator.Calculate(input);
        Assert.True(value.IsValid);
        Assert.True(double.IsFinite(value.SchroederFrequency!.Value));
        input.LengthX = input.LengthY = input.LengthZ = 1e-104;
        value = RoomModeCalculator.Calculate(input);
        Assert.False(value.IsValid);
        Assert.Null(value.SchroederFrequency);
        Assert.NotEmpty(value.Warnings);
    }

    [Fact]
    public void HugeRequestsAreGuardedAndPrecancelledCalculationsThrow()
    {
        Assert.False(RoomModeCalculator.Calculate(new() { LengthX = 500, LengthY = 500, LengthZ = 500 }).IsValid);
        Assert.Throws<OperationCanceledException>(() => RoomModeCalculator.Calculate(new(), new CancellationToken(true)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RoomModeCalculator.DetermineModeType(0, 0, 0));
    }

    [Fact]
    public void HighOrderPressureSamplesContainNodesAndBothPhasesWithoutDuplicateEdges()
    {
        var room = new RoomModeInput { LengthX = 15 };
        var mode = new RoomMode(457.6, 40, 0, 0, RoomModeType.Axial);
        var points = PressureFieldSampler.SampleSurface(mode, room, out bool limited);
        Assert.False(limited);
        Assert.Equal(7202, points.Count);
        Assert.Equal(points.Count, points.DistinctBy(p => (p.X, p.Y, p.Z)).Count());
        Assert.Contains(points, p => p.X == .1875 && p.Pressure == 0);
        Assert.Contains(points, p => p.X == .375 && p.Pressure == -1);
        Assert.Contains(points, p => p.Pressure == 1);
    }

    [Fact]
    public void OversizedSurfaceCanBeInspectedOnAFeasibleSlice()
    {
        var mode = new RoomMode(100, 500, 0, 0, RoomModeType.Axial);
        var room = new RoomModeInput();
        Assert.Empty(PressureFieldSampler.SampleSurface(mode, room, out bool limited));
        Assert.True(limited);
        var slice = PressureFieldSampler.SampleSlice(mode, room, RoomAxis.X, 0.001, out bool sliceLimited);
        Assert.False(sliceLimited);
        Assert.Equal(441, slice.Count);
        Assert.All(slice, p => { Assert.Equal(.005, p.X); Assert.Equal(0, p.Pressure); });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(65)]
    public void InvalidPressureResolutionIsRejected(int resolution)
    {
        var mode = new RoomMode(50, 1, 0, 0, RoomModeType.Axial);
        Assert.Throws<ArgumentOutOfRangeException>(() => PressureFieldSampler.SampleSurface(mode, new(), resolution));
    }
}
