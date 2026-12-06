using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.Controls;

public class PanelPreviewControl : Control
{
    public static readonly StyledProperty<IEnumerable<LayerViewModel>?> LayersProperty =
        AvaloniaProperty.Register<PanelPreviewControl, IEnumerable<LayerViewModel>?>(nameof(Layers));

    public IEnumerable<LayerViewModel>? Layers
    {
        get => GetValue(LayersProperty);
        set => SetValue(LayersProperty, value);
    }

    private readonly HashSet<LayerViewModel> subscribed = [];
    private INotifyCollectionChanged? collection;
    private bool attached;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        attached = true;
        RefreshSubscriptions();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false;
        RefreshSubscriptions();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LayersProperty) RefreshSubscriptions();
    }

    private void RefreshSubscriptions()
    {
        if (collection != null) collection.CollectionChanged -= CollectionChanged;
        collection = attached ? Layers as INotifyCollectionChanged : null;
        if (collection != null) collection.CollectionChanged += CollectionChanged;
        foreach (var layer in subscribed) layer.LayerChanged -= LayerChanged;
        subscribed.Clear();
        if (attached && Layers != null)
        {
            foreach (var layer in Layers)
                if (subscribed.Add(layer)) layer.LayerChanged += LayerChanged;
        }
        InvalidateVisual();
    }

    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshSubscriptions();
    private void LayerChanged(object? sender, EventArgs e) => InvalidateVisual();

    private sealed record Sheet(LayerViewModel Layer, double Width, double Height, double Front, double Back);
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#08111B"));
    private static readonly IBrush ApertureBrush = new SolidColorBrush(Color.Parse("#0A1620"), .82);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var viewport = new Rect(Bounds.Size);
        context.FillRectangle(BackgroundBrush, viewport);
        var layers = Layers?.ToArray();
        if (layers is not { Length: > 0 } || viewport.Width <= 8 || viewport.Height <= 8) return;
        var reference = layers.Select(layer => Dimensions(layer.Analysis)).FirstOrDefault(size => size.HasValue) ?? new Size(600, 600);
        var sheets = new List<Sheet>(layers.Length);
        var projected = new List<Point>(8 * layers.Length);
        double depth = 0;
        foreach (var layer in layers)
        {
            var size = Dimensions(layer.Analysis) ?? reference;
            var sheet = new Sheet(layer, size.Width, size.Height, depth, depth + layer.Thickness);
            sheets.Add(sheet);
            foreach (double z in new[] { sheet.Front, sheet.Back })
                foreach (double x in new[] { -sheet.Width / 2, sheet.Width / 2 })
                    foreach (double y in new[] { -sheet.Height / 2, sheet.Height / 2 })
                        projected.Add(Project(x, y, z));
            depth = sheet.Back;
        }
        double xmin = projected.Min(p => p.X), xmax = projected.Max(p => p.X);
        double ymin = projected.Min(p => p.Y), ymax = projected.Max(p => p.Y);
        double scale = Math.Min((viewport.Width - 8) / (xmax - xmin), (viewport.Height - 8) / (ymax - ymin)) * .94;
        var offset = new Vector((viewport.Width - (xmin + xmax) * scale) / 2, (viewport.Height - (ymin + ymax) * scale) / 2);
        Point Screen(double x, double y, double z) => Project(x, y, z) * scale + offset;
        using var clip = context.PushClip(viewport);
        for (int i = sheets.Count - 1; i >= 0; i--)
        {
            var sheet = sheets[i];
            var front = FacePose(sheet, sheet.Front, Screen);
            var back = FacePose(sheet, sheet.Back, Screen);
            var brush = Material(sheet.Layer);
            if (sheet.Layer.Analysis is { PanelBounds: not null } dxf)
            {
                PanelContourView.DrawFace(context, dxf, back.Origin, back.Right, back.Bottom, brush, false);
                var bounds = dxf.PanelBounds.Value;
                foreach (var contour in dxf.PreviewContours.Where(c => c.Kind is DxfContourKind.Panel or DxfContourKind.Island))
                {
                    var face = contour.Points.Select(p => At(front, (p.X - bounds.MinX) / (bounds.MaxX - bounds.MinX),
                        (bounds.MaxY - p.Y) / (bounds.MaxY - bounds.MinY))).ToArray();
                    DrawSides(context, face, back.Origin - front.Origin, brush);
                }
                PanelContourView.DrawFace(context, dxf, front.Origin, front.Right, front.Bottom, brush, false);
            }
            else
            {
                var face = new[] { front.Origin, front.Right, At(front, 1, 1), front.Bottom };
                DrawSides(context, face, back.Origin - front.Origin, brush);
                DrawPolygon(context, face, brush);
                if (sheet.Layer.IsPerforated) DrawRegularHoles(context, sheet, front);
            }
        }
    }

    private static Size? Dimensions(DxfAnalysisResult? dxf)
    {
        if (dxf?.PanelBounds is not { } b) return null;
        double width = (b.MaxX - b.MinX) * dxf.UnitScaleToMeters * 1000, height = (b.MaxY - b.MinY) * dxf.UnitScaleToMeters * 1000;
        return width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height) ? new Size(width, height) : null;
    }

    // Local X and Y span the sheet; Z increases from its room-facing surface toward the rigid backing.
    private static Point Project(double x, double y, double z) => new(x - .20 * y + .52 * z, .16 * x + .80 * y - .52 * z);
    private readonly record struct Pose(Point Origin, Point Right, Point Bottom);
    private static Pose FacePose(Sheet s, double z, Func<double, double, double, Point> project)
        => new(project(-s.Width / 2, -s.Height / 2, z), project(s.Width / 2, -s.Height / 2, z), project(-s.Width / 2, s.Height / 2, z));
    private static Point At(Pose p, double u, double v) => p.Origin + (p.Right - p.Origin) * u + (p.Bottom - p.Origin) * v;

    private static void DrawSides(DrawingContext dc, IReadOnlyList<Point> face, Vector depth, IBrush brush)
    {
        if (depth.Length < .3 || face.Count < 3) return;
        double area = 0;
        for (int i = 0; i < face.Count; i++)
        {
            var a = face[i]; var b = face[(i + 1) % face.Count];
            area += a.X * b.Y - b.X * a.Y;
        }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (int i = 0; i < face.Count; i++)
            {
                var a = face[i]; var b = face[(i + 1) % face.Count]; var edge = b - a;
                if ((edge.X * depth.Y - edge.Y * depth.X) * area >= 0) continue;
                g.BeginFigure(a, true);
                g.LineTo(b); g.LineTo(b + depth); g.LineTo(a + depth); g.EndFigure(true);
            }
        }
        dc.DrawGeometry(brush, null, geometry);
    }

    private static void DrawPolygon(DrawingContext dc, IReadOnlyList<Point> points, IBrush brush)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], true);
            for (int i = 1; i < points.Count; i++) path.LineTo(points[i]);
            path.EndFigure(true);
        }
        dc.DrawGeometry(brush, new Pen(new SolidColorBrush(Colors.White, .25), 1), geometry);
    }

    private static void DrawRegularHoles(DrawingContext dc, Sheet sheet, Pose face)
    {
        double pitch = sheet.Layer.HoleSpacing, radius = sheet.Layer.HoleDiameter / 2;
        if (pitch <= 0 || radius <= 0 || sheet.Layer.OpenAreaRatio <= 0) return;
        bool staggered = sheet.Layer.HolePatternName == "Şaşırtmalı";
        double rowPitch = staggered ? pitch * Math.Sqrt(3) / 2 : pitch;
        Vector x = (face.Right - face.Origin) / sheet.Width;
        Vector y = (face.Bottom - face.Origin) / sheet.Height;
        using var transform = dc.PushTransform(new Matrix(x.X, x.Y, y.X, y.Y, face.Origin.X, face.Origin.Y));
        if (Math.Min(x.Length * pitch, y.Length * rowPitch) < 3 || sheet.Width / pitch * sheet.Height / rowPitch > 6000)
        {
            using var opacity = dc.PushOpacity(Math.Clamp(sheet.Layer.OpenAreaRatio / 100, 0, 1));
            dc.FillRectangle(ApertureBrush, new Rect(0, 0, sheet.Width, sheet.Height));
            return;
        }
        int row = 0;
        for (double cy = rowPitch / 2; cy + radius <= sheet.Height; cy += rowPitch, row++)
        {
            if (cy < radius) continue;
            double start = staggered && (row & 1) != 0 ? pitch : pitch / 2;
            for (double cx = start; cx + radius <= sheet.Width; cx += pitch)
                if (cx >= radius) dc.DrawEllipse(ApertureBrush, null, new Point(cx, cy), radius, radius);
        }
    }

    private static IBrush Material(LayerViewModel l)
    {
        double opacity = l.IsIncludedInCalculation ? 1 : .35;
        if (l.IsAir) return new SolidColorBrush(Colors.LightBlue, .13 * opacity);
        if (l.IsPorous) return new SolidColorBrush(Color.Parse("#4A90E2"), .85 * opacity);
        if (l.IsFabric) return new SolidColorBrush(Color.Parse("#D8EEFF"), .70 * opacity);
        return new SolidColorBrush(Color.Parse("#70C8A8"), .95 * opacity);
    }
}
