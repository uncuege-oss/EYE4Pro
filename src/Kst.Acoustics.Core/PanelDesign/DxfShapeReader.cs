using static Kst.Acoustics.Core.PanelDesign.DxfPanelReader;

namespace Kst.Acoustics.Core.PanelDesign;

internal static class DxfShapeReader
{
    private const double AngularStep = Math.PI / 128;
    internal static DxfTransform ObjectPlane(DxfEntity e)
    {
        if (Math.Abs(Number(e, "210")) > 1e-10 || Math.Abs(Number(e, "220")) > 1e-10)
            throw new FormatException("Panel düzlemine eğik geometriyi XY düzlemine dönüştürün.");
        return Number(e, "230", 1) < 0 ? DxfTransform.Scale(-1, 1) : DxfTransform.Identity;
    }

    internal static DxfShape Read(DxfEntity e, DxfTransform transform, CancellationToken token)
    {
        var plane = ObjectPlane(e);
        switch (e.Type)
        {
            case "CIRCLE":
            case "ARC":
                return Ellipse(e, transform * plane, false);
            case "ELLIPSE":
                return Ellipse(e, transform, true);
            case "LINE": return new([transform.Apply(Point(e)), transform.Apply(Point(e, "11", "21"))], false, e.Type);
            case "3DFACE":
                var face = new List<DxfPoint>();
                for (int i = 0; i < 4; i++)
                {
                    if (!e.Pairs.Any(p => p.Code == (10 + i).ToString())) continue;
                    if (Math.Abs(Number(e, (30 + i).ToString()) - Number(e, "30")) > 1e-8)
                        throw new FormatException("3DFACE köşeleri aynı yatay düzlemde değil.");
                    var p = transform.Apply(Point(e, (10 + i).ToString(), (20 + i).ToString()));
                    if (face.Count == 0 || p != face[^1]) face.Add(p);
                }
                RemoveClosingDuplicate(face);
                return new(face, true, e.Type);
            case "SPLINE": return Spline(e, transform, token);
            default: return Polyline(e, transform * plane, token);
        }
    }

    private static DxfShape Ellipse(DxfEntity e, DxfTransform tr, bool elliptical)
    {
        var center = tr.Apply(Point(e));
        DxfPoint u, v;
        double start, sweep;
        bool closed;
        if (elliptical)
        {
            var major = Point(e, "11", "21");
            double ratio = Number(e, "40"), direction = Number(e, "230", 1) < 0 ? -1 : 1;
            if (ratio <= 0 || ratio > 1 || Math.Abs(Number(e, "31")) > 1e-9)
                throw new FormatException("Elips eksen oranı veya düzlemi geçersiz.");
            u = tr.Vector(major); v = tr.Vector(new(-major.Y * ratio * direction, major.X * ratio * direction));
            start = Number(e, "41"); double end = Number(e, "42", Math.Tau);
            closed = Math.Abs(Math.Abs(end - start) - Math.Tau) < 1e-7;
            sweep = closed ? Math.Tau : (end - start) % Math.Tau;
        }
        else
        {
            double r = Number(e, "40");
            if (r <= 0) throw new FormatException("Çember yarıçapı pozitif olmalı.");
            u = tr.Vector(new(r, 0)); v = tr.Vector(new(0, r));
            closed = e.Type == "CIRCLE";
            start = Number(e, "50") * Math.PI / 180;
            sweep = closed ? Math.Tau : (Number(e, "51") * Math.PI / 180 - start) % Math.Tau;
        }
        if (sweep < 0) sweep += Math.Tau;
        if (!(sweep > 0)) throw new FormatException("Yayın açısal kapsamı sıfır.");
        double norm = u.X * u.X + u.Y * u.Y + v.X * v.X + v.Y * v.Y;
        double det = Math.Abs(u.X * v.Y - u.Y * v.X);
        if (!(det > 0)) throw new FormatException("Elipsin eksen uzunluğu geçersiz.");
        double a = Math.Sqrt((norm + Math.Sqrt(Math.Max(0, norm * norm - 4 * det * det))) / 2);
        double b = det / a;
        // Exact circle metrics; its polygon is used only in preview or as a fallback for topology.
        bool circle = Math.Abs(a - b) <= 1e-7 * a;
        var steps = (int)Math.Max(4, Math.Ceiling(sweep / (circle && closed ? Math.Tau / 64 : AngularStep)));
        var points = new List<DxfPoint>(steps + 1);
        for (int i = 0; i < (closed ? steps : steps + 1); i++)
        {
            double angle = start + sweep * i / steps;
            var (sin, cos) = Math.SinCos(angle);
            points.Add(new(center.X + u.X * cos + v.X * sin, center.Y + u.Y * cos + v.Y * sin));
        }
        if (!closed) return new(points, false, e.Type);
        double h = Math.Pow((a - b) / (a + b), 2);
        double length = circle ? Math.Tau * a : Math.PI * (a + b) * (1 + 3 * h / (10 + Math.Sqrt(4 - 3 * h)));
        // For very elongated ellipses, integrate the speed; the closed-form approximation loses accuracy.
        if (b / a < .1)
        {
            length = 0;
            const int n = 2048;
            for (int i = 0; i < n; i++)
            {
                double t = (i + .5) * Math.PI / (2 * n);
                length += double.Hypot(a * Math.Sin(t), b * Math.Cos(t));
            }
            length *= Math.Tau / n;
        }
        double extentX = double.Hypot(u.X, v.X), extentY = double.Hypot(u.Y, v.Y);
        return new(points, true, circle ? "CIRCLE" : "ELLIPSE", Math.PI * det, length, a / b, circle ? (center, a) : null, true,
            new(center.X - extentX, center.Y - extentY, center.X + extentX, center.Y + extentY));
    }

