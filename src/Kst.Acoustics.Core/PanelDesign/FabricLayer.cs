using System;
using System.Numerics;

namespace Kst.Acoustics.Core.PanelDesign;

public enum FabricMounting { Fixed, FreelySuspended }

/// <summary>
/// Represents a thin acoustically transparent backing fabric as a resistive sheet.
/// </summary>
public class FabricLayer : AcousticLayer
{
    /// <summary>
    /// Specific airflow resistance in Pa.s/m (MKS Rayl).
    /// </summary>
    public double SpecificFlowResistance { get; set; } = 500.0;

    /// <summary>
    /// Surface density in kg/m². Used for the small mass reactance of thin fabrics.
    /// </summary>
    public double SurfaceDensity { get; set; } = 0.06;

    public FabricMounting Mounting { get; set; } = FabricMounting.Fixed;

    public static void ApplySoundTex65(FabricLayer layer)
    {
        layer.SpecificFlowResistance = 350.0;
        layer.SurfaceDensity = 0.04;
    }

    public static void ApplySoundTex100(FabricLayer layer)
    {
        layer.SpecificFlowResistance = 500.0;
        layer.SurfaceDensity = 0.06;
    }

    public static void ApplySoundTex130(FabricLayer layer)
    {
        layer.SpecificFlowResistance = 750.0;
        layer.SurfaceDensity = 0.08;
    }

    public override TransferMatrix GetTransferMatrix(double frequency)
    {
        if (frequency <= 0 || SpecificFlowResistance < 0)
        {
            return new TransferMatrix(1, 0, 0, 1);
        }

        double omega = 2 * Math.PI * frequency;
        double resistance = Math.Clamp(SpecificFlowResistance, 0.0, 100_000.0);
        double surfaceDensity = Math.Clamp(SurfaceDensity, 0.0, 5.0);
        // A fixed backing dissipates by through-flow. In a freely suspended
        // textile through-flow and motion of the fabric are parallel paths (Pieren, 2012).
        Complex impedance = resistance;
        if (Mounting == FabricMounting.FreelySuspended)
        {
            var mass = Complex.ImaginaryOne * omega * surfaceDensity;
            impedance = resistance > 0 ? resistance * mass / (resistance + mass) : Complex.Zero;
        }

        return new TransferMatrix(1, impedance, 0, 1);
    }
}
