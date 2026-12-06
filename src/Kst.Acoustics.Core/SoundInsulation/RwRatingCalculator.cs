using System;
using System.Collections.Generic;
using System.Linq;

namespace Kst.Acoustics.Core.SoundInsulation;

public sealed record RwRatingResult(
    int Rw,
    int C,
    int Ctr,
    List<int> LimitingFrequencies,
    List<int>? MissingFrequencies = null,
    int? Stc = null,
    int? Oitc = null
)
{
    public IReadOnlyList<int> InvalidFrequencies { get; init; } = [];
    public bool IsOutOfRange { get; init; }
    public bool IsEligible { get; init; } = true;

    // STC and OITC have separate band requirements and may be available independently.
    public bool IsValid => IsEligible && MissingFrequencies is not { Count: > 0 }
        && InvalidFrequencies.Count == 0
        && !IsOutOfRange;
}

public static class RwRatingCalculator
{
    private const int TotalDeficiencyDb = 32;
    private const int StcBandDeficiencyDb = 8;
    private const double OitcReferenceLevel = 100.13;

    // ISO 717-1:2020 Table 3. Reference contour relative to 500 Hz.
    private static readonly int[] RwFrequencies =
        [100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150];
    private static readonly int[] RwContour =
        [-19, -16, -13, -10, -7, -4, -1, 0, 1, 2, 3, 4, 4, 4, 4, 4];

    // ISO 717-1:2020 Table 4. A-weighted sound spectra for C and Ctr.
    private static readonly double[] PinkNoiseSpectrum =
        [-29, -26, -23, -21, -19, -17, -15, -13, -12, -11, -10, -9, -9, -9, -9, -9];
    private static readonly double[] TrafficNoiseSpectrum =
        [-20, -20, -18, -16, -15, -14, -13, -12, -11, -9, -8, -9, -10, -11, -13, -15];

    // ASTM E413-22 Table 1. Reference contour relative to 500 Hz.
    private static readonly int[] StcFrequencies =
        [125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000];
    private static readonly int[] StcContour =
        [-16, -13, -10, -7, -4, -1, 0, 1, 2, 3, 4, 4, 4, 4, 4, 4];

    private static readonly int[] OitcFrequencies =
        [80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000];

    // A-weighted source levels from the published E1332 calculation worksheet.
    // The raw source spectrum and resulting rating were checked against RAL TL24-317,
    // which cites ASTM E1332-22. See the laboratory fixture in M03RatingTests.
    private static readonly double[] OitcSourceSpectrum =
        [80.5, 82.9, 84.9, 84.6, 86.1, 86.4, 87.4, 88.2, 89.8, 89.1, 89.2, 89.0, 89.6, 89.0, 89.2, 88.3, 86.2, 85.0];

    public static RwRatingResult Calculate(Dictionary<int, double> tlValues)
    {
        ArgumentNullException.ThrowIfNull(tlValues);
        var missing = new List<int>();
        var invalid = new List<int>();
        var measured = ReadBands(tlValues, RwFrequencies, missing, invalid);
        var stc = CalculateStc(tlValues);
        var oitc = CalculateOitc(tlValues);
        if (measured is null)
        {
            return new RwRatingResult(0, 0, 0, [], missing, stc, oitc)
            {
                InvalidFrequencies = invalid.AsReadOnly()
            };
        }

        // ISO 717-1 clauses 4.4/4.5 use band values given to one decimal place.
        RoundBands(measured, 1);
        if (FitContour(measured, RwContour, TotalDeficiencyDb) is not { } rw)
            return new RwRatingResult(0, 0, 0, [], missing, stc, oitc) { IsOutOfRange = true };

        var limiting = new List<int>();
        for (int i = 0; i < RwFrequencies.Length; i++)
        {
            if ((double)rw + RwContour[i] > measured[i])
                limiting.Add(RwFrequencies[i]);
        }

        int c = AdaptationTerm(measured, rw, PinkNoiseSpectrum);
        int ctr = AdaptationTerm(measured, rw, TrafficNoiseSpectrum);
        return new RwRatingResult(rw, c, ctr, limiting, [], stc, oitc);
    }

