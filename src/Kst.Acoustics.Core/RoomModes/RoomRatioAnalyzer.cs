namespace Kst.Acoustics.Core.RoomModes;

public static class RoomRatioAnalyzer
{
    // Bolt (JASA 18, 1946, 130–133), contour reproduced with permission by Klipsch, p. 2:
    // https://assets.klipsch.com/files/Dope_680201_v9n1.pdf#page=2
    // Read the curved line at its changes of direction, interpolating on its local 0.2-ratio grid
    // to compensate for skew in the scan. Vertices are rounded to 0.01. A 0.02-ratio band around
    // the resulting polyline is reported as a boundary estimate, not a pass/fail design rule.
    private static readonly (double X, double Y)[] BoltContour =
    [
        (1.16, 1.40), (1.15, 1.44), (1.16, 1.48), (1.18, 1.55), (1.21, 1.61),
        (1.27, 1.70), (1.32, 1.80), (1.34, 1.85), (1.36, 1.94), (1.37, 1.98),
        (1.37, 2.08), (1.38, 2.20), (1.39, 2.30), (1.41, 2.36), (1.42, 2.42),
        (1.46, 2.50), (1.48, 2.54), (1.51, 2.56), (1.53, 2.55), (1.56, 2.53),
        (1.57, 2.48), (1.59, 2.41), (1.60, 2.35), (1.62, 2.32), (1.68, 2.30),
        (1.74, 2.29), (1.80, 2.27), (1.82, 2.26), (1.83, 2.23), (1.81, 2.20),
        (1.77, 2.09), (1.73, 2.02), (1.69, 1.95), (1.66, 1.90), (1.63, 1.86),
        (1.59, 1.80), (1.55, 1.73), (1.51, 1.68), (1.47, 1.64), (1.43, 1.59),
        (1.38, 1.55), (1.33, 1.50), (1.28, 1.46), (1.23, 1.43), (1.19, 1.41)
    ];

    public static void Analyze(RoomModeInput input, RoomModeResult result)
    {
        double[] dims = [input.LengthX, input.LengthY, input.LengthZ];
        Array.Sort(dims);
        double width = dims[1] / dims[0];
        double length = dims[2] / dims[0];
        var relation = Locate(width, length);
        result.IsInBoltRegion = relation.Inside;
        string description = relation.NearBoundary
            ? "Bolt konturunun sınır bandında (yaklaşık ±0,02 oran birimi)."
            : relation.Inside ? "Yayımlanmış Bolt konturunun yaklaşık içinde." : "Yayımlanmış Bolt konturunun yaklaşık dışında.";
        result.RatioAnalysis = $"Normalize oranlar 1 : {width:F2} : {length:F2}\n{description}";

        int count = Math.Min(25, result.Modes.Count);
        if (count < 2) return;
        int coincident = 0;
        for (int i = 1; i < count; i++)
            if (RoomModeCalculator.AreCoincident(result.Modes[i - 1].Frequency, result.Modes[i].Frequency)) coincident++;
        result.RatioAnalysis += $"\nİlk {count} moddaki {count - 1} komşu aralığın {coincident} tanesinde frekans çakışması var.";
    }

    private static (bool Inside, bool NearBoundary) Locate(double x, double y)
    {
        bool inside = false, near = false;
        var a = BoltContour[^1];
        foreach (var b in BoltContour)
        {
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;

            double dx = b.X - a.X, dy = b.Y - a.Y;
            double t = Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            double edgeX = a.X + t * dx, edgeY = a.Y + t * dy;
            if ((x - edgeX) * (x - edgeX) + (y - edgeY) * (y - edgeY) <= 0.02 * 0.02) near = true;
            a = b;
        }
        return (inside, near);
    }
}
