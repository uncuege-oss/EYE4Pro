using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Kst.Acoustics.App.Controls;

internal static class DiffuserPreviewDrawing
{
    internal static readonly IBrush Background = Brush.Parse("#0F172A");
    internal static readonly IBrush TextBrush = Brush.Parse("#D8E4F0");
    internal static readonly IBrush Muted = Brush.Parse("#A2B4C9");
    internal static readonly IPen Edge = new Pen(Brush.Parse("#536A81"), 0.8);

    internal static void Label(DrawingContext context, string text, double x, double y, IBrush? color = null, double size = 11)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, size, color ?? TextBrush);
        context.DrawText(label, new Point(x, y));
    }

    internal static void Face(DrawingContext context, IBrush fill, Point a, Point b, Point c, Point d)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(a, true);
            path.LineTo(b);
            path.LineTo(c);
            path.LineTo(d);
            path.EndFigure(true);
        }
        context.DrawGeometry(fill, Edge, geometry);
    }

    internal static void WidthDimension(DrawingContext context, double left, double right, double y, double widthMm)
    {
        context.DrawLine(Edge, new Point(left, y), new Point(right, y));
        context.DrawLine(Edge, new Point(left, y - 3), new Point(left, y + 3));
        context.DrawLine(Edge, new Point(right, y - 3), new Point(right, y + 3));
        Label(context, $"{widthMm:0.##} mm", left, y + 1, Muted);
    }
}
