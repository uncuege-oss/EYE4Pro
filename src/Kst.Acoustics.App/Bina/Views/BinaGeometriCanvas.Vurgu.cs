using System;
using Avalonia;
using Avalonia.Media;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.App.Bina.Views;

// m50 akıllı içe aktarma Faz 5: kontrol listesinde tıklanan noktayı (odaya düşmeyen mahal etiketi,
// duvara oturmayan açıklık adayı) çizimde işaretler ve görünümü oraya kaydırır.
public sealed partial class BinaGeometriCanvas
{
    private Point2D? _vurgu;
    private static readonly IPen VurguKalem = new Pen(new SolidColorBrush(Color.Parse("#FF4FD8")), 2.5);
    private static readonly IBrush VurguDolgu = new SolidColorBrush(Color.Parse("#40FF4FD8"));

    /// Katın yerel çerçevesinde bir noktayı işaretler; null işareti kaldırır.
    public Point2D? VurguNoktasi
    {
        get => _vurgu;
        set { _vurgu = value; InvalidateVisual(); }
    }

    /// Görünümü dünya noktasını ortalayacak biçimde kaydırır; yakınlaştırma en az <paramref name="enAzZoom"/> olur.
    public void Odakla(Point2D dunya, double enAzZoom = 2.5)
    {
        var kat = Kat;
        var bounds = PlanAlani;
        if (kat is null || bounds.Width < 4 || bounds.Height < 4) return;
        _fitPending = false;
        var (sc, ox, oy, minX, maxY) = GetLayout(bounds, kat);
        if (!double.IsFinite(sc) || sc <= 0) return;
        _zoom = Math.Max(_zoom, enAzZoom);
        var c = bounds.Center;
        var b = new Point(ox + (dunya.X - minX) * sc, oy + (maxY - dunya.Y) * sc);
        _pan = -((b - c) * _zoom);
        InvalidateVisual();
    }

    private void VurguCiz(DrawingContext ctx, Func<Point2D, Point> w2s)
    {
        if (_vurgu is not { } v) return;
        var p = w2s(v);
        ctx.DrawEllipse(VurguDolgu, VurguKalem, p, 16, 16);
        ctx.DrawLine(VurguKalem, new Point(p.X - 24, p.Y), new Point(p.X - 8, p.Y));
        ctx.DrawLine(VurguKalem, new Point(p.X + 8, p.Y), new Point(p.X + 24, p.Y));
        ctx.DrawLine(VurguKalem, new Point(p.X, p.Y - 24), new Point(p.X, p.Y - 8));
        ctx.DrawLine(VurguKalem, new Point(p.X, p.Y + 8), new Point(p.X, p.Y + 24));
    }
}
