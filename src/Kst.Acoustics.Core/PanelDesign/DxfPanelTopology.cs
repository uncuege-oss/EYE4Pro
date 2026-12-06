namespace Kst.Acoustics.Core.PanelDesign;

internal static class DxfPanelTopology
{
    internal sealed record Result(double Area, DxfBounds? Bounds, IReadOnlyList<DxfOpening> Openings, IReadOnlyList<DxfPreviewContour> Contours);

    internal static Result Analyze(IReadOnlyList<DxfShape> shapes, HashSet<string> errors,
        CancellationToken token, IProgress<double>? progress)
    {
        var guides = shapes.Where(s => !s.Closed).Select(s => new DxfPreviewContour(DxfContourKind.Guide, s.Points, false, 0)).ToList();
        var closed = shapes.Where(s => s.Closed).OrderByDescending(s => s.Area).ToList();
        if (closed.Count == 0)
        {
            errors.Add("Kapalı panel dış sınırı bulunamadı. Dış sınırı kapalı bir kontur olarak çizin.");
            return new(0, null, [], guides);
        }
        var panel = closed[0];
        if (SelfIntersects(panel, token)) errors.Add("Panel dış sınırı kendi kendini kesiyor.");
        var eligible = new List<DxfShape>();
        var rectangularPanel = IsAxisAlignedRectangle(panel);
        for (int i = 1; i < closed.Count; i++)
        {
            if ((i & 127) == 0) { token.ThrowIfCancellationRequested(); progress?.Report(.65 + .12 * i / closed.Count); }
            var shape = closed[i];
            if (!panel.Bounds.Intersects(shape.Bounds)) continue;
            // Bounding boxes prove containment in the very common rectangular sheet.
            bool insideRectangle = rectangularPanel
                && shape.Bounds.MinX > panel.Bounds.MinX && shape.Bounds.MaxX < panel.Bounds.MaxX
                && shape.Bounds.MinY > panel.Bounds.MinY && shape.Bounds.MaxY < panel.Bounds.MaxY;
            if (!insideRectangle)
            {
                if (EdgesTouch(panel, shape, token))
                {
                    errors.Add("Bir kontur panel dış sınırını kesiyor veya sınıra değiyor. Açıklığı panel sınırı içine alın.");
                    guides.Add(new(DxfContourKind.Guide, shape.Points, true, 0));
                    continue;
                }
                if (!panel.Bounds.Contains(shape.Bounds) || !Inside(shape.Points[0], panel)) continue;
            }
            if (SelfIntersects(shape, token))
            {
                errors.Add("Bir açıklık konturu kendi kendini kesiyor. Konturu düzeltin.");
                guides.Add(new(DxfContourKind.Guide, shape.Points, true, 0));
                continue;
            }
            shape.Parent = panel;
            eligible.Add(shape);
        }

        // Sweep along X. Only contours sharing an X interval can intersect or contain each other.
        var sorted = eligible.OrderBy(s => s.Bounds.MinX).ToList();
        var active = new List<DxfShape>();
        for (int i = 0; i < sorted.Count; i++)
        {
            if ((i & 63) == 0) { token.ThrowIfCancellationRequested(); progress?.Report(.77 + .17 * i / Math.Max(1, sorted.Count)); }
            var item = sorted[i];
            active.RemoveAll(s => s.Bounds.MaxX < item.Bounds.MinX);
            foreach (var other in active)
            {
                if (!item.Bounds.Intersects(other.Bounds)) continue;
                if (EdgesTouch(item, other, token))
                {
                    errors.Add("Kapalı açıklık konturları kesişiyor veya birbirine değiyor. Tek açıklık için konturları CAD çiziminde birleştirin.");
                    continue;
                }
                SetParent(item, other);
                SetParent(other, item);
            }
            active.Add(item);
        }

        var contours = new List<DxfPreviewContour> { new(DxfContourKind.Panel, panel.Points, true, 0) };
        var openings = new List<DxfOpening>();
        foreach (var item in eligible.OrderByDescending(s => s.Area))
        {
            item.Depth = item.Parent!.Depth + 1;
            item.Parent.Children.Add(item);
        }
        foreach (var item in eligible.OrderBy(s => s.Depth))
        {
            token.ThrowIfCancellationRequested();
            bool hole = (item.Depth & 1) == 1;
            contours.Add(new(hole ? DxfContourKind.Opening : DxfContourKind.Island, item.Points, true, item.Depth));
            if (!hole || errors.Count > 0) continue;
            double area = item.Area - item.Children.Sum(c => c.Area);
            double perimeter = item.Perimeter + item.Children.Sum(c => c.Perimeter);
            if (area <= 0 || perimeter <= 0)
            {
                errors.Add("İç konturların alanları geçerli bir açıklık oluşturmuyor.");
                continue;
            }
            openings.Add(new(area, perimeter, 4 * area / perimeter, Math.Clamp(4 * Math.PI * area / (perimeter * perimeter), 0, 1), item.Aspect, item.Type));
        }
        contours.AddRange(guides);
        if (errors.Count > 0) openings.Clear();
        return new(panel.Area, panel.Bounds, openings, contours);
    }

