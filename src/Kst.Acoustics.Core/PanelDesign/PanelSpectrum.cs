namespace Kst.Acoustics.Core.PanelDesign;

/// <summary>Samples the spectrum once for the plot and all band integrations.</summary>
internal sealed class PanelSpectrum
{
    private readonly IReadOnlyList<AcousticLayer> _layers;
    private readonly PanelWaveSolver _solver;
    private readonly SortedDictionary<double, (PanelAbsorptionPoint Point, double Reactance)> _samples = new();
    private readonly CancellationToken _cancellation;

    public PanelSpectrum(IReadOnlyList<AcousticLayer> layers, DiffuseFieldModel diffuseModel, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _layers = layers.Select(l => l.Snapshot()).ToArray();
        _solver = new(_layers, diffuseModel, cancellation);
        _cancellation = cancellation;
    }

    public PanelDesignCalculation CalculateDesign()
    {
        var bounds = BandEdges(TmmCalculator.OctaveCenters, 1)
            .Concat(BandEdges(TmmCalculator.ThirdOctaveCenters, 3)).Append(63).Append(8000);
        Sample(bounds);
        var octaves = IntegrateSamples(TmmCalculator.OctaveCenters, 1, true);
        var thirds = IntegrateSamples(TmmCalculator.ThirdOctaveCenters, 3, true);
        var curve = _samples.Values.Where(s => s.Point.Frequency >= 63 && s.Point.Frequency <= 8000)
            .Select(s => s.Point).ToArray();
        return new(Array.AsReadOnly(curve), octaves.AsReadOnly(), thirds.AsReadOnly(), TmmCalculator.CalculateNrcFromBands(thirds),
            TmmCalculator.CalculateAlphaWResultFromThirdOctaves(thirds), TmmCalculator.EstimateResonance(_layers));
    }

    public Dictionary<int, double> Integrate(int[] centers, int division, bool diffuse)
    {
        Sample(BandEdges(centers, division));
        return IntegrateSamples(centers, division, diffuse);
    }

    // Exact base-ten fractional-octave edges (IEC 61260). Nominal names such
    // as 63, 160 and 630 are display labels. The mean assumes uniform incident power per Hz.
    private static (double Lower, double Upper) Edges(int nominal, int division)
    {
        int index = (int)Math.Round(Math.Log10(nominal / 1000.0) * 10 * division / 3);
        double exponent = 3.0 / (20 * division);
        return (1000 * Math.Pow(10, (2 * index - 1) * exponent),
                1000 * Math.Pow(10, (2 * index + 1) * exponent));
    }

    private static IEnumerable<double> BandEdges(IEnumerable<int> centers, int division)
    {
        foreach (int center in centers)
        {
            var (lower, upper) = Edges(center, division);
            yield return lower;
            yield return center;
            yield return upper;
        }
    }

    private void Sample(IEnumerable<double> required)
    {
        _cancellation.ThrowIfCancellationRequested();
        var seeds = new SortedSet<double>(required);
        double min = seeds.Min, max = seeds.Max;
        // Include poles of each contiguous air cavity. A narrow resonance can
        // sit just above a pole, with almost zero absorption on both sides.
        double cavity = 0, total = 0;
        void AddCavityModes()
        {
            if (cavity <= 0) return;
            double spacing = TmmCalculator.SoundSpeed / (2 * cavity);
            for (double f = Math.Max(1, Math.Ceiling(min / spacing)) * spacing; f < max; f += spacing)
            {
                _cancellation.ThrowIfCancellationRequested();
                var delta = Math.Min(spacing, f) * 1e-7;
                seeds.Add(Math.Max(min, f - delta));
                seeds.Add(Math.Min(max, f + delta));
            }
            cavity = 0;
        }
        foreach (var layer in _layers)
        {
            if (layer is AirLayer or PorousLayer) total += layer.Thickness;
            if (layer is AirLayer) cavity += layer.Thickness;
            else AddCavityModes();
        }
        AddCavityModes();
        var resonance = TmmCalculator.EstimateResonance(_layers);
        if (resonance is double f0 && f0 > min && f0 < max) seeds.Add(f0);
        const double maxLogRatio = 1.0145453349375; // 1/48 octave
        double maxStep = total > 0 ? Math.Max(0.25, TmmCalculator.SoundSpeed / (32 * total)) : max;
        for (double f = min; f < max; f = Math.Min(f * maxLogRatio, f + maxStep))
        {
            _cancellation.ThrowIfCancellationRequested();
            seeds.Add(f);
        }
        var frequencies = seeds.ToArray();
        for (int i = 1; i < frequencies.Length; i++)
            Refine(frequencies[i - 1], frequencies[i], 0);
    }

    private (PanelAbsorptionPoint Point, double Reactance) At(double frequency)
    {
        if (!_samples.TryGetValue(frequency, out var value))
            _samples.Add(frequency, value = _solver.Evaluate(frequency));
        return value;
    }

    private void Refine(double a, double b, int depth)
    {
        var left = At(a);
        var right = At(b);
        if (b - a < 0.04 || depth >= 14) return;
        double mid = (a + b) / 2;
        var middle = At(mid);
        bool Crossing(double x, double y) => x * y < 0;
        double normalError = Math.Abs(middle.Point.Normal - (left.Point.Normal + right.Point.Normal) / 2);
        double diffuseError = Math.Abs(middle.Point.Diffuse - (left.Point.Diffuse + right.Point.Diffuse) / 2);
        bool curved = Math.Max(normalError, diffuseError) > 0.002;
        if (curved || Crossing(left.Reactance, middle.Reactance)) Refine(a, mid, depth + 1);
        if (curved || Crossing(middle.Reactance, right.Reactance)) Refine(mid, b, depth + 1);
    }

    private Dictionary<int, double> IntegrateSamples(int[] centers, int division, bool diffuse)
    {
        var result = new Dictionary<int, double>();
        foreach (int center in centers)
        {
            _cancellation.ThrowIfCancellationRequested();
            var (lower, upper) = Edges(center, division);
            double previousF = lower;
            double previousAlpha = diffuse ? _samples[lower].Point.Diffuse : _samples[lower].Point.Normal;
            double area = 0;
            foreach (var (frequency, sample) in _samples)
            {
                if (frequency <= lower) continue;
                if (frequency > upper) break;
                double alpha = diffuse ? sample.Point.Diffuse : sample.Point.Normal;
                area += (alpha + previousAlpha) * (frequency - previousF) / 2;
                previousF = frequency;
                previousAlpha = alpha;
            }
            result[center] = Math.Clamp(area / (upper - lower), 0, 1);
        }
        return result;
    }
}
