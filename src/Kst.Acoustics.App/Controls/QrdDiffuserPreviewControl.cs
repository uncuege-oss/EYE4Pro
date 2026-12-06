using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Kst.Acoustics.Core.RoomModes.Diffusers;
using static Kst.Acoustics.App.Controls.DiffuserPreviewDrawing;

namespace Kst.Acoustics.App.Controls;

public sealed class QrdDiffuserPreviewControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<DiffuserWell>?> WellsProperty =
        AvaloniaProperty.Register<QrdDiffuserPreviewControl, IReadOnlyList<DiffuserWell>?>(nameof(Wells));
    public static readonly StyledProperty<double> PanelHeightMmProperty =
        AvaloniaProperty.Register<QrdDiffuserPreviewControl, double>(nameof(PanelHeightMm), 600);
    public static readonly StyledProperty<double> DividerThicknessMmProperty =
        AvaloniaProperty.Register<QrdDiffuserPreviewControl, double>(nameof(DividerThicknessMm));

    public IReadOnlyList<DiffuserWell>? Wells { get => GetValue(WellsProperty); set => SetValue(WellsProperty, value); }
    public double PanelHeightMm { get => GetValue(PanelHeightMmProperty); set => SetValue(PanelHeightMmProperty, value); }
    public double DividerThicknessMm { get => GetValue(DividerThicknessMmProperty); set => SetValue(DividerThicknessMmProperty, value); }

    private static readonly IBrush Bottom = Brush.Parse("#41627D");
    private static readonly IBrush Side = Brush.Parse("#665481");
    private static readonly IBrush Roof = Brush.Parse("#9378B1");
    private static readonly IBrush Frame = Brush.Parse("#3C4859");

    static QrdDiffuserPreviewControl() =>
        AffectsRender<QrdDiffuserPreviewControl>(WellsProperty, PanelHeightMmProperty, DividerThicknessMmProperty);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        var wells = Wells;
        if (wells is not { Count: > 0 } || !double.IsFinite(PanelHeightMm) || PanelHeightMm <= 0)
        {
            Label(context, "Panel verisi yok", 9, 8);
            return;
        }

        double divider = Math.Max(0, DividerThicknessMm);
        double width = wells.Sum(well => well.WidthMm + divider);
        double deepest = wells.Max(well => well.DepthMm);
        Label(context, $"QRD · {width:0.##} × {PanelHeightMm:0.##} mm · azami derinlik {deepest:0.#} mm", 9, 5);
        if (bounds.Width < 60 || bounds.Height < 65 || width <= 0) return;

        // Cabinet projection: all dimensions share one millimetre scale, with a fixed oblique depth axis.
        const double depthX = 0.38, depthY = -0.32;
        double plotHeight = bounds.Height - 53;
        double boxWidth = width + deepest * depthX;
        double boxHeight = PanelHeightMm - deepest * depthY;
        double scale = Math.Min((bounds.Width - 26) / boxWidth, plotHeight / boxHeight);
        if (!double.IsFinite(scale) || scale <= 0) return;
        double frontLeft = (bounds.Width - boxWidth * scale) / 2;
        double frontTop = 24 + (plotHeight - boxHeight * scale) / 2 - deepest * depthY * scale;
        Point Project(double x, double down, double depth) =>
            new(frontLeft + scale * (x + depthX * depth), frontTop + scale * (down + depthY * depth));

        var frontTopLeft = Project(0, 0, 0);
        var frontBottomRight = Project(width, PanelHeightMm, 0);
        Face(context, Frame, frontTopLeft, Project(width, 0, 0), Project(width, 0, deepest), Project(0, 0, deepest));
        Face(context, Side, Project(width, 0, 0), Project(width, 0, deepest),
            Project(width, PanelHeightMm, deepest), frontBottomRight);
        context.DrawRectangle(Frame, Edge, new Rect(frontTopLeft, frontBottomRight));
        double x = divider / 2;
        foreach (var well in wells)
        {
            double right = x + well.WidthMm;
            var opening = new Rect(Project(x, 0, 0), Project(right, PanelHeightMm, 0));
            using (context.PushClip(opening))
            {
                context.FillRectangle(Side, opening);
                var backTopLeft = Project(x, 0, well.DepthMm);
                var backBottomRight = Project(right, PanelHeightMm, well.DepthMm);
                context.DrawRectangle(Bottom, Edge, new Rect(backTopLeft, backBottomRight));
                Face(context, Side, opening.TopLeft, backTopLeft, Project(x, PanelHeightMm, well.DepthMm), opening.BottomLeft);
                Face(context, Roof, opening.BottomLeft, opening.BottomRight, backBottomRight, Project(x, PanelHeightMm, well.DepthMm));
            }
            context.DrawRectangle(null, Edge, opening);
            x = right + divider;
        }
        WidthDimension(context, frontLeft, frontLeft + width * scale, frontBottomRight.Y + 5, width);
    }
}
