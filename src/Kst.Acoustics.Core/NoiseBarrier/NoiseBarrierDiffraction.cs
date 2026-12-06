using System;

namespace Kst.Acoustics.Core.NoiseBarrier;

public static class NoiseBarrierDiffraction
{
    public const double DefaultSpeedOfSound = 343.0;

    public static double CalculateFresnelNumber(double pathDifferenceMeters, double frequencyHz, double speedOfSound = DefaultSpeedOfSound)
    {
        if (pathDifferenceMeters <= 0 || frequencyHz <= 0 || speedOfSound <= 0)
            return 0;

        return 2.0 * pathDifferenceMeters * frequencyHz / speedOfSound;
    }

    public static double CalculateMaekawaAttenuation(double pathDifferenceMeters, double frequencyHz, double speedOfSound = DefaultSpeedOfSound)
    {
        double fresnel = CalculateFresnelNumber(pathDifferenceMeters, frequencyHz, speedOfSound);
        if (fresnel <= 0)
            return 0;

        return 10.0 * Math.Log10(3.0 + 20.0 * fresnel);
    }

    public static double CalculateKurzeAndersonAttenuation(double pathDifferenceMeters, double frequencyHz, double speedOfSound = DefaultSpeedOfSound)
    {
        double fresnel = CalculateFresnelNumber(pathDifferenceMeters, frequencyHz, speedOfSound);
        if (fresnel <= 0)
            return 0;

        double x = Math.Sqrt(2.0 * Math.PI * fresnel);
        double tanh = Math.Tanh(x);
        if (tanh <= 1e-12)
            return 0;

        return 5.0 + 20.0 * Math.Log10(x / tanh);
    }

    public static double CalculateIso9613_2Attenuation(double pathDifferenceMeters, double frequencyHz, double speedOfSound = DefaultSpeedOfSound)
    {
        double lambda = speedOfSound / frequencyHz;
        // Dz = 10 log10 [3 + (20/lambda) * delta * Kmet] 
        // Kmet = 1.0 (neutral conditions for engineering preview)
        if (pathDifferenceMeters <= 0) return 0;
        return 10.0 * Math.Log10(3.0 + (20.0 / lambda) * pathDifferenceMeters);
    }

    public static double CalculateEngineeringPreviewAttenuation(double pathDifferenceMeters, double frequencyHz, double speedOfSound = DefaultSpeedOfSound)
    {
        return Math.Clamp(CalculateKurzeAndersonAttenuation(pathDifferenceMeters, frequencyHz, speedOfSound), 0.0, 30.0);
    }

    internal static double CalculateScreenEdge(DiffractionMethod method, double signedDelta, double frequency,
        double directLength, double firstLeg, double lastLeg, double betweenEdges, bool verticalRoute)
    {
        if (method == DiffractionMethod.Iso9613_2)
        {
            // ISO 9613-2:2024, §7.4.1, eşitlik 18–21. Geometri sonlu perde yaklaşımına aittir.
            const double nominalSoundSpeed = 340;
            double wavelength = nominalSoundSpeed / frequency;
            double multiple = 1;
            if (betweenEdges > 0)
            {
                double ratio = 5 * wavelength / betweenEdges;
                double squared = ratio * ratio;
                multiple = (1 + squared) / (1.0 / 3 + squared);
            }
            double rate = 20 * multiple / wavelength;
            double aboveThreshold = signedDelta + 2 / rate;
            if (aboveThreshold <= 0)
                return 0;
            double weather = verticalRoute
                ? Math.Exp(-Math.Sqrt(firstLeg * lastLeg * directLength / (2 * aboveThreshold)) / 2000)
                : 1;
            double loss = 10 * Math.Log10(1 + rate * aboveThreshold * weather);
            return verticalRoute ? Math.Min(betweenEdges > 0 ? 25 : 20, loss) : loss;
        }

        // Pozitif yol farkında yayımlanan ampirik bağıntılar, aydınlık bölgede sürekli Fresnel geçişi.
        double fresnel = 2 * signedDelta * frequency / DefaultSpeedOfSound;
        if (fresnel <= 0)
        {
            double brightLoss = 10 * Math.Log10(Math.Max(1, 3 + 20 * fresnel));
            return method == DiffractionMethod.Maekawa ? brightLoss : brightLoss * (5 / (10 * Math.Log10(3)));
        }

        return method == DiffractionMethod.Maekawa
            ? CalculateMaekawaAttenuation(signedDelta, frequency)
            : CalculateKurzeAndersonAttenuation(signedDelta, frequency);
    }
}
