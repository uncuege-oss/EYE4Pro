using System.Numerics;

namespace Kst.Acoustics.Core.PanelDesign;

/// <summary>Rigid-backed, plane-wave absorption and design estimates.</summary>
public static class TmmCalculator
{
    public const double SoundSpeed = 343;
    public const double Z0 = 1.21 * SoundSpeed;
    internal static readonly int[] OctaveCenters = [63, 125, 250, 500, 1000, 2000, 4000, 8000];
    internal static readonly int[] ThirdOctaveCenters = [100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000];
    private static readonly int[][] RatingBands = [[200,250,315], [400,500,630], [800,1000,1250], [1600,2000,2500], [3150,4000,5000]];
    private static readonly int[] ReferenceOffsetSteps = [-4, 0, 0, 0, -2];

    public readonly record struct AlphaWResult(double Value, string ShapeIndicators);

    public static PanelDesignCalculation CalculateDesign(IReadOnlyList<AcousticLayer> layers,
        DiffuseFieldModel diffuseModel = DiffuseFieldModel.LocallyReacting, CancellationToken cancellationToken = default)
        => new PanelSpectrum(layers, diffuseModel, cancellationToken).CalculateDesign();

    public static double CalculateNormalAbsorption(IEnumerable<AcousticLayer> layers, double frequency)
        => frequency > 0 && double.IsFinite(frequency)
           ? new PanelWaveSolver(layers, DiffuseFieldModel.LocallyReacting, default).NormalSurface(frequency).Absorption(1) : 0;

    public static double CalculateRandomIncidenceAbsorption(IEnumerable<AcousticLayer> layers, double frequency)
        => CalculateRandomIncidenceAbsorption(layers, frequency, DiffuseFieldModel.LocallyReacting);

    public static double CalculateRandomIncidenceAbsorption(IEnumerable<AcousticLayer> layers, double frequency, DiffuseFieldModel model)
        => frequency > 0 && double.IsFinite(frequency)
           ? new PanelWaveSolver(layers, model, default).Evaluate(frequency).Point.Diffuse : 0;

    public static double CalculateRandomIncidenceAbsorptionFromSurfaceImpedance(Complex surfaceImpedance)
    {
        if (!double.IsFinite(surfaceImpedance.Real) || !double.IsFinite(surfaceImpedance.Imaginary)) return 0;
        return PanelWaveSolver.LocalDiffuse(new(surfaceImpedance / Z0, 1));
    }

    public static Complex CalculateSurfaceImpedance(IEnumerable<AcousticLayer> layers, double frequency)
        => frequency > 0 && double.IsFinite(frequency)
           ? new PanelWaveSolver(layers, DiffuseFieldModel.LocallyReacting, default).NormalSurface(frequency).Impedance : new(1e30, 0);

    private static Dictionary<int, double> Bands(IEnumerable<AcousticLayer> layers, int[] centers, int division, bool diffuse)
        => new PanelSpectrum(layers.ToArray(), DiffuseFieldModel.LocallyReacting, default).Integrate(centers, division, diffuse);

    public static Dictionary<int, double> CalculateOctaveBands(IEnumerable<AcousticLayer> layers)
        => Bands(layers, OctaveCenters, 1, false);

    public static Dictionary<int, double> CalculateRandomIncidenceOctaveBands(IEnumerable<AcousticLayer> layers)
        => Bands(layers, OctaveCenters, 1, true);

    public static Dictionary<int, double> CalculateThirdOctaveBands(IEnumerable<AcousticLayer> layers)
        => Bands(layers, ThirdOctaveCenters, 3, false);

    public static Dictionary<int, double> CalculateRandomIncidenceThirdOctaveBands(IEnumerable<AcousticLayer> layers)
        => Bands(layers, ThirdOctaveCenters, 3, true);

    public static double CalculateNRC(IEnumerable<AcousticLayer> layers) =>
        CalculateNrcFromBands(Bands(layers, [250, 500, 1000, 2000], 3, true));

    internal static double CalculateNrcFromBands(IReadOnlyDictionary<int, double> bands)
    {
        double average = (bands[250] + bands[500] + bands[1000] + bands[2000]) / 4;
        return Math.Round(20 * average, MidpointRounding.AwayFromZero) / 20;
    }

    public static double CalculateAlphaW(IEnumerable<AcousticLayer> layers) => CalculateAlphaWResult(layers).Value;

    public static AlphaWResult CalculateAlphaWResult(IEnumerable<AcousticLayer> layers)
        => CalculateAlphaWResultFromThirdOctaves(CalculateRandomIncidenceThirdOctaveBands(layers));

    public static AlphaWResult CalculateAlphaWResultFromThirdOctaves(IReadOnlyDictionary<int, double> thirdOctaves)
    {
        ArgumentNullException.ThrowIfNull(thirdOctaves);
        if (thirdOctaves.Values.Any(v => !double.IsFinite(v) || v < 0))
            throw new ArgumentException("Emilim katsayıları sonlu ve negatif olmayan değerler olmalıdır.", nameof(thirdOctaves));
        var missing = RatingBands.SelectMany(b => b).Where(f => !thirdOctaves.ContainsKey(f)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException($"Eksik 1/3 oktav bantları (Hz): {string.Join(", ", missing)}", nameof(thirdOctaves));

        // ISO 11654 practical coefficients: mean to 0.01, then nearest 0.05, capped at 1.
        // Count twentieths throughout the reference-curve fit and shape comparison.
        int[] steps = RatingBands.Select(b =>
        {
            var mean = Math.Round(b.Average(f => thirdOctaves[f]), 2, MidpointRounding.AwayFromZero);
            return (int)Math.Round(20 * Math.Min(1, mean), MidpointRounding.AwayFromZero);
        }).ToArray();
        for (int rating = 20; rating >= 0; rating--)
        {
            int deviation = 0;
            for (int i = 0; i < steps.Length; i++)
                deviation += Math.Max(0, rating + ReferenceOffsetSteps[i] - steps[i]);
            if (deviation > 2) continue;
            var indicators = string.Concat(Enumerable.Range(0, steps.Length)
                .Where(i => steps[i] - rating - ReferenceOffsetSteps[i] >= 5)
                .Select(i => i == 0 ? 'L' : i < 3 ? 'M' : 'H').Distinct());
            return new(rating / 20.0, indicators);
        }
        return new(0, "");
    }

    public static string CalculateAbsorptionClass(double alphaW) => alphaW switch
    {
        >= 0.90 => "A", >= 0.80 => "B", >= 0.60 => "C", >= 0.30 => "D", >= 0.15 => "E", _ => "-"
    };

    /// <summary>Lumped single-neck estimate for a front plate and contiguous empty backing cavity.</summary>
    public static double? EstimateResonance(IReadOnlyList<AcousticLayer> layers)
    {
        if (layers.Count < 2 || layers[0] is not PerforatedLayer plate) return null;
        double depth = 0;
        for (int i = 1; i < layers.Count; i++)
        {
            if (layers[i] is not AirLayer { Thickness: > 0 } air) return null;
            depth += air.Thickness;
        }
        var frequency = plate.EstimateHelmholtzResonance(depth);
        return frequency > 0 && double.IsFinite(frequency) ? frequency : null;
    }
}
