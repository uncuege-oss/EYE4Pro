using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Controls;

public enum NoiseBarrierPlanTool { Select, Point, Line, Traffic, Barrier }

public sealed partial class NoiseBarrierPreviewControl : Control
{
    public static readonly StyledProperty<NoiseBarrierProject?> ProjectProperty =
        AvaloniaProperty.Register<NoiseBarrierPreviewControl, NoiseBarrierProject?>(nameof(Project));
    public static readonly StyledProperty<int> SceneRevisionProperty =
        AvaloniaProperty.Register<NoiseBarrierPreviewControl, int>(nameof(SceneRevision));
    public static readonly StyledProperty<ReceiverPoint?> SelectedReceiverProperty =
        AvaloniaProperty.Register<NoiseBarrierPreviewControl, ReceiverPoint?>(nameof(SelectedReceiver));
    public static readonly StyledProperty<NoiseSource?> SelectedSourceProperty =
        AvaloniaProperty.Register<NoiseBarrierPreviewControl, NoiseSource?>(nameof(SelectedSource));
    public static readonly StyledProperty<BarrierModel?> SelectedBarrierProperty =
        AvaloniaProperty.Register<NoiseBarrierPreviewControl, BarrierModel?>(nameof(SelectedBarrier));

    public NoiseBarrierProject? Project { get => GetValue(ProjectProperty); set => SetValue(ProjectProperty, value); }
    public int SceneRevision { get => GetValue(SceneRevisionProperty); set => SetValue(SceneRevisionProperty, value); }
    public ReceiverPoint? SelectedReceiver { get => GetValue(SelectedReceiverProperty); set => SetValue(SelectedReceiverProperty, value); }
    public NoiseSource? SelectedSource { get => GetValue(SelectedSourceProperty); set => SetValue(SelectedSourceProperty, value); }
    public BarrierModel? SelectedBarrier { get => GetValue(SelectedBarrierProperty); set => SetValue(SelectedBarrierProperty, value); }

    public bool IsPlanView { get; private set; }
    public NoiseBarrierPlanTool Tool { get; private set; }
    public NoiseBarrierDisplayMetric Metric { get; private set; }
    public double? ImprovementThreshold { get; private set; }

    private double _zoom = 1, _azimuth = -Math.PI / 4, _elevation = 0.75;
    private Vector _pan;
    private Point? _lineStart, _cursorWorld;
    private NoiseBarrierProject? _heatmapProject;
    private Dictionary<double, (double Lower, double Upper)> _columnBounds = [];
    private Dictionary<double, (double Lower, double Upper)> _rowBounds = [];
    private static readonly IBrush BackgroundBrush = Brush.Parse("#091521");
    private static readonly IPen BuildingPen = new Pen(Brush.Parse("#83ACCD"), 1);
    private static readonly IPen SelectedPen = new Pen(Brushes.White, 2);
    private static readonly IPen RoutePen = new Pen(Brush.Parse("#80EEFF"), 2);

    static NoiseBarrierPreviewControl() => AffectsRender<NoiseBarrierPreviewControl>(
        ProjectProperty, SceneRevisionProperty, SelectedReceiverProperty, SelectedBarrierProperty, SelectedSourceProperty);

    public void Fit()
    {
        _zoom = 1;
        _pan = default;
        InvalidateVisual();
    }

    public void SetMode(bool plan, NoiseBarrierPlanTool tool)
    {
        if (IsPlanView != plan) { IsPlanView = plan; Fit(); }
        Tool = tool;
        _lineStart = null;
        InvalidateVisual();
    }

    public void SetMetric(NoiseBarrierDisplayMetric metric, double? threshold)
    {
        Metric = metric;
        ImprovementThreshold = threshold;
        InvalidateVisual();
    }

    private sealed record Frame(double Scale, double X, double Y, double Cos, double Sin, double Vertical, double Depth, bool Plan)
    {
        public Point Map(double x, double y, double z) => Plan
            ? new Point(X + Scale * x, Y - Scale * y)
            : new Point(X + Scale * (x * Cos - y * Sin), Y - Scale * (z * Vertical + (x * Sin + y * Cos) * Depth));
        public Point PlanWorld(Point point) => new((point.X - X) / Scale, (Y - point.Y) / Scale);
    }