    private static double[]? ReadBands(
        Dictionary<int, double> levels, int[] frequencies,
        List<int>? missing = null, List<int>? invalid = null)
    {
        var bands = new double[frequencies.Length];
        bool complete = true;
        for (int i = 0; i < frequencies.Length; i++)
        {
            int frequency = frequencies[i];
            if (!levels.TryGetValue(frequency, out double level))
            {
                missing?.Add(frequency);
                complete = false;
            }
            else if (!double.IsFinite(level))
            {
                invalid?.Add(frequency);
                complete = false;
            }
            else
            {
                bands[i] = level;
            }
        }

        return complete ? bands : null;
    }

    internal static double RoundBand(double level, int digits) =>
        Math.Round(level, digits, MidpointRounding.AwayFromZero);

    private static void RoundBands(double[] levels, int digits)
    {
        for (int i = 0; i < levels.Length; i++)
            levels[i] = RoundBand(levels[i], digits);
    }

    private static int? FitContour(double[] levels, int[] contour, int maxBandDeficiencyDb)
    {
        // Round the already quantized levels to integral tenths for exact deficit comparisons.
        var zeroDeficiencyRatings = new double[levels.Length];
        for (int i = 0; i < levels.Length; i++)
            zeroDeficiencyRatings[i] = Math.Round(levels[i] * 10) - contour[i] * 10;

        // The weakest band bounds the shift to a window of at most 32 dB.
        double weakestRating = zeroDeficiencyRatings.Min() / 10;
        double lower = Math.Floor(weakestRating);
        double upper = Math.Floor(weakestRating + maxBandDeficiencyDb);
        if (lower > int.MaxValue || upper < int.MinValue)
            return null;

        long best = (long)lower;
        for (long candidate = best + 1; candidate <= (long)upper; candidate++)
        {
            double totalDeficiency = 0;
            foreach (double zeroDeficiencyRating in zeroDeficiencyRatings)
                totalDeficiency += Math.Max(0, candidate * 10 - zeroDeficiencyRating);

            if (totalDeficiency > TotalDeficiencyDb * 10)
                break;

            best = candidate;
        }

        return best >= int.MinValue && best <= int.MaxValue ? (int)best : null;
    }

    private static int AdaptationTerm(double[] measured, int rw, double[] spectrum)
    {
        // ISO 717-1 clause 4.5 rounds X_Aj before subtracting the integer Rw.
        double xa = Math.Round(-ReceivedLevel(spectrum, measured), MidpointRounding.AwayFromZero);
        return (int)(xa - rw);
    }

    private static int? CalculateStc(Dictionary<int, double> tlValues)
    {
        if (ReadBands(tlValues, StcFrequencies) is not { } measured)
            return null;

        RoundBands(measured, 0);
        return FitContour(measured, StcContour, StcBandDeficiencyDb);
    }

    private static int? CalculateOitc(Dictionary<int, double> tlValues)
    {
        if (ReadBands(tlValues, OitcFrequencies) is not { } measured)
            return null;

        double rating = Math.Round(
            OitcReferenceLevel - ReceivedLevel(OitcSourceSpectrum, measured),
            MidpointRounding.AwayFromZero);
        return rating >= int.MinValue && rating <= int.MaxValue ? (int)rating : null;
    }

    private static double ReceivedLevel(double[] spectrum, double[] attenuation)
    {
        // Normalize by the strongest received band before summing transmitted energies.
        double peak = double.NegativeInfinity;
        for (int i = 0; i < spectrum.Length; i++)
            peak = Math.Max(peak, spectrum[i] - attenuation[i]);

        double energy = 0;
        for (int i = 0; i < spectrum.Length; i++)
            energy += Math.Pow(10, (spectrum[i] - attenuation[i] - peak) / 10);

        return peak + 10 * Math.Log10(energy);
    }
}
