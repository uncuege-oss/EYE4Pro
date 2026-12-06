using System.Numerics;

namespace Kst.Acoustics.Core.PanelDesign;

public enum DiffuseFieldModel { LocallyReacting, ExtendedReaction }

public readonly record struct PanelAbsorptionPoint(double Frequency, double Normal, double Diffuse);

public sealed record PanelDesignCalculation(
    IReadOnlyList<PanelAbsorptionPoint> Curve,
    IReadOnlyDictionary<int, double> DiffuseOctaveBands,
    IReadOnlyDictionary<int, double> DiffuseThirdOctaveBands,
    double Nrc, TmmCalculator.AlphaWResult AlphaW, double? ResonanceHz);

/// <summary>Frequency-domain propagation from a rigid termination toward the incident face.</summary>
internal sealed class PanelWaveSolver
{
    private readonly AcousticLayer[] _layers;
    private readonly Element[] _elements;
    private readonly DiffuseFieldModel _diffuseModel;
    private readonly CancellationToken _cancellation;
    private double _k0;

    // Midpoints uniformly spaced in cos(theta); the diffuse flux weight is 2 cos(theta).
    private static readonly double[] AngleCosines = Enumerable.Range(0, 48).Select(i => (i + 0.5) / 48).ToArray();

    public PanelWaveSolver(IEnumerable<AcousticLayer> layers, DiffuseFieldModel diffuseModel, CancellationToken cancellation)
    {
        _layers = layers.ToArray();
        foreach (var layer in _layers)
            if (layer is null || !double.IsFinite(layer.Thickness))
                throw new ArgumentException("Katman kalınlığı sonlu bir sayı olmalıdır.", nameof(layers));
        _elements = new Element[_layers.Length];
        _diffuseModel = diffuseModel;
        _cancellation = cancellation;
    }

    private readonly record struct Element(TransferMatrix Sheet, Complex Impedance, Complex WaveNumber, double Depth);
    internal readonly record struct Surface(Complex Pressure, Complex Velocity)
    {
        public Complex Impedance => Velocity == Complex.Zero ? new Complex(1e30, 0) : TmmCalculator.Z0 * Pressure / Velocity;
        public double ReactanceSign => (Pressure * Complex.Conjugate(Velocity)).Imaginary;
        public double Absorption(double cosine)
        {
            Complex pressure = Pressure * cosine;
            double norm = NormSquared(pressure + Velocity);
            if (norm == 0) return 0;
            return Math.Clamp(4 * (pressure * Complex.Conjugate(Velocity)).Real / norm, 0, 1);
        }
    }

    public Surface NormalSurface(double frequency)
    {
        Prepare(frequency);
        return Propagate(1);
    }

    public (PanelAbsorptionPoint Point, double Reactance) Evaluate(double frequency)
    {
        var normal = NormalSurface(frequency);
        double diffuse;
        if (_diffuseModel == DiffuseFieldModel.LocallyReacting)
            diffuse = LocalDiffuse(normal);
        else
        {
            double sum = 0;
            foreach (double u in AngleCosines)
            {
                _cancellation.ThrowIfCancellationRequested();
                sum += 2 * u * Propagate(u).Absorption(u);
            }
            diffuse = sum / AngleCosines.Length;
        }
        return (new(frequency, normal.Absorption(1), diffuse), normal.ReactanceSign);
    }

    public static double LocalDiffuse(Surface surface)
    {
        var pressure = NormSquared(surface.Pressure);
        var velocity = NormSquared(surface.Velocity);
        var power = (surface.Pressure * Complex.Conjugate(surface.Velocity)).Real;
        if (power <= 0) return 0;
        double sum = 0;
        foreach (double u in AngleCosines)
            sum += 8 * u * u * power / ((pressure * u + 2 * power) * u + velocity);
        return Math.Clamp(sum / AngleCosines.Length, 0, 1);
    }

    private static double NormSquared(Complex value) => value.Real * value.Real + value.Imaginary * value.Imaginary;

    private void Prepare(double frequency)
    {
        _cancellation.ThrowIfCancellationRequested();
        _k0 = 2 * Math.PI * frequency / TmmCalculator.SoundSpeed;
        for (int i = 0; i < _layers.Length; i++)
        {
            var layer = _layers[i];
            if (layer is AirLayer && layer.Thickness > 0)
                _elements[i] = new(default, 1, _k0, layer.Thickness);
            else if (layer is PorousLayer porous && porous.Thickness > 0 && porous.FlowResistivity > 0)
            {
                var (zc, k) = porous.GetPropagation(frequency);
                _elements[i] = new(default, zc / TmmCalculator.Z0, k, porous.Thickness);
            }
            else
            {
                var m = layer.GetTransferMatrix(frequency);
                _elements[i] = new(new(m.T11, m.T12 / TmmCalculator.Z0, m.T21 * TmmCalculator.Z0, m.T22), 0, 0, 0);
            }
        }
    }

    private Surface Propagate(double cosine)
    {
        Complex p = 1, v = 0; // v = Z0 * particle velocity
        double tangentialSquared = _k0 * _k0 * (1 - cosine * cosine);
        for (int i = _elements.Length - 1; i >= 0; i--)
        {
            ref readonly var e = ref _elements[i];
            TransferMatrix m;
            if (e.Depth > 0)
            {
                // Conservation of the tangential wave number at all interfaces.
                var kn = cosine == 1 ? e.WaveNumber : Complex.Sqrt(e.WaveNumber * e.WaveNumber - tangentialSquared);
                if (kn.Imaginary > 0) kn = -kn;
                var zn = e.Impedance * e.WaveNumber / kn;
                // Scale out exp(+i kn d), which grows exponentially in a lossy layer.
                var roundTrip = Complex.Exp(-2 * Complex.ImaginaryOne * kn * e.Depth);
                var diagonal = 1 + roundTrip;
                var offDiagonal = 1 - roundTrip;
                m = new(diagonal, zn * offDiagonal, offDiagonal / zn, diagonal);
            }
            else m = e.Sheet;

            (p, v) = (m.T11 * p + m.T12 * v, m.T21 * p + m.T22 * v);
            var scale = Math.Max(p.Magnitude, v.Magnitude);
            if (!double.IsFinite(scale) || scale == 0)
                throw new ArithmeticException("Katman empedansı hesaplanamadı. Kalınlık ve malzeme değerlerini kontrol edin.");
            p /= scale;
            v /= scale;
        }
        return new(p, v);
    }
}
