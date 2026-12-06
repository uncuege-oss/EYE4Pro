using System;
using System.Collections.Generic;
using System.Numerics;

namespace Kst.Acoustics.Core.SoundInsulation;

public static partial class TransferMatrixCalculator
{
    // Elastic blocks retain longitudinal and shear amplitudes through all bonded interfaces.
    // Only outer, fluid-facing surfaces have zero shear traction. Local scattering uses the
    // decaying wave referenced to its entry face, including for evanescent modes.
    private static AcousticScattering ElasticStack(
        IReadOnlyList<SoundInsulationLayer> layers, int start, int end, double omega, double kx, double referenceImpedance)
    {
        var air = ElasticModes.Air;
        var current = SolidModes(layers[start].Material, omega, kx, referenceImpedance);
        var stack = Interface(air, current);
        for (int i = start; i < end; i++)
        {
            var thickness = layers[i].Thickness;
            stack = stack.Then(ElasticScattering.Through(
                new ComplexMatrix2(Delay(current.P, thickness), 0, 0, Delay(current.S, thickness))));
            var next = i + 1 < end ? SolidModes(layers[i + 1].Material, omega, kx, referenceImpedance) : air;
            stack = stack.Then(Interface(current, next));
            current = next;
        }
        return new AcousticScattering(stack.Left.A, stack.Backward.A, stack.Forward.A, stack.Right.A);
    }

    private static ElasticModes SolidModes(SoundInsulationMaterial material, double omega, double kx, double impedance)
    {
        // A tiny positive loss regularizes the zero-damping limit at exactly grazing modal incidence.
        double loss = Math.Max(material.LossFactor, 1e-8);
        double nu = material.PoissonRatio;
        var young = new Complex(material.YoungModulus, material.YoungModulus * loss);
        var mu = young / (2 * (1 + nu));
        var lambda = young * nu / ((1 + nu) * (1 - 2 * nu));
        double inertia = omega * omega * material.Density;
        double kxSquared = kx * kx;
        var shearWavenumberSquared = inertia / mu;
        var p = PassiveRoot(inertia / (lambda + 2 * mu) - kxSquared);
        var s = PassiveRoot(shearWavenumberSquared - kxSquared);
        var pressureP = (inertia - 2 * mu * kxSquared) / impedance;
        var shearS = mu * (shearWavenumberSquared - 2 * kxSquared) / impedance;
        var coupling = 2 * mu * kx / impedance;

        // State is [v_x, v_z, −σ_zz/Z_air, σ_xz/Z_air].
        var pForward = new Trace(omega * kx, omega * p, pressureP, -coupling * p).Normalized();
        var pBackward = pForward with { NormalVelocity = -pForward.NormalVelocity, Shear = -pForward.Shear };
        var sForward = new Trace(-omega * s, omega * kx, coupling * s, shearS).Normalized();
        var sBackward = sForward with { TangentialVelocity = -sForward.TangentialVelocity, Pressure = -sForward.Pressure };
        return new ElasticModes(pForward, sForward, pBackward, sBackward, p, s, Count: 2);
    }

    private static ElasticScattering Interface(ElasticModes left, ElasticModes right)
    {
        int size = left.Count + right.Count;
        int stride = size * 2;
        Span<Complex> equations = stackalloc Complex[32];
        // L⁻·out_left − R⁺·out_right = −L⁺·in_left + R⁻·in_right.
        // At fluid boundaries omit tangential velocity, preserving zero shear traction.
        for (int row = 0; row < size; row++)
        {
            int component = size == 3 ? row + 1 : row;
            var equation = equations.Slice(row * stride, stride);
            for (int mode = 0; mode < left.Count; mode++)
            {
                equation[mode] = left.Wave(forward: false, mode)[component];
                equation[size + mode] = -left.Wave(forward: true, mode)[component];
            }
            for (int mode = 0; mode < right.Count; mode++)
            {
                equation[left.Count + mode] = -right.Wave(forward: true, mode)[component];
                equation[size + left.Count + mode] = right.Wave(forward: false, mode)[component];
            }
        }
        if (!Solve(equations, size, stride))
            return ElasticScattering.Invalid;

        return new ElasticScattering(
            ReadBlock(equations, stride, 0, size, left.Count, left.Count),
            ReadBlock(equations, stride, 0, size + left.Count, left.Count, right.Count),
            ReadBlock(equations, stride, left.Count, size, right.Count, left.Count),
            ReadBlock(equations, stride, left.Count, size + left.Count, right.Count, right.Count));
    }

