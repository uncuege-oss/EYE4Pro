using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Kst.Acoustics.App.ViewModels;

namespace Kst.Acoustics.App.Views;

public sealed class AbsorptionPlotControl : Control
{
    public static readonly StyledProperty<List<GraphPoint>?> PointsProperty = AvaloniaProperty.Register<AbsorptionPlotControl,List<GraphPoint>?>(nameof(Points));
    public static readonly StyledProperty<List<GraphPoint>?> OtherPointsProperty = AvaloniaProperty.Register<AbsorptionPlotControl,List<GraphPoint>?>(nameof(OtherPoints));
    public static readonly StyledProperty<List<GraphPoint>?> BaselineProperty = AvaloniaProperty.Register<AbsorptionPlotControl,List<GraphPoint>?>(nameof(Baseline));
    public static readonly StyledProperty<string> FirstLabelProperty = AvaloniaProperty.Register<AbsorptionPlotControl,string>(nameof(FirstLabel),"Normal geliş");
    public static readonly StyledProperty<string> OtherLabelProperty = AvaloniaProperty.Register<AbsorptionPlotControl,string>(nameof(OtherLabel),"Rastgele geliş");
    public List<GraphPoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty,value); }
    public List<GraphPoint>? OtherPoints { get => GetValue(OtherPointsProperty); set => SetValue(OtherPointsProperty,value); }
    public List<GraphPoint>? Baseline { get => GetValue(BaselineProperty); set => SetValue(BaselineProperty,value); }
    public string FirstLabel { get => GetValue(FirstLabelProperty); set => SetValue(FirstLabelProperty,value); }
    public string OtherLabel { get => GetValue(OtherLabelProperty); set => SetValue(OtherLabelProperty,value); }
    private static readonly IBrush Green = new SolidColorBrush(Color.Parse("#75D7B8")), Blue = new SolidColorBrush(Color.Parse("#76B7F6")), Gold = Brushes.SandyBrown;
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#284257")), .65);
    private sealed class CachedPath { public Size Size; public StreamGeometry? Geometry; }
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<List<GraphPoint>, CachedPath> _curves = new();
    private StreamGeometry GeometryFor(List<GraphPoint> data)
    {
        var cache = _curves.GetOrCreateValue(data);
        if (cache.Geometry is not null && cache.Size == Bounds.Size) return cache.Geometry;
        var path = new StreamGeometry();
        using (var line = path.Open())
        {
            line.BeginFigure(new Point(X(data[0].X), Y(data[0].Y)), false);
            for (int i=1; i<data.Count; i++) line.LineTo(new Point(X(data[i].X), Y(data[i].Y)));
            line.EndFigure(false);
        }
        cache.Size = Bounds.Size;
        cache.Geometry = path;
        return path;
    }

    private double? _frequency;
    private bool _pinned;
    private const double Left=38, Top=40, Right=22, Bottom=48;
    private static readonly double LogSpan = Math.Log(8000d/63);
    private double X(double f) => Left+(Bounds.Width-Left-Right)*Math.Log(f/63)/LogSpan;
    private double Y(double a) => Top+(Bounds.Height-Top-Bottom)*(1-a);

    static AbsorptionPlotControl() => AffectsRender<AbsorptionPlotControl>(PointsProperty,OtherPointsProperty,BaselineProperty,FirstLabelProperty,OtherLabelProperty);

    private void Inspect(Point p)
    {
        double fraction=Math.Clamp((p.X-Left)/Math.Max(1,Bounds.Width-Left-Right),0,1);
        _frequency=63*Math.Exp(fraction*LogSpan);
        InvalidateVisual();
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); if(!_pinned) Inspect(e.GetPosition(this)); }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Inspect(e.GetPosition(this)); _pinned=!_pinned; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if(!_pinned){_frequency=null; InvalidateVisual();} }

    private static double At(List<GraphPoint> data,double f)
    {
        int i=0,j=data.Count-1;
        while(j-i>1) { int m=(i+j)/2; if(data[m].X<f) i=m; else j=m; }
        if(data[i].X==data[j].X) return data[i].Y;
        double fraction=Math.Clamp(Math.Log(f/data[i].X)/Math.Log(data[j].X/data[i].X),0,1);
        return data[i].Y+(data[j].Y-data[i].Y)*fraction;
    }
    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        ctx.FillRectangle(new SolidColorBrush(Color.Parse("#081522")),new Rect(Bounds.Size));
        if(Bounds.Width<170 || Bounds.Height<Top+Bottom+20) return;
        void Label(string value,double x,double y, IBrush color, double size=11)
        {
            var text=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Typeface.Default,size,color);
            ctx.DrawText(text,new Point(x,y));
        }
        for(int i=0;i<=5;i++) { double y=Y(i*.2);ctx.DrawLine(GridPen,new(Left,y),new(Bounds.Width-Right,y));Label((i*.2).ToString("0.0"),4,y-7,Brushes.Silver); }
        foreach(double f in new[]{63,125,250,500,1000,2000,4000,8000})
        { double x=X(f);ctx.DrawLine(GridPen,new(x,Top),new(x,Y(0)));Label(f>=1000?$"{f/1000}k":$"{f}",x-8,Y(0)+4,Brushes.Silver); }
        var series=new (List<GraphPoint>? Data,string Name,IBrush Color)[] {(Points,FirstLabel,Green),(OtherPoints,OtherLabel,Blue),(Baseline,"Referans",Gold)};
        double legend=Left; var readings=new List<string>();
        foreach(var (data,name,color) in series)
        {
            if(data is not {Count:>0}) continue;
            Label(name,legend,7,color);legend+=name.Length*7+20;
            ctx.DrawGeometry(null,new Pen(color,1.6),GeometryFor(data));
            if(_frequency is { } f)
            {
                double value=At(data,f);
                readings.Add($"{name} {value:0.000}");
                ctx.DrawEllipse(color,null,new Point(X(f),Y(value)),3,3);
            }
        }
        if(_frequency is { } hz)
        {
            ctx.DrawLine(new Pen(Brushes.Silver,.7),new(X(hz),Top),new(X(hz),Y(0)));
            Label($"{hz:N1} Hz · "+string.Join(" / ",readings),Left,Bounds.Height-21,Brushes.White);
        }
    }
}