    private static DxfShape Polyline(DxfEntity e, DxfTransform tr, CancellationToken token)
    {
        int flags = (int)Number(e, "70");
        if (e.Type == "POLYLINE" && (flags & (2 | 4 | 16 | 64)) != 0)
            throw new FormatException("Ağ veya eğri uydurmalı POLYLINE için düzlemsel çoklu çizgiye dönüştürün.");
        var vertices = new List<(DxfPoint P, double Bulge)>();
        bool classic = e.Type == "POLYLINE", active = !classic;
        double? x = null, y = null; double bulge = 0; double? elevation = null;
        void Flush()
        {
            if (x.HasValue && y.HasValue) vertices.Add((new(x.Value, y.Value), bulge));
            else if (x.HasValue || y.HasValue) throw new FormatException("Çoklu çizgi köşesinde koordinat eksik.");
            x = null; y = null; bulge = 0;
        }
        foreach (var pair in e.Pairs)
        {
            if (pair.Code == "0" && classic) { Flush(); active = pair.Value == "VERTEX"; continue; }
            if (!active) continue;
            switch (pair.Code)
            {
                case "10": Flush(); x = Number(pair); break;
                case "20": y = Number(pair); break;
                case "42": bulge = Number(pair); break;
                case "30" when classic:
                    double z = Number(pair);
                    if (elevation.HasValue && Math.Abs(z - elevation.Value) > 1e-8) throw new FormatException("Çoklu çizgi XY düzlemine paralel değil.");
                    elevation = z; break;
            }
        }
        Flush();
        if (vertices.Count < 2) throw new FormatException("Çoklu çizginin iki geçerli köşesi bulunamadı.");
        bool closed = (flags & 1) != 0 || vertices[0].P == vertices[^1].P;
        if (closed && vertices[0].P == vertices[^1].P) vertices.RemoveAt(vertices.Count - 1);
        var pts = new List<DxfPoint>();
        double arcArea = 0, exactLength = 0;
        DxfPoint origin = vertices[0].P;
        double chordArea = 0;
        for (int i = 0; i < vertices.Count; i++)
        {
            if ((i & 127) == 0) token.ThrowIfCancellationRequested();
            var (a, bulgeAtStart) = vertices[i];
            if (pts.Count == 0 || pts[^1] != tr.Apply(a)) pts.Add(tr.Apply(a));
            if (!closed && i == vertices.Count - 1) break;
            var b = vertices[(i + 1) % vertices.Count].P;
            double dx = b.X - a.X, dy = b.Y - a.Y, dist = double.Hypot(dx, dy);
            if (dist == 0) continue;
            chordArea += ((a.X - origin.X) * (b.Y - origin.Y) - (a.Y - origin.Y) * (b.X - origin.X)) / 2;
            if (Math.Abs(bulgeAtStart) < 1e-12) { exactLength += dist; continue; }
            double theta = 4 * Math.Atan(bulgeAtStart);
            double r = dist * (1 + bulgeAtStart * bulgeAtStart) / (4 * Math.Abs(bulgeAtStart));
            double offset = (1 - bulgeAtStart * bulgeAtStart) / (4 * bulgeAtStart);
            var c = new DxfPoint(a.X + dx / 2 - dy * offset, a.Y + dy / 2 + dx * offset);
            double start = Math.Atan2(a.Y - c.Y, a.X - c.X);
            int n = (int)Math.Ceiling(Math.Abs(theta) / AngularStep);
            for (int j = 1; j < n; j++)
            {
                double angle = start + theta * j / n;
                pts.Add(tr.Apply(new(c.X + r * Math.Cos(angle), c.Y + r * Math.Sin(angle))));
            }
            arcArea += r * r * (theta - Math.Sin(theta)) / 2;
            exactLength += r * Math.Abs(theta);
        }
        return new(pts, closed, e.Type, closed ? Math.Abs((chordArea + arcArea) * tr.Determinant) : null,
            tr.IsSimilarity ? exactLength * double.Hypot(tr.A, tr.C) : null);
    }

