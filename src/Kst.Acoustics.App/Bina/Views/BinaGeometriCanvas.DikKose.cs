using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.App.Bina.Views;

public sealed partial class BinaGeometriCanvas
{
    private (BinaOda Oda, Point2D Nokta)? _silmeOnizlemesi;
    private (BinaOda Oda, Point2D Bas, Point2D Bit, Point2D Onceki, Point2D Kose, Point2D Sonraki)? _dikKoseOnizlemesi;
    public Action<int>? OnDikKoseIstegi { get; set; }

    public BinaGeometriCanvas()
    {
        ContextRequested += DuzenlemeMenusuIstendi;
    }

    private void DuzenlemeMenusuIstendi(object? sender, ContextRequestedEventArgs e)
    {
        if (_odaCizimModu || _aciklikEkleModu || OdaBolmeModu || Kat is not { BloklariGoster: true } kat ||
            !e.TryGetPosition(this, out var tik)) return;

        // Görünür bir tutamaç, arkasındaki başka bir mahalin duvarından önce gelir.
        var oda = SeciliOda();
        int nokta = HitTestVertex(tik, oda);
        int kenar = -1;
        if (nokta < 0)
        {
            var hedef = EnYakinKenar(tik, sadeceSecili: false, tolerans: VertexHitPx);
            oda = hedef.Oda;
            nokta = HitTestVertex(tik, oda);
            if (hedef.Mesafe <= EdgeHitPx) kenar = hedef.Kenar;
        }
        if (oda is null || (nokta < 0 && kenar < 0)) return;

        e.Handled = true;
        if (SeciliAciklikId is not null)
        {
            SetCurrentValue(SeciliAciklikIdProperty, null);
            OnAciklikSecildi?.Invoke(null);
        }
        SetCurrentValue(SeciliOdaIdProperty, oda.Id);
        OnOdaSecildi?.Invoke(oda);

        var bounds = PlanAlani;
        var (sc, ox, oy, minX, maxY) = GetLayout(bounds, kat);
        Point Ekran(Point2D p) => W2Screen(p.X, p.Y, sc, ox, oy, minX, maxY, bounds);
        var sinir = oda.Poligon.ToArray();
        if (nokta >= 0) kenar = KisaKomsuKenar(sinir, nokta, tik, Ekran);
        var menu = new ContextMenu
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            PlacementRect = new Rect(tik.X, tik.Y - 14, 1, 28)
        };

        bool Guncel() => !_odaCizimModu && !_aciklikEkleModu && !OdaBolmeModu && ReferenceEquals(Kat, kat) &&
            kat.BloklariGoster && ReferenceEquals(SeciliOda(), oda) && oda.Poligon.SequenceEqual(sinir);

        void KomutEkle(string ad, Action goster, Action uygula)
        {
            var komut = new MenuItem { Header = ad };
            void Onizle()
            {
                if (!Guncel()) return;
                _silmeOnizlemesi = null;
                _dikKoseOnizlemesi = null;
                goster();
                InvalidateVisual();
            }
            komut.PointerEntered += (_, _) => Onizle();
            komut.GotFocus += (_, _) => Onizle();
            komut.PointerExited += (_, _) => OnizlemeyiKapat();
            komut.LostFocus += (_, _) => OnizlemeyiKapat();
            komut.Click += (_, _) =>
            {
                if (Guncel()) uygula();
                OnizlemeyiKapat();
            };
            menu.Items.Add(komut);
        }

        void DevreDisiKomut(string ad, string neden, bool nedeniGoster)
        {
            var komut = new MenuItem { Header = ad, IsEnabled = false };
            ToolTip.SetTip(komut, neden);
            menu.Items.Add(komut);
            if (nedeniGoster) menu.Items.Add(new MenuItem { Header = neden, IsEnabled = false });
        }

        if (nokta >= 0)
        {
            if (oda.NoktaSilinmisSinir(nokta) is not null)
                KomutEkle("Noktayı sil", () => _silmeOnizlemesi = (oda, sinir[nokta]),
                    () => OnVertexSilIstegi?.Invoke(nokta));
            else
                DevreDisiKomut("Noktayı sil", "Mahalde alan çevreleyen en az üç nokta kalmalı.", kenar < 0);
        }

        if (kenar >= 0)
        {
            if (OdaDikKoseServisi.KoseyiBul(sinir, kenar, out var neden) is { } kose)
            {
                var a = sinir[kenar];
                var b = sinir[(kenar + 1) % sinir.Length];
                var onceki = sinir[(kenar + sinir.Length - 1) % sinir.Length];
                var sonraki = sinir[(kenar + 2) % sinir.Length];
                var ilkBas = PoligonYardimci.SegmentMesafesi(a, onceki, kose) < 1e-8 ? a : onceki;
                var sonBit = PoligonYardimci.SegmentMesafesi(b, sonraki, kose) < 1e-8 ? b : sonraki;
                if (Ekran(kose).Y >= tik.Y) menu.Placement = PlacementMode.TopEdgeAlignedLeft;
                KomutEkle("Dik köşeye çevir", () => _dikKoseOnizlemesi = (oda, a, b, ilkBas, kose, sonBit),
                    () => OnDikKoseIstegi?.Invoke(kenar));
            }
            else DevreDisiKomut("Dik köşeye çevir", neden!, nokta < 0);
        }

        ContextMenu = menu;
        menu.Closed += (_, _) =>
        {
            OnizlemeyiKapat();
            if (ReferenceEquals(ContextMenu, menu)) ContextMenu = null;
        };
        menu.Open(this);
    }

    // Uçların yakalama alanları örtüşüyorsa, tıklanan kısa kenar da menüde erişilebilir.
    private static int KisaKomsuKenar(Point2D[] sinir, int nokta, Point tik, Func<Point2D, Point> ekrana)
    {
        int hedef = -1;
        double enYakin = double.PositiveInfinity;
        foreach (int i in new[] { (nokta + sinir.Length - 1) % sinir.Length, nokta })
        {
            var a = ekrana(sinir[i]);
            var b = ekrana(sinir[(i + 1) % sinir.Length]);
            if (a == b || Point.Distance(a, b) > 2 * VertexHitPx || NoktaKenarMesafe(tik, a, b) > EdgeHitPx)
                continue;
            double mesafe = Point.Distance(tik, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            if (mesafe < enYakin) { enYakin = mesafe; hedef = i; }
        }
        return hedef;
    }

    private void OnizlemeyiKapat()
    {
        _silmeOnizlemesi = null;
        _dikKoseOnizlemesi = null;
        InvalidateVisual();
    }

    private void DuzenlemeOnizlemesiniCiz(DrawingContext ctx, Func<Point2D, Point> ekrana)
    {
        if (_silmeOnizlemesi is { } s && ReferenceEquals(s.Oda, SeciliOda()))
        {
            var merkez = ekrana(s.Nokta);
            ctx.DrawEllipse(null, KapiPen, merkez, 8, 8);
            ctx.DrawEllipse(KapiBrush, VertexPen, merkez, 4, 4);
        }
        if (_dikKoseOnizlemesi is not { } p || !ReferenceEquals(p.Oda, SeciliOda())) return;
        ctx.DrawLine(CizimPen, ekrana(p.Bas), ekrana(p.Bit));
        var kose = ekrana(p.Kose);
        ctx.DrawLine(DikKoseOnizlemeKalemi, ekrana(p.Onceki), kose);
        ctx.DrawLine(DikKoseOnizlemeKalemi, kose, ekrana(p.Sonraki));
        ctx.DrawEllipse(CizimBrush, VertexPen, kose, 5, 5);
    }
}
