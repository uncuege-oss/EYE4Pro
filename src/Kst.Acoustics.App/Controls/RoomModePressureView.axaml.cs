using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Kst.Acoustics.Core.RoomModes;

namespace Kst.Acoustics.App.Controls;

public partial class RoomModePressureView : UserControl
{
    public static readonly StyledProperty<List<PressurePoint>?> PointsProperty = RoomModePressureControl.PointsProperty.AddOwner<RoomModePressureView>();
    public static readonly StyledProperty<RoomMode?> ModeProperty = RoomModePressureControl.ModeProperty.AddOwner<RoomModePressureView>();
    public static readonly StyledProperty<double> RoomLengthXProperty = RoomModePressureControl.RoomLengthXProperty.AddOwner<RoomModePressureView>();
    public static readonly StyledProperty<double> RoomLengthYProperty = RoomModePressureControl.RoomLengthYProperty.AddOwner<RoomModePressureView>();
    public static readonly StyledProperty<double> RoomLengthZProperty = RoomModePressureControl.RoomLengthZProperty.AddOwner<RoomModePressureView>();

    public List<PressurePoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public RoomMode? Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public double RoomLengthX { get => GetValue(RoomLengthXProperty); set => SetValue(RoomLengthXProperty, value); }
    public double RoomLengthY { get => GetValue(RoomLengthYProperty); set => SetValue(RoomLengthYProperty, value); }
    public double RoomLengthZ { get => GetValue(RoomLengthZProperty); set => SetValue(RoomLengthZProperty, value); }

    public RoomModePressureView()
    {
        InitializeComponent();
        UpdateSlice();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RoomLengthXProperty || change.Property == RoomLengthYProperty || change.Property == RoomLengthZProperty)
            UpdateSlice();
    }

    private void OnAxisChanged(object? sender, SelectionChangedEventArgs e) => UpdateSlice();
    private void OnSliceMoved(object? sender, RangeBaseValueChangedEventArgs e) => UpdateSlice();
    private void OnFit(object? sender, RoutedEventArgs e) => Map.Fit();

    private void UpdateSlice()
    {
        if (Map is null || AxisPicker is null || PositionSlider is null || CoordinateLabel is null) return;
        RoomAxis? axis = AxisPicker.SelectedIndex switch { 1 => RoomAxis.X, 2 => RoomAxis.Y, 3 => RoomAxis.Z, _ => null };
        SliceBar.IsVisible = axis.HasValue;
        var length = axis switch { RoomAxis.X => RoomLengthX, RoomAxis.Y => RoomLengthY, _ => RoomLengthZ };
        CoordinateLabel.Text = double.IsFinite(length) ? $"{axis} = {length * PositionSlider.Value:0.##} m" : "—";
        Map.SetSlice(axis, PositionSlider.Value);
    }
}
