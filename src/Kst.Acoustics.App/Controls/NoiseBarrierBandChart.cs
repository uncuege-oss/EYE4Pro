using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Controls;

public enum NoiseBarrierDisplayMetric { WithBarrier, WithoutBarrier, Improvement }

public sealed class NoiseBarrierLabelConverter : IValueConverter
{
    public static NoiseBarrierLabelConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        SourceType.Point => "Noktasal",
        SourceType.Line => "Çizgisel",
        SourceType.Traffic => "Trafik",
        TrafficEmissionModel.EngineeringPreview => "Mühendislik önizlemesi",
        TrafficEmissionModel.CnossosEuPreview => "CNOSSOS-EU benzeri",
        TrafficEmissionModel.FhwaTnmPreview => "FHWA TNM benzeri",
        TrafficEmissionModel.NmpbRoutesPreview => "NMPB-Routes benzeri",
        DiffractionMethod.Maekawa => "Maekawa",
        DiffractionMethod.KurzeAnderson => "Kurze–Anderson",
        DiffractionMethod.Iso9613_2 => "ISO 9613-2 (kırınım yaklaşımı)",
        _ => value?.ToString()
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NoiseBarrierBandChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ReceiverBandRow>?> BandsProperty =
        AvaloniaProperty.Register<NoiseBarrierBandChart, IReadOnlyList<ReceiverBandRow>?>(nameof(Bands));

    private static readonly IBrush GridBrush = Brush.Parse("#31465A");
    private static readonly IBrush NoBarrierBrush = Brush.Parse("#F4BD76");
    private static readonly IBrush WithBarrierBrush = Brush.Parse("#78E3E9");

    static NoiseBarrierBandChart() => AffectsRender<NoiseBarrierBandChart>(BandsProperty);

    public IReadOnlyList<ReceiverBandRow>? Bands
    {
        get => GetValue(BandsProperty);
        set => SetValue(BandsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BandsProperty) return;
        if (change.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldSeries)
            oldSeries.CollectionChanged -= OnBandChanged;
        if (change.NewValue is System.Collections.Specialized.INotifyCollectionChanged newSeries)
            newSeries.CollectionChanged += OnBandChanged;
    }

    private void OnBandChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 95 || Bounds.Height < 85) return;
        var series = Bands?.Where(b => double.IsFinite(b.NoBarrierDb) && double.IsFinite(b.WithBarrierDb)).ToArray();
        context.FillRectangle(Brush.Parse("#111F2D"), new Rect(Bounds.Size), 4);
        if (series is not { Length: > 0 })
        {
            Label(context, "Oktav sonucu yok", 8, 8, Brushes.LightGray);
            return;
        }

        double min = 10 * Math.Floor(series.Min(b => Math.Min(b.NoBarrierDb, b.WithBarrierDb)) / 10);
        double max = Math.Max(min + 10, 10 * Math.Ceiling(series.Max(b => Math.Max(b.NoBarrierDb, b.WithBarrierDb)) / 10));
        double width = Bounds.Width - 40, height = Bounds.Height - 43;
        double left = 31, top = 24;
        double X(double frequency) => left + width * Math.Log(frequency / 63) / Math.Log(8000.0 / 63);
        double Y(double level) => top + height * (max - level) / (max - min);
        Label(context, "Önce", 7, 3, NoBarrierBrush);
        Label(context, "Sonra", 43, 3, WithBarrierBrush);
        var grid = new Pen(GridBrush);
        context.DrawLine(grid, new Point(left, top), new Point(left + width, top));
        context.DrawLine(grid, new Point(left, top + height), new Point(left + width, top + height));
        Label(context, $"{max:F0}", 3, top - 6, Brushes.LightGray);
        Label(context, $"{min:F0}", 3, top + height - 7, Brushes.LightGray);
        foreach (var (frequency, label) in new[] { (63, "63"), (500, "500"), (2000, "2k"), (8000, "8k") })
            Label(context, label, Math.Min(Bounds.Width - 15, X(frequency) - 5), top + height + 2, Brushes.LightGray);

        var before = new Pen(NoBarrierBrush, 1.6);
        var after = new Pen(WithBarrierBrush, 1.7);
        Point? previousBefore = null, previousAfter = null;
        foreach (var frequency in NoiseBarrierEngine.OctaveBands)
        {
            var band = series.FirstOrDefault(b => b.FrequencyHz == frequency);
            if (band is null)
            {
                previousBefore = previousAfter = null;
                continue;
            }
            var beforePoint = new Point(X(frequency), Y(band.NoBarrierDb));
            var afterPoint = new Point(X(frequency), Y(band.WithBarrierDb));
            if (previousBefore is { } first) context.DrawLine(before, first, beforePoint);
            if (previousAfter is { } second) context.DrawLine(after, second, afterPoint);
            context.DrawEllipse(NoBarrierBrush, null, beforePoint, 2, 2);
            context.DrawEllipse(WithBarrierBrush, null, afterPoint, 2, 2);
            previousBefore = beforePoint;
            previousAfter = afterPoint;
        }
    }

    private static void Label(DrawingContext context, string text, double x, double y, IBrush brush) =>
        context.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 10, brush), new Point(x, y));
}

