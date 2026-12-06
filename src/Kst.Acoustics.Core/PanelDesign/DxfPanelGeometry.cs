namespace Kst.Acoustics.Core.PanelDesign;

public readonly record struct DxfPoint(double X, double Y)
{
    internal static double Distance(DxfPoint a, DxfPoint b)
        => double.Hypot(a.X - b.X, a.Y - b.Y);
}

public readonly record struct DxfBounds(double MinX, double MinY, double MaxX, double MaxY)
{
    internal bool Intersects(DxfBounds b) => MaxX >= b.MinX && MinX <= b.MaxX && MaxY >= b.MinY && MinY <= b.MaxY;
    internal bool Contains(DxfBounds b) => MinX <= b.MinX && MinY <= b.MinY && MaxX >= b.MaxX && MaxY >= b.MaxY;

    internal static DxfBounds From(IReadOnlyList<DxfPoint> points)
    {
        double x = points[0].X, y = points[0].Y, xx = x, yy = y;
        foreach (var p in points)
        {
            x = Math.Min(x, p.X); y = Math.Min(y, p.Y);
            xx = Math.Max(xx, p.X); yy = Math.Max(yy, p.Y);
        }
        return new(x, y, xx, yy);
    }
}

public enum DxfContourKind { Panel, Opening, Island, Guide }

public sealed record DxfPreviewContour(DxfContourKind Kind, IReadOnlyList<DxfPoint> Points, bool Closed, int Depth);

internal sealed class DxfNumberException(string message) : FormatException(message);

internal readonly record struct DxfTransform(double A, double B, double C, double D, double X, double Y)
{
    internal static DxfTransform Identity => new(1, 0, 0, 1, 0, 0);
    internal static DxfTransform Scale(double x, double y) => new(x, 0, 0, y, 0, 0);
    internal static DxfTransform Translation(double x, double y) => new(1, 0, 0, 1, x, y);
    internal static DxfTransform Rotation(double angle) => new(Math.Cos(angle), -Math.Sin(angle), Math.Sin(angle), Math.Cos(angle), 0, 0);
    internal DxfPoint Apply(DxfPoint p) => new(A * p.X + B * p.Y + X, C * p.X + D * p.Y + Y);
    internal DxfPoint Vector(DxfPoint p) => new(A * p.X + B * p.Y, C * p.X + D * p.Y);
    internal double Determinant => A * D - B * C;
    internal bool IsSimilarity => Math.Abs(A * B + C * D) <= 1e-12 * (A * A + C * C + B * B + D * D)
        && Math.Abs((A * A + C * C) - (B * B + D * D)) <= 1e-12 * (A * A + C * C + B * B + D * D);
    public static DxfTransform operator *(DxfTransform l, DxfTransform r)
        => new(l.A * r.A + l.B * r.C, l.A * r.B + l.B * r.D, l.C * r.A + l.D * r.C, l.C * r.B + l.D * r.D,
            l.A * r.X + l.B * r.Y + l.X, l.C * r.X + l.D * r.Y + l.Y);
}

internal sealed class DxfShape
{
    internal List<DxfPoint> Points { get; }
    internal bool Closed { get; }
    internal string Type { get; }
    internal double Area { get; }
    internal double Perimeter { get; }
    internal double Aspect { get; }
    internal DxfBounds Bounds { get; }
    internal (DxfPoint Center, double Radius)? Circle { get; }
    internal bool ConvexEllipse { get; }
    internal DxfShape? Parent { get; set; }
    internal List<DxfShape> Children { get; } = [];
    internal int Depth { get; set; }

    internal DxfShape(List<DxfPoint> points, bool closed, string type, double? area = null, double? perimeter = null,
        double? aspect = null, (DxfPoint Center, double Radius)? circle = null, bool ellipse = false, DxfBounds? bounds = null)
    {
        if (points.Count < 2 || points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new FormatException("Geçerli düzlem koordinatları bulunamadı.");
        Points = points; Closed = closed; Circle = circle; ConvexEllipse = ellipse; Bounds = bounds ?? DxfBounds.From(points);
        var metrics = Measures(points, closed);
        Area = closed ? area ?? Math.Abs(metrics.Area) : 0;
        Perimeter = perimeter ?? metrics.Length;
        Aspect = aspect ?? metrics.Aspect;
        var circularity = Perimeter > 0 ? 4 * Math.PI * Area / (Perimeter * Perimeter) : 0;
        Type = type switch
        {
            "CIRCLE" => "Dairesel",
            "ELLIPSE" => "Eliptik",
            _ when Aspect >= 4 || circularity < .35 => "Slot/Serbest",
            _ when circularity > .85 => "Daireye Yakın",
            _ => "Poligon/Serbest"
        };
        if (closed && (!(Area > 0) || !double.IsFinite(Area) || !double.IsFinite(Perimeter)))
            throw new FormatException("Kapalı konturun alanı sıfır veya geçersiz. Çakışan/kesişen kenarları kontrol edin.");
    }

    // Area moments of the filled polygon give principal axes in any coordinate system.
    // Subtracting a local origin before cross products retains precision in georeferenced drawings.
    internal static (double Area, double Length, double Aspect) Measures(IReadOnlyList<DxfPoint> points, bool closed)
    {
        var origin = points[0];
        double a2 = 0, length = 0, cx6 = 0, cy6 = 0, xx12 = 0, yy12 = 0, xy24 = 0;
        for (int i = 0; i < (closed ? points.Count : points.Count - 1); i++)
        {
            var a = points[i]; var b = points[(i + 1) % points.Count];
            length += DxfPoint.Distance(a, b);
            double x = a.X - origin.X, y = a.Y - origin.Y, u = b.X - origin.X, v = b.Y - origin.Y, cross = x * v - y * u;
            a2 += cross; cx6 += (x + u) * cross; cy6 += (y + v) * cross;
            xx12 += (x * x + x * u + u * u) * cross; yy12 += (y * y + y * v + v * v) * cross;
            xy24 += (2 * x * y + x * v + u * y + 2 * u * v) * cross;
        }
        double area = a2 / 2, aspect = 1;
        if (closed && area != 0)
        {
            double cx = cx6 / (6 * area), cy = cy6 / (6 * area);
            double xx = xx12 / (12 * area) - cx * cx, yy = yy12 / (12 * area) - cy * cy, xy = xy24 / (24 * area) - cx * cy;
            double disc = double.Hypot(xx - yy, 2 * xy), sum = xx + yy;
            if (sum > 0) aspect = Math.Sqrt(Math.Max(1, (sum + disc) / Math.Max(sum - disc, sum * 1e-15)));
        }
        return (area, length, aspect);
    }
}
