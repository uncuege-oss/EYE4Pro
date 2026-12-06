using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.Controls;

public sealed class PanelContourView : Control
{
    public static readonly StyledProperty<DxfAnalysisResult?> AnalysisProperty =
        AvaloniaProperty.Register<PanelContourView,DxfAnalysisResult?>(nameof(Analysis));
    public DxfAnalysisResult? Analysis { get => GetValue(AnalysisProperty); set => SetValue(AnalysisProperty,value); }
    private static readonly ConditionalWeakTable<object, ContourDrawing> Cache = new();
    static PanelContourView() => AffectsRender<PanelContourView>(AnalysisProperty);

    private sealed record ContourDrawing(StreamGeometry Sheet, StreamGeometry Guides);

    private static ContourDrawing Drawing(DxfAnalysisResult result) => Cache.GetValue(result.PreviewContours, _ =>
    {
        var sheet = new StreamGeometry();
        var guides = new StreamGeometry();
        if (result.PanelBounds is not { } bounds) return new(sheet, guides);
        double width = Math.Max(1e-12,bounds.MaxX-bounds.MinX), height = Math.Max(1e-12,bounds.MaxY-bounds.MinY);
        using var solids = sheet.Open();
        using var lines = guides.Open();
        solids.SetFillRule(FillRule.EvenOdd);
        foreach (var contour in result.PreviewContours)
        {
            if (contour.Points.Count < 2) continue;
            bool guide = contour.Kind == DxfContourKind.Guide;
            var ctx = guide ? lines : solids;
            Point Local(DxfPoint p) => new((p.X-bounds.MinX)/width,(bounds.MaxY-p.Y)/height);
            ctx.BeginFigure(Local(contour.Points[0]), !guide && contour.Closed);
            for (int i=1; i<contour.Points.Count; i++) ctx.LineTo(Local(contour.Points[i]));
            ctx.EndFigure(contour.Closed);
        }
        return new(sheet, guides);
    });

    internal static void DrawFace(DrawingContext ctx, DxfAnalysisResult result, Point origin, Point right, Point bottom,
        IBrush material, bool showGuides)
    {
        if (result.PanelBounds is null) return;
        var drawing = Drawing(result);
        var transform = new Matrix(right.X-origin.X,right.Y-origin.Y,bottom.X-origin.X,bottom.Y-origin.Y,origin.X,origin.Y);
        using var pose = ctx.PushTransform(transform);
        ctx.DrawGeometry(material, null, drawing.Sheet);
        if (showGuides) ctx.DrawGeometry(null,new Pen(Brushes.Orange,.002),drawing.Guides);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(new SolidColorBrush(Color.Parse("#08111B")),new Rect(Bounds.Size));
        if (Analysis is not {PanelBounds: { } b} result) return;
        double w=b.MaxX-b.MinX,h=b.MaxY-b.MinY;
        if (w<=0 || h<=0 || Bounds.Width<8 || Bounds.Height<8) return;
        double scale = Math.Min((Bounds.Width-8)/w,(Bounds.Height-8)/h)*.92;
        double x=(Bounds.Width-w*scale)/2,y=(Bounds.Height-h*scale)/2;
        using var clip = context.PushClip(new Rect(0,0,Bounds.Width,Bounds.Height));
        DrawFace(context,result,new(x,y),new(x+w*scale,y),new(x,y+h*scale),Brushes.LightSteelBlue,true);
    }
}
