using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    // Pafta kenarı ile çizim başlangıcı arasındaki boşluk her paftada aynı olmayabilir.
    private sealed record DuvarIzi(string Katman, double En, double Boy, double X, double Y);

    private static List<DuvarIzi> DuvarIzleri(Baglam ctx, int no)
    {
        var katmanlar = ctx.Yorum.OdaKaynagi.DuvarKatmanlari.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var izler = new HashSet<DuvarIzi>();
        foreach (var (ad, k) in ctx.T.Katmanlar.Where(k => katmanlar.Contains(k.Key)))
            foreach (var (a, b) in k.Segmentler)
            {
                var orta = new P((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                double w = Math.Abs(a.X - b.X) * ctx.S, h = Math.Abs(a.Y - b.Y) * ctx.S;
                if (Math.Max(w, h) < .75 || Math.Min(w, h) > .01 || ctx.BolgeBul(orta) != no) continue;
                izler.Add(new(ad, Math.Round(w, 2), Math.Round(h, 2), orta.X * ctx.S, orta.Y * ctx.S));
            }
        return izler.ToList();
    }

    private static void TekrarlananDuvarlarlaHizala(Baglam ctx)
    {
        if (ctx.Bolgeler.Count < 2) return;
        var izler = ctx.Bolgeler.Select((_, i) => DuvarIzleri(ctx, i)).ToList();
        var ortak = ctx.Bolgeler.Where(b => b.Pafta.KatSirasi == 0).OrderByDescending(b => b.Alan).FirstOrDefault();
        foreach (var grup in Enumerable.Range(0, ctx.Bolgeler.Count).GroupBy(i => ctx.Bolgeler[i].Pafta.Bina))
        {
            int referans = grup.OrderByDescending(i => ctx.Bolgeler[i].Pafta.Kaynak == ortak?.Pafta.Kaynak)
                .ThenBy(i => Math.Abs(ctx.Bolgeler[i].Pafta.KatSirasi)).First();
            var sabit = ctx.Bolgeler[referans];
            var indeks = izler[referans].ToLookup(d => (d.Katman, d.En, d.Boy));
            foreach (int i in grup.Where(i => i != referans))
            {
                var b = ctx.Bolgeler[i];
                double x0 = (b.HizaKosesi.X - sabit.HizaKosesi.X) * ctx.S;
                double y0 = (b.HizaKosesi.Y - sabit.HizaKosesi.Y) * ctx.S;
                var oylar = new List<(DuvarIzi Iz, double X, double Y)>();
                foreach (var iz in izler[i])
                {
                    var esler = indeks[(iz.Katman, iz.En, iz.Boy)];
                    if (esler.Count() > 100) continue;
                    foreach (var es in esler)
                    {
                        double dx = iz.X - es.X - x0, dy = iz.Y - es.Y - y0;
                        if (Math.Abs(dx) <= 5 && Math.Abs(dy) <= 5) oylar.Add((iz, dx, dy));
                    }
                }
                var adaylar = oylar.GroupBy(o => (Math.Round(o.X, 2), Math.Round(o.Y, 2)))
                    .Select(g => g.DistinctBy(o => o.Iz).ToList()).OrderByDescending(g => g.Count).Take(2).ToList();
                if (adaylar.Count == 0) continue;
                var a = adaylar[0];
                if (a.Count < 10 || adaylar.Count > 1 && a.Count < adaylar[1].Count * 1.6 ||
                    a.Count(o => o.Iz.En > .5) < 3 || a.Count(o => o.Iz.Boy > .5) < 3 ||
                    a.Max(o => o.Iz.X) - a.Min(o => o.Iz.X) < 5 || a.Max(o => o.Iz.Y) - a.Min(o => o.Iz.Y) < 3) continue;
                double x = a.Average(o => o.X), y = a.Average(o => o.Y);
                if (Math.Abs(x) + Math.Abs(y) < .005) continue;
                ctx.Bolgeler[i] = b with
                {
                    HizaKosesi = new P(b.HizaKosesi.X + x / ctx.S, b.HizaKosesi.Y + y / ctx.S),
                    HizaNotu = $"{sabit.Pafta.Kaynak} ile {a.Count} ortak duvar çizgisine göre hizalandı (X {-x:0.###} m, Y {-y:0.###} m)."
                };
            }
        }
    }

    private static double? AynaEkseni(List<DuvarIzi> izler)
    {
        var oylar = new List<double>();
        foreach (var g in izler.GroupBy(d => (d.Katman, d.En, d.Boy, Y: Math.Round(d.Y, 2))))
        {
            if (g.Count() > 100) continue;
            foreach (var a in g)
                foreach (var b in g.Where(t => t.X > a.X + 5)) oylar.Add((a.X + b.X) / 2);
        }
        var gruplar = oylar.GroupBy(x => Math.Round(x, 2)).OrderByDescending(g => g.Count()).Take(2).ToList();
        return gruplar.Count > 0 && gruplar[0].Count() >= 10 &&
            (gruplar.Count == 1 || gruplar[0].Count() >= 1.5 * gruplar[1].Count()) ? gruplar[0].Average() : null;
    }

    // Her kenar boyunca örnek al. Yalnız yakın ve paralel çizgiler duvar kanıtıdır.
    private static double DuvarDestegi(List<Point2D> p, List<(Point2D A, Point2D B)> duvar)
    {
        int toplam = 0, uyum = 0;
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Count];
            double l = Uzaklik(a,b);
            int n = (int)Math.Ceiling(l / .25);
            for (int j = 0; j < n; j++)
            {
                double t = (j + .5) / n;
                var q = new Point2D(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
                toplam++;
                if (duvar.Any(s => Math.Min(s.A.X,s.B.X) <= q.X + .12 && Math.Max(s.A.X,s.B.X) >= q.X - .12 &&
                    Math.Min(s.A.Y,s.B.Y) <= q.Y + .12 && Math.Max(s.A.Y,s.B.Y) >= q.Y - .12 &&
                    Math.Abs((b.X-a.X)*(s.B.Y-s.A.Y) - (b.Y-a.Y)*(s.B.X-s.A.X)) <= .1*l*Uzaklik(s.A,s.B) &&
                    PoligonYardimci.SegmentMesafesi(q,s.A,s.B) < .12)) uyum++;
            }
        }
        return uyum / (double)Math.Max(1,toplam);
    }

    private static void EksikSinirlariTamamla(Baglam ctx, int no, List<OdaTaslagi> odalar, List<Mahal> mahaller,
        HashSet<string> duvarKatmanlari, MotorKatRaporu rapor)
    {
        var bolge = ctx.Bolgeler[no];
        bool Bende(P q) => ctx.BolgeBul(q) == no;
        bool IcerirMi(OdaTaslagi o, Mahal m) => PoligonYardimci.IsPointInside(ctx.M(m.Konum),o.Poligon);
        bool tarama = rapor.OdaYontemi == "duvar_boslugu";
        var eksikler = mahaller.Where(m => m.YaziliAlanM2 is >= MinOdaM2 and <= MaksOdaM2 &&
            (tarama ? odalar.Any(o => IcerirMi(o,m) && Math.Abs(o.AlanM2/m.YaziliAlanM2.Value-1) > .03)
                    : !odalar.Any(o => IcerirMi(o,m)))).ToList();
        if (eksikler.Count == 0) return;
        var duvar = ctx.T.Katmanlar.Where(k => duvarKatmanlari.Contains(k.Key)).SelectMany(k => k.Value.Segmentler)
            .Where(s => Bende(new P((s.A.X+s.B.X)/2,(s.A.Y+s.B.Y)/2))).Select(s => (A:ctx.M(s.A), B:ctx.M(s.B))).ToList();
        if (duvar.Count == 0) return;
        var kaynaklar = new List<(Mahal Etiket, List<Point2D> Sinir, string Pafta)>();
        var odaKatmanlari = ctx.Yorum.OdaKaynagi.Katmanlar.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < ctx.Bolgeler.Count; i++)
        {
            var diger = ctx.Bolgeler[i];
            if (i == no || diger.Pafta.Bina != bolge.Pafta.Bina) continue;
            var etiketler = MahalleriOku(ctx,q => ctx.BolgeBul(q) == i);
            foreach (var m in etiketler.Where(m => m.YaziliAlanM2 > 0 && eksikler.Any(e => e.Ad == m.Ad && e.YaziliAlanM2 == m.YaziliAlanM2)))
            {
                var h = ctx.T.Poligonlar.Where(h => odaKatmanlari.Contains(h.Katman) &&
                    CizimOzetiServisi.Icinde(h,m.Konum) && ctx.BolgeBul(CizimOzetiServisi.Agirlik(h.Noktalar)) == i)
                    .MinBy(h => h.AlanHam);
                if (h == null) continue;
                var tasinan = Temizle(h.Noktalar.Select(p => ctx.M(new P(p.X - diger.HizaKosesi.X + bolge.HizaKosesi.X,
                    p.Y - diger.HizaKosesi.Y + bolge.HizaKosesi.Y))).ToList());
                kaynaklar.Add((m,tasinan,diger.Pafta.Kaynak));
            }
        }
        double? eksen = tarama ? null : AynaEkseni(DuvarIzleri(ctx,no));
        var cephe = new Lazy<List<(Point2D, Point2D)>>(() => duvar.Concat(ctx.T.Katmanlar
            .Where(k => k.Key.Contains("korkuluk",StringComparison.OrdinalIgnoreCase) ||
                k.Key.StartsWith("gorunus",StringComparison.OrdinalIgnoreCase) || k.Key.Equals("PEKA",StringComparison.OrdinalIgnoreCase) ||
                ctx.Yorum.Aciklik.YayKatmanlari.Contains(k.Key,StringComparer.OrdinalIgnoreCase))
            .SelectMany(k => k.Value.Segmentler).Where(s => Bende(new P((s.A.X+s.B.X)/2,(s.A.Y+s.B.Y)/2)))
            .Select(s => (ctx.M(s.A),ctx.M(s.B)))).ToList());
        var asil = odalar.ToList();
        var tamamlanan = new List<string>();
        foreach (var m in eksikler)
        {
            var eski = odalar.FirstOrDefault(o => IcerirMi(o,m));
            if (tarama != (eski != null)) continue;
            var q = ctx.M(m.Konum);
            double alan = m.YaziliAlanM2!.Value;
            var adaylar = new List<(List<Point2D> P, string Kaynak, double Esik)>();
            foreach (var k in kaynaklar.Where(k => k.Etiket.Ad == m.Ad && k.Etiket.YaziliAlanM2 == alan))
                adaylar.Add((k.Sinir, k.Pafta, .55));
            if (eksen is double x)
                foreach (var o in asil.Where(o => Math.Abs(o.AlanM2-alan) < .02*alan &&
                    mahaller.Any(e => e.Ad == m.Ad && e.YaziliAlanM2 == alan && IcerirMi(o,e))))
                    adaylar.Add((o.Poligon.Select(p => new Point2D(2*x-p.X,p.Y)).Reverse().ToList(), "simetrik kanat", .45));
            foreach (var (p,kaynak,esik) in adaylar)
            {
                if (p.Count < 3 || !PoligonYardimci.IsPointInside(q,p) ||
                    Math.Abs(Math.Abs(PoligonYardimci.Alan(p))-alan) > .30*alan ||
                    !p.All(v => v.X >= bolge.Sinir[0]*ctx.S-.015 && v.X <= bolge.Sinir[2]*ctx.S+.015 &&
                        v.Y >= bolge.Sinir[1]*ctx.S-.015 && v.Y <= bolge.Sinir[3]*ctx.S+.015) ||
                    mahaller.Any(e => e.Etiket != m.Etiket && PoligonYardimci.IsPointInside(ctx.M(e.Konum),p))) continue;
                double destek = DuvarDestegi(p,duvar);
                // Kapalı net alanı olmayan bir katta kabin duvarları taramayı
                // küçültebilir. Yalnız aynı çekirdekteki, yerel duvarlarla örtüşen
                // net poligonu kullan. Etikete uydurmak için sınır ölçeklenmez.
                if (eski != null && (destek < .88 ||
                    OrtakAlan(p,eski.Poligon) < .90 * Math.Max(eski.AlanM2,Math.Abs(PoligonYardimci.Alan(p))) ||
                    Math.Abs(Math.Abs(PoligonYardimci.Alan(p))-alan) >= Math.Abs(eski.AlanM2-alan))) continue;
                if (destek < esik && kaynak == "simetrik kanat")
                    destek = DuvarDestegi(p,cephe.Value);
                if (destek < esik || odalar.Any(o => o != eski && OrtakAlan(p,o.Poligon) > .01)) continue;
                if (eski != null) odalar.Remove(eski);
                odalar.Add(new OdaTaslagi(p));
                tamamlanan.Add($"{m.Etiket} ({kaynak}, duvar desteği %{destek*100:0})");
                break;
            }
        }
        if (tamamlanan.Count > 0)
        {
            if (!tarama) rapor.TamamlananOda += tamamlanan.Count;
            rapor.Notlar.Add("Yerel duvar ve mahal etiketiyle doğrulanan sınırlar: " + string.Join(", ", tamamlanan));
        }
    }
}
