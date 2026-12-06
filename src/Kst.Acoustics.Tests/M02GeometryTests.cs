using System.Globalization;
using Kst.Acoustics.Core.PanelDesign;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M02GeometryTests
{
    [Fact]
    public void SlotOrientationAndWorldOriginDoNotChangeAcousticGeometry()
    {
        DxfOpening Slot(double angle, double origin)
        {
            var (sin, cos) = Math.SinCos(angle);
            (double X, double Y)[] corners = [(-15, -1.5), (15, -1.5), (15, 1.5), (-15, 1.5)];
            var rotated = corners.Select(p => (origin + 50 + p.X * cos - p.Y * sin, origin + 50 + p.X * sin + p.Y * cos)).ToArray();
            return Assert.Single(Parse(Rect(origin, origin, 100, 100) + Poly(rotated)).Openings!);
        }
        var a = Slot(0, 0); var b = Slot(Math.PI / 4, 0); var c = Slot(Math.PI / 4, 4e6);
        Assert.Equal(10, a.AspectRatio, 8);
        Assert.Equal(a.AspectRatio, b.AspectRatio, 8);
        Assert.Equal(a.HydraulicDiameter, c.HydraulicDiameter, 8);
        double offset = 4e6;
        Assert.Equal(.04, Parse(Rect(offset, offset, .1, .1) + Rect(offset + .03, offset + .03, .02, .02)).OpenAreaRatio, 8);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void SignedBulgesRetainTheAnalyticCircle(int sign)
    {
        var arc = P(0, "LWPOLYLINE", 70, 1, 10, 40, 20, 50, 42, sign, 10, 60, 20, 50, 42, sign);
        var r = Parse(Rect(0, 0, 100, 100) + arc);
        var h = Assert.Single(r.Openings!);
        Assert.Equal(100 * Math.PI, h.Area, 10);
        Assert.Equal(20 * Math.PI, h.Perimeter, 10);
        Assert.True(r.PreviewContours.Single(s => s.Kind == DxfContourKind.Opening).Points.Count > 10);
    }

    [Fact]
    public void ClassicPolylineSkipsHeaderPointAndBlankValuesStayPaired()
    {
        var classic = P(0, "POLYLINE", 66, 1, 10, 0, 20, 0, 30, 0, 70, 1)
            + string.Concat(new[] { (1000, 1000), (1100, 1000), (1100, 1100), (1000, 1100) }
                .Select(p => P(0, "VERTEX", 10, p.Item1, 20, p.Item2, 30, 0))) + P(0, "SEQEND");
        var r = Parse(classic + Circle(1050, 1050, 5), header: P(9, "$MENU", 1, ""));
        Assert.False(r.HasGeometryErrors);
        Assert.Equal(10000, r.TotalArea);
        Assert.Equal(25 * Math.PI, r.OpenArea, 10);
    }

    [Fact]
    public void InsertUsesBlockBasePointRotationAnisotropicScaleAndArraySpacing()
    {
        var blocks = P(0, "SECTION", 2, "BLOCKS", 0, "BLOCK", 2, "cut", 10, 2, 20, 3)
            + Circle(3, 3, 1) + P(0, "ENDBLK", 0, "BLOCK", 2, "unused") + Circle(20, 20, 8) + P(0, "ENDBLK", 0, "ENDSEC");
        var insert = P(0, "INSERT", 2, "cut", 10, 50, 20, 50, 41, 2, 42, 1, 50, 90, 70, 2, 71, 1, 44, 10);
        var r = Parse(Rect(0, 0, 100, 100) + insert, blocks);
        Assert.False(r.HasGeometryErrors);
        Assert.Equal(2, r.HoleCount);
        Assert.Equal(4 * Math.PI, r.OpenArea, 8);
        var extents = r.PreviewContours.Where(s => s.Kind == DxfContourKind.Opening).OrderBy(s => s.Points.Min(p => p.Y)).ToArray();
        Assert.Equal(49, extents[0].Points.Min(p => p.X), 8);
        Assert.Equal(50, extents[0].Points.Min(p => p.Y), 8);
        Assert.Equal(64, extents[1].Points.Max(p => p.Y), 8);
        Assert.All(r.Openings!, o => Assert.Equal(2, o.AspectRatio, 8));
    }

    [Fact]
    public void NestedAndRecursiveBlocksHaveDefinedResults()
    {
        var defs = P(0, "SECTION", 2, "BLOCKS", 0, "BLOCK", 2, "A") + Circle(0, 0, 2) + P(0, "ENDBLK", 0, "BLOCK", 2, "B",
            0, "INSERT", 2, "A", 10, 2, 20, 3, 0, "ENDBLK", 0, "BLOCK", 2, "cycle", 0, "INSERT", 2, "cycle", 0, "ENDBLK", 0, "ENDSEC");
        var good = Parse(Rect(0, 0, 100, 100) + P(0, "INSERT", 2, "B", 10, 15, 20, 20), defs);
        Assert.False(good.HasGeometryErrors);
        Assert.Equal(4 * Math.PI, good.OpenArea, 8);
        var bad = Parse(Rect(0, 0, 100, 100) + P(0, "INSERT", 2, "cycle"), defs);
        Assert.True(bad.HasGeometryErrors);
    }

    [Fact]
    public void CrossingsAreRejectedAndNestingDrivesBothIslandDisplayAndHydraulicArea()
    {
        var panel = Rect(0, 0, 100, 100);
        var overlap = Parse(panel + Rect(20, 20, 20, 20) + Rect(30, 20, 20, 20));
        Assert.True(overlap.HasGeometryErrors);
        Assert.Empty(overlap.Openings!);
        Assert.NotEmpty(overlap.WithUnitScale(.01).DiagnosticMessages);
        var bridge = Parse(Poly((0, 0), (100, 0), (100, 100), (70, 100), (70, 30), (30, 30), (30, 100), (0, 100)) + Rect(10, 50, 80, 10));
        Assert.True(bridge.HasGeometryErrors);
        var nested = Parse(panel + Circle(50, 50, 20) + Circle(50, 50, 10) + Circle(50, 50, 5));
        Assert.False(nested.HasGeometryErrors);
        Assert.Equal(new[] { DxfContourKind.Panel, DxfContourKind.Opening, DxfContourKind.Island, DxfContourKind.Opening },
            nested.PreviewContours.Select(c => c.Kind).ToArray());
        Assert.Equal(325 * Math.PI, nested.OpenArea, 8);
        Assert.Equal(60 * Math.PI, nested.Openings![0].Perimeter, 8);
    }

    [Fact]
    public void RationalQuadraticSplineIsEvaluatedAndWrappedEllipseIsAGuide()
    {
        (int X, int Y)[] cp = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1), (1, 0)];
        var spline = P(0, "SPLINE", 70, 5, 71, 2, 72, 12, 73, 9)
            + string.Concat(new[] { 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 4 }.Select(v => P(40, v)))
            + string.Concat(cp.Select((_, i) => P(41, i % 2 == 0 ? 1 : Math.Sqrt(.5))))
            + string.Concat(cp.Select(p => P(10, 50 + p.X * 10, 20, 50 + p.Y * 10, 30, 0)));
        var arc = P(0, "ELLIPSE", 10, 30, 20, 20, 11, 10, 21, 0, 40, .5, 41, 5.5, 42, .5);
        var r = Parse(Rect(0, 0, 100, 100) + spline + arc);
        Assert.False(r.HasGeometryErrors);
        Assert.InRange(Math.Abs(r.OpenArea - 100 * Math.PI), 0, .01);
        Assert.Equal(1, r.HoleCount);
        Assert.False(Assert.Single(r.PreviewContours.Where(c => c.Kind == DxfContourKind.Guide)).Closed);
    }

    [Fact]
    public void CancelledImportStopsBeforeReturningResults()
    {
        var cts = new CancellationTokenSource();
        var feedback = new InlineProgress(p => { if (p >= .25) cts.Cancel(); });
        Assert.Throws<OperationCanceledException>(() => new DxfPanelParser().Parse(PanelTemplateDxfBuilder.Build600x600MillimeterTemplate(), cts.Token, feedback));
    }

    private sealed class InlineProgress(Action<double> notify) : IProgress<double>
    {
        public void Report(double value) => notify(value);
    }

    private static DxfAnalysisResult Parse(string body, string blocks = "", string header = "")
        => new DxfPanelParser().Parse(P(0, "SECTION", 2, "HEADER", 9, "$INSUNITS", 70, 4) + header + P(0, "ENDSEC")
            + blocks + P(0, "SECTION", 2, "ENTITIES") + body + P(0, "ENDSEC", 0, "EOF"));
    private static string Rect(double x, double y, double w, double h) => Poly((x, y), (x + w, y), (x + w, y + h), (x, y + h));
    private static string Circle(double x, double y, double r) => P(0, "CIRCLE", 10, x, 20, y, 40, r);
    private static string Poly(params (double X, double Y)[] points) => P(0, "LWPOLYLINE", 70, 1, 90, points.Length)
        + string.Concat(points.Select(p => P(10, p.X, 20, p.Y)));
    private static string P(params object[] values) => string.Join("\n", values.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))) + "\n";
}