    private static bool Solve(Span<Complex> equations, int size, int stride)
    {
        for (int column = 0; column < size; column++)
        {
            int pivot = column;
            double largest = SquaredMagnitude(equations[pivot * stride + column]);
            for (int row = column + 1; row < size; row++)
            {
                double magnitude = SquaredMagnitude(equations[row * stride + column]);
                if (magnitude > largest)
                {
                    largest = magnitude;
                    pivot = row;
                }
            }
            if (!(largest > 1e-28) || !double.IsFinite(largest))
                return false;

            var pivotRow = equations.Slice(column * stride, stride);
            if (pivot != column)
            {
                var other = equations.Slice(pivot * stride, stride);
                for (int i = column; i < stride; i++)
                    (pivotRow[i], other[i]) = (other[i], pivotRow[i]);
            }

            var diagonal = pivotRow[column];
            for (int i = column + 1; i < stride; i++)
                pivotRow[i] /= diagonal;

            for (int row = 0; row < size; row++)
            {
                if (row == column)
                    continue;
                var target = equations.Slice(row * stride, stride);
                var factor = target[column];
                for (int i = column + 1; i < stride; i++)
                    target[i] -= factor * pivotRow[i];
            }
        }
        return true;
    }

    private static ComplexMatrix2 ReadBlock(Span<Complex> solved, int stride, int row, int column, int rows, int columns)
    {
        var a = solved[row * stride + column];
        var b = columns == 2 ? solved[row * stride + column + 1] : Complex.Zero;
        var c = rows == 2 ? solved[(row + 1) * stride + column] : Complex.Zero;
        var d = rows == 2 && columns == 2 ? solved[(row + 1) * stride + column + 1] : Complex.Zero;
        return new ComplexMatrix2(a, b, c, d);
    }

    private readonly record struct Trace(Complex TangentialVelocity, Complex NormalVelocity, Complex Pressure, Complex Shear)
    {
        public Complex this[int index] => index switch
        {
            0 => TangentialVelocity,
            1 => NormalVelocity,
            2 => Pressure,
            3 => Shear,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public Trace Normalized()
        {
            double scale = Math.Sqrt(Math.Max(Math.Max(SquaredMagnitude(TangentialVelocity), SquaredMagnitude(NormalVelocity)),
                Math.Max(SquaredMagnitude(Pressure), SquaredMagnitude(Shear))));
            return new Trace(TangentialVelocity / scale, NormalVelocity / scale, Pressure / scale, Shear / scale);
        }
    }

    private readonly record struct ElasticModes(
        Trace ForwardP, Trace ForwardS, Trace BackwardP, Trace BackwardS, Complex P, Complex S, int Count)
    {
        public static ElasticModes Air => new(new Trace(0, 1, 1, 0), default, new Trace(0, -1, 1, 0), default, 0, 0, 1);

        public Trace Wave(bool forward, int mode) =>
            forward ? (mode == 0 ? ForwardP : ForwardS) : (mode == 0 ? BackwardP : BackwardS);
    }

    private readonly record struct ElasticScattering(
        ComplexMatrix2 Left, ComplexMatrix2 Backward, ComplexMatrix2 Forward, ComplexMatrix2 Right)
    {
        public static ElasticScattering Invalid => new(ComplexMatrix2.Invalid, ComplexMatrix2.Invalid,
            ComplexMatrix2.Invalid, ComplexMatrix2.Invalid);

        public static ElasticScattering Through(ComplexMatrix2 phases) => new(default, phases, phases, default);

        public ElasticScattering Then(ElasticScattering next)
        {
            var junction = (ComplexMatrix2.Identity - Right * next.Left).Inverse();
            var incident = junction * Forward;
            var returned = junction * Right * next.Backward;
            return new ElasticScattering(
                Left + Backward * next.Left * incident,
                Backward * (next.Backward + next.Left * returned),
                next.Forward * incident,
                next.Right + next.Forward * returned);
        }
    }

    private readonly record struct ComplexMatrix2(Complex A, Complex B, Complex C, Complex D)
    {
        public static ComplexMatrix2 Identity => new(1, 0, 0, 1);
        public static ComplexMatrix2 Invalid => new(double.NaN, double.NaN, double.NaN, double.NaN);

        public ComplexMatrix2 Inverse()
        {
            var determinant = A * D - B * C;
            return new ComplexMatrix2(D / determinant, -B / determinant, -C / determinant, A / determinant);
        }

        public static ComplexMatrix2 operator +(ComplexMatrix2 x, ComplexMatrix2 y) =>
            new(x.A + y.A, x.B + y.B, x.C + y.C, x.D + y.D);

        public static ComplexMatrix2 operator -(ComplexMatrix2 x, ComplexMatrix2 y) =>
            new(x.A - y.A, x.B - y.B, x.C - y.C, x.D - y.D);

        public static ComplexMatrix2 operator *(ComplexMatrix2 x, ComplexMatrix2 y) =>
            new(x.A * y.A + x.B * y.C, x.A * y.B + x.B * y.D,
                x.C * y.A + x.D * y.C, x.C * y.B + x.D * y.D);
    }
}
