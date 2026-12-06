using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.App.Bina.Views;

public sealed partial class BinaGeometriCanvas
{
    private static readonly IBrush BolmeMavi = new SolidColorBrush(Color.Parse("#48BFF5"), .42);
    private static readonly IBrush BolmeYesil = new SolidColorBrush(Color.Parse("#64DBAE"), .42);
    private static readonly Pen BolmeCizgisi = new(Brushes.White, 2) { DashStyle = new DashStyle([4, 2], 0) };

    private BinaOda? _bolunenOda;
    private OdaBolmeServisi? _bolme;
    private OdaBolmeNoktasi? _bolmeBas, _bolmeAday;
    private Point2D _bolmeYonu;
    private bool _mesafeGecerli;
    private OdaBolmeSonucu? _bolmeOnizleme;

    internal bool OdaBolmeModu => _bolme is not null;
    internal double? BolmeMesafesiCm => _bolmeBas?.Referans is { } r ? Distance(r, _bolmeBas.Konum) * 100 : null;
    internal event Action? BolmeAraciDegisti;
    internal event Action<string>? BolmeIpucu;
    internal Func<BinaOda, OdaBolmeSonucu, bool>? OdaBolIstegi { get; set; }

    internal void OdaBolmeyeBasla()
    {
        if (SeciliOda() is not { } oda) return;
        if (Kat?.BloklariGoster != true)
        {
            BolmeIpucu?.Invoke("Odayı bölmek için katın oda bloklarını görünür yapın.");
            return;
        }
        var servis = OdaBolmeServisi.Hazirla(oda.Poligon);
        if (servis is null)
        {
            BolmeIpucu?.Invoke("Bu odanın sınırı geçersiz. Bölmeden önce kesişen veya eksik kenarları düzeltin.");
            return;
        }
        if (_odaCizimModu) OdaCizimIptal();
        if (_aciklikEkleModu) AciklikEkleIptal();
        if (SeciliAciklikId is not null)
        {
            SetCurrentValue(SeciliAciklikIdProperty, null);
            OnAciklikSecildi?.Invoke(null);
        }
        ContextMenu?.Close();
        _bolme = servis;
        _bolunenOda = oda;
        _mesafeGecerli = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        Focus();
        BolmeAraciDegisti?.Invoke();
        BolmeIpucu?.Invoke("Bölme çizgisinin geçeceği noktayı duvarda veya odanın içinde seçin. Esc ile vazgeçin.");
        InvalidateVisual();
    }

    internal void BolmeyiKapat(string? mesaj = null)
    {
        if (!OdaBolmeModu) return;
        _bolme = null;
        _bolunenOda = null;
        _bolmeBas = _bolmeAday = null;
        _bolmeOnizleme = null;
        _bolmeYonu = default;
        Cursor = Cursor.Default;
        BolmeAraciDegisti?.Invoke();
        if (mesaj is not null) BolmeIpucu?.Invoke(mesaj);
        InvalidateVisual();
    }

    internal bool BolmeHedefiGuncel()
    {
        if (_bolme is null) return false;
        if (Kat?.BloklariGoster == true && _bolunenOda is { } oda && ReferenceEquals(SeciliOda(), oda) &&
            _bolme.Guncel(oda.Poligon)) return true;
        BolmeyiKapat("Oda seçimi veya sınırı değiştiği için bölme kapatıldı.");
        return false;
    }

