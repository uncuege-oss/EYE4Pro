using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03RatingTests
{
    private static readonly int[] RwBands =
        [100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150];
    private static readonly int[] OitcBands = [80, ..RwBands, 4000];

    [Theory]
    [InlineData(-0.04, 54)]
    [InlineData(-0.06, 53)]
    [InlineData(60.0, 114)]
    [InlineData(-100.0, -46)]
    public void IsoContourFitUsesReportedTenthsAndDerivesSearchBounds(double offset, int expected)
    {
        double[] reference = [33, 36, 39, 42, 45, 48, 51, 52, 53, 54, 55, 56, 56, 56, 56, 56];
        var input = RwBands.Zip(reference).ToDictionary(band => band.First, band => band.Second + offset);

        var result = RwRatingCalculator.Calculate(input);

        Assert.True(result.IsValid);
        Assert.Equal(expected, result.Rw);
        Assert.Equal(RwBands, result.LimitingFrequencies);
    }

    [Fact]
    public void IsoAnnexCMatchesReferenceRatingAndAdaptationTerms()
    {
        // ISO 717-1:2020 Table C.1.
        double[] levels = [20.4, 16.3, 17.7, 22.6, 22.4, 22.7, 24.8, 26.6, 28, 30.5, 31.8, 32.5, 33.4, 33, 31, 25.5];

        var result = RwRatingCalculator.Calculate(Bands(RwBands, levels));

        Assert.Equal((30, -2, -3), (result.Rw, result.C, result.Ctr));
    }

    [Fact]
    public void MissingAndInvalidIsoBandsAreReportedWhileStcCanStillBeCalculated()
    {
        var input = FlatSpectrum(40);
        input.Remove(100);

        var missing = RwRatingCalculator.Calculate(input);

        Assert.False(missing.IsValid);
        Assert.Equal(new[] { 100 }, missing.MissingFrequencies);
        Assert.Empty(missing.InvalidFrequencies);
        Assert.Equal(40, missing.Stc);
        Assert.Null(missing.Oitc);

        input[100] = double.NaN;
        var invalid = RwRatingCalculator.Calculate(input);

        Assert.False(invalid.IsValid);
        Assert.Empty(invalid.MissingFrequencies!);
        Assert.Equal(new[] { 100 }, invalid.InvalidFrequencies);
        Assert.Equal(40, invalid.Stc);
        Assert.Null(invalid.Oitc);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonfiniteSpectrumCannotProduceAnyRating(double level)
    {
        var result = RwRatingCalculator.Calculate(FlatSpectrum(level));

        Assert.False(result.IsValid);
        Assert.Equal(RwBands, result.InvalidFrequencies);
        Assert.Empty(result.LimitingFrequencies);
        Assert.Null(result.Stc);
        Assert.Null(result.Oitc);
    }

    [Fact]
    public void ZeroIsolationIsAValidResultAndOutOfRangeValuesAreNot()
    {
        var zero = RwRatingCalculator.Calculate(FlatSpectrum(0));
        Assert.True(zero.IsValid);
        Assert.Equal((0, 0, 0), (zero.Rw, zero.C, zero.Ctr));
        Assert.Equal(0, zero.Stc);
        Assert.Equal(0, zero.Oitc);

        var outOfRange = RwRatingCalculator.Calculate(FlatSpectrum(double.MaxValue));
        Assert.False(outOfRange.IsValid);
        Assert.True(outOfRange.IsOutOfRange);
        Assert.Null(outOfRange.Stc);
        Assert.Null(outOfRange.Oitc);
    }

    [Fact]
    public void AnInvalidBandOutsideTheIsoRangeDoesNotInvalidateRw()
    {
        var input = FlatSpectrum(40);
        input[4000] = double.NegativeInfinity;

        var result = RwRatingCalculator.Calculate(input);

        Assert.True(result.IsValid);
        Assert.Null(result.Stc);
        Assert.Null(result.Oitc);
    }

    [Fact]
    public void StcRoundsBandsAndAppliesTheEightDecibelSingleBandLimit()
    {
        var input = FlatSpectrum(110);
        input[2500] = 101.6;

        var result = RwRatingCalculator.Calculate(input);

        // 101.6 is rounded to 102. The contour's 2500 Hz value is 4 dB above its rating.
        Assert.Equal(106, result.Stc);
    }

    [Fact]
    public void RiverbankTl20_233MatchesStcAndOitc()
    {
        // Appendix D of https://www.wiltonct.gov/sites/g/files/vyhlif10026/f/uploads/acoustical_report_recd_04-01-22.pdf#page=8
        double[] levels = [10, 18, 18, 19, 20, 22, 23, 24, 26, 27, 29, 30, 32, 34, 36, 37, 39, 40];

        var result = RwRatingCalculator.Calculate(Bands(OitcBands, levels));

        Assert.Equal(30, result.Stc);
        Assert.Equal(24, result.Oitc);
    }

    [Fact]
    public void RiverbankTl24_317MatchesE1332_22Oitc()
    {
        // Appendix D of https://www.clarkdietrich.com/sites/default/files/media/documents/TL24-317.pdf#page=13
        double[] levels = [12, 16, 30, 34, 37, 39, 39, 44, 46, 50, 53, 55, 57, 54, 46, 41, 46, 51];

        var result = RwRatingCalculator.Calculate(Bands(OitcBands, levels));

        Assert.Equal(45, result.Stc);
        Assert.Equal(29, result.Oitc);
    }

    private static Dictionary<int, double> FlatSpectrum(double level) =>
        OitcBands.ToDictionary(frequency => frequency, _ => level);

    private static Dictionary<int, double> Bands(int[] frequencies, double[] levels) =>
        frequencies.Zip(levels).ToDictionary(band => band.First, band => band.Second);
}
