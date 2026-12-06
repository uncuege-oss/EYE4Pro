using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace Kst.Acoustics.Core.SoundInsulation;

/// <summary>Katmanlı elemanlarda 0–78° geliş için güç iletimi hesabı.</summary>
public static partial class TransferMatrixCalculator
{
    private const double C0 = 343.0;
    private const double Rho0 = 1.213;
    private const double Eta = 1.84e-5;
    private const double Gamma = 1.4;
    private const double Pr = 0.71;
    private const double P0 = 1.01325e5;
    internal const double MaximumReportedLoss = 120.0;
    private static readonly double MinimumReportedTau = Math.Pow(10, -MaximumReportedLoss / 10);
    private static readonly double MaxSinSquared = Math.Pow(Math.Sin(78.0 * Math.PI / 180.0), 2);

    public static Dictionary<int, double> Calculate(WallAssembly assembly) => Calculate(assembly, preview: false);

    /// <summary>Hızlı önizlemede bant merkezi, tam hesapta bant içi enerji ortalaması kullanır.</summary>
    public static Dictionary<int, double> Calculate(
        WallAssembly assembly, bool preview, CancellationToken cancellationToken = default) =>
        Calculate(assembly, preview, cancellationToken, out _);

    internal static Dictionary<int, double> Calculate(
        WallAssembly assembly, bool preview, CancellationToken cancellationToken, out List<int> limitedBands) =>
        CalculateBands(assembly, SoundInsulationConstants.ThirdOctaveBands, preview, cancellationToken, out limitedBands);

    internal static Dictionary<int, double> CalculateBands(WallAssembly assembly, IEnumerable<int> frequencies,
        bool preview, CancellationToken cancellationToken, out List<int> limitedBands) =>
        Calculate(assembly, frequencies, averageBands: !preview, preview, cancellationToken, out limitedBands);

    /// <summary>Özel frekans noktalarında tam açısal ortalama hesaplar.</summary>
    public static Dictionary<int, double> Calculate(WallAssembly assembly, IEnumerable<int> frequencies) =>
        Calculate(assembly, frequencies, averageBands: false, preview: false, CancellationToken.None, out _);

    private static Dictionary<int, double> Calculate(
        WallAssembly assembly, IEnumerable<int> frequencies, bool averageBands, bool preview,
        CancellationToken cancellationToken, out List<int> limitedBands)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(frequencies);
        cancellationToken.ThrowIfCancellationRequested();

