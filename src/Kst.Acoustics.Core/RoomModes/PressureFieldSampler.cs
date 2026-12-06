namespace Kst.Acoustics.Core.RoomModes;

public enum RoomAxis { X, Y, Z }

public static class PressureFieldSampler
{
    public const int MaximumSamples = 32_768;
    public const int MaximumResolution = 64;

    /// <summary>Samples the rigid-wall mode on the six surfaces, sharing edges and corners.</summary>
    public static List<PressurePoint> SampleSurface(RoomMode mode, RoomModeInput room, int resolution = 20) =>
        SampleSurface(mode, room, out _, resolution);

    public static List<PressurePoint> SampleSurface(RoomMode mode, RoomModeInput room, out bool resolutionLimited,
        int resolution = 20)
    {
        Validate(mode, room, resolution);
        long nx = Intervals(mode.Nx, resolution);
        long ny = Intervals(mode.Ny, resolution);
        long nz = Intervals(mode.Nz, resolution);
        double count = 2 * ((double)nx * ny + (double)nx * nz + (double)ny * nz) + 2;
        resolutionLimited = count > MaximumSamples;
        if (resolutionLimited) return [];
        var x = SampleAxis(room.LengthX, mode.Nx, (int)nx);
        var y = SampleAxis(room.LengthY, mode.Ny, (int)ny);
        var z = SampleAxis(room.LengthZ, mode.Nz, (int)nz);
        var points = new List<PressurePoint>((int)count);
        // Z faces include all four edges, Y faces omit those Z edges, X faces keep the interiors.
        for (int i = 0; i < x.Length; i++)
        {
            for (int j = 0; j < y.Length; j++)
            {
                points.Add(MakePoint(x[i], y[j], z[0]));
                points.Add(MakePoint(x[i], y[j], z[^1]));
            }
            for (int k = 1; k < z.Length - 1; k++)
            {
                points.Add(MakePoint(x[i], y[0], z[k]));
                points.Add(MakePoint(x[i], y[^1], z[k]));
            }
        }
        for (int j = 1; j < y.Length - 1; j++)
            for (int k = 1; k < z.Length - 1; k++)
            {
                points.Add(MakePoint(x[0], y[j], z[k]));
                points.Add(MakePoint(x[^1], y[j], z[k]));
            }
        return points;
    }

    /// <summary>Samples a plane perpendicular to axis, at a fraction (0..1) of the corresponding room dimension.</summary>
    public static List<PressurePoint> SampleSlice(RoomMode mode, RoomModeInput room, RoomAxis axis,
        double positionFraction, out bool resolutionLimited, int resolution = 20)
    {
        Validate(mode, room, resolution);
        if (!Enum.IsDefined(axis)) throw new ArgumentOutOfRangeException(nameof(axis));
        if (!(positionFraction is >= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(positionFraction));

        long nx = axis == RoomAxis.X ? 0 : Intervals(mode.Nx, resolution);
        long ny = axis == RoomAxis.Y ? 0 : Intervals(mode.Ny, resolution);
        long nz = axis == RoomAxis.Z ? 0 : Intervals(mode.Nz, resolution);
        double count = (nx + 1d) * (ny + 1) * (nz + 1);
        resolutionLimited = count > MaximumSamples;
        if (resolutionLimited) return [];

        var x = SampleAxis(room.LengthX, mode.Nx, (int)nx, positionFraction);
        var y = SampleAxis(room.LengthY, mode.Ny, (int)ny, positionFraction);
        var z = SampleAxis(room.LengthZ, mode.Nz, (int)nz, positionFraction);
        var points = new List<PressurePoint>((int)count);
        foreach (var a in x)
            foreach (var b in y)
                foreach (var c in z)
                    points.Add(MakePoint(a, b, c));
        return points;
    }

    // A multiple of two intervals per half-wave puts a sample on every node and antinode.
    private static long Intervals(int index, int resolution)
    {
        if (index == 0) return resolution;
        long halfPeriods = 2L * index;
        return halfPeriods * ((resolution + halfPeriods - 1) / halfPeriods);
    }

    private static (double Position, double Value)[] SampleAxis(double length, int index, int intervals, double fraction = 0)
    {
        var samples = new (double, double)[intervals + 1];
        for (int i = 0; i < samples.Length; i++)
        {
            double t = intervals == 0 ? fraction : (double)i / intervals;
            double phase = intervals == 0 ? index * fraction : (double)index * i / intervals;
            samples[i] = (t * length, double.CosPi(phase));
        }
        return samples;
    }

    private static PressurePoint MakePoint((double Position, double Value) x, (double Position, double Value) y,
        (double Position, double Value) z) => new(x.Position, y.Position, z.Position, x.Value * y.Value * z.Value);

    private static void Validate(RoomMode mode, RoomModeInput room, int resolution)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(room);
        if (resolution is < 1 or > MaximumResolution)
            throw new ArgumentOutOfRangeException(nameof(resolution), $"Örnekleme çözünürlüğü 1–{MaximumResolution} aralığında olmalıdır.");
        if (!(room.LengthX > 0 && room.LengthY > 0 && room.LengthZ > 0) ||
            !double.IsFinite(room.LengthX) || !double.IsFinite(room.LengthY) || !double.IsFinite(room.LengthZ))
            throw new ArgumentOutOfRangeException(nameof(room), "Oda boyutları pozitif ve sonlu olmalıdır.");
        _ = RoomModeCalculator.DetermineModeType(mode.Nx, mode.Ny, mode.Nz);
    }

    public static double CalculatePressure(double x, double y, double z, RoomMode mode, RoomModeInput room)
    {
        Validate(mode, room, 1);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
            throw new ArgumentOutOfRangeException(nameof(x), "Örnekleme koordinatları sonlu olmalıdır.");
        return double.CosPi(mode.Nx * (x / room.LengthX)) *
               double.CosPi(mode.Ny * (y / room.LengthY)) *
               double.CosPi(mode.Nz * (z / room.LengthZ));
    }
}

public record PressurePoint(double X, double Y, double Z, double Pressure);
