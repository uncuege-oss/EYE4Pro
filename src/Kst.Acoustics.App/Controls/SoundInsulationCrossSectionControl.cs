using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using System;
using System.Linq;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.Controls;

public sealed class SoundInsulationCrossSectionControl : Control
{
    public static readonly StyledProperty<WallAssembly?> AssemblyProperty =
        AvaloniaProperty.Register<SoundInsulationCrossSectionControl, WallAssembly?>(nameof(Assembly));
    public static readonly StyledProperty<int> SelectedNumberProperty =
        AvaloniaProperty.Register<SoundInsulationCrossSectionControl, int>(nameof(SelectedNumber));
    public int SelectedNumber { get => GetValue(SelectedNumberProperty); set => SetValue(SelectedNumberProperty, value); }
    public event Action<int>? LayerPicked;

    static SoundInsulationCrossSectionControl()
    {
        AffectsRender<SoundInsulationCrossSectionControl>(AssemblyProperty);
        AffectsRender<SoundInsulationCrossSectionControl>(SelectedNumberProperty);
    }

    public WallAssembly? Assembly
    {
        get => GetValue(AssemblyProperty);
        set => SetValue(AssemblyProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 60 || h < 40) return;

        var assembly = Assembly;
        if (assembly == null || assembly.Layers.Count == 0) return;

        double totalThickness = assembly.TotalThickness;
        if (!double.IsFinite(totalThickness) || totalThickness <= 0 ||
            assembly.Layers.Any(layer => !double.IsFinite(layer.Thickness) || layer.Thickness <= 0))
            return;

        // Draw scale and padding
        double padY = Math.Min(28, h / 3);
        double padX = 10;
        double drawW = w - 2 * padX;
        double drawH = h - 2 * padY;

        double currentX = padX;
        int rowSlots = Math.Max(1, (int)(drawW / 22));
        for (int i = 0; i < assembly.Layers.Count; i++)
        {
            var layer = assembly.Layers[i];
            double layerW = (layer.Thickness / totalThickness) * drawW;
            var rect = new Rect(currentX, padY, Math.Max(2, layerW), drawH);

            // Coloring based on material type
            var brush = GetLayerBrush(layer);
            ctx.FillRectangle(brush, rect);
            ctx.DrawRectangle(new Pen(Brushes.White, 0.5), rect);

            if (i + 1 == SelectedNumber)
                ctx.DrawRectangle(new Pen(Brushes.Cyan, 2), rect);
            int row = i / rowSlots;
            double textY = 2 + row * 11;
            if (textY + 11 <= padY)
            {
                int rowCount = Math.Min(rowSlots, assembly.Layers.Count - row * rowSlots);
                double labelX = padX + ((i % rowSlots) + .5) * drawW / rowCount;
                ctx.DrawLine(new Pen(Brushes.LightSlateGray, 0.6), new Point(labelX, textY + 11), new Point(currentX + layerW / 2, padY));
                DrawLabel(ctx, (i + 1).ToString(), labelX, textY, true);
            }

            currentX += layerW;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Assembly is not { Layers.Count: > 0 } wall || Bounds.Width <= 20 || wall.TotalThickness <= 0) return;
        var fraction = (e.GetPosition(this).X - 10) / (Bounds.Width - 20);
        if (fraction < 0 || fraction > 1) return;
        double remaining = fraction * wall.TotalThickness;
        for (int i = 0; i < wall.Layers.Count; i++)
        {
            remaining -= wall.Layers[i].Thickness;
            if (remaining <= 0) { LayerPicked?.Invoke(i); return; }
        }
    }

    private IBrush GetLayerBrush(SoundInsulationLayer layer)
    {
        if (layer.IsAirGap)
        {
            return layer.HasPorousFill ? new SolidColorBrush(Color.Parse("#444422")) : Brushes.Transparent;
        }

        return layer.Material?.Category switch
        {
            "Masif" => new SolidColorBrush(Color.Parse("#666666")),
            "Levha" => new SolidColorBrush(Color.Parse("#886644")),
            "Cam" => new SolidColorBrush(Color.Parse("#4488AA"), 0.6),
            _ => new SolidColorBrush(Color.Parse("#555555"))
        };
    }

    private void DrawLabel(DrawingContext ctx, string text, double x, double y, bool center = false)
    {
        var ft = new FormattedText(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Inter, Arial, sans-serif"),
            10,
            Brushes.White);
        ctx.DrawText(ft, new Point(center ? x - ft.Width / 2 : x, y));
    }
}
