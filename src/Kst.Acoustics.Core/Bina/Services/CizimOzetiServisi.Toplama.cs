using netDxf;
using netDxf.Blocks;
using netDxf.Entities;

namespace Kst.Acoustics.Core.Bina.Services;

// Çizimi tek geçişte ham birimde toplar. Ölçek kararı ve aday seçimi bu verinin üzerinde yapılır.
public static partial class CizimOzetiServisi
{
    internal readonly record struct P(double X, double Y);

    internal sealed class KatmanSayaci
    {
        public int Nesne, Metin, Yay90;
        public readonly Dictionary<string, int> Tipler = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Bloklar = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Ornekler = new();
        public readonly HashSet<string> Desenler = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<(P A, P B)> Segmentler = new();
        public readonly List<double> PoligonAlanHam = new();
    }

    internal sealed class HamPoligon
    {
        public required string Katman { get; init; }
        public required string Kaynak { get; init; }
        public required P[] Noktalar { get; init; }
        public string? Blok { get; init; }
        public double AlanHam { get; init; }
        public double MinX { get; init; }
        public double MinY { get; init; }
        public double MaxX { get; init; }
        public double MaxY { get; init; }
        /// Çizgi listesindeki kendi kenarları; çerçeveler kümelemeden bu aralıkla çıkarılır.
        public int SegBas { get; init; } = -1;
        public int SegSon { get; init; } = -1;
    }

    /// Yukseklik: yazı yüksekliği (ham birim; bilinmiyorsa 0). Metin katmanı mahal okuyucusu yazı sınıfını bununla ayırır.
    internal sealed record HamMetin(string Katman, P Konum, string Deger, string? Blok, double Yukseklik = 0);

    internal sealed record HamAttribute(string Etiket, string Deger, P Konum);

    internal sealed record HamInsert(Block Blok, string Katman, P Konum, double Donus, double Sx, double Sy,
        List<HamAttribute> Attributeler, string? DisBlok, int Ebeveyn);

    internal sealed record HamYay(string Katman, P Merkez, double R, double Bas, double Bit, string? Blok, int Ebeveyn);

    internal sealed class Toplayici
    {
        public readonly Dictionary<string, KatmanSayaci> Katmanlar = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<HamPoligon> Poligonlar = new();
        // Açık duvar çizgisinin iki ucu kapı kasasında bitebilir. Özetin aday
        // listesine kapalı poligon olarak ekleme, yalnız yerel geometriye aktar.
        public readonly List<(string Katman, List<P> Noktalar)> AcikDuvarAdaylari = new();
        public readonly List<HamMetin> Metinler = new();
        public readonly List<HamInsert> Insertler = new();
        public readonly List<HamYay> Yaylar = new();
        public readonly List<double> MetinYukseklikleri = new();
        public readonly List<(P A, P B)> Segmentler = new();
        public int AcilmisNesne, PatlatmaHatasi;
        public double MinX = double.PositiveInfinity, MinY = double.PositiveInfinity,
            MaxX = double.NegativeInfinity, MaxY = double.NegativeInfinity;

        public KatmanSayaci K(string ad)
        {
            if (!Katmanlar.TryGetValue(ad, out var k)) Katmanlar[ad] = k = new KatmanSayaci();
            return k;
        }

        private void Sinir(P p)
        {
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) return;
            if (p.X < MinX) MinX = p.X; if (p.Y < MinY) MinY = p.Y;
            if (p.X > MaxX) MaxX = p.X; if (p.Y > MaxY) MaxY = p.Y;
        }

        private void Seg(KatmanSayaci k, P a, P b)
        {
            Segmentler.Add((a, b)); k.Segmentler.Add((a, b)); Sinir(a); Sinir(b);
        }

        private void Cizgi(KatmanSayaci k, IReadOnlyList<P> noktalar, bool kapali)
        {
            for (int i = 1; i < noktalar.Count; i++) Seg(k, noktalar[i - 1], noktalar[i]);
            if (kapali && noktalar.Count > 2) Seg(k, noktalar[^1], noktalar[0]);
        }

