using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.Controls;

public sealed class SoundInsulationPlotControl : Control
{
    private const double Left = 48, Right = 16, Top = 24, Bottom = 31;
    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#111923"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#ABBFD1"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#2A3A4B")));
    private static readonly IPen MainPen = new Pen(new SolidColorBrush(Color.Parse("#66DEED")), 2);
    private static readonly IPen FacadePen = new Pen(new SolidColorBrush(Color.Parse("#D6A2FF")), 2, DashStyle.Dash);
    private static readonly IPen GlassPen = new Pen(new SolidColorBrush(Color.Parse("#F6C987")), 2, DashStyle.DashDot);
    private static readonly IPen OverlayPen = new Pen(new SolidColorBrush(Color.Parse("#79D9A2")), 1.5, DashStyle.Dash);
    private static readonly IPen ReferencePen = new Pen(new SolidColorBrush(Color.Parse("#FFCC77")), 1, DashStyle.Dash);
    private static readonly IPen CriticalPen = new Pen(new SolidColorBrush(Color.Parse("#ED8D88")), 1, DashStyle.Dot);
    private static readonly IPen ResonancePen = new Pen(new SolidColorBrush(Color.Parse("#FFAD83")), 1, DashStyle.Dash);
    private static readonly IPen[] ComparisonPens =
        [new Pen(new SolidColorBrush(Color.Parse("#9AABFF")), 1.6), new Pen(new SolidColorBrush(Color.Parse("#F5A2D3")), 1.6)];
    private static readonly int[] ReferenceBands =
        [100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150];
    private static readonly int[] ReferenceOffsets = [-19, -16, -13, -10, -7, -4, -1, 0, 1, 2, 3, 4, 4, 4, 4, 4];
    private int? _hoverFrequency;

    public static readonly StyledProperty<SoundInsulationResult?> ResultProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, SoundInsulationResult?>(nameof(Result));
    public static readonly StyledProperty<CompositeResult?> FacadeProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, CompositeResult?>(nameof(Facade));
    public CompositeResult? Facade { get => GetValue(FacadeProperty); set => SetValue(FacadeProperty, value); }
    public static readonly StyledProperty<int?> WorstFacadeBandProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, int?>(nameof(WorstFacadeBand));
    public int? WorstFacadeBand { get => GetValue(WorstFacadeBandProperty); set => SetValue(WorstFacadeBandProperty, value); }
    public static readonly StyledProperty<bool> ShowGlassReferenceProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, bool>(nameof(ShowGlassReference));
    public bool ShowGlassReference { get => GetValue(ShowGlassReferenceProperty); set => SetValue(ShowGlassReferenceProperty, value); }

    public static readonly StyledProperty<SoundInsulationResult?> OverlayResultProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, SoundInsulationResult?>(nameof(OverlayResult));

    public static readonly StyledProperty<string> OverlayLabelProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, string>(nameof(OverlayLabel), "TMM");

    public static readonly StyledProperty<IReadOnlyList<SoundInsulationResult>?> ComparisonResultsProperty =
        AvaloniaProperty.Register<SoundInsulationPlotControl, IReadOnlyList<SoundInsulationResult>?>(nameof(ComparisonResults));

    static SoundInsulationPlotControl() => AffectsRender<SoundInsulationPlotControl>(
        ResultProperty, OverlayResultProperty, OverlayLabelProperty, ComparisonResultsProperty, FacadeProperty, WorstFacadeBandProperty, ShowGlassReferenceProperty);

    public SoundInsulationResult? Result
    {
        get => GetValue(ResultProperty);
        set => SetValue(ResultProperty, value);
    }

    public SoundInsulationResult? OverlayResult
    {
        get => GetValue(OverlayResultProperty);
        set => SetValue(OverlayResultProperty, value);
    }

    public string OverlayLabel
    {
        get => GetValue(OverlayLabelProperty);
        set => SetValue(OverlayLabelProperty, value);
    }

