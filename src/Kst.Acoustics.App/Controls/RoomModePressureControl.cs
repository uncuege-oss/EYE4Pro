using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Kst.Acoustics.Core.RoomModes;

namespace Kst.Acoustics.App.Controls;

public sealed class RoomModePressureControl : Control
{
    public static readonly StyledProperty<List<PressurePoint>?> PointsProperty =
        AvaloniaProperty.Register<RoomModePressureControl, List<PressurePoint>?>(nameof(Points));
    public static readonly StyledProperty<double> RoomLengthXProperty =
        AvaloniaProperty.Register<RoomModePressureControl, double>(nameof(RoomLengthX), 5);
    public static readonly StyledProperty<double> RoomLengthYProperty =
        AvaloniaProperty.Register<RoomModePressureControl, double>(nameof(RoomLengthY), 4);
    public static readonly StyledProperty<double> RoomLengthZProperty =
        AvaloniaProperty.Register<RoomModePressureControl, double>(nameof(RoomLengthZ), 3);
    public static readonly StyledProperty<RoomMode?> ModeProperty =
        AvaloniaProperty.Register<RoomModePressureControl, RoomMode?>(nameof(Mode));

    public List<PressurePoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public double RoomLengthX { get => GetValue(RoomLengthXProperty); set => SetValue(RoomLengthXProperty, value); }
    public double RoomLengthY { get => GetValue(RoomLengthYProperty); set => SetValue(RoomLengthYProperty, value); }
    public double RoomLengthZ { get => GetValue(RoomLengthZProperty); set => SetValue(RoomLengthZProperty, value); }
    public RoomMode? Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    private static readonly IBrush BackgroundBrush = Brush.Parse("#0C1624");
    private static readonly IPen EdgePen = new Pen(Brush.Parse("#7B96B1"), 1);
    private readonly Dictionary<(RoomAxis Axis, bool Upper), WriteableBitmap> _faces = [];
    private bool _facesPrepared;
    private WriteableBitmap? _slice;
    private bool _slicePrepared;
    private RoomAxis? _sliceAxis;
    private double _sliceFraction = 0.5;
    private double _zoom = 1, _azimuth = 0.8, _elevation = 0.5;
    private Vector _pan;
    private Point? _lastPointer;
    private bool _rotate;

    static RoomModePressureControl() => AffectsRender<RoomModePressureControl>(
        PointsProperty, RoomLengthXProperty, RoomLengthYProperty, RoomLengthZProperty, ModeProperty);

    public RoomModePressureControl() => ClipToBounds = true;

    public void SetSlice(RoomAxis? axis, double fraction)
    {
        if (_sliceAxis == axis && _sliceFraction == fraction) return;
        _sliceAxis = axis;
        _sliceFraction = Math.Clamp(fraction, 0, 1);
        ResetSlice();
        InvalidateVisual();
    }

    public void Fit()
    {
        _pan = default;
        _zoom = 1;
        _azimuth = 0.8;
        _elevation = 0.5;
        InvalidateVisual();
    }

    private void ResetSlice()
    {
        _slice?.Dispose();
        _slice = null;
        _slicePrepared = false;
    }