        private void Poligon(KatmanSayaci k, string katman, string kaynak, List<P> noktalar, string? blok, int segBas = -1, int segSon = -1)
        {
            if (noktalar.Count > 3 && Yakin(noktalar[0], noktalar[^1])) noktalar.RemoveAt(noktalar.Count - 1);
            if (noktalar.Count < 3) return;
            double alan = Alan(noktalar);
            if (!(alan > 0) || !double.IsFinite(alan)) return;
            k.PoligonAlanHam.Add(alan);
            Poligonlar.Add(new HamPoligon {
                Katman = katman, Kaynak = kaynak, Noktalar = noktalar.ToArray(), Blok = blok, AlanHam = alan, SegBas = segBas, SegSon = segSon,
                MinX = noktalar.Min(p => p.X), MinY = noktalar.Min(p => p.Y),
                MaxX = noktalar.Max(p => p.X), MaxY = noktalar.Max(p => p.Y)
            });
        }

        private void MetinEkle(KatmanSayaci k, string katman, string? ham, Vector3 konum, string? blok, double yukseklik)
        {
            var deger = Temizle(ham);
            if (string.IsNullOrWhiteSpace(deger)) return;
            if (yukseklik > 0 && double.IsFinite(yukseklik)) MetinYukseklikleri.Add(yukseklik);
            k.Metin++;
            if (k.Ornekler.Count < 12 && !k.Ornekler.Contains(deger)) k.Ornekler.Add(Kisalt(deger, 40));
            var p = new P(konum.X, konum.Y);
            Metinler.Add(new HamMetin(katman, p, deger, blok, yukseklik > 0 && double.IsFinite(yukseklik) ? yukseklik : 0)); Sinir(p);
        }