    public IReadOnlyList<SoundInsulationResult>? ComparisonResults
    {
        get => GetValue(ComparisonResultsProperty);
        set => SetValue(ComparisonResultsProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        double width = Bounds.Width - Left - Right;
        double height = Bounds.Height - Top - Bottom;
        ctx.FillRectangle(BackgroundBrush, new Rect(Bounds.Size));
        if (width < 45 || height < 50)
            return;

        var comparisons = ComparisonResults?.Take(ComparisonPens.Length).ToArray() ?? [];
        var calibrated = ShowGlassReference ? Result?.GlazingReference?.CalibratedThirdOctaveBands : null;
        var levels = new[] { Result, OverlayResult }.OfType<SoundInsulationResult>()
            .Concat(comparisons).SelectMany(result => result.TransmissionLossValues.Values)
            .Concat(Facade?.TransmissionLossValues.Values.AsEnumerable() ?? [])
            .Concat(calibrated?.Values ?? [])
            .Where(double.IsFinite).ToArray();
        double max = levels.Length > 0 ? Math.Max(40, Math.Ceiling(levels.Max() / 10) * 10) : 80;
        double min = levels.Length > 0 ? Math.Min(0, Math.Floor(levels.Min() / 10) * 10) : 0;
        if (Result?.RwRating is { IsValid: true } rating)
            max = Math.Max(max, Math.Ceiling((rating.Rw + 4.0) / 10) * 10);
        double step = Math.Max(10, Math.Ceiling((max - min) / 70) * 10);
        for (double value = min; value <= max; value += step)
        {
            double y = Y(value, height, min, max);
            ctx.DrawLine(GridPen, new Point(Left, y), new Point(Left + width, y));
            DrawLabel(ctx, value.ToString("0", CultureInfo.CurrentCulture), new Point(Left - 6, y - 7), MutedBrush, true);
        }

        var ticks = width < 220 ? new[] { 125, 500, 2000 } : new[] { 125, 250, 500, 1000, 2000, 4000 };
        foreach (int frequency in ticks)
        {
            double x = X(frequency, width);
            ctx.DrawLine(GridPen, new Point(x, Top), new Point(x, Top + height));
            DrawLabel(ctx, frequency >= 1000 ? $"{frequency / 1000}k" : frequency.ToString(), new Point(x - 8, Top + height + 4), MutedBrush);
        }

        var caption = _hoverFrequency is { } selectedBand && Result?.TransmissionLossValues.TryGetValue(selectedBand, out double loss) == true
            ? $"{selectedBand} Hz · {loss:F1} dB" : "Ana duvar R (dB)";
        DrawLabel(ctx, caption, new Point(8, 4), MutedBrush);
        DrawLabel(ctx, "Hz", new Point(Left + width - 10, Top + height + 4), MutedBrush);
        if (levels.Length == 0)
        {
            DrawLabel(ctx, "Bant sonucu bekleniyor", new Point(Left + 4, Top + 10), MutedBrush);
            return;
        }

        using (ctx.PushClip(new Rect(Left, Top, width, height)))
        {
            if (Result is { } primary)
            {
                DrawCurve(ctx, primary.TransmissionLossValues, MainPen, width, height, min, max);
                foreach (int band in primary.CappedBands)
                    if (primary.TransmissionLossValues.TryGetValue(band, out var capped))
                        ctx.DrawEllipse(ReferencePen.Brush, null, new Point(X(band, width), Y(capped, height, min, max)), 3.0, 3.0);
                if (primary.RwRating is { IsValid: true } rw)
                {
                    var contour = ReferenceBands.Select((frequency, i) => (frequency, loss: (double)rw.Rw + ReferenceOffsets[i]))
                        .ToDictionary(band => band.frequency, band => band.loss);
                    DrawCurve(ctx, contour, ReferencePen, width, height, min, max);
                }
                foreach (double critical in primary.CriticalFrequencies?.Values ?? Enumerable.Empty<double>())
                    DrawMarker(ctx, critical, width, height, CriticalPen);
                foreach (double resonance in primary.ResonanceFrequencies)
                    DrawMarker(ctx, resonance, width, height, ResonancePen);
            }

            if (OverlayResult is { } overlay)
                DrawCurve(ctx, overlay.TransmissionLossValues, OverlayPen, width, height, min, max);
            if (calibrated is { Count: > 0 })
                DrawCurve(ctx, calibrated, GlassPen, width, height, min, max);
            if (Facade is { TransmissionLossValues.Count: > 0 } facade)
            {
                DrawCurve(ctx, facade.TransmissionLossValues, FacadePen, width, height, min, max);
                if (WorstFacadeBand is { } worst && facade.TransmissionLossValues.TryGetValue(worst, out var level))
                {
                    var cx = X(worst, width);
                    ctx.DrawEllipse(null, FacadePen, new Point(cx, Y(level, height, min, max)), 5, 5);
                }
            }
            for (int i = 0; i < comparisons.Length; i++)
                DrawCurve(ctx, comparisons[i].TransmissionLossValues, ComparisonPens[i], width, height, min, max);
            if (_hoverFrequency is { } hovered)
                DrawMarker(ctx, hovered, width, height, GridPen);
        }

        if (Facade?.TransmissionLossValues.Count > 0)
            DrawLabel(ctx, "Cephe", new Point(Left + width, 4), FacadePen.Brush!, true);
        if (OverlayResult is not null)
            DrawLabel(ctx, OverlayLabel, new Point(Left + width - (Facade?.TransmissionLossValues.Count > 0 ? 44 : 0), 4), OverlayPen.Brush!, true);

        if (comparisons.Length > 0)
        {
            double slot = width / comparisons.Length;
            for (int i = 0; i < comparisons.Length; i++)
            {
                var name = comparisons[i].Assembly.Name;
                var maxLength = Math.Max(6, (int)(slot / 6));
                if (name.Length > maxLength)
                    name = name[..(maxLength - 1)] + "…";
                DrawLabel(ctx, name, new Point(Left + i * slot, Top + 3), ComparisonPens[i].Brush!);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        double width = Bounds.Width - Left - Right;
        if (width <= 0 || point.X < Left || point.X > Left + width ||
            point.Y < Top || point.Y > Bounds.Height - Bottom)
        {
            SetHover(null);
            return;
        }
        SetHover(SoundInsulationConstants.ThirdOctaveBands.MinBy(frequency => Math.Abs(X(frequency, width) - point.X)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(null);
    }

    private void SetHover(int? frequency)
    {
        if (_hoverFrequency == frequency)
            return;
        _hoverFrequency = frequency;
        InvalidateVisual();
        UpdateHoverTip();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_hoverFrequency.HasValue && (change.Property == ResultProperty ||
            change.Property == OverlayResultProperty || change.Property == ComparisonResultsProperty || change.Property == FacadeProperty || change.Property == ShowGlassReferenceProperty))
            UpdateHoverTip();
    }

    private void UpdateHoverTip()
    {
        if (_hoverFrequency is not { } band)
        {
            ToolTip.SetTip(this, null);
            return;
        }

        var displayed = new[] { Result, OverlayResult }.OfType<SoundInsulationResult>()
            .Concat(ComparisonResults?.Take(ComparisonPens.Length) ?? []);
        var rows = displayed.Where(result => result.TransmissionLossValues.TryGetValue(band, out var loss) && double.IsFinite(loss))
            .Select(result => $"{result.Assembly.Name} · {SoundInsulationReportService.MethodLabel(result.Assembly.Method)}: {result.TransmissionLossValues[band]:F1} dB"
                + (result.CappedBands.Contains(band) ? " · model tavanı" : "")).ToList();
        if (Facade?.TransmissionLossValues.TryGetValue(band, out var combined) == true)
            rows.Add($"Cephe · Alan ağırlıklı R {combined:F1} dB" +
                (Result?.TransmissionLossValues.TryGetValue(band, out var wall) == true ? $" · Ana duvara göre {combined - wall:+0.0;-0.0;0.0} dB" : ""));
        if (ShowGlassReference && Result?.GlazingReference?.CalibratedThirdOctaveBands.TryGetValue(band, out var glass) == true)
            rows.Add($"Kalibre cam · Pilkington ölçümünden türetilen {glass:F1} dB");
        ToolTip.SetTip(this, string.Join(Environment.NewLine, new[] { $"{band} Hz" }.Concat(rows)));
    }

    private static void DrawCurve(DrawingContext ctx, IReadOnlyDictionary<int, double> levels,
        IPen pen, double width, double height, double min, double max)
    {
        Point? previous = null;
        foreach (int frequency in SoundInsulationConstants.ThirdOctaveBands)
        {
            if (!levels.TryGetValue(frequency, out double loss) || !double.IsFinite(loss))
            {
                previous = null;
                continue;
            }

            var current = new Point(X(frequency, width), Y(loss, height, min, max));
            if (previous is { } point) ctx.DrawLine(pen, point, current);
            if (ReferenceEquals(pen, MainPen)) ctx.DrawEllipse(pen.Brush, null, current, 2.1, 2.1);
            previous = current;
        }
    }

    private static void DrawMarker(DrawingContext ctx, double frequency, double width, double height, IPen pen)
    {
        if (!(frequency >= 50 && frequency <= 5000))
            return;
        double x = X(frequency, width);
        ctx.DrawLine(pen, new Point(x, Top), new Point(x, Top + height));
    }

    private static double X(double frequency, double width) => Left + Math.Log10(frequency / 50) * width / 2;
    private static double Y(double level, double height, double min, double max) => Top + (max - level) / (max - min) * height;

    private static void DrawLabel(DrawingContext ctx, string label, Point at, IBrush brush, bool right = false)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 11, brush);
        ctx.DrawText(text, right ? at.WithX(at.X - text.Width) : at);
    }
}