        var layers = MergeEquivalentLayers(assembly.Layers);
        var result = new Dictionary<int, double>();
        limitedBands = [];
        foreach (int frequency in frequencies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (frequency <= 0)
            {
                result[frequency] = double.NaN;
                continue;
            }

            if (layers.Count == 0)
            {
                result[frequency] = 0;
                continue;
            }

            double tau;
            if (averageBands)
            {
                var (lower, upper) = SoundInsulationConstants.ThirdOctaveEdges(frequency);
                double width = upper - lower;
                bool angleConverged = true;
                double Sample(double position)
                {
                    double transmission = FieldIncidenceTau(layers, lower + position * width,
                        preview: false, cancellationToken, out bool converged);
                    angleConverged &= converged;
                    return transmission;
                }
                tau = IntegrateAverage(Sample, minimumIntervals: 8, maximumIntervals: 64,
                    toleranceDb: 0.10, cancellationToken, out bool bandConverged);
                if (double.IsFinite(tau) && (!angleConverged || !bandConverged))
                    limitedBands.Add(frequency);
            }
            else
            {
                tau = FieldIncidenceTau(layers, frequency, preview, cancellationToken, out _);
            }

            result[frequency] = double.IsFinite(tau) ? -10 * Math.Log10(Math.Clamp(tau, MinimumReportedTau, 1)) : double.NaN;
        }
        return result;
    }

    private static IReadOnlyList<SoundInsulationLayer> MergeEquivalentLayers(IReadOnlyList<SoundInsulationLayer> layers)
    {
        if (layers.Count < 2)
            return layers;

        var merged = new List<SoundInsulationLayer>(layers.Count);
        foreach (var layer in layers)
        {
            if (merged.Count > 0 && UseSameMedium(merged[^1], layer))
                merged[^1] = merged[^1] with { Thickness = merged[^1].Thickness + layer.Thickness };
            else
                merged.Add(layer);
        }
        return merged;
    }

    private static bool UseSameMedium(SoundInsulationLayer left, SoundInsulationLayer right)
    {
        if (left.HasPorousFill != right.HasPorousFill || left.IsAirGap != right.IsAirGap)
            return false;

        if (left.HasPorousFill)
        {
            var a = left.Material;
            var b = right.Material;
            return a.FlowResistivity == b.FlowResistivity && a.Porosity == b.Porosity && a.Tortuosity == b.Tortuosity
                && a.ViscousLengthUm == b.ViscousLengthUm && a.ThermalLengthUm == b.ThermalLengthUm;
        }

        return left.IsAirGap || SoundInsulationCalculator.SameSolid(left.Material, right.Material);
    }

    private static double FieldIncidenceTau(
        IReadOnlyList<SoundInsulationLayer> layers, double frequency, bool preview, CancellationToken cancellationToken,
        out bool converged)
    {
        // u = sin²(θ). The diffuse field power weight sin(θ)cos(θ)dθ is constant in u.
        double omega = 2.0 * Math.PI * frequency;
        double Sample(double u) => PowerTransmission(layers, omega, u * MaxSinSquared);

        return IntegrateAverage(Sample, minimumIntervals: preview ? 16 : 128,
            maximumIntervals: preview ? 16 : 1024, toleranceDb: 0.10, cancellationToken, out converged);
    }

    private static double IntegrateAverage(
        Func<double, double> sample, int minimumIntervals, int maximumIntervals, double toleranceDb,
        CancellationToken cancellationToken, out bool converged)
    {
        // Nested composite Simpson rules reuse each old node on the next refinement.
        double trapezoid = (sample(0) + sample(1)) * 0.5;
        double previousDb = double.NaN;
        double average = double.NaN;
        int stableRefinements = 0;
        converged = false;
        for (int intervals = 2; intervals <= maximumIntervals; intervals *= 2)
        {
            double newSamples = 0;
            for (int i = 1; i < intervals; i += 2)
            {
                if ((i & 31) == 1)
                    cancellationToken.ThrowIfCancellationRequested();
                newSamples += sample((double)i / intervals);
            }

            double nextTrapezoid = trapezoid * 0.5 + newSamples / intervals;
            average = (4 * nextTrapezoid - trapezoid) / 3;
            if (!double.IsFinite(average) || average < 0)
                return double.NaN;

            double db = -10 * Math.Log10(Math.Max(MinimumReportedTau, average));
            stableRefinements = Math.Abs(db - previousDb) <= toleranceDb ? stableRefinements + 1 : 0;
            if (intervals >= minimumIntervals && stableRefinements >= 2)
            {
                converged = true;
                break;
            }

            trapezoid = nextTrapezoid;
            previousDb = db;
        }
        return average;
    }

    private static double PowerTransmission(IReadOnlyList<SoundInsulationLayer> layers, double omega, double sinSquared)
    {
        double normalCosine = Math.Sqrt(1 - sinSquared);
        double transverseWavenumber = omega / C0 * Math.Sqrt(sinSquared);
        double airImpedance = Rho0 * C0 / normalCosine;
        var total = AcousticScattering.Through(Complex.One);
        for (int i = 0; i < layers.Count;)
        {
            var layer = layers[i];
            AcousticScattering next;
            if (IsElasticLayer(layer))
            {
                int start = i++;
                while (i < layers.Count && IsElasticLayer(layers[i]))
                    i++;

                next = ElasticStack(layers, start, i, omega, transverseWavenumber, airImpedance);
            }
            else
            {
                if (layer.IsAirGap || layer.HasPorousFill)
                {
                    next = layer.HasPorousFill
                        ? PorousLayer(layer, omega, transverseWavenumber, airImpedance)
                        : AcousticScattering.Through(Delay(omega / C0 * normalCosine, layer.Thickness));
                }
                else
                {
                    var massImpedance = new Complex(0, omega * layer.SurfaceMass / airImpedance);
                    var transmission = 2 / (2 + massImpedance);
                    var sheetReflection = 1 - transmission;
                    next = new AcousticScattering(sheetReflection, transmission, transmission, sheetReflection);
                }
                i++;
            }

            total = total.Then(next);
        }

        double tau = SquaredMagnitude(total.Forward);
        double reflection = SquaredMagnitude(total.Left);
        if (!double.IsFinite(tau) || !double.IsFinite(reflection) || tau + reflection > 1.00001)
            return double.NaN;

        return Math.Min(1, tau);
    }

    private static bool IsElasticLayer(SoundInsulationLayer layer) =>
        !layer.IsAirGap && !layer.HasPorousFill && layer.Material.YoungModulus > 0;

    private static AcousticScattering PorousLayer(
        SoundInsulationLayer layer, double omega, double transverseWavenumber, double airImpedance)
    {
        var (sigma, porosity, tortuosity, viscousLength, thermalLength) = ResolvePorousParameters(layer.Material);

        var jw = new Complex(0, omega);
        var viscous = Complex.Sqrt(1 + jw * (4 * tortuosity * tortuosity * Eta * Rho0 /
            Math.Pow(sigma * viscousLength * porosity, 2)));
        var density = Rho0 * tortuosity / porosity * (1 + sigma * porosity / (jw * Rho0 * tortuosity) * viscous);

        var thermal = jw * (Pr * Rho0 * thermalLength * thermalLength);
        var modulus = (Gamma * P0 / porosity) /
            (Gamma - (Gamma - 1) / (1 + 8 * Eta / thermal * Complex.Sqrt(1 + thermal / (16 * Eta))));

        var kz = PassiveRoot(omega * omega * density / modulus - transverseWavenumber * transverseWavenumber);
        var impedance = omega * density / kz;
        var boundaryReflection = (impedance - airImpedance) / (impedance + airImpedance);
        var boundaryReflectionSquared = boundaryReflection * boundaryReflection;
        var phase = Delay(kz, layer.Thickness);
        var phaseSquared = phase * phase;
        var denominator = 1 - boundaryReflectionSquared * phaseSquared;
        var transmission = (1 - boundaryReflectionSquared) * phase / denominator;
        var reflection = boundaryReflection * (1 - phaseSquared) / denominator;
        return new AcousticScattering(reflection, transmission, transmission, reflection);
    }

    internal static (double FlowResistivity, double Porosity, double Tortuosity,
        double ViscousLengthMeters, double ThermalLengthMeters) ResolvePorousParameters(SoundInsulationMaterial material)
    {
        double sigma = material.FlowResistivity > 0 ? material.FlowResistivity : 1000.0;
        double porosity = material.Porosity;
        double tortuosity = Math.Max(material.Tortuosity, 1.0);
        double viscousLength = material.ViscousLengthUm > 0
            ? material.ViscousLengthUm * 1e-6
            : Math.Sqrt(8 * tortuosity * Eta / (sigma * porosity));
        double thermalLength = material.ThermalLengthUm > 0
            ? material.ThermalLengthUm * 1e-6
            : 2 * viscousLength;
        return (sigma, porosity, tortuosity, viscousLength, thermalLength);
    }

    private static Complex PassiveRoot(Complex value)
    {
        var root = Complex.Sqrt(value);
        return root.Imaginary > 0 ? -root : root;
    }

    private static Complex Delay(Complex normalWavenumber, double distance) =>
        Complex.Exp(-Complex.ImaginaryOne * normalWavenumber * distance);

    private static double SquaredMagnitude(Complex value) =>
        value.Real * value.Real + value.Imaginary * value.Imaginary;

    // Air-referenced amplitudes. Cascading scattering coefficients uses only decaying
    // propagation factors and stays bounded even when a transfer-matrix chain overflows.
    private readonly record struct AcousticScattering(
        Complex Left, Complex Backward, Complex Forward, Complex Right)
    {
        public static AcousticScattering Through(Complex phase) => new(0, phase, phase, 0);

        public AcousticScattering Then(AcousticScattering next)
        {
            var denominator = 1 - Right * next.Left;
            return new AcousticScattering(
                Left + Backward * next.Left * Forward / denominator,
                Backward * next.Backward / denominator,
                next.Forward * Forward / denominator,
                next.Right + next.Forward * Right * next.Backward / denominator);
        }
    }
}