        public void Gez(IEnumerable<EntityObject> nesneler, string? miras, string? disBlok, int ebeveyn, int derinlik,
            HashSet<string>? attributeMetinleri)
        {
            if (derinlik > 16) throw new InvalidOperationException("CAD blok iç içe geçme sınırı aşıldı (16). Çizimi sadeleştirin.");
            foreach (var nesne in nesneler)
            {
                if (!nesne.IsVisible) continue;
                string katman = string.IsNullOrEmpty(nesne.Layer?.Name) || (nesne.Layer.Name == "0" && miras is not null)
                    ? miras ?? "0" : nesne.Layer.Name;
                // Insert.Explode attribute değerlerini metin olarak da döndürür; etiket bir kez sayılır.
                if (attributeMetinleri is not null && nesne is Text or MText &&
                    attributeMetinleri.Remove(Temizle(nesne is Text tx ? tx.Value : ((MText)nesne).Value)))
                    continue;
                var k = K(katman);
                k.Nesne++; AcilmisNesne++;
                string tip = nesne.GetType().Name;
                k.Tipler[tip] = k.Tipler.GetValueOrDefault(tip) + 1;
                bool ters = nesne.Normal.Z < 0;
                P O(double x, double y) => ters ? new P(-x, y) : new P(x, y);
                switch (nesne)
                {
                    case Insert insert:
                    {
                        var attributeler = insert.Attributes
                            .Select(a => new HamAttribute(a.Tag ?? "", Temizle(a.Value), new P(a.Position.X, a.Position.Y)))
                            .Where(a => a.Deger.Length > 0).ToList();
                        int id = Insertler.Count;
                        var konum = new P(insert.Position.X, insert.Position.Y);
                        Insertler.Add(new HamInsert(insert.Block, katman, konum, insert.Rotation, insert.Scale.X, insert.Scale.Y,
                            attributeler, disBlok, ebeveyn));
                        Sinir(konum);
                        k.Bloklar[insert.Block.Name] = k.Bloklar.GetValueOrDefault(insert.Block.Name) + 1;
                        List<EntityObject> cocuklar;
                        try { cocuklar = insert.Explode(); }
                        catch (Exception) { PatlatmaHatasi++; break; }
                        var atla = attributeler.Count == 0 ? null
                            : new HashSet<string>(attributeler.Select(a => a.Deger), StringComparer.Ordinal);
                        Gez(cocuklar, katman, disBlok ?? insert.Block.Name, id, derinlik + 1, atla);
                        break;
                    }
                    case Text text: MetinEkle(k, katman, text.Value, text.Position, disBlok, text.Height); break;
                    case MText mtext: MetinEkle(k, katman, mtext.Value, mtext.Position, disBlok, mtext.Height); break;
                    case Line l: Seg(k, new P(l.StartPoint.X, l.StartPoint.Y), new P(l.EndPoint.X, l.EndPoint.Y)); break;
                    case Polyline2D p:
                    {
                        var noktalar = p.PolygonalVertexes(16).Select(v => O(v.X, v.Y)).ToList();
                        bool kapali = p.IsClosed || (noktalar.Count > 3 && Yakin(noktalar[0], noktalar[^1]));
                        int bas = Segmentler.Count;
                        Cizgi(k, noktalar, p.IsClosed);
                        if (kapali) Poligon(k, katman, "polyline", noktalar, disBlok, bas, Segmentler.Count);
                        else if (disBlok == null && noktalar.Count >= 2)
                            AcikDuvarAdaylari.Add((katman, noktalar));
                        break;
                    }
                    case Polyline3D p:
                    {
                        var noktalar = p.Vertexes.Select(v => new P(v.X, v.Y)).ToList();
                        int bas = Segmentler.Count;
                        Cizgi(k, noktalar, p.IsClosed);
                        if (p.IsClosed) Poligon(k, katman, "polyline", noktalar, disBlok, bas, Segmentler.Count);
                        break;
                    }
                    case Arc arc:
                    {
                        Cizgi(k, arc.PolygonalVertexes(16).Select(v => O(v.X, v.Y)).ToList(), false);
                        double tarama = ((arc.EndAngle - arc.StartAngle) % 360 + 360) % 360;
                        if (tarama is >= 75 and <= 105 && arc.Radius > 0)
                        {
                            k.Yay90++;
                            Yaylar.Add(new HamYay(katman, new P(arc.Center.X, arc.Center.Y), arc.Radius,
                                arc.StartAngle, arc.EndAngle, disBlok, ebeveyn));
                        }
                        break;
                    }
                    case Circle c: Cizgi(k, c.PolygonalVertexes(16).Select(v => O(v.X, v.Y)).ToList(), true); break;
                    case Ellipse e: Cizgi(k, e.PolygonalVertexes(16).Select(v => O(v.X, v.Y)).ToList(), e.IsFullEllipse); break;
                    case Spline s: Cizgi(k, s.PolygonalVertexes(16).Select(v => new P(v.X, v.Y)).ToList(), s.IsClosed); break;
                    case Hatch h:
                    {
                        if (h.Pattern?.Name is { Length: > 0 } desen && k.Desenler.Count < 4) k.Desenler.Add(desen);
                        foreach (var yol in h.BoundaryPaths)
                        {
                            var noktalar = new List<P>();
                            foreach (var kenar in yol.Edges)
                            {
                                EntityObject? e;
                                try { e = kenar.ConvertTo(); } catch (Exception) { continue; }
                                IEnumerable<P> parca = e switch {
                                    Line l => [O(l.StartPoint.X, l.StartPoint.Y), O(l.EndPoint.X, l.EndPoint.Y)],
                                    Polyline2D pl => pl.PolygonalVertexes(16).Select(v => O(v.X, v.Y)),
                                    Arc a => a.PolygonalVertexes(8).Select(v => O(v.X, v.Y)),
                                    Ellipse el => el.PolygonalVertexes(16).Select(v => O(v.X, v.Y)),
                                    Spline sp => sp.PolygonalVertexes(16).Select(v => O(v.X, v.Y)),
                                    _ => []
                                };
                                foreach (var n in parca)
                                    if (noktalar.Count == 0 || !Yakin(noktalar[^1], n)) noktalar.Add(n);
                            }
                            Poligon(k, katman, "tarama", noktalar, disBlok);
                        }
                        break;
                    }
                }
            }
        }
    }

    /// Blok içindeki 90° yay, blok tabanına göre: menteşe merkezi, yarıçap ve açılar (derece, saat yönü tersine).
    internal readonly record struct BlokYayi(double X, double Y, double R, double Bas, double Bit);

    /// Blok tanımının kendi koordinatlarındaki boyutu ve kapı/pencere ipuçları.
    internal sealed record BlokOzelligi(double MinX, double MinY, double MaxX, double MaxY, int Cizgi, List<BlokYayi> Yaylar)
    {
        public double Genislik => MaxX >= MinX ? MaxX - MinX : 0;
        public double Derinlik => MaxY >= MinY ? MaxY - MinY : 0;
        public IEnumerable<double> Yay90R => Yaylar.Select(y => y.R);
    }

    internal static BlokOzelligi BlokOzelliginiHesapla(Block blok)
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        int cizgi = 0; var yaylar = new List<BlokYayi>();
        void Ekle(double x, double y)
        {
            x -= blok.Origin.X; y -= blok.Origin.Y;
            if (x < minX) minX = x; if (y < minY) minY = y; if (x > maxX) maxX = x; if (y > maxY) maxY = y;
        }
        void Gez(IEnumerable<EntityObject> nesneler, int derinlik)
        {
            if (derinlik > 8) return;
            foreach (var e in nesneler)
            {
                if (!e.IsVisible) continue;
                bool ters = e.Normal.Z < 0;
                void O(double x, double y) => Ekle(ters ? -x : x, y);
                switch (e)
                {
                    case Line l: Ekle(l.StartPoint.X, l.StartPoint.Y); Ekle(l.EndPoint.X, l.EndPoint.Y); cizgi++; break;
                    case Polyline2D p:
                        var v = p.PolygonalVertexes(8);
                        foreach (var n in v) O(n.X, n.Y);
                        cizgi += Math.Max(1, v.Count - 1); break;
                    case Arc a:
                        // PolygonalVertexes yayın merkezine göredir (m50 Faz 7: merkez eklenmeyince berecik kapı blokları
                        // 300.000 birim genişliğinde görünüyordu).
                        foreach (var n in a.PolygonalVertexes(8)) O(a.Center.X + n.X, a.Center.Y + n.Y);
                        double tarama = ((a.EndAngle - a.StartAngle) % 360 + 360) % 360;
                        if (tarama is >= 75 and <= 105 && a.Radius > 0)
                        {
                            // Ters normalde (aynalı yay) X ekseni döner: θ → 180° − θ, yön de tersine döner.
                            double cx = (ters ? -a.Center.X : a.Center.X) - blok.Origin.X, cy = a.Center.Y - blok.Origin.Y;
                            yaylar.Add(ters ? new BlokYayi(cx, cy, a.Radius, 180 - a.EndAngle, 180 - a.StartAngle)
                                            : new BlokYayi(cx, cy, a.Radius, a.StartAngle, a.EndAngle));
                        }
                        break;
                    case Circle c: foreach (var n in c.PolygonalVertexes(8)) O(c.Center.X + n.X, c.Center.Y + n.Y); break;
                    case Insert i:
                        try { Gez(i.Explode(), derinlik + 1); } catch (Exception) { }
                        break;
                }
            }
        }
        Gez(blok.Entities, 0);
        return new BlokOzelligi(minX, minY, maxX, maxY, cizgi, yaylar);
    }

    private static bool Yakin(P a, P b) => Math.Abs(a.X - b.X) < 1e-9 * Math.Max(1, Math.Abs(a.X)) + 1e-9 &&
                                          Math.Abs(a.Y - b.Y) < 1e-9 * Math.Max(1, Math.Abs(a.Y)) + 1e-9;

    internal static double Alan(IReadOnlyList<P> p)
    {
        double a = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].X * p[i].Y - p[i].X * p[j].Y;
        return Math.Abs(a) / 2;
    }

    internal static P Agirlik(IReadOnlyList<P> p)
    {
        double a = 0, cx = 0, cy = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
        {
            double f = p[j].X * p[i].Y - p[i].X * p[j].Y;
            a += f; cx += (p[j].X + p[i].X) * f; cy += (p[j].Y + p[i].Y) * f;
        }
        if (Math.Abs(a) < 1e-12) return new P(p.Average(q => q.X), p.Average(q => q.Y));
        return new P(cx / (3 * a), cy / (3 * a));
    }

    internal static bool Icinde(HamPoligon poligon, P q)
    {
        if (q.X < poligon.MinX || q.X > poligon.MaxX || q.Y < poligon.MinY || q.Y > poligon.MaxY) return false;
        var p = poligon.Noktalar; bool icinde = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].Y > q.Y) != (p[j].Y > q.Y) &&
                q.X < (p[j].X - p[i].X) * (q.Y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X)
                icinde = !icinde;
        return icinde;
    }

    /// AutoCAD özel karakter kodları (%%P=±, %%C=Ø, %%D=°) kot ve ölçü metinlerinde okunur hâle getirilir.
    private static string Temizle(string? ham) => DxfKatPlaniParser.TemizleMetin(ham)
        .Replace("%%P", "±", StringComparison.OrdinalIgnoreCase).Replace("%%C", "Ø", StringComparison.OrdinalIgnoreCase)
        .Replace("%%D", "°", StringComparison.OrdinalIgnoreCase).Replace("%%U", "", StringComparison.OrdinalIgnoreCase);

    private static string Kisalt(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
