using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Kst.Acoustics.Core.RoomModes.Diffusers;
using static Kst.Acoustics.App.Controls.DiffuserPreviewDrawing;

namespace Kst.Acoustics.App.Controls;

public sealed class SkylineDiffuserPreviewControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<SkylineCell>?> CellsProperty =
        AvaloniaProperty.Register<SkylineDiffuserPreviewControl, IReadOnlyList<SkylineCell>?>(nameof(Cells));

    public IReadOnlyList<SkylineCell>? Cells { get => GetValue(CellsProperty); set => SetValue(CellsProperty, value); }

    private static readonly IBrush LeftFace = Brush.Parse("#52658B");
    private static readonly IBrush RightFace = Brush.Parse("#6C568D");
    private static readonly IBrush TopFace = Brush.Parse("#AAC0DE");

    static SkylineDiffuserPreviewControl() => AffectsRender<SkylineDiffuserPreviewControl>(CellsProperty);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        var cells = Cells;
        if (cells is not { Count: > 0 })
        {
            Label(context, "Skyline verisi yok", 9, 8);
            return;
        }

        double pitch = cells[0].SizeMm;
        double width = pitch * cells.Max(cell => cell.Column);
        double length = pitch * cells.Max(cell => cell.Row);
        double maxRelief = cells.Max(cell => cell.DepthMm);
        Label(context, $"Skyline · {width:0.##} × {length:0.##} mm · azami blok yüksekliği {maxRelief:0.#} mm", 9, 5);
        if (bounds.Width < 60 || bounds.Height < 75 || pitch <= 0) return;

        // Orthographic isometry. Horizontal axes and block heights have the same millimetre scale.
        const double horizontal = 0.8660254037844386;
        double plotHeight = bounds.Height - 55;
        double boxWidth = horizontal * (width + length);
        double boxHeight = (width + length) / 2 + maxRelief;
        double scale = Math.Min((bounds.Width - 26) / boxWidth, plotHeight / boxHeight);
        if (!double.IsFinite(scale) || scale <= 0) return;
        double originX = (bounds.Width - boxWidth * scale) / 2 + horizontal * length * scale;
        double originY = 24 + (plotHeight - boxHeight * scale) / 2 + maxRelief * scale;
        Point Project(double x, double y, double height) =>
            new(originX + (x - y) * horizontal * scale, originY + ((x + y) * 0.5 - height) * scale);

        foreach (var cell in cells.OrderBy(cell => cell.Row + cell.Column))
        {
            double x = (cell.Column - 1) * pitch, y = (cell.Row - 1) * pitch;
            double x2 = x + pitch, y2 = y + pitch, h = cell.DepthMm;
            var front = Project(x2, y2, h);
            var left = Project(x, y2, h);
            var right = Project(x2, y, h);
            if (h > 0)
            {
                Face(context, LeftFace, left, front, Project(x2, y2, 0), Project(x, y2, 0));
                Face(context, RightFace, front, right, Project(x2, y, 0), Project(x2, y2, 0));
            }
            Face(context, TopFace, Project(x, y, h), right, front, left);
        }

        var near = Project(width, length, 0);
        var side = Project(width, 0, 0);
        var offset = new Vector(5, 6);
        context.DrawLine(Edge, near + offset, side + offset);
        context.DrawLine(Edge, near, near + offset);
        context.DrawLine(Edge, side, side + offset);
        Label(context, $"{length:0.##} mm", (near.X + side.X) / 2 + 4, (near.Y + side.Y) / 2 + 5, Muted);
    }
}
