using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03TransferMatrixTests
{
    [Fact]
    public void HomogeneousLayerCanBeRepresentedBySeveralRows()
    {
        var glass = Find("GLASS_FLOAT");
        var sameGlass = Find("GLASS_FLOAT");
        var whole = TransferMatrixCalculator.Calculate(Wall(new SoundInsulationLayer(glass, 0.008)), [500, 2000, 5000]);
        var divided = TransferMatrixCalculator.Calculate(Wall(new(glass, 0.004), new(sameGlass, 0.004)), [500, 2000, 5000]);

        foreach (var frequency in whole.Keys)
            Assert.Equal(whole[frequency], divided[frequency], precision: 8);
    }

    [Fact]
    public void BondedDissimilarSolidsAreReciprocal()
    {
        var glass = new SoundInsulationLayer(Find("GLASS_FLOAT"), 0.008);
        var concrete = new SoundInsulationLayer(Find("CONC_NORMAL"), 0.025);
        var original = TransferMatrixCalculator.Calculate(Wall(glass, concrete), [500, 2000, 3150]);
        var reverse = TransferMatrixCalculator.Calculate(Wall(concrete, glass), [500, 2000, 3150]);

        foreach (var (frequency, loss) in original)
        {
            Assert.True(double.IsFinite(loss));
            Assert.InRange(reverse[frequency], loss - 0.05, loss + 0.05);
        }
    }

    [Fact]
    public void NarrowAngularPeakIsCapturedInDoubleGlazing()
    {
        var sample = SoundInsulationLibrary.GetSampleAssemblies().Single(w => w.Name.Contains("IGU"));
        var centers = TransferMatrixCalculator.Calculate(sample, [5000]);
        Assert.InRange(centers[5000], 29, 33);
    }

    [Fact]
    public void FullBandAveragesPowerAcrossFrequencies()
    {
        var glass = new SoundInsulationLayer(Find("GLASS_FLOAT"), 0.008);
        var gap = new SoundInsulationLayer(Find("AIR"), 0.1, IsAirGap: true);
        var wall = Wall(glass, gap, glass);

        const int center = 3150;
        double ratio = Math.Pow(2, 1.0 / 6.0);
        double lower = center / ratio;
        double upper = center * ratio;
        var frequencies = Enumerable.Range(0, 41)
            .Select(i => (int)Math.Round(lower + (i + 0.5) * (upper - lower) / 41));
        var points = TransferMatrixCalculator.Calculate(wall, frequencies);
        double expected = -10 * Math.Log10(points.Values.Average(loss => Math.Pow(10, -loss / 10)));
        var exact = TransferMatrixCalculator.Calculate(wall);

        Assert.InRange(exact[center], expected - 0.75, expected + 0.75);
    }

    [Fact]
    public void ThermalLengthChangesResultWhenResistivityIsEstimated()
    {
        var gypsum = new SoundInsulationLayer(Find("GYP_STD"), 0.0125);
        var wool = new SoundInsulationMaterial { Density = 40, Porosity = 0.95, ThermalLengthUm = 20 };
        var woolWithLongerPores = new SoundInsulationMaterial { Density = 40, Porosity = 0.95, ThermalLengthUm = 2000 };
        var shortPores = new SoundInsulationLayer(wool, 0.07, IsAirGap: true, HasPorousFill: true);
        var longPores = shortPores with { Material = woolWithLongerPores };
        var frequencies = new[] { 125, 315, 500, 1000 };
        var first = TransferMatrixCalculator.Calculate(Wall(gypsum, shortPores, gypsum), frequencies);
        var second = TransferMatrixCalculator.Calculate(Wall(gypsum, longPores, gypsum), frequencies);

        Assert.Contains(frequencies, f => Math.Abs(first[f] - second[f]) > 0.5);
    }

    [Fact]
    public void HighlyAttenuatingStackDoesNotOverflowOrCreateANonfiniteBand()
    {
        var wool = new SoundInsulationMaterial { Density = 40, FlowResistivity = 100_000, Porosity = 0.95 };
        var slab = new SoundInsulationLayer(wool, 2, IsAirGap: true, HasPorousFill: true);
        var layers = Enumerable.Range(0, 16)
            .SelectMany(_ => new[] { slab, new SoundInsulationLayer(Find("AIR"), 0.02, IsAirGap: true) })
            .ToArray();
        var curve = TransferMatrixCalculator.Calculate(Wall(layers), [80, 500, 4000]);

        Assert.All(curve.Values, loss => Assert.InRange(loss, 100, 120));
    }

    [Fact]
    public void CanceledCalculationCannotPublishBands()
    {
        var wall = Wall(new SoundInsulationLayer(Find("GLASS_FLOAT"), 0.008));
        Assert.Throws<OperationCanceledException>(() => TransferMatrixCalculator.Calculate(
            wall, preview: false, cancellationToken: new CancellationToken(canceled: true)));
    }

    private static SoundInsulationMaterial Find(string id) =>
        SoundInsulationLibrary.GetBuiltInMaterials().Single(m => m.Id == id);

    private static WallAssembly Wall(params SoundInsulationLayer[] layers) => new("probe", "Deneme", layers);
}
