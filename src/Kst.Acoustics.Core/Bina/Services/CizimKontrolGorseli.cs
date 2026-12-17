using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using SkiaSharp;

namespace Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// m50 akıllı içe aktarma §4.4 (Faz 4): KONTROL çağrısı için kat görüntüsü (PNG).
/// Gri: kaynak çizim · açık dolgu + R…: üretilen oda · turuncu A…: kapı · mavi A…: pencere ·
/// mor kesikli D…: aday · kırmızı artı + yazı: mahal etiketi. Renk anlamları talimatla aynıdır.
/// </summary>
public static class CizimKontrolGorseli
{
    /// Uzun kenar (piksel). Görüntü modellerinin önerdiği üst sınıra yakın; daha büyüğü küçültülür, token boşa gider.
    public const int UzunKenar = 1568;

    private static readonly SKColor[] Dolgular =
    [
        new(255, 224, 178), new(200, 230, 201), new(187, 222, 251), new(248, 187, 208),
        new(225, 190, 231), new(255, 249, 196), new(178, 235, 242), new(215, 204, 200),
    ];

    public static byte[] Ciz(KontrolKati k)
    {
        var kat = k.Kat;
        var noktalar = kat.Odalar.SelectMany(o => o.Poligon)
            .Concat(kat.DxfSegmentler.SelectMany(s => new[] { s.A, s.B })).ToList();
        if (noktalar.Count == 0) noktalar.Add(new Point2D(0, 0));
        // Odaların, etiketlerin ve adayların çevresi esas alınır; arka plan çizgileri ancak 5 m'ye kadar taşabilir (pafta antedi resmi küçültmesin).
        var odaNoktalari = kat.Odalar.SelectMany(o => o.Poligon).Concat(k.Rapor.MahalEtiketleri.Select(e => e.Konum))
            .Concat(k.Adaylar.Values.SelectMany(d => new[] { d.Bas, d.Bit })).ToList();
        double minX, minY, maxX, maxY;
        if (odaNoktalari.Count > 0)
        {
            minX = odaNoktalari.Min(p => p.X) - 5; minY = odaNoktalari.Min(p => p.Y) - 5;
            maxX = odaNoktalari.Max(p => p.X) + 5; maxY = odaNoktalari.Max(p => p.Y) + 5;
        }
        else
        {
            minX = noktalar.Min(p => p.X); minY = noktalar.Min(p => p.Y);
            maxX = noktalar.Max(p => p.X); maxY = noktalar.Max(p => p.Y);
        }
        double gx = Math.Max(maxX - minX, 1), gy = Math.Max(maxY - minY, 1);
        double olcek = (UzunKenar - 40) / Math.Max(gx, gy);
        int w = (int)Math.Ceiling(gx * olcek) + 40, h = (int)Math.Ceiling(gy * olcek) + 70;
        SKPoint P(Point2D p) => new((float)((p.X - minX) * olcek + 20), (float)(h - 20 - (p.Y - minY) * olcek));

        using var yuzey = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = yuzey.Canvas;
        c.Clear(SKColors.White);
        using var yazi = SKTypeface.FromFamilyName("Arial") ?? SKTypeface.Default;
        using var kucuk = new SKFont(yazi, 11);
        using var orta = new SKFont(yazi, 13) { Embolden = true };
        using var baslik = new SKFont(yazi, 16) { Embolden = true };

        // Kaynak çizim.
        using (var gri = new SKPaint { Color = new SKColor(160, 160, 160), StrokeWidth = 1, IsAntialias = true, Style = SKPaintStyle.Stroke })
            foreach (var s in kat.DxfSegmentler) c.DrawLine(P(s.A), P(s.B), gri);

        // Odalar.
        int renk = 0;
        var odaKodlari = k.Odalar.Where(x => kat.Odalar.Contains(x.Value)).ToList();
        foreach (var (_, oda) in odaKodlari)
        {
            if (oda.Poligon.Count < 3) continue;
            using var yol = new SKPath();
            foreach (var sinir in oda.Sinirlar().Where(h => h.Count >= 3))
            {
                yol.MoveTo(P(sinir[0]));
                foreach (var p in sinir.Skip(1)) yol.LineTo(P(p));
                yol.Close();
            }
            using var dolgu = new SKPaint { Color = Dolgular[renk++ % Dolgular.Length].WithAlpha(150), Style = SKPaintStyle.Fill, IsAntialias = true };
            using var cerceve = new SKPaint { Color = new SKColor(60, 60, 60), StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke, IsAntialias = true };
            c.DrawPath(yol, dolgu);
            c.DrawPath(yol, cerceve);
        }

        // Açıklıklar (yansımalar kaynaklarıyla aynı çizgi; yalnız kaynak kodlu olanlar yazılır).
        using var kapiK = new SKPaint { Color = new SKColor(230, 120, 0), StrokeWidth = 4, IsAntialias = true, StrokeCap = SKStrokeCap.Butt };
        using var pencereK = new SKPaint { Color = new SKColor(0, 120, 230), StrokeWidth = 4, IsAntialias = true, StrokeCap = SKStrokeCap.Butt };
        foreach (var a in kat.Acikliklar.Where(a => !a.IptalEdildi))
            c.DrawLine(P(a.Bas), P(a.Bit), a.Tip == BinaAciklikTipi.Kapi ? kapiK : pencereK);
        using var adayK = new SKPaint
        {
            Color = new SKColor(150, 0, 200), StrokeWidth = 3, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([6, 4], 0)
        };
        foreach (var (_, d) in k.Adaylar) c.DrawLine(P(d.Bas), P(d.Bit), adayK);

        // Mahal etiketleri (çizimdeki konum).
        using var etiketK = new SKPaint { Color = new SKColor(200, 0, 0), StrokeWidth = 1.5f, IsAntialias = true };
        using var etiketY = new SKPaint { Color = new SKColor(140, 0, 0), IsAntialias = true };
        foreach (var e in k.Rapor.MahalEtiketleri)
        {
            var q = P(e.Konum);
            c.DrawLine(q.X - 4, q.Y, q.X + 4, q.Y, etiketK);
            c.DrawLine(q.X, q.Y - 4, q.X, q.Y + 4, etiketK);
            c.DrawText(Kisalt(e.Etiket, 28), q.X + 5, q.Y + 12, SKTextAlign.Left, kucuk, etiketY);
        }

        // Kodlar en üstte, beyaz zeminli.
        void Kod(string metin, SKPoint q, SKColor renkK, SKFont font)
        {
            float gen = font.MeasureText(metin);
            using var zemin = new SKPaint { Color = SKColors.White.WithAlpha(210), Style = SKPaintStyle.Fill };
            c.DrawRect(q.X - gen / 2 - 2, q.Y - font.Size + 1, gen + 4, font.Size + 3, zemin);
            using var boya = new SKPaint { Color = renkK, IsAntialias = true };
            c.DrawText(metin, q.X, q.Y, SKTextAlign.Center, font, boya);
        }
        foreach (var (kod, oda) in odaKodlari)
            if (oda.Poligon.Count >= 3) Kod(kod, P(oda.IcSinirlar.Count == 0 ? Ic(oda.Poligon) : oda.Merkez), SKColors.Black, orta);
        foreach (var (kod, a) in k.Acikliklar.Where(x => !x.Value.IptalEdildi))
            Kod(kod, P(new Point2D((a.Bas.X + a.Bit.X) / 2, (a.Bas.Y + a.Bit.Y) / 2)),
                a.Tip == BinaAciklikTipi.Kapi ? new SKColor(170, 80, 0) : new SKColor(0, 80, 170), kucuk);
        foreach (var (kod, d) in k.Adaylar)
            Kod(kod, P(new Point2D((d.Bas.X + d.Bit.X) / 2, (d.Bas.Y + d.Bit.Y) / 2)), new SKColor(120, 0, 160), kucuk);

        using (var baslikY = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            c.DrawText($"{k.Kod} · {(k.BinaAdi is "" ? "" : k.BinaAdi + " · ")}{kat.Ad}   (1 m = {olcek:0.#} px)", 20, 24, SKTextAlign.Left, baslik, baslikY);

        using var resim = yuzey.Snapshot();
        using var veri = resim.Encode(SKEncodedImageFormat.Png, 100);
        return veri.ToArray();
    }

    /// Etiket noktası: içteki bir nokta (dışbükey olmayan odalarda ağırlık merkezi dışarı düşebilir).
    private static Point2D Ic(IReadOnlyList<Point2D> p)
    {
        var m = PoligonYardimci.Centroid(p.ToList());
        if (PoligonYardimci.IsPointInside(m, p)) return m;
        // Ağırlık merkezinden geçen yatay çizginin içte kalan en uzun parçasının ortası.
        var kesisimler = new List<double>();
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Count];
            if ((a.Y <= m.Y) == (b.Y <= m.Y)) continue;
            kesisimler.Add(a.X + (m.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
        }
        kesisimler.Sort();
        double enIyi = -1, x = m.X;
        for (int i = 0; i + 1 < kesisimler.Count; i += 2)
            if (kesisimler[i + 1] - kesisimler[i] > enIyi) { enIyi = kesisimler[i + 1] - kesisimler[i]; x = (kesisimler[i] + kesisimler[i + 1]) / 2; }
        return new Point2D(x, m.Y);
    }

    private static string Kisalt(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
