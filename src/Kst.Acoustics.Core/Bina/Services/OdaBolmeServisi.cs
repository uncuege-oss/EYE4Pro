using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

public sealed record OdaBolmeNoktasi(Point2D Konum, Point2D? Referans = null, Point2D? DuvarSonu = null);

public sealed record OdaBolmeSonucu(IReadOnlyList<Point2D> Kaynak, Point2D Bas, Point2D Bit,
    List<Point2D> Birinci, List<Point2D> Ikinci, double BirinciAlan, double IkinciAlan);

/// Seçilen noktadan geçen doğrunun yalnız o noktadaki oda içi parçasını kullanır.
/// Girintili odalarda doğrunun daha uzakta kestiği duvarlar böylece korunur.
public sealed class OdaBolmeServisi
{
    private const double Eps = 1e-8;
    private readonly Point2D[] _kaynak;
    private readonly List<Point2D> _sinir;

    private OdaBolmeServisi(Point2D[] kaynak, List<Point2D> sinir)
    {
        _kaynak = kaynak;
        _sinir = sinir;
    }

    public bool Guncel(IReadOnlyList<Point2D> sinir) => _kaynak.SequenceEqual(sinir);

    public static OdaBolmeServisi? Hazirla(IReadOnlyList<Point2D> kaynak)
    {
        var sinir = new List<Point2D>();
        foreach (var p in kaynak)
        {
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) return null;
            if (sinir.Count == 0 || Uzaklik(p, sinir[^1]) > Eps) sinir.Add(p);
        }
        if (sinir.Count > 1 && Uzaklik(sinir[0], sinir[^1]) <= Eps) sinir.RemoveAt(sinir.Count - 1);
        int n = sinir.Count;
        if (n < 3 || PoligonYardimci.Alan(sinir) <= Eps * Eps) return null;
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (PoligonYardimci.SegmentlerKesisiyor(sinir[i], sinir[(i + 1) % n],
                        sinir[j], sinir[(j + 1) % n])) return null;
            }
        }
        return new(kaynak.ToArray(), sinir);
    }

    public OdaBolmeNoktasi? BaslangicBul(Point2D fare, double yakalamaM)
    {
        int kenar = -1;
        double enYakin = yakalamaM;
        var nokta = fare;
        for (int i = 0; i < _sinir.Count; i++)
        {
            var a = _sinir[i];
            var b = _sinir[(i + 1) % _sinir.Count];
            var izd = PoligonYardimci.SegmentProje(fare, a, b);
            double d = Uzaklik(fare, izd);
            if (d > enYakin || (d == enYakin && kenar >= 0)) continue;
            kenar = i;
            enYakin = d;
            var yakinUc = Uzaklik(fare, a) <= Uzaklik(fare, b) ? a : b;
            nokta = Uzaklik(fare, yakinUc) <= yakalamaM ? yakinUc : izd;
        }
        if (kenar < 0) return PoligonYardimci.IsPointInside(fare, _sinir) ? new(fare) : null;

        // Düz duvarın üzerindeki ara tutamaçlar ölçü başlangıcını değiştirmesin.
        int n = _sinir.Count, bas = kenar, bit = (kenar + 1) % n;
        var ilk = _sinir[bas];
        var son = _sinir[bit];
        double boy = Uzaklik(ilk, son), ux = (son.X - ilk.X) / boy, uy = (son.Y - ilk.Y) / boy;
        bool AyniDogrultu(Point2D a, Point2D b) =>
            Math.Abs((b.X - a.X) * uy - (b.Y - a.Y) * ux) <= Eps && (b.X - a.X) * ux + (b.Y - a.Y) * uy > 0;
        while (AyniDogrultu(_sinir[(bas + n - 1) % n], _sinir[bas])) bas = (bas + n - 1) % n;
        while (AyniDogrultu(_sinir[bit], _sinir[(bit + 1) % n])) bit = (bit + 1) % n;
        return Uzaklik(nokta, _sinir[bas]) <= Uzaklik(nokta, _sinir[bit])
            ? new(nokta, _sinir[bas], _sinir[bit]) : new(nokta, _sinir[bit], _sinir[bas]);
    }

    private readonly record struct Kesisim(Point2D P, double Sira, double Uzaklik);

    public OdaBolmeSonucu? Bol(Point2D merkez, Point2D yon)
    {
        double boy = double.Hypot(yon.X, yon.Y);
        if (!double.IsFinite(boy) || boy <= Eps) return null;
        double ux = yon.X / boy, uy = yon.Y / boy;
        double Yanal(Point2D p) => (p.Y - merkez.Y) * ux - (p.X - merkez.X) * uy;
        var kesimler = new List<Kesisim>();
        void Ekle(Point2D p, double sira) =>
            kesimler.Add(new(p, sira, (p.X - merkez.X) * ux + (p.Y - merkez.Y) * uy));

        for (int i = 0; i < _sinir.Count; i++)
        {
            var a = _sinir[i];
            var b = _sinir[(i + 1) % _sinir.Count];
            double sa = Yanal(a), sb = Yanal(b);
            if (Math.Abs(sa) <= Eps) Ekle(a, i);
            else if (Math.Abs(sb) > Eps && Math.Sign(sa) != Math.Sign(sb))
            {
                double t = sa / (sa - sb);
                Ekle(new(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y)), i + t);
            }
        }
        kesimler.Sort((a, b) => a.Uzaklik.CompareTo(b.Uzaklik));
        // İçbükey köşede iki yön mümkünse imlecin gösterdiği tarafı önce dene.
        for (int i = kesimler.Count - 2; i >= 0; i--)
        {
            var a = kesimler[i];
            var b = kesimler[i + 1];
            if (a.Uzaklik > Eps || b.Uzaklik < -Eps || b.Uzaklik - a.Uzaklik <= Eps) continue;
            var orta = new Point2D((a.P.X + b.P.X) / 2, (a.P.Y + b.P.Y) / 2);
            if (!PoligonYardimci.IsPointInside(orta, _sinir) || Duvarda(orta)) continue;
            var p = SinirYayi(a, b);
            var q = SinirYayi(b, a);
            double alanP = PoligonYardimci.Alan(p), alanQ = PoligonYardimci.Alan(q);
            if (alanP > Eps * Eps && alanQ > Eps * Eps)
                return new(_kaynak, a.P, b.P, p, q, alanP, alanQ);
        }
        return null;
    }

    private bool Duvarda(Point2D p)
    {
        for (int i = 0; i < _sinir.Count; i++)
            if (PoligonYardimci.SegmentMesafesi(p, _sinir[i], _sinir[(i + 1) % _sinir.Count]) <= Eps)
                return true;
        return false;
    }

    private List<Point2D> SinirYayi(Kesisim a, Kesisim b)
    {
        var parca = new List<Point2D> { a.P };
        double bitis = b.Sira > a.Sira ? b.Sira : b.Sira + _sinir.Count;
        for (int i = (int)a.Sira + 1; i < bitis; i++) parca.Add(_sinir[i % _sinir.Count]);
        parca.Add(b.P);
        return parca;
    }

    private static double Uzaklik(Point2D a, Point2D b) => double.Hypot(b.X - a.X, b.Y - a.Y);
}