    private Frame GetFrame(NoiseBarrierProject project)
    {
        if (_dragFrame is not null) return _dragFrame;
        var unit = new Frame(1, 0, 0, Math.Cos(_azimuth), Math.Sin(_azimuth), Math.Sin(_elevation), Math.Cos(_elevation), IsPlanView);
        var b = project.Building;
        double minX = double.PositiveInfinity, minY = minX, maxX = double.NegativeInfinity, maxY = maxX;
        void Include(double x, double y, double z)
        {
            var p = unit.Map(x, y, z);
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) return;
            minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
            minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
        }
        foreach (double x in new[] { b.CenterX - b.Width / 2, b.CenterX + b.Width / 2 })
            foreach (double y in new[] { b.CenterY - b.FacadeReceiverOffset, b.CenterY + b.Depth })
            { Include(x, y, b.BaseZ); Include(x, y, b.BaseZ + b.Height); }
        foreach (var s in project.Sources)
        {
            Include(s.X, s.Y, s.Z);
            if (s.IsLineLike) Include(s.XEnd, s.YEnd, s.Z);
        }
        foreach (var barrier in project.Barriers)
            foreach (double x in new[] { barrier.CenterX - barrier.Length / 2, barrier.CenterX + barrier.Length / 2 })
            {
                var y = NoiseBarrierGeometry.BarrierY(project, barrier);
                Include(x, y, barrier.BaseZ); Include(x, y, barrier.BaseZ + barrier.Height);
            }
        if (!double.IsFinite(minX)) return unit;
        double scale = Math.Max(0.001, Math.Min(Math.Max(1, Bounds.Width - 52) / Math.Max(5, maxX - minX),
            Math.Max(1, Bounds.Height - 96) / Math.Max(5, maxY - minY))) * _zoom;
        return unit with
        {
            Scale = scale,
            X = Bounds.Width / 2 + _pan.X - (minX + maxX) * scale / 2,
            Y = Bounds.Height / 2 + _pan.Y - (minY + maxY) * scale / 2
        };
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (Project is not { } project || Bounds.Width < 25 || Bounds.Height < 40) return;
        var f = GetFrame(project);
        var b = project.Building;
        double x0 = b.CenterX - b.Width / 2, x1 = b.CenterX + b.Width / 2;
        double y0 = b.CenterY, y1 = b.CenterY + b.Depth, z0 = b.BaseZ, z1 = z0 + b.Height;
        if (!IsPlanView)
        {
            Face(context, Brush.Parse("#274459"), BuildingPen, f.Map(x1, y0, z0), f.Map(x1, y1, z0), f.Map(x1, y1, z1), f.Map(x1, y0, z1));
            Face(context, Brush.Parse("#1E384C"), BuildingPen, f.Map(x0, y0, z0), f.Map(x1, y0, z0), f.Map(x1, y0, z1), f.Map(x0, y0, z1));
        }
        Face(context, Brush.Parse("#354F64"), BuildingPen, f.Map(x0, y0, z1), f.Map(x1, y0, z1), f.Map(x1, y1, z1), f.Map(x0, y1, z1));
        if (IsPlanView) Label(context, $"Cephe  Y {b.CenterY:0.##} m", f.Map(x0, y0, z0) + new Vector(2, -17));
        DrawReceivers(context, project, f);
        foreach (var barrier in project.Barriers)
        {
            var y = NoiseBarrierGeometry.BarrierY(project, barrier);
            var l = barrier.CenterX - barrier.Length / 2;
            var r = barrier.CenterX + barrier.Length / 2;
            var top = barrier.BaseZ + barrier.Height;
            var stroke = ReferenceEquals(barrier, SelectedBarrier) ? SelectedPen :
                new Pen(barrier.IsEnabled ? Brush.Parse("#72AEFF") : Brushes.SlateGray, 2);
            Face(context, barrier.IsEnabled ? Brush.Parse("#85527B9D") : Brush.Parse("#555E6E77"), stroke,
                f.Map(l, y, barrier.BaseZ), f.Map(r, y, barrier.BaseZ), f.Map(r, y, top), f.Map(l, y, top));
            if (IsPlanView && ReferenceEquals(barrier, SelectedBarrier))
                Label(context, $"{barrier.Name}  {barrier.DistanceFromBuilding:0.##} m", f.Map(l, y, top) + new Vector(1, 3));
        }
        foreach (var s in project.Sources)
        {
            var start = f.Map(s.X, s.Y, s.Z);
            var brush = s.IsEnabled ? Brush.Parse("#FF9D69") : Brushes.SlateGray;
            if (s.IsLineLike)
            {
                var end = f.Map(s.XEnd, s.YEnd, s.Z);
                var pen = new Pen(brush, s.IsTraffic ? 4 : 2);
                context.DrawLine(pen, start, end);
                if (IsPlanView)
                {
                    var direction = new Vector(end.X - start.X, end.Y - start.Y);
                    if (direction.Length > 20)
                    {
                        direction /= direction.Length;
                        var tip = new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2);
                        var wing = new Vector(-direction.Y, direction.X) * 3;
                        context.DrawLine(pen, tip, tip - direction * 7 + wing);
                        context.DrawLine(pen, tip, tip - direction * 7 - wing);
                    }
                }
                context.DrawRectangle(brush, ReferenceEquals(s, SelectedSource) ? SelectedPen : null, new Rect(end.X - 3, end.Y - 3, 6, 6));
            }
            context.DrawEllipse(brush, ReferenceEquals(s, SelectedSource) ? SelectedPen : null, start, 5, 5);
        }
        if (SelectedReceiver is { HasResult: true, DiffractionPath: { Count: > 1 } route } selected &&
            project.Receivers.Contains(selected))
        {
            for (int i = 1; i < route.Count; i++)
                context.DrawLine(RoutePen, f.Map(route[i - 1].X, route[i - 1].Y, route[i - 1].Z), f.Map(route[i].X, route[i].Y, route[i].Z));
            Label(context, $"R{selected.Id} · hesaplanan kırınım yolu", new Point(8, Bounds.Height - 52));
        }
        if (_lineStart is Point first && _cursorWorld is Point last)
            context.DrawLine(RoutePen, f.Map(first.X, first.Y, 0), f.Map(last.X, last.Y, 0));
        DrawLegend(context);
        if (IsPlanView)
        {
            string hint = Tool switch
            {
                NoiseBarrierPlanTool.Select => "Sürükle: konum veya uç",
                NoiseBarrierPlanTool.Barrier => "Bariyer merkezine tıklayın",
                NoiseBarrierPlanTool.Point => "Kaynak konumuna tıklayın",
                _ => _lineStart.HasValue ? "İkinci uca tıklayın" : "İlk uca tıklayın"
            };
            if (_cursorWorld is Point p) hint += $"   X {p.X:0.#}  Y {p.Y:0.#} m";
            Label(context, hint, new Point(6, 4));
        }
    }

    private void DrawReceivers(DrawingContext context, NoiseBarrierProject project, Frame f)
    {
        if (!IsPlanView && !ReferenceEquals(project, _heatmapProject))
        {
            var b = project.Building;
            _columnBounds = CellBoundaries(project.Receivers.Select(r => r.X), b.CenterX - b.Width / 2, b.CenterX + b.Width / 2);
            _rowBounds = CellBoundaries(project.Receivers.Select(r => r.Z), b.BaseZ, b.BaseZ + b.Height);
            _heatmapProject = project;
        }
        foreach (var r in project.Receivers)
        {
            var p = f.Map(r.X, r.Y, r.Z);
            double value = Metric switch
            {
                NoiseBarrierDisplayMetric.WithBarrier => r.TotalDbAWithBarrier,
                NoiseBarrierDisplayMetric.WithoutBarrier => r.TotalDbANoBarrier,
                _ => r.InsertionLoss
            };
            var color = r.HasResult ? MetricColor(value) : Colors.SlateGray;
            if (!IsPlanView && r.HasResult)
            {
                var (x0, x1) = _columnBounds[r.X];
                var (z0, z1) = _rowBounds[r.Z];
                Face(context, new SolidColorBrush(color, 0.60), null,
                    f.Map(x0, r.Y, z0), f.Map(x1, r.Y, z0), f.Map(x1, r.Y, z1), f.Map(x0, r.Y, z1));
            }
            bool highlight = ImprovementThreshold is double threshold && r.HasResult && r.InsertionLoss < threshold;
            context.DrawEllipse(new SolidColorBrush(color), highlight ? new Pen(Brushes.Magenta, 2) : null, p, 3, 3);
        }
        if (SelectedReceiver is { } selected && project.Receivers.Contains(selected))
            context.DrawEllipse(null, SelectedPen, f.Map(selected.X, selected.Y, selected.Z), 6, 6);
    }

    private static Dictionary<double, (double, double)> CellBoundaries(IEnumerable<double> coordinates, double min, double max)
    {
        var positions = coordinates.Distinct().Order().ToArray();
        var cells = new Dictionary<double, (double, double)>(positions.Length);
        for (int i = 0; i < positions.Length; i++)
        {
            double lower = i == 0 ? min : (positions[i - 1] + positions[i]) / 2;
            double upper = i == positions.Length - 1 ? max : (positions[i] + positions[i + 1]) / 2;
            cells.Add(positions[i], (lower, upper));
        }
        return cells;
    }

    private Color MetricColor(double value)
    {
        bool improvement = Metric == NoiseBarrierDisplayMetric.Improvement;
        double t = improvement ? 1 - Math.Clamp(value / 15, 0, 1) : Math.Clamp((value - 30) / 50, 0, 1);
        return Color.FromRgb((byte)(255 * Math.Min(1, 2 * t)), (byte)(255 * Math.Min(1, 2 * (1 - t))), 55);
    }

    private void DrawLegend(DrawingContext context)
    {
        bool il = Metric == NoiseBarrierDisplayMetric.Improvement;
        double y = Bounds.Height - 32, width = Math.Max(25, Math.Min(160, Bounds.Width - 25));
        for (int i = 0; i < 24; i++)
        {
            var color = MetricColor(il ? 15 * i / 23d : 30 + 50 * i / 23d);
            context.FillRectangle(new SolidColorBrush(color), new Rect(8 + width * i / 24, y, width / 24 + 0.5, 5));
        }
        Label(context, il ? "0" : "30", new Point(8, y + 5));
        Label(context, il ? "7,5" : "55", new Point(5 + width / 2, y + 5));
        Label(context, il ? "15 dB IL" : "80 dB(A)", new Point(width - 12, y + 5));
    }

    private static void Face(DrawingContext context, IBrush fill, IPen? border, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], true);
            foreach (var p in points.AsSpan(1)) path.LineTo(p);
            path.EndFigure(true);
        }
        context.DrawGeometry(fill, border, geometry);
    }

    private static void Label(DrawingContext context, string text, Point position) =>
        context.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11,
            Brushes.WhiteSmoke), position);
}
