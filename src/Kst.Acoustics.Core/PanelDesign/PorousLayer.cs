using System;
using System.Numerics;

namespace Kst.Acoustics.Core.PanelDesign;

/// <summary>
/// Model types for porous materials.
/// </summary>
public enum PorousModel
{
    DelanyBazley,
    Miki
}

/// <summary>
/// Represents a porous acoustic material layer (e.g., mineral wool, foam).
/// </summary>
public class PorousLayer : AcousticLayer
{
    /// <summary>
    /// Flow resistivity in Pa.s/m² (Rayl/m).
    /// </summary>
    public double FlowResistivity { get; set; }

    /// <summary>
    /// The physical model to use for calculations.
    /// </summary>
    public PorousModel Model { get; set; } = PorousModel.Miki;

    // f/σ with frequency in Hz and airflow resistivity in Pa·s/m².
    public const double EmpiricalXMin = 0.01;
    public const double EmpiricalXMax = 1.0;

    public bool IsFrequencyOutsideEmpiricalRange(double frequency)
    {
        if (frequency <= 0 || FlowResistivity <= 0 || Thickness <= 0)
        {
            return false;
        }

        double x = frequency / FlowResistivity;
        return x < EmpiricalXMin || x > EmpiricalXMax;
    }

    public override TransferMatrix GetTransferMatrix(double frequency)
    {
        if (frequency <= 0 || FlowResistivity <= 0 || Thickness <= 0)
        {
            return new TransferMatrix(1, 0, 0, 1);
        }

        var (zc, k) = GetPropagation(frequency);

        // TMM for a fluid layer:
        // T11 = cos(k*d)
        // T12 = j * zc * sin(k*d)
        // T21 = j * sin(k*d) / zc
        // T22 = cos(k*d)

        Complex kd = k * Thickness;
        Complex coskd = Complex.Cos(kd);
        Complex sinkd = Complex.Sin(kd);
        Complex j = Complex.ImaginaryOne;

        return new TransferMatrix(
            coskd,
            j * zc * sinkd,
            j * sinkd / zc,
            coskd
        );
    }

    internal (Complex Impedance, Complex WaveNumber) GetPropagation(double frequency)
    {
        // Delany & Bazley (1970), figures 1–4, and Miki (1990).
        // Both fits use ξ = 1000 f/σ when σ is expressed in SI units.
        double xi = 1000 * Math.Clamp(frequency / FlowResistivity, EmpiricalXMin, EmpiricalXMax);
        var k0 = 2 * Math.PI * frequency / TmmCalculator.SoundSpeed;
        if (Model == PorousModel.DelanyBazley)
        {
            return (TmmCalculator.Z0 * new Complex(1 + 9.08 * Math.Pow(xi, -0.75), -11.9 * Math.Pow(xi, -0.73)),
                    k0 * new Complex(1 + 10.8 * Math.Pow(xi, -0.70), -10.3 * Math.Pow(xi, -0.59)));
        }
        double impedanceFactor = Math.Pow(xi, -0.632);
        double waveNumberFactor = Math.Pow(xi, -0.618);
        return (TmmCalculator.Z0 * new Complex(1 + 5.50 * impedanceFactor, -8.43 * impedanceFactor),
                k0 * new Complex(1 + 7.81 * waveNumberFactor, -11.41 * waveNumberFactor));
    }
}
