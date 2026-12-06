using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03WallCalculationTests
{
    [Theory]
    [InlineData(CalculationMethod.Empirical)]
    [InlineData(CalculationMethod.TMM)]
    [InlineData(CalculationMethod.Hybrid)]
    public void AirOnlyAndMissingSolidDensityCannotProduceRating(CalculationMethod method)
    {
        var airOnly = SoundInsulationCalculator.Calculate(Wall([Air(.05)], method));
        Assert.Empty(airOnly.TransmissionLossValues);
        Assert.Null(airOnly.RwRating);
        Assert.Equal(0, airOnly.ReliabilityScore);
        Assert.Contains(airOnly.Warnings, warning => warning.Contains("masif", StringComparison.Ordinal));

        var missingDensity = SoundInsulationCalculator.Calculate(Wall([new(new SoundInsulationMaterial(), .05)], method));
        Assert.Empty(missingDensity.TransmissionLossValues);
        Assert.Null(missingDensity.RwRating);
        Assert.Equal(0, missingDensity.ReliabilityScore);
    }

    [Theory]
    [InlineData(CalculationMethod.Empirical)]
    [InlineData(CalculationMethod.TMM)]
    [InlineData(CalculationMethod.Hybrid)]
    public void SplitCavityAndExteriorAirPreserveInteriorResonance(CalculationMethod method)
    {
        var plate = Gypsum();
        var reference = SoundInsulationCalculator.Calculate(Wall([plate, Air(.1), plate], method));
        var divided = SoundInsulationCalculator.Calculate(Wall([plate, Air(.05), Air(.05), plate], method));
        var exterior = SoundInsulationCalculator.Calculate(Wall([Air(.02), plate, Air(.1), plate], method));
        Assert.Equal(84.9, reference.MassAirMassResonance, 0.3);
        Assert.Equal(reference.MassAirMassResonance, divided.MassAirMassResonance, 8);
        Assert.Equal(reference.MassAirMassResonance, exterior.MassAirMassResonance, 8);
        foreach (var (f, loss) in reference.TransmissionLossValues)
        {
            Assert.Equal(loss, divided.TransmissionLossValues[f], 5);
            Assert.Equal(loss, exterior.TransmissionLossValues[f], 5);
        }
    }

    [Fact]
    public void PartialFillPreservesReciprocityAndUsesFilledThickness()
    {
        var plate = Gypsum();
        var empty = SoundInsulationCalculator.Calculate(Wall([plate, Air(.1), plate]));
        var partiallyFilled = SoundInsulationCalculator.Calculate(Wall([plate, Air(.05), Wool(.05), plate]));
        var reversed = SoundInsulationCalculator.Calculate(Wall([plate, Wool(.05), Air(.05), plate]));
        var filled = SoundInsulationCalculator.Calculate(Wall([plate, Wool(.1), plate]));
        Assert.Equal(partiallyFilled.TransmissionLossValues, reversed.TransmissionLossValues);
        Assert.True(empty.TransmissionLossValues[100] < partiallyFilled.TransmissionLossValues[100]);
        Assert.True(partiallyFilled.TransmissionLossValues[100] < filled.TransmissionLossValues[100]);
    }

    [Fact]
    public void BridgeDensityUsesPhysicalDirectionAndDisclosesHybridBandScope()
    {
        var wall = Wall([Gypsum(), Wool(.07), Gypsum()]) with { ConnectionType = "Direct" };
        double At(double spacing) => SoundInsulationCalculator.Calculate(wall with { StudSpacing = spacing }).TransmissionLossValues[1000];
        Assert.True(At(.2) < At(.6) && At(.6) < At(1.2));

        var tmm = SoundInsulationCalculator.Calculate(wall with { StudSpacing = .6, Method = CalculationMethod.TMM });
        Assert.Contains(tmm.Warnings, warning => warning.Contains("köprü iletimini hesaplamaz", StringComparison.Ordinal));
        var hybrid = SoundInsulationCalculator.Calculate(wall with { StudSpacing = .6, Method = CalculationMethod.Hybrid });
        Assert.Contains(hybrid.Warnings, warning => warning.Contains("300–700", StringComparison.Ordinal));
        Assert.Equal(tmm.TransmissionLossValues[125], hybrid.TransmissionLossValues[125], 8);
    }

    [Fact]
    public void TinyDirectBridgeCannotEmitNegativeLossOrPretendToRate()
    {
        var wall = Wall([Gypsum(.001), Air(.05), Gypsum(.001)]) with { ConnectionType = "Direct", StudSpacing = .6 };
        var result = SoundInsulationCalculator.Calculate(wall);
        Assert.DoesNotContain(50, result.TransmissionLossValues.Keys);
        Assert.All(result.TransmissionLossValues.Values, loss => Assert.True(double.IsFinite(loss) && loss >= 0));
        Assert.Contains(result.Warnings, warning => warning.Contains("pasiflik", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(CalculationMethod.Empirical)]
    [InlineData(CalculationMethod.TMM)]
    [InlineData(CalculationMethod.Hybrid)]
    public void ThreeLeafSystemReportsBothCavityModes(CalculationMethod method)
    {
        var plate = Gypsum();
        var equal = SoundInsulationCalculator.Calculate(Wall([plate, Air(.075), plate, Air(.075), plate], method));
        var unequal = SoundInsulationCalculator.Calculate(Wall([plate, Air(.025), plate, Air(.125), plate], method));
        Assert.Equal(2, equal.ResonanceFrequencies.Count);
        Assert.Equal(2, unequal.ResonanceFrequencies.Count);
        Assert.Equal(Math.Sqrt(3), equal.ResonanceFrequencies[1] / equal.ResonanceFrequencies[0], 8);
        Assert.NotEqual(equal.ResonanceFrequencies[0], unequal.ResonanceFrequencies[0]);
        Assert.NotEqual(equal.TransmissionLossValues[125], unequal.TransmissionLossValues[125]);
        Assert.Equal(3, equal.CriticalFrequencies!.Count);
    }

    [Fact]
    public void InvalidCompositeDoesNotSignalInfiniteInsulationAndSharesUseEnergy()
    {
        var wall = Wall([Gypsum()]);
        var invalid = SoundInsulationCalculator.CalculateComposite([new(wall, 1), new(Wall([]), 9)]);
        Assert.False(invalid.RwRating.IsValid);
        Assert.Empty(invalid.TransmissionLossValues);
        Assert.NotEmpty(invalid.Warnings);
        var negative = SoundInsulationCalculator.CalculateComposite([new(wall, 10), new(wall, -1)]);
        Assert.False(negative.RwRating.IsValid);
        Assert.Empty(negative.TransmissionLossValues);

        var composite = SoundInsulationCalculator.CalculateComposite([new(wall, 10), new(wall, 1)],
            [new Dictionary<int, double> { [500] = 60 }, new Dictionary<int, double> { [500] = 30 }]);
        Assert.Single(composite.TransmissionLossValues);
        Assert.Equal(-10 * Math.Log10((10e-6 + .001) / 11), composite.TransmissionLossValues[500], 10);
        Assert.Equal(.001 / .00101, composite.ContributionShares[500][1], 10);
    }

    [Fact]
    public void PreviewHasNoRatingAndCalculationSnapshotsMaterials()
    {
        var gypsum = Gypsum();
        var preview = SoundInsulationCalculator.Calculate(Wall([gypsum]), preview: true);
        Assert.True(preview.IsPreview);
        Assert.Null(preview.RwRating);
        Assert.NotEmpty(preview.TransmissionLossValues);

        var result = SoundInsulationCalculator.Calculate(Wall([gypsum]));
        double mass = result.Assembly.TotalSurfaceMass;
        gypsum.Material.Density /= 2;
        Assert.Equal(mass, result.Assembly.TotalSurfaceMass);
    }

    private static WallAssembly Wall(IReadOnlyList<SoundInsulationLayer> layers,
        CalculationMethod method = CalculationMethod.Empirical) => new("test", "Deney", layers, Method: method);

    private static SoundInsulationLayer Gypsum(double d = .0125) =>
        new(new SoundInsulationMaterial("g", "Alçı", "Levha", density: 800, youngModulus: 2.5e9, lossFactor: .02), d);

    private static SoundInsulationLayer Air(double d) =>
        new(new SoundInsulationMaterial("a", "Hava", "Boşluk"), d, IsAirGap: true);

    private static SoundInsulationLayer Wool(double d) =>
        new(new SoundInsulationMaterial("w", "Yün", "Dolgu", density: 40, flowResistivity: 10000)
            { Porosity = .95, Tortuosity = 1.1 }, d, IsAirGap: true, HasPorousFill: true);
}
