using Kst.Acoustics.Core.RoomModes.Diffusers;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M06DiffuserTests
{
    private static DiffuserDesignInput Panel(double frequency = 500, double width = 150, double cap = 400) =>
        new() { TargetFrequencyHz = frequency, WellWidthMm = width, MaxDepthLimitMm = cap, SoundSpeed = 343.2 };

    [Fact]
    public void IntactOneAndTwoDimensionalPatternsGiveTheSameNominalBand()
    {
        var input = Panel();
        var qrd = QrdDiffuserCalculator.Calculate(input);
        var skyline = SkylineDiffuserCalculator.Calculate(input);
        Assert.Equal(new[] { 0, 1, 4, 2, 2, 4, 1 }, qrd.Wells.Select(well => well.Residue).ToArray());
        Assert.Equal(49, skyline.CellCount);
        Assert.Equal(196.1, qrd.MaxDepthMm, 6);
        Assert.Equal(294.2, skyline.MaxDepthMm, 6);
        foreach (var result in new DiffuserPanelResult[] { qrd, skyline })
        {
            Assert.Equal(DiffuserSuitability.Suitable, result.Suitability);
            Assert.True(result.HasEstimatedBand);
            Assert.Equal(500, result.LowerFrequencyHz, 6);
            Assert.Equal(1144, result.UpperFrequencyHz, 6);
            Assert.False(result.HasRoomContext);
        }
    }

    [Fact]
    public void CollapsedPatternRetainsBuildableGeometryButDoesNotAdvertiseTargetBand()
    {
        var input = Panel(250, 70, 40);
        var qrd = QrdDiffuserCalculator.Calculate(input);
        var skyline = SkylineDiffuserCalculator.Calculate(input);
        Assert.Equal(392.22857, qrd.RequiredMaxDepthMm, 4);
        Assert.Equal(588.34286, skyline.RequiredMaxDepthMm, 4);
        Assert.Equal(6, qrd.ClippedElementCount);
        Assert.Equal(48, skyline.ClippedElementCount);
        foreach (var result in new DiffuserPanelResult[] { qrd, skyline })
        {
            Assert.True(result.HasGeometry);
            Assert.False(result.HasEstimatedBand);
            Assert.Equal(DiffuserSuitability.NotRecommended, result.Suitability);
            Assert.Equal("—", result.WorkingBandText);
            Assert.Equal(40, result.MaxDepthMm, 6);
        }
    }

    [Fact]
    public void NarrowPeriodRaisesEstimatedLowerBoundAndMarksPhaseRealignment()
    {
        var result = QrdDiffuserCalculator.Calculate(Panel(width: 20));
        Assert.Equal(DiffuserSuitability.Conditional, result.Suitability);
        Assert.Equal(2451.42857, result.LowerFrequencyHz, 4);
        Assert.Equal(8580, result.UpperFrequencyHz, 6);
        Assert.Contains(result.Warnings, w => w.Contains("3500"));
    }

    [Fact]
    public void TargetBeyondCellWidthLimitHasNoUsableBand()
    {
        var input = Panel(4000, 300, 1000);
        foreach (var result in new DiffuserPanelResult[] { QrdDiffuserCalculator.Calculate(input), SkylineDiffuserCalculator.Calculate(input) })
        {
            Assert.False(result.HasEstimatedBand);
            Assert.Equal(572, result.UpperPlaneWaveLimitHz, 6);
            Assert.Equal(DiffuserSuitability.NotRecommended, result.Suitability);
        }
    }

    [Fact]
    public void AtLimitAndBetweenManufacturingStepsTheOutputRespectsTheCap()
    {
        var exact = Panel(cap: 196);
        exact.SoundSpeed = 343;
        var qrd = QrdDiffuserCalculator.Calculate(exact);
        Assert.False(qrd.IsClipped);
        Assert.Equal(196, qrd.MaxDepthMm, 6);
        Assert.DoesNotContain(qrd.Warnings, w => w.Contains("kırpıldı"));

        var fractional = Panel(250, 70, 100.06);
        var manufactured = SkylineDiffuserCalculator.Calculate(fractional);
        Assert.True(manufactured.IsClipped);
        Assert.Equal(100.0, manufactured.MaxDepthMm);
        Assert.All(manufactured.Cells, cell => Assert.True(cell.DepthMm <= fractional.MaxDepthLimitMm));
    }

    [Theory]
    [InlineData(double.NaN, 2000)]
    [InlineData(0, 1000)]
    [InlineData(700, -7)]
    [InlineData(700, 700)]
    [InlineData(1100, 1000)]
    public void InvalidRequestedBandIsRejectedBeforeGeneratingGeometry(double lower, double upper)
    {
        var input = Panel();
        input.LowerFrequencyHz = lower;
        input.UpperFrequencyHz = upper;
        foreach (var result in new DiffuserPanelResult[] { QrdDiffuserCalculator.Calculate(input), SkylineDiffuserCalculator.Calculate(input) })
        {
            Assert.False(result.HasGeometry);
            Assert.Equal("—", result.PanelSizeText);
            Assert.Equal("—", result.AverageDepthText);
            Assert.NotEmpty(result.Warnings);
        }
    }

    [Fact]
    public void UserRangeIntersectsPhysicallyEstimatedBand()
    {
        var input = Panel();
        input.LowerFrequencyHz = 45;
        input.UpperFrequencyHz = 900;
        var result = QrdDiffuserCalculator.Calculate(input);
        Assert.Equal(500, result.LowerFrequencyHz);
        Assert.Equal(900, result.UpperFrequencyHz);
        input.LowerFrequencyHz = 1300;
        input.UpperFrequencyHz = null;
        Assert.False(QrdDiffuserCalculator.Calculate(input).HasEstimatedBand);
    }

    [Fact]
    public void SameInputsHaveIndependentOneAndTwoDimensionalWarnings()
    {
        var input = Panel(500, 70, 220);
        var qrd = QrdDiffuserCalculator.Calculate(input);
        var skyline = SkylineDiffuserCalculator.Calculate(input);
        Assert.False(qrd.IsClipped);
        Assert.True(qrd.HasEstimatedBand);
        Assert.True(skyline.IsClipped);
        Assert.False(skyline.HasEstimatedBand);
        Assert.DoesNotContain(qrd.Warnings, w => w.Contains("kırpıldı"));
        Assert.Contains(skyline.Warnings, w => w.Contains("kırpıldı"));
    }

    [Fact]
    public void ThicknessDefinesClearWellsAndPhysicalPeriodOnlyForQrd()
    {
        var input = Panel();
        input.DividerThicknessMm = 4;
        var qrd = QrdDiffuserCalculator.Calculate(input);
        var skyline = SkylineDiffuserCalculator.Calculate(input);
        Assert.Equal(1078, qrd.PanelWidthMm);
        Assert.Equal(1050, qrd.Wells.Sum(well => well.WidthMm));
        Assert.Equal(343200 / 1078.0, qrd.PeriodThresholdHz, 8);
        Assert.Equal(1050, skyline.PanelWidthMm);
        Assert.Equal(1050, skyline.PanelHeightMm);
    }

    [Fact]
    public void IndependentAndRoomBasedDecisionsExposeTheirContext()
    {
        var input = Panel();
        var independent = QrdDiffuserCalculator.Calculate(input);
        Assert.False(independent.HasRoomContext);
        input.SchroederFrequencyHz = 900;
        var contextual = QrdDiffuserCalculator.Calculate(input);
        Assert.True(contextual.HasRoomContext);
        Assert.Equal(DiffuserSuitability.Conditional, contextual.Suitability);
        Assert.Contains(contextual.Warnings, w => w.Contains("Schroeder"));
    }

    [Fact]
    public void IndependentLargeLowFrequencyPanelGetsGeometricDecisionOnly()
    {
        var input = Panel(80, 700, 2000);
        Assert.Equal(DiffuserSuitability.Suitable, QrdDiffuserCalculator.Calculate(input).Suitability);
        input.SchroederFrequencyHz = 180;
        var withRoom = QrdDiffuserCalculator.Calculate(input);
        Assert.Equal(DiffuserSuitability.NotRecommended, withRoom.Suitability);
        Assert.Contains(withRoom.Warnings, w => w.Contains("bas tuzağı"));
    }

    [Fact]
    public void QuantizationThatMergesResiduesInvalidatesEstimatedBand()
    {
        var result = QrdDiffuserCalculator.Calculate(Panel(1_000_000, 0.1, 10));
        Assert.False(result.IsClipped);
        Assert.True(result.MaxDepthMm > 0);
        Assert.False(result.HasEstimatedBand);
        Assert.Equal(DiffuserSuitability.NotRecommended, result.Suitability);
    }

    [Fact]
    public void UnsupportedPrimeHasNoNumericalCards()
    {
        var input = Panel();
        input.PrimeOrder = 9;
        var result = SkylineDiffuserCalculator.Calculate(input);
        Assert.False(result.HasGeometry);
        Assert.Equal("—", result.ElementCountText);
        Assert.Equal(DiffuserSuitability.NotRecommended, result.Suitability);
        Assert.Equal(new[] { 7, 11, 13, 17 }, QrdDiffuserCalculator.SupportedPrimeOrders.ToArray());
    }
}
