using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M03PhysicalAuditTests
{
    private static SoundInsulationMaterial Material(string id) =>
        SoundInsulationLibrary.GetBuiltInMaterials().Single(m => m.Id == id);
    private static SoundInsulationLayer Glass(double mm) => new(Material("GLASS_FLOAT"), mm / 1000);
    private static SoundInsulationLayer Air(double mm) => new(Material("AIR"), mm / 1000, true);
    private static WallAssembly Wall(params SoundInsulationLayer[] layers) => new("audit", "Deney", layers);

    [Theory]
    [InlineData(CalculationMethod.Empirical)]
    [InlineData(CalculationMethod.Hybrid)]
    public void BondedLimitIsContinuousInBothDirections(CalculationMethod method)
    {
        var single = SoundInsulationCalculator.Calculate(Wall(Glass(8)) with { Method = method });
        foreach (double change in new[] { -1e-6, 0, 1e-6 })
        {
            var other = Glass(4);
            other.Material.Density *= 1 + change;
            var bonded = SoundInsulationCalculator.Calculate(Wall(Glass(4), other) with { Method = method });
            Assert.Equal(21, bonded.TransmissionLossValues.Count);
            Assert.InRange(Math.Abs(bonded.CriticalFrequencies!.Single().Value - single.CriticalFrequencies!.Single().Value), 0, .001);
            foreach (var (f, loss) in single.TransmissionLossValues)
                Assert.InRange(Math.Abs(bonded.TransmissionLossValues[f] - loss), 0, .002);
        }
    }

    [Fact]
    public void BondedBendingAccountsForDissimilarStiffnessAndIsReciprocal()
    {
        var layer1 = Glass(4);
        var layer2 = new SoundInsulationLayer(Material("STEEL"), .001);
        var a = SoundInsulationCalculator.Calculate(Wall(layer1, layer2));
        var b = SoundInsulationCalculator.Calculate(Wall(layer2, layer1));
        Assert.Equal(a.CriticalFrequencies!.Single().Value, b.CriticalFrequencies!.Single().Value, 8);
        Assert.NotEqual(layer1.Material.EstimateCriticalFrequency(.004), a.CriticalFrequencies!.Single().Value);
        foreach (var (f, loss) in a.TransmissionLossValues) Assert.Equal(loss, b.TransmissionLossValues[f], 8);
    }

    [Fact]
    public void ExactContiguousBandsAndFullEmpiricalIntegratePower()
    {
        var bands = SoundInsulationConstants.ThirdOctaveBands;
        for (int i = 1; i < bands.Count; i++)
            Assert.Equal(SoundInsulationConstants.ThirdOctaveEdges(bands[i-1]).Upper,
                SoundInsulationConstants.ThirdOctaveEdges(bands[i]).Lower);
        Assert.Equal(141.2537544622754, SoundInsulationConstants.ThirdOctaveEdges(125).Upper, 8);

        // For mass law tau is proportional to 1/f². Its uniform-frequency average equals tau at sqrt(f1*f2).
        var sheet = Glass(8);
        sheet.Material.YoungModulus = 0;
        var full = SoundInsulationCalculator.Calculate(Wall(sheet));
        var preview = SoundInsulationCalculator.Calculate(Wall(sheet), preview: true);
        double center = 1000 * Math.Pow(10, -.9);
        Assert.Equal(20 * Math.Log10(20 * center) - 47, full.TransmissionLossValues[125], 6);
        Assert.Equal(20 * Math.Log10(20 * 125) - 47, preview.TransmissionLossValues[125], 8);
    }

    [Fact]
    public void FullEmpiricalAveragesCoincidenceRegionRatherThanSamplingTheCenter()
    {
        const int nominal = 1600;
        var single = Wall(Glass(8));
        var full = SoundInsulationCalculator.Calculate(single);
        var point = SoundInsulationCalculator.Calculate(single, preview: true);
        var (lo, hi) = SoundInsulationConstants.ThirdOctaveEdges(nominal);
        double power = 0;
        const int intervals = 400;
        for (int i = 0; i < intervals; i++)
        {
            double f = lo + (hi - lo) * (i + .5) / intervals;
            // For the homogeneous plate both m*f and f/fc depend only on f*t.
            // Scaling thickness allows the point API to audit this integral without using its quadrature.
            var scaled = SoundInsulationCalculator.Calculate(Wall(Glass(8 * f / nominal)), preview: true);
            power += Math.Pow(10, -scaled.TransmissionLossValues[nominal] / 10);
        }
        Assert.InRange(Math.Abs(full.TransmissionLossValues[nominal] + 10 * Math.Log10(power / intervals)), 0, .003);
        Assert.True(Math.Abs(full.TransmissionLossValues[nominal] - point.TransmissionLossValues[nominal]) > .02);
    }

    [Fact]
    public void EmpiricalCapIsReportedPerBandAndCompositeModelAssumptionIsExplicit()
    {
        var concrete = new SoundInsulationLayer(Material("CONC_NORMAL"), .1);
        var capped = SoundInsulationCalculator.Calculate(Wall(concrete, Air(100), concrete));
        Assert.Contains(1000, capped.CappedBands);
        Assert.Equal(85, capped.TransmissionLossValues[1000]);
        Assert.Contains(capped.Warnings, w => w.Contains("sınırlandırılmış eğri"));
        var triple = SoundInsulationCalculator.Calculate(Wall(Glass(4), Air(40), Glass(6), Air(60), Glass(4)));
        Assert.Contains(triple.Warnings, w => w.Contains("İç yaprağın eğilme rijitliği"));
    }

    [Fact]
    public void UnsupportedBridgeSpacingIsReportedWithoutSilentlyChangingIt()
    {
        var panel = new SoundInsulationLayer(Material("GYP_STD"), .0125);
        var wall = Wall(panel, Air(100), panel) with { ConnectionType = "Direct" };
        foreach (double mm in new[] { 50, 100, 199, 1201 })
        {
            var unresolved = SoundInsulationCalculator.Calculate(wall with { StudSpacing = mm / 1000 });
            Assert.Empty(unresolved.TransmissionLossValues);
            Assert.Contains(unresolved.Warnings, w => w.Contains("200–1.200"));
        }
        foreach (double mm in new[] { 0, 200, 600, 1200 })
            Assert.NotEmpty(SoundInsulationCalculator.Calculate(wall with { StudSpacing = mm / 1000 }).TransmissionLossValues);
    }

    [Fact]
    public void JcaUsesTheFullAcceptedOpenPorosityRange()
    {
        double Calc(double porosity)
        {
            var wool = Material("SW_LIGHT");
            wool.Porosity = porosity;
            wool.ViscousLengthUm = 100;
            wool.ThermalLengthUm = 200;
            var sample = Wall(new SoundInsulationLayer(wool, .05, true, true)) with { Method = CalculationMethod.TMM };
            return SoundInsulationCalculator.Calculate(sample).TransmissionLossValues[500];
        }
        Assert.True(Calc(.001) > Calc(.005) + 2);
        Assert.True(Calc(.005) > Calc(.01) + 2);
    }

    [Fact]
    public void QualityCountsOneSourceOnceAndUsesItsReliability()
    {
        var glass = Glass(8);
        glass.Material.Source = "Tahmini";
        var single = SoundInsulationCalculator.Calculate(Wall(glass));
        var ten = SoundInsulationCalculator.Calculate(Wall(Enumerable.Repeat(glass with {Thickness = .0008}, 10).ToArray()));
        Assert.Equal(single.ReliabilityScore, ten.ReliabilityScore);
        Assert.Equal(single.QualityFactors, ten.QualityFactors);
        glass.Material.Reliability = "Düşük";
        var low = SoundInsulationCalculator.Calculate(Wall(glass));
        glass.Material.Reliability = "Yüksek";
        var high = SoundInsulationCalculator.Calculate(Wall(glass));
        Assert.True(low.ReliabilityScore < high.ReliabilityScore);
    }

    [Theory]
    [InlineData(6,31)]
    [InlineData(8,32)]
    [InlineData(10,33)]
    public void EndpointCalibrationPredictsHeldOutMonolithicThicknesses(double measuredMm, int publishedRw)
    {
        // Slightly off the nominal product row exercises the independent two-endpoint estimator.
        var estimate = SoundInsulationCalculator.Calculate(Wall(Glass(measuredMm + .00001))).GlazingReference!;
        Assert.Equal(publishedRw, estimate.Rw);
        Assert.Null(estimate.C);
        Assert.Empty(estimate.OctaveBands);
        var published = SoundInsulationCalculator.Calculate(Wall(Glass(measuredMm))).GlazingReference!;
        Assert.Equal(publishedRw, published.Rw);
        Assert.Equal(6, published.OctaveBands.Count);
    }

    [Fact]
    public void ScaledEightMillimeterCurveIsCheckedAgainstIndependentSpecimensWithoutExtrapolating()
    {
        // 10 mm: Pilkington USA100B, p.2 (separate specimen; excluded from calibration).
        // 1/4 inch: Riverbank RAL-TL85-169, NGA Glazing Manual (2022), table 24, p.90.
        int[] ten = [29,27,29,30,31,32,32,33,35,34,33,32,32,36,39,42,44];
        int[] riverbank = [23,25,25,24,28,26,29,31,33,34,34,35,34,30,27,32,37];
        foreach (var (thickness, specimen, maxRms) in new[] { (10d, ten, 1.2), (6.35d, riverbank, 2.7) })
        {
            var reference = SoundInsulationCalculator.Calculate(Wall(Glass(thickness))).GlazingReference!;
            var heldOut = SoundInsulationConstants.ThirdOctaveBands.SkipWhile(f => f < 100)
                .Zip(specimen, (f, value) => (f, value)).ToDictionary(p => p.f, p => p.value);
            var curve = reference.CalibratedThirdOctaveBands;
            Assert.InRange(curve.Count, 15, 16);
            double rms = Math.Sqrt(curve.Average(pair => Math.Pow(heldOut[pair.Key] - pair.Value, 2)));
            Assert.InRange(rms, 0, maxRms);
        }
        Assert.Empty(SoundInsulationCalculator.Calculate(Wall(Glass(12))).GlazingReference!.CalibratedThirdOctaveBands);
    }

    [Fact]
    public void GlazingValidityChecksTheSpectrumEvenWhenHybridRwMatches()
    {
        var igu = SoundInsulationCalculator.Calculate(Wall(Glass(4), Air(12), Glass(4)) with { Method = CalculationMethod.Hybrid });
        Assert.InRange(Math.Abs(igu.RwRating!.Rw - igu.GlazingReference!.Rw), 0, 1);
        Assert.True(igu.HasGlazingReferenceMismatch);
        Assert.Contains("Ürün oktavı", igu.GlazingValidity);
        var iso = SoundInsulationCalculator.Calculate(Wall(Glass(6), Air(16), Glass(6)));
        Assert.Equal((38.4,39.9), iso.GlazingReference!.ThirdOctaveRanges[1000]);
        Assert.Equal(16, iso.GlazingReference.ThirdOctaveRanges.Count);
        Assert.True(iso.HasGlazingReferenceMismatch);
        Assert.Contains("ISO referans numunesi", iso.GlazingValidity);
        Assert.Contains(iso.GlazingValidity, iso.Warnings);
        var other = SoundInsulationCalculator.Calculate(Wall(Glass(6), Air(12), Glass(6)));
        Assert.Empty(other.GlazingReference!.ThirdOctaveRanges);
    }

    [Fact]
    public void ProductReferenceDoesNotLeakToOtherGlassOrGeometryAndNeverOverridesTheModel()
    {
        var sample = Wall(Glass(4), Air(12), Glass(4));
        var actual = SoundInsulationCalculator.Calculate(sample);
        Assert.Equal(29, actual.GlazingReference!.Rw);
        Assert.NotEqual(actual.RwRating!.Rw, actual.GlazingReference.Rw);
        Assert.Equal(17, actual.GlazingReference.OctaveBands[250]);
        Assert.Null(SoundInsulationCalculator.Calculate(Wall(Glass(4), Air(18), Glass(4))).GlazingReference);
        var edited = Glass(4);
        edited.Material.YoungModulus *= .95;
        Assert.Null(SoundInsulationCalculator.Calculate(Wall(edited)).GlazingReference);
        var flat = SoundInsulationConstants.ThirdOctaveBands.ToDictionary(f => f, _ => 30d);
        Assert.All(GlazingReference.GetModelOctaveBands(flat).Values, d => Assert.Equal(30, d, 9));
        flat.Remove(160);
        Assert.DoesNotContain(125, GlazingReference.GetModelOctaveBands(flat).Keys);
    }
}
