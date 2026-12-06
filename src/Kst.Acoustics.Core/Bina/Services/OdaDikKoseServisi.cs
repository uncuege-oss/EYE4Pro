using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

/// Bir pahın iki ucunun yerine geçecek dik köşeyi katın yerel koordinatlarında bulur.
public static class OdaDikKoseServisi
{
    private const double MesafeToleransi = 1e-8;
    private static readonly double DikAcidanSapma = Math.Sin(2 * Math.PI / 180);

    public static Point2D? KoseyiBul(IReadOnlyList<Point2D> sinir, int kenar, out string? neden)
    {
        int n = sinir.Count;
        neden = "İki ucu birleştirmek için mahalde en az dört köşe olmalı.";
        if (n < 4 || kenar < 0 || kenar >= n) return null;
        int onceki = (kenar + n - 1) % n, bitis = (kenar + 1) % n, sonraki = (kenar + 2) % n;
        var p = sinir[onceki];
        var a = sinir[kenar];
        var b = sinir[bitis];
        var d = sinir[sonraki];
        double ux = a.X - p.X, uy = a.Y - p.Y, vx = b.X - d.X, vy = b.Y - d.Y;
        double ilkBoy = double.Hypot(ux, uy), sonBoy = double.Hypot(vx, vy);
        neden = "Komşu duvarların yönleri belirlenemedi.";
        if (!(ilkBoy > MesafeToleransi && sonBoy > MesafeToleransi)) return null;
        ux /= ilkBoy; uy /= ilkBoy;
        vx /= sonBoy; vy /= sonBoy;
        neden = "Komşu duvarlar arasındaki açı 90° ± 2° olmalı.";
        if (Math.Abs(ux * vx + uy * vy) > DikAcidanSapma) return null;

        // Daha uzun duvarın doğrultusu sabit. Karşı duvarın uzak ucunu bu
        // doğruya izdüşürmek, döndürülmüş planda da tam 90° verir.
        double t = (d.X - a.X) * ux + (d.Y - a.Y) * uy;
        double s = (p.X - b.X) * vx + (p.Y - b.Y) * vy;
        var kose = ilkBoy >= sonBoy
            ? new Point2D(a.X + t * ux, a.Y + t * uy)
            : new Point2D(b.X + s * vx, b.Y + s * vy);
        neden = "Duvarların ileri uzantıları bu kenarda birleşmiyor.";
        if (!double.IsFinite(kose.X) || !double.IsFinite(kose.Y) ||
            (kose.X - a.X) * ux + (kose.Y - a.Y) * uy <= MesafeToleransi ||
            (kose.X - b.X) * vx + (kose.Y - b.Y) * vy <= MesafeToleransi) return null;

        neden = "Yeni duvar mahalin başka bir kenarıyla kesişiyor.";
        for (int i = sonraki; i != onceki; i = (i + 1) % n)
        {
            int j = (i + 1) % n;
            // Komşu kenarla tek ortak uç geçerli, aynı ışında geri katlanma geçersiz.
            bool ilkKesisir = j == onceki ? AyniIsinda(p, kose, sinir[i])
                : PoligonYardimci.SegmentlerKesisiyor(p, kose, sinir[i], sinir[j]);
            bool sonKesisir = i == sonraki ? AyniIsinda(d, kose, sinir[j])
                : PoligonYardimci.SegmentlerKesisiyor(d, kose, sinir[i], sinir[j]);
            if (ilkKesisir || sonKesisir) return null;
        }
        neden = null;
        return kose;
    }

    private static bool AyniIsinda(Point2D uc, Point2D a, Point2D b)
    {
        double x = a.X - uc.X, y = a.Y - uc.Y, bx = b.X - uc.X, by = b.Y - uc.Y;
        return x * bx + y * by > 0 && Math.Abs(x * by - y * bx) <= MesafeToleransi * double.Hypot(x, y);
    }
}