    internal void BolmeMesafesiniAyarla(double cm)
    {
        if (_bolmeBas is not { Referans: { } a, DuvarSonu: { } b } bas || !BolmeHedefiGuncel()) return;
        double boy = Distance(a, b);
        _mesafeGecerli = double.IsFinite(cm) && cm >= 0 && cm <= boy * 100 + 1e-8;
        if (_mesafeGecerli)
        {
            double t = Math.Clamp(cm / (boy * 100), 0, 1);
            _bolmeBas = bas with { Konum = new(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y)) };
            BolmeOnizlemesiniGuncelle();
        }
        else
        {
            _bolmeOnizleme = null;
            BolmeIpucu?.Invoke($"Köşeden uzaklığı 0 ile {boy * 100:0.##} cm arasında girin.");
            InvalidateVisual();
        }
    }

    private void BolmeIsaretle(Point ekran, bool tiklandi)
    {
        if (!BolmeHedefiGuncel() || !TryGetWorldPoint(ekran, out var x, out var y)) return;
        double pikselM = 1 / (GetLayout(PlanAlani, Kat!).sc * _zoom);
        if (_bolmeBas is null)
        {
            _bolmeAday = _bolme!.BaslangicBul(new(x, y), VertexHitPx * pikselM);
            if (tiklandi && _bolmeAday is { } aday)
            {
                _bolmeBas = aday;
                if (aday.Referans is { } a && aday.DuvarSonu is { } b)
                    _bolmeYonu = new(a.Y - b.Y, b.X - a.X);
                BolmeAraciDegisti?.Invoke();
                BolmeOnizlemesiniGuncelle();
            }
            InvalidateVisual();
            return;
        }

        if (!_mesafeGecerli) return;
        var p = _bolmeBas.Konum;
        var yon = new Point2D(x - p.X, y - p.Y);
        double uzaklik = double.Hypot(yon.X, yon.Y);
        if (uzaklik > 3 * pikselM)
        {
            if (_bolmeBas.Referans is { } a && _bolmeBas.DuvarSonu is { } b)
            {
                double boy = Distance(a, b), nx = (a.Y - b.Y) / boy, ny = (b.X - a.X) / boy;
                // Duvarın normaline yakın hareketi döndürülmüş planlarda da tam dik tut.
                if (Math.Abs(yon.X * ny - yon.Y * nx) <= uzaklik * Math.Sin(6 * Math.PI / 180))
                {
                    int isaret = Math.Sign(yon.X * nx + yon.Y * ny);
                    yon = new(isaret * nx, isaret * ny);
                }
            }
            _bolmeYonu = yon;
        }
        BolmeOnizlemesiniGuncelle();
        if (tiklandi && _bolmeOnizleme is { } sonuc && _bolunenOda is { } oda)
        {
            // Model değişikliği bildirimleri artık bir taslakla yarışmasın.
            BolmeyiKapat();
            if (OdaBolIstegi?.Invoke(oda, sonuc) != true) BolmeIpucu?.Invoke("Oda değişti. Bölme noktasını yeniden seçin.");
        }
    }

    private void BolmeOnizlemesiniGuncelle()
    {
        _bolmeOnizleme = _bolme!.Bol(_bolmeBas!.Konum, _bolmeYonu);
        BolmeIpucu?.Invoke(_bolmeOnizleme is { } s
            ? $"{s.BirinciAlan:N2} m²  +  {s.IkinciAlan:N2} m²   ·   Yönü seçip ikinci kez tıklayın."
            : "İmleci iki ayrı alan oluşturacak yönde hareket ettirin.");
        InvalidateVisual();
    }

    private void BolmeOnizlemesiniCiz(DrawingContext ctx, Func<Point2D, Point> ekran)
    {
        if ((_bolmeBas ?? _bolmeAday) is not { } bas) return;
        var nokta = ekran(bas.Konum);
        if (_bolmeOnizleme is { } s)
        {
            void Boya(List<Point2D> sinir, IBrush dolgu)
            {
                var sekil = new StreamGeometry();
                using (var gc = sekil.Open())
                {
                    gc.BeginFigure(ekran(sinir[0]), true);
                    for (int i = 1; i < sinir.Count; i++) gc.LineTo(ekran(sinir[i]));
                    gc.EndFigure(true);
                }
                ctx.DrawGeometry(dolgu, null, sekil);
            }
            Boya(s.Birinci, BolmeMavi);
            Boya(s.Ikinci, BolmeYesil);
            ctx.DrawLine(BolmeCizgisi, ekran(s.Bas), ekran(s.Bit));
            Point Etiket(List<Point2D> parca)
            {
                var merkez = ekran(AlanEtiketiKonumu(parca));
                var alan = PlanAlani;
                if (alan.Width < 80 || alan.Height < 40) return merkez;
                var gorunen = new Point(Math.Clamp(merkez.X, 38, alan.Width - 38),
                    Math.Clamp(merkez.Y, 16, alan.Height - 16));
                if (gorunen != merkez && TryGetWorldPoint(gorunen, out double x, out double y) &&
                    PoligonYardimci.IsPointInside(new(x, y), parca)) return gorunen;
                return merkez;
            }
            var ilk = Etiket(s.Birinci);
            var son = Etiket(s.Ikinci);
            if (Math.Abs(ilk.Y - son.Y) < 20 && Math.Abs(ilk.X - son.X) < 70)
            {
                var ofset = new Vector(0, ilk.Y <= son.Y ? -12 : 12);
                ctx.DrawLine(DimensionPen, ilk, ilk + ofset);
                ctx.DrawLine(DimensionPen, son, son - ofset);
                ilk += ofset;
                son -= ofset;
            }
            DrawDimensionLabel(ctx, $"{s.BirinciAlan:N2} m²", ilk);
            DrawDimensionLabel(ctx, $"{s.IkinciAlan:N2} m²", son);
        }
        if (bas.Referans is { } r)
        {
            var refNokta = ekran(r);
            ctx.DrawLine(DimensionPen, refNokta, nokta);
            ctx.DrawEllipse(DimensionBrush, VertexPen, refNokta, 3, 3);
            if (_bolmeBas is null)
                DrawDimensionLabel(ctx, $"{Distance(r, bas.Konum) * 100:0.##} cm", nokta + new Vector(0, -16));
        }
        ctx.DrawEllipse(CizimBrush, VertexPen, nokta, 5, 5);
    }

    private static Point2D AlanEtiketiKonumu(List<Point2D> sinir)
    {
        var merkez = PoligonYardimci.Centroid(sinir);
        if (PoligonYardimci.IsPointInside(merkez, sinir)) return merkez;

        // İçbükey bir mahalde ağırlık merkezi dışarı düşebilir. Köşelerden
        // geçmeyen yatay bir kesitin en geniş iç aralığına etiketi yerleştir.
        var ordinatlar = sinir.Select(p => p.Y).Distinct().Order().ToArray();
        var aralik = ordinatlar.Zip(ordinatlar.Skip(1)).MaxBy(c => c.Second - c.First);
        double y = (aralik.First + aralik.Second) / 2;
        var xs = new List<double>();
        for (int i = 0; i < sinir.Count; i++)
        {
            var a = sinir[i];
            var b = sinir[(i + 1) % sinir.Count];
            if ((a.Y > y) != (b.Y > y)) xs.Add(a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
        }
        xs.Sort();
        double genislik = 0, x = merkez.X;
        for (int i = 0; i + 1 < xs.Count; i += 2)
        {
            double w = xs[i + 1] - xs[i];
            if (w <= genislik) continue;
            genislik = w;
            x = (xs[i + 1] + xs[i]) / 2;
        }
        return new(x, y);
    }
}