    private void ResetTextures()
    {
        foreach (var image in _faces.Values) image.Dispose();
        _faces.Clear();
        _facesPrepared = false;
        ResetSlice();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PointsProperty || change.Property == ModeProperty || change.Property == RoomLengthXProperty ||
            change.Property == RoomLengthYProperty || change.Property == RoomLengthZProperty) ResetTextures();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ResetTextures();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (Bounds.Width < 35 || Bounds.Height < 35 || !double.IsFinite(RoomLengthX + RoomLengthY + RoomLengthZ)
            || Math.Min(RoomLengthX, Math.Min(RoomLengthY, RoomLengthZ)) <= 0) return;
        if (_sliceAxis is { } axis) DrawSlice(context, axis);
        else DrawRoom(context);
    }

    private readonly record struct Position(double X, double Y, double Z);

    private Position OnFace(RoomAxis axis, double fixedCoordinate, double u, double v) => axis switch
    {
        RoomAxis.X => new(fixedCoordinate, u * RoomLengthY, v * RoomLengthZ),
        RoomAxis.Y => new(u * RoomLengthX, fixedCoordinate, v * RoomLengthZ),
        _ => new(u * RoomLengthX, v * RoomLengthY, fixedCoordinate)
    };

    private double Length(RoomAxis axis) => axis switch { RoomAxis.X => RoomLengthX, RoomAxis.Y => RoomLengthY, _ => RoomLengthZ };

    private static double Coordinate(PressurePoint p, RoomAxis axis) =>
        axis switch { RoomAxis.X => p.X, RoomAxis.Y => p.Y, _ => p.Z };

    private static (double U, double V) FaceCoordinates(PressurePoint p, RoomAxis axis) =>
        axis switch { RoomAxis.X => (p.Y, p.Z), RoomAxis.Y => (p.X, p.Z), _ => (p.X, p.Y) };

    private void DrawRoom(DrawingContext context)
    {
        double ca = Math.Cos(_azimuth), sa = Math.Sin(_azimuth), ce = Math.Cos(_elevation), se = Math.Sin(_elevation);
        double projectedWidth = Math.Abs(ca) * RoomLengthX + Math.Abs(sa) * RoomLengthY;
        double projectedHeight = Math.Abs(sa * se) * RoomLengthX + Math.Abs(ca * se) * RoomLengthY + Math.Abs(ce) * RoomLengthZ;
        double scale = Math.Min((Bounds.Width - 30) / projectedWidth, (Bounds.Height - 30) / projectedHeight) * _zoom;
        Point center = new Point(Bounds.Width / 2, Bounds.Height / 2) + _pan;
        Point Project(Position p)
        {
            double x = p.X - RoomLengthX / 2, y = p.Y - RoomLengthY / 2, z = p.Z - RoomLengthZ / 2;
            return new(center.X + (x * ca - y * sa) * scale, center.Y - ((x * sa + y * ca) * se + z * ce) * scale);
        }

        if (!_facesPrepared)
        {
            if (Points is { Count: > 0 } points)
            {
                foreach (var axis in Enum.GetValues<RoomAxis>())
                    foreach (bool upper in new[] { false, true })
                    {
                        double coord = upper ? Length(axis) : 0;
                        var samples = points.Where(p => Math.Abs(Coordinate(p, axis) - coord) <= 1e-9);
                        if (MakeTexture(samples, axis) is { } texture) _faces[(axis, upper)] = texture;
                    }
            }
            _facesPrepared = true;
        }

        void Face(RoomAxis axis, double viewComponent)
        {
            if (Math.Abs(viewComponent) < 1e-9) return;
            bool upper = viewComponent < 0;
            double fixedCoordinate = upper ? Length(axis) : 0;
            Point At(double u, double v) => Project(OnFace(axis, fixedCoordinate, u, v));
            Point o = At(0, 0), u = At(1, 0), v = At(0, 1), uv = At(1, 1);
            if (_faces.TryGetValue((axis, upper), out var texture))
            {
                var matrix = new Matrix(u.X - o.X, u.Y - o.Y, v.X - o.X, v.Y - o.Y, o.X, o.Y);
                using (context.PushTransform(matrix)) DrawTexture(context, texture, new Rect(0, 0, 1, 1));
            }
            context.DrawLine(EdgePen, o, u);
            context.DrawLine(EdgePen, u, uv);
            context.DrawLine(EdgePen, uv, v);
            context.DrawLine(EdgePen, v, o);
        }

        // Only camera-facing walls of the convex box project into the exterior view.
        Face(RoomAxis.X, sa * ce);
        Face(RoomAxis.Y, ca * ce);
        Face(RoomAxis.Z, -se);
        Label(context, "X", Project(new(RoomLengthX, 0, 0)));
        Label(context, "Y", Project(new(0, RoomLengthY, 0)));
        Label(context, "Z", Project(new(0, 0, RoomLengthZ)));
        if (_faces.Count == 0) Label(context, Mode is null ? "Bir mod seçin" : "Yüzey örnekleme sınırı · kesit seçin", new Point(5, 4));
    }

    private void DrawSlice(DrawingContext context, RoomAxis axis)
    {
        if (Mode is null) { Label(context, "Bir mod seçin", new(5, 4)); return; }
        if (!_slicePrepared)
        {
            var room = new RoomModeInput { LengthX = RoomLengthX, LengthY = RoomLengthY, LengthZ = RoomLengthZ };
            var samples = PressureFieldSampler.SampleSlice(Mode, room, axis, _sliceFraction, out bool limited);
            if (!limited) _slice = MakeTexture(samples, axis);
            _slicePrepared = true;
        }

        if (_slice is null) { Label(context, "Kesit örnekleme sınırı", new(5, 4)); return; }
        RoomAxis horizontal = axis == RoomAxis.X ? RoomAxis.Y : RoomAxis.X;
        RoomAxis vertical = axis == RoomAxis.Z ? RoomAxis.Y : RoomAxis.Z;
        double scale = Math.Min((Bounds.Width - 30) / Length(horizontal), (Bounds.Height - 30) / Length(vertical)) * _zoom;
        double w = Length(horizontal) * scale, h = Length(vertical) * scale;
        var left = (Bounds.Width - w) / 2 + _pan.X;
        var bottom = (Bounds.Height + h) / 2 + _pan.Y;
        using (context.PushTransform(new Matrix(w, 0, 0, -h, left, bottom)))
            DrawTexture(context, _slice, new Rect(0, 0, 1, 1));
        context.DrawRectangle(null, EdgePen, new Rect(left, bottom - h, w, h));
        Label(context, $"{vertical} {Length(vertical):0.##} m", new(left, bottom - h));
        Label(context, $"{horizontal} {Length(horizontal):0.##} m", new(left + w - 45, bottom));
        Label(context, "0", new(left, bottom));
    }

    private static WriteableBitmap? MakeTexture(IEnumerable<PressurePoint> points, RoomAxis axis)
    {
        var samples = points.ToArray();
        if (samples.Length == 0) return null;
        var us = samples.Select(p => FaceCoordinates(p, axis).U).Distinct().Order().ToArray();
        var vs = samples.Select(p => FaceCoordinates(p, axis).V).Distinct().Order().ToArray();
        if (us.Length < 2 || vs.Length < 2 || (long)us.Length * vs.Length > 1_000_000) return null;
        var uIndices = us.Select((value, index) => (value, index)).ToDictionary(x => x.value, x => x.index);
        var vIndices = vs.Select((value, index) => (value, index)).ToDictionary(x => x.value, x => x.index);
        var pixels = new int[us.Length * vs.Length];
        foreach (var p in samples)
        {
            var uv = FaceCoordinates(p, axis);
            pixels[vIndices[uv.V] * us.Length + uIndices[uv.U]] = PressurePixel(p.Pressure);
        }
        var texture = new WriteableBitmap(new PixelSize(us.Length, vs.Length), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var buffer = texture.Lock();
        for (int row = 0; row < vs.Length; row++)
            Marshal.Copy(pixels, us.Length * row, buffer.Address + row * buffer.RowBytes, us.Length);
        return texture;
    }

    private static int PressurePixel(double p)
    {
        double t = Math.Clamp(Math.Abs(p), 0, 1);
        int r = (int)Math.Round(165 + ((p >= 0 ? 224 : 58) - 165) * t);
        int g = (int)Math.Round(175 + ((p >= 0 ? 92 : 136) - 175) * t);
        int b = (int)Math.Round(180 + ((p >= 0 ? 92 : 200) - 180) * t);
        return unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
    }

    private static void DrawTexture(DrawingContext context, WriteableBitmap image, Rect target) =>
        context.DrawImage(image, new Rect(0.5, 0.5, image.Size.Width - 1, image.Size.Height - 1), target);

    private static void Label(DrawingContext context, string text, Point position)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Brushes.White);
        context.DrawRectangle(BackgroundBrush, null, new Rect(position.X, position.Y, label.Width + 3, label.Height));
        context.DrawText(label, position);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed && !props.IsRightButtonPressed) return;
        _rotate = props.IsRightButtonPressed && _sliceAxis is null;
        _lastPointer = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_lastPointer is not Point last) return;
        var point = e.GetPosition(this);
        var delta = point - last;
        if (_rotate)
        {
            _azimuth += delta.X * 0.01;
            _elevation = Math.Clamp(_elevation + delta.Y * 0.01, -Math.PI / 2 + 0.01, Math.PI / 2 - 0.01);
        }
        else _pan += new Vector(delta.X, delta.Y);
        _lastPointer = point;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _lastPointer = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _lastPointer = null; }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _zoom = Math.Clamp(_zoom * Math.Exp(0.12 * e.Delta.Y), 0.2, 10);
        InvalidateVisual();
        e.Handled = true;
    }
}