    private static DxfShape Spline(DxfEntity e, DxfTransform tr, CancellationToken token)
    {
        int flags = (int)Number(e, "70"), degree = (int)Number(e, "71");
        var x = Values(e, "10"); var y = Values(e, "20");
        var z = Values(e, "30"); var weights = Values(e, "41"); var knots = Values(e, "40");
        if (z.Length > 0 && z.Max() - z.Min() > 1e-8) throw new FormatException("Spline kontrol noktaları aynı yatay düzlemde değil.");
        if (degree < 1 || degree > 25 || x.Length != y.Length || x.Length <= degree || knots.Length != x.Length + degree + 1
            || weights.Length != 0 && weights.Length != x.Length || weights.Any(w => w <= 0)
            || knots.Zip(knots.Skip(1), (a, b) => b < a).Any(v => v))
            throw new FormatException("Spline derecesi, kontrol noktaları, düğümleri veya ağırlıkları eksik/geçersiz. Eğriyi yeniden dışa aktarın.");
        var ox = x[0]; var oy = y[0];
        var control = new (double X, double Y, double W)[x.Length];
        for (int i = 0; i < x.Length; i++)
        {
            double w = weights.Length > 0 ? weights[i] : 1;
            control[i] = ((x[i] - ox) * w, (y[i] - oy) * w, w);
        }
        var temp = new (double X, double Y, double W)[degree + 1];
        DxfPoint Evaluate(int span, double t)
        {
            Array.Copy(control, span - degree, temp, 0, degree + 1);
            for (int r = 1; r <= degree; r++)
                for (int j = degree; j >= r; j--)
                {
                    int i = span - degree + j;
                    double den = knots[i + degree + 1 - r] - knots[i];
                    double q = den > 0 ? (t - knots[i]) / den : 0;
                    var a = temp[j - 1]; var b = temp[j];
                    temp[j] = ((1 - q) * a.X + q * b.X, (1 - q) * a.Y + q * b.Y, (1 - q) * a.W + q * b.W);
                }
            var h = temp[degree];
            return tr.Apply(new(ox + h.X / h.W, oy + h.Y / h.W));
        }
        var points = new List<DxfPoint>();
        var bounds = DxfBounds.From(x.Zip(y, (vx, vy) => tr.Apply(new(vx, vy))).ToArray());
        double tolerance = Math.Max(bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY) * 1e-5;
        void Sample(int span, double a, double b, DxfPoint p, DxfPoint q, int level)
        {
            token.ThrowIfCancellationRequested();
            double mid = (a + b) * .5; var m = Evaluate(span, mid);
            var v1 = Evaluate(span, (3 * a + b) * .25); var v2 = Evaluate(span, (a + 3 * b) * .25);
            double error = Math.Max(ChordDistance(m, p, q), Math.Max(ChordDistance(v1, p, q), ChordDistance(v2, p, q)));
            if (error <= tolerance || level >= 18) { points.Add(q); return; }
            Sample(span, a, mid, p, m, level + 1); Sample(span, mid, b, m, q, level + 1);
        }
        for (int span = degree; span < x.Length; span++)
        {
            if (knots[span + 1] <= knots[span]) continue;
            double a = knots[span], b = knots[span + 1]; var p = Evaluate(span, a); var q = Evaluate(span, b);
            if (points.Count == 0) points.Add(p);
            Sample(span, a, b, p, q, 0);
        }
        if (points.Count < 2) throw new FormatException("Spline parametre aralığı boş.");
        bool close = DxfPoint.Distance(points[0], points[^1]) <= tolerance;
        if ((flags & 3) != 0 && !close) throw new FormatException("Kapalı spline uçları birleşmiyor. Kontrol noktalarını ve düğüm dizisini doğrulayın.");
        if (close) points.RemoveAt(points.Count - 1);
        return new(points, close, e.Type);
    }

    private static double ChordDistance(DxfPoint p, DxfPoint a, DxfPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, d2 = dx * dx + dy * dy;
        if (d2 == 0) return DxfPoint.Distance(p, a);
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / d2, 0, 1);
        return double.Hypot(p.X - a.X - t * dx, p.Y - a.Y - t * dy);
    }
    private static double[] Values(DxfEntity e, string key) => e.Pairs.Where(p => p.Code == key).Select(Number).ToArray();
    private static void RemoveClosingDuplicate(List<DxfPoint> points)
    {
        if (points.Count > 1 && points[0] == points[^1]) points.RemoveAt(points.Count - 1);
    }
}