    private static void SetParent(DxfShape inner, DxfShape outer)
    {
        if (outer.Area > inner.Area && outer.Area < inner.Parent!.Area && outer.Bounds.Contains(inner.Bounds)
            && Inside(inner.Points[0], outer)) inner.Parent = outer;
    }

    private static bool IsAxisAlignedRectangle(DxfShape s)
    {
        var b = s.Bounds;
        return s.Points.Count == 4 && s.Points.All(p => (p.X == b.MinX || p.X == b.MaxX) && (p.Y == b.MinY || p.Y == b.MaxY))
            && s.Points.Distinct().Count() == 4;
    }

    private static bool Inside(DxfPoint p, DxfShape s)
    {
        if (s.Circle is { } c) return DxfPoint.Distance(p, c.Center) < c.Radius;
        bool inside = false;
        var q = s.Points[^1];
        foreach (var a in s.Points)
        {
            if ((a.Y > p.Y) != (q.Y > p.Y) && p.X - a.X < (q.X - a.X) * (p.Y - a.Y) / (q.Y - a.Y)) inside = !inside;
            q = a;
        }
        return inside;
    }

    private static bool EdgesTouch(DxfShape a, DxfShape b, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (a.Circle is { } ca && b.Circle is { } cb)
        {
            double d = DxfPoint.Distance(ca.Center, cb.Center);
            return d <= ca.Radius + cb.Radius && d >= Math.Abs(ca.Radius - cb.Radius);
        }
        if (a.Circle is { } circleA) return CircleHitsEdges(circleA, b.Points);
        if (b.Circle is { } circleB) return CircleHitsEdges(circleB, a.Points);
        for (int i = 0; i < a.Points.Count; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            var a0 = a.Points[i]; var a1 = a.Points[(i + 1) % a.Points.Count];
            for (int j = 0; j < b.Points.Count; j++)
                if (Touches(a0, a1, b.Points[j], b.Points[(j + 1) % b.Points.Count])) return true;
        }
        return false;
    }

    private static bool CircleHitsEdges((DxfPoint Center, double Radius) circle, List<DxfPoint> poly)
    {
        var c = circle.Center; var b = poly[^1];
        foreach (var a in poly)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double t = (dx == 0 && dy == 0) ? 0 : Math.Clamp(((c.X - a.X) * dx + (c.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            double min = double.Hypot((a.X - c.X) + t * dx, (a.Y - c.Y) + t * dy);
            if (min <= circle.Radius && Math.Max(DxfPoint.Distance(a, c), DxfPoint.Distance(b, c)) >= circle.Radius) return true;
            b = a;
        }
        return false;
    }

    private static bool SelfIntersects(DxfShape s, CancellationToken token)
    {
        if (s.ConvexEllipse || s.Points.Count < 4) return false;
        var points = s.Points;
        var edges = Enumerable.Range(0, points.Count)
            .Select(i => (Index: i, MinX: Math.Min(points[i].X, points[(i + 1) % points.Count].X), MaxX: Math.Max(points[i].X, points[(i + 1) % points.Count].X)))
            .OrderBy(e => e.MinX).ToArray();
        for (int i = 0; i < edges.Length; i++)
        {
            if ((i & 127) == 0) token.ThrowIfCancellationRequested();
            int a = edges[i].Index;
            for (int j = i + 1; j < edges.Length && edges[j].MinX <= edges[i].MaxX; j++)
            {
                int b = edges[j].Index;
                if ((a + 1) % points.Count == b || (b + 1) % points.Count == a) continue;
                if (Touches(points[a], points[(a + 1) % points.Count], points[b], points[(b + 1) % points.Count])) return true;
            }
        }
        return false;
    }

    private static bool Touches(DxfPoint a, DxfPoint b, DxfPoint c, DxfPoint d)
    {
        if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X)
            || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y)) return false;
        return Orientation(a, b, c) * Orientation(a, b, d) <= 0 && Orientation(c, d, a) * Orientation(c, d, b) <= 0;
    }

    private static int Orientation(DxfPoint a, DxfPoint b, DxfPoint c)
    {
        double u = (b.X - a.X) * (c.Y - a.Y), v = (b.Y - a.Y) * (c.X - a.X);
        double delta = u - v;
        return Math.Abs(delta) <= 1e-14 * (Math.Abs(u) + Math.Abs(v)) ? 0 : Math.Sign(delta);
    }
}
