using Avalonia;
using Avalonia.Input;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Controls;

public sealed partial class NoiseBarrierPreviewControl
{
    private enum Handle { None, Source, Start, End, Barrier }
    private Point? _pressed, _previous;
    private Frame? _dragFrame;
    private Handle _handle;
    private NoiseBarrierViewModel? _editOwner;
    private bool _moved, _panGesture;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _zoom = Math.Clamp(_zoom * Math.Exp(0.12 * e.Delta.Y), 0.25, 12);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Project is not { } project || DataContext is not NoiseBarrierViewModel vm) return;
        var info = e.GetCurrentPoint(this);
        if (!info.Properties.IsLeftButtonPressed && !info.Properties.IsMiddleButtonPressed) return;
        var f = GetFrame(project);
        var p = info.Position;
        _previous = _pressed = p;
        _moved = false;
        _panGesture = info.Properties.IsMiddleButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _handle = Handle.None;
        if (IsPlanView && !_panGesture)
        {
            if (Tool != NoiseBarrierPlanTool.Select)
            {
                var world = f.PlanWorld(p);
                switch (Tool)
                {
                    case NoiseBarrierPlanTool.Point: vm.AddSourceAt(world.X, world.Y, SourceType.Point); break;
                    case NoiseBarrierPlanTool.Barrier: vm.AddBarrierAt(world.X, world.Y); break;
                    default:
                        if (_lineStart is not Point start) _lineStart = world;
                        else if (Distance(world, start) > 0.1)
                        {
                            vm.AddSourceAt(start.X, start.Y, Tool == NoiseBarrierPlanTool.Line ? SourceType.Line : SourceType.Traffic, world.X, world.Y);
                            _lineStart = null;
                        }
                        break;
                }
                _pressed = _previous = null;
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            _handle = Pick(p, project, f);
            if (_handle != Handle.None)
            {
                _dragFrame = f;
                _editOwner = vm;
                vm.BeginPlanEdit();
            }
        }
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private Handle Pick(Point p, NoiseBarrierProject project, Frame f)
    {
        double nearest = 10;
        Handle handle = Handle.None;
        object? item = null;
        void Candidate(double distance, object row, Handle target)
        {
            if (distance >= nearest) return;
            nearest = distance; item = row; handle = target;
        }
        foreach (var s in project.Sources)
        {
            var start = f.Map(s.X, s.Y, s.Z);
            if (s.IsLineLike)
            {
                var end = f.Map(s.XEnd, s.YEnd, s.Z);
                Candidate(Distance(p, start), s, Handle.Start);
                Candidate(Distance(p, end), s, Handle.End);
                // The endpoint handles take precedence within their visual hit area.
                if (Math.Min(Distance(p, start), Distance(p, end)) > 7)
                    Candidate(SegmentDistance(p, start, end), s, Handle.Source);
            }
            else Candidate(Distance(p, start), s, Handle.Source);
        }
        foreach (var b in project.Barriers)
        {
            double y = NoiseBarrierGeometry.BarrierY(project, b), z = b.BaseZ + b.Height;
            Candidate(SegmentDistance(p, f.Map(b.CenterX - b.Length / 2, y, z), f.Map(b.CenterX + b.Length / 2, y, z)), b, Handle.Barrier);
        }
        foreach (var r in project.Receivers) Candidate(Distance(p, f.Map(r.X, r.Y, r.Z)), r, Handle.None);
        if (item is NoiseSource source) SetCurrentValue(SelectedSourceProperty, source);
        if (item is BarrierModel barrier) SetCurrentValue(SelectedBarrierProperty, barrier);
        if (item is ReceiverPoint receiver) SetCurrentValue(SelectedReceiverProperty, receiver);
        return handle;
    }

    private static double Distance(Point a, Point b) => double.Hypot(a.X - b.X, a.Y - b.Y);

    private static double SegmentDistance(Point p, Point start, Point end)
    {
        var a = end - start;
        var b = p - start;
        double lengthSquared = a.X * a.X + a.Y * a.Y;
        double t = lengthSquared > 0 ? Math.Clamp((a.X * b.X + a.Y * b.Y) / lengthSquared, 0, 1) : 0;
        return Distance(p, start + a * t);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Project is not { } project) return;
        var pos = e.GetPosition(this);
        var f = GetFrame(project);
        if (IsPlanView) _cursorWorld = f.PlanWorld(pos);
        if (_pressed is Point down && _previous is Point last && (_moved || Distance(pos, down) >= 3))
        {
            var delta = pos - last;
            _moved = true;
            if (IsPlanView && _handle != Handle.None)
            {
                var world = f.PlanWorld(pos) - f.PlanWorld(last);
                if (_handle == Handle.Barrier && SelectedBarrier is { } b)
                {
                    b.CenterX += world.X;
                    b.DistanceFromBuilding = Math.Max(0.1, b.DistanceFromBuilding - world.Y);
                }
                else if (SelectedSource is { } s)
                {
                    if (_handle is Handle.Start or Handle.Source) { s.X += world.X; s.Y += world.Y; }
                    if (s.IsLineLike && _handle is (Handle.End or Handle.Source)) { s.XEnd += world.X; s.YEnd += world.Y; }
                }
            }
            else if (IsPlanView || _panGesture) _pan += delta;
            else
            {
                _azimuth += delta.X * 0.01;
                _elevation = Math.Clamp(_elevation - delta.Y * 0.008, 0.18, 1.4);
            }
            _previous = pos;
        }
        if (_pressed.HasValue || IsPlanView) InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_moved && !_panGesture && !IsPlanView && _pressed.HasValue && Project is { } project)
            Pick(e.GetPosition(this), project, GetFrame(project));
        FinishPointer();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FinishPointer();
    }

    private void FinishPointer()
    {
        _pressed = _previous = null;
        _handle = Handle.None;
        _dragFrame = null;
        var owner = _editOwner;
        _editOwner = null;
        owner?.CommitPlanEdit();
        InvalidateVisual();
    }
}
