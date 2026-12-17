using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    private static List<Point2D> Dortgen(double sol, double alt, double sag, double ust) =>
        [new(sol,alt),new(sag,alt),new(sag,ust),new(sol,ust)];

    private static bool MerdivenMi(Mahal m) => m.Ad.Contains("MERDİVEN",StringComparison.OrdinalIgnoreCase) ||
        m.Ad.Contains("MERDIVEN",StringComparison.OrdinalIgnoreCase);

    // Tarama dar kabinleri duvar gövdesi sayabilir. Açık sıva çizgileri doğrulanmış
    // kasa aralıklarıyla kapanıyorsa hücreyi gerçek konturuna oturt.
    private static void KasaSinirlariniUygula(Baglam ctx, List<(string Katman, List<P> Noktalar)> yollar,
        HashSet<(Point2D, Point2D)> araliklar, List<List<Point2D>> hucreler, List<Mahal> mahaller)
    {
        var esler = araliklar.SelectMany(k => new[] { k, (k.Item2,k.Item1) }).ToLookup(k => k.Item1, k => k.Item2);
        var adaylar = yollar.Select(y => (y.Katman, P: y.Noktalar.Select(ctx.M).ToList()))
            .Where(y => esler.Contains(y.P[0]) && esler.Contains(y.P[^1])).ToList();
        var uclar = adaylar.SelectMany((y,i) => new[] { (q:y.P[0],i), (q:y.P[^1],i) }).ToLookup(t => t.q, t => t.i);
        // Çok kapılı hollerde yalnız her uçta tek devam yolu varsa zinciri izle.
        // Önce holü düzelt ki eşiklerdeki tarama taşmaları bitişik kanadı engellemesin.
        for (int i = 0; i < adaylar.Count; i++)
        {
            var (katman, ilk) = adaylar[i];
            var yol = ilk.ToList();
            var gorulen = new HashSet<int> { i };
            while (gorulen.Count <= 32)
            {
                var devam = (from q in esler[yol[^1]] from j in uclar[q]
                             where adaylar[j].Katman == katman select (q,j)).Distinct().Take(2).ToList();
                if (devam.Count != 1) break;
                var (uc,sira) = devam[0];
                if (sira == i && uc == ilk[0] && gorulen.Count > 2) Dene(yol);
                if (sira <= i || !gorulen.Add(sira)) break;
                var parca = adaylar[sira].P;
                yol.AddRange(parca[0] == uc ? parca : parca.AsEnumerable().Reverse());
            }
        }
        for (int i = 0; i < adaylar.Count; i++)
        {
            var (katman, p) = adaylar[i];
            foreach (var q in esler[p[^1]])
            {
                if (q == p[0]) { Dene(p); continue; }
                foreach (int j in uclar[q].Where(j => j > i && adaylar[j].Katman == katman))
                {
                    var b = adaylar[j].P;
                    bool ters = b[^1] == q;
                    if (!esler[p[0]].Contains(ters ? b[0] : b[^1])) continue;
                    Dene(p.Concat(ters ? b.AsEnumerable().Reverse() : b).ToList());
                }
            }
        }

        void Dene(List<Point2D> sinir)
        {
            double alan = Math.Abs(PoligonYardimci.Alan(sinir));
            if (alan is < MinOdaM2 or > MaksOdaM2) return;
            var halkalar = ClipperAdaptor.Birlestir([sinir]);
            if (halkalar.Count != 1 || Math.Abs(ClipperAdaptor.NetAlan(halkalar) - alan) > .01*alan) return;
            var p = halkalar[0];
            // Sıva çizgisi merdiven kollarını da dolaşır. Ayrı modellenmiş
            // merdivenin basamak alanını holün alanına tekrar ekleme.
            foreach (var m in mahaller.Where(m => MerdivenMi(m) && PoligonYardimci.IsPointInside(ctx.M(m.Konum),p)))
            {
                var kol = hucreler.FirstOrDefault(h => PoligonYardimci.IsPointInside(ctx.M(m.Konum),h));
                if (kol == null || Math.Abs(PoligonYardimci.Alan(kol)) >= .35*alan) continue;
                var kalan = ClipperAdaptor.Fark(p,[kol]);
                // Taranan basamak sınırı sıva yüzünden birkaç cm içeride biterse
                // merdivenin arkasında kopuk bir şerit kalır. Yalnız bu ince dış
                // parçaları ele. Delik veya ikinci bir mahal varsa sınırı değiştirme.
                if (kalan.Count > 1)
                    kalan.RemoveAll(r => ClipperAdaptor.IsaretliAlan(r) is > 0 and <= .2 &&
                        Math.Min(r.Max(q => q.X)-r.Min(q => q.X), r.Max(q => q.Y)-r.Min(q => q.Y)) <= .05 &&
                        !mahaller.Any(e => PoligonYardimci.IsPointInside(ctx.M(e.Konum),r)));
                if (kalan.Count != 1) return;
                p = kalan[0];
                alan = Math.Abs(PoligonYardimci.Alan(p));
            }
            int hedef = -1;
            for (int i = 0; i < hucreler.Count; i++)
            {
                var h = hucreler[i];
                double ortak = OrtakAlan(p,h);
                if (ortak < .01) continue;
                // İçeride kalan etiketsiz tefriş hücreleri OdalariAyikla ile elenir.
                // Bunlar doğrulanmış bir dış konturun yerleşmesini engellemesin.
                if (ortak < .35*alan && ortak >= Math.Abs(PoligonYardimci.Alan(h))-.01 &&
                    h.All(q => PoligonYardimci.IsPointInside(q,p) || KenardaMi(q,p)) &&
                    !mahaller.Any(m => PoligonYardimci.IsPointInside(ctx.M(m.Konum),h))) continue;
                if (hedef >= 0 || ortak < .85*alan || ortak < .93*Math.Abs(PoligonYardimci.Alan(h)) ||
                    mahaller.Any(m => PoligonYardimci.IsPointInside(ctx.M(m.Konum),p) !=
                                      PoligonYardimci.IsPointInside(ctx.M(m.Konum),h))) return;
                hedef = i;
            }
            if (hedef >= 0) hucreler[hedef] = p;
        }
    }

    private static void YerelSinirlariTamamla(Baglam ctx, Func<P,bool> bende, List<OdaTaslagi> odalar,
        List<Mahal> mahaller, HashSet<string> duvarKatmanlari, MotorKatRaporu rapor)
    {
        var duvarlar = ctx.T.Katmanlar.Where(k => duvarKatmanlari.Contains(k.Key)).SelectMany(k => k.Value.Segmentler)
            .Where(s => bende(new P((s.A.X+s.B.X)/2,(s.A.Y+s.B.Y)/2))).Select(s => (A:ctx.M(s.A),B:ctx.M(s.B))).ToList();
        if (duvarlar.Count == 0) return;
        var eklenen = new List<string>();
        foreach (var m in mahaller.Where(m => m.YaziliAlanM2 is >= 2 and <= 60))
        {
            var q = ctx.M(m.Konum);
            var eski = odalar.FirstOrDefault(o => PoligonYardimci.IsPointInside(q,o.Poligon));
            bool merdiven = MerdivenMi(m);
            double alan = m.YaziliAlanM2!.Value;
            if (eski != null && (!merdiven || rapor.OdaYontemi == "poligon" || eski.AlanM2 > .8*alan)) continue;
            var p = merdiven ? BasamakSiniri(ctx,q,duvarlar) : DikdortgenBosluk(ctx,m,duvarlar);
            if (p == null || !PoligonYardimci.IsPointInside(q,p) ||
                mahaller.Any(e => e.Etiket != m.Etiket && PoligonYardimci.IsPointInside(ctx.M(e.Konum),p))) continue;
            var yeni = new OdaTaslagi(p);
            if (Math.Abs(yeni.AlanM2-alan) > (merdiven ? .20 : .08)*alan) continue;
            // Duvar taraması basamak çizgilerinde kesilebilir. Merdiven alanını komşu
            // tarama hücresinden düş, ancak çizilmiş net mahal sınırlarını kesme.
            var kesilenler = new List<(OdaTaslagi Oda, OdaTaslagi Kalan)>();
            bool gecerli = true;
            foreach (var komsu in odalar.Where(o => o != eski && OrtakAlan(p,o.Poligon) > .005))
            {
                if (rapor.OdaYontemi == "poligon" || !merdiven) { gecerli = false; break; }
                var kalan = ClipperAdaptor.Fark(komsu.Poligon,[p]).Where(r => Math.Abs(PoligonYardimci.Alan(r))>.04).ToList();
                if (kalan.Count != 1 || Math.Abs(PoligonYardimci.Alan(kalan[0])) < .65*komsu.AlanM2) { gecerli = false; break; }
                kesilenler.Add((komsu,new OdaTaslagi(kalan[0])));
            }
            if (!gecerli) continue;
            if (eski != null) odalar.Remove(eski);
            foreach (var (oda,kalan) in kesilenler) odalar[odalar.IndexOf(oda)] = kalan;
            odalar.Add(yeni);
            eklenen.Add(m.Etiket);
            if (eski == null) rapor.TamamlananOda++;
        }
        if (eklenen.Count > 0) rapor.Notlar.Add($"Basamak, duvar ve açıklık çizgileriyle tamamlanan sınırlar: {string.Join(", ", eklenen)}.");
    }

    // İki paralel kolun en az altı eşit aralıklı basamağını ve sahanlık duvarını ara.
    private static List<Point2D>? BasamakSiniri(Baglam ctx, Point2D q, List<(Point2D A,Point2D B)> duvarlar)
    {
        // Kesit çizgisi bir kolu böldüğünde diğer kol izdüşüm katmanında devam eder.
        var gruplar = ctx.T.Katmanlar.Values.SelectMany(katman => katman.Segmentler.Where(s => Math.Abs(s.A.X*ctx.S-q.X)<5 && Math.Abs(s.A.Y*ctx.S-q.Y)<6 &&
                Math.Abs(s.B.Y-s.A.Y)*ctx.S < .005 && Math.Abs(s.B.X-s.A.X)*ctx.S is >= .85 and <= 2.5)
                .GroupBy(s => (Sol:Math.Round(Math.Min(s.A.X,s.B.X)*ctx.S,2),Sag:Math.Round(Math.Max(s.A.X,s.B.X)*ctx.S,2)))
                .Select(g => (g.Key.Sol,g.Key.Sag, Y:g.Select(s => Math.Round(s.A.Y*ctx.S,3)).Distinct().Order().ToList()))
                .Where(g => g.Y.Count >= 6 && g.Y.Zip(g.Y.Skip(1)).All(t => t.Second-t.First is >= .20 and <= .4))).ToList();
        foreach (var a in gruplar)
        foreach (var b in gruplar.Where(g => g.Sol-a.Sag is >= .05 and <= .65 &&
            Math.Abs(g.Y[0]-a.Y[0]) < .04 && Math.Abs(g.Y[^1]-a.Y[^1]) < .04))
        {
            if (q.X < a.Sol || q.X > b.Sag) continue;
            bool alt = q.Y <= a.Y[0] + .1;
            if (!alt && q.Y < a.Y[^1] - .1) continue;
            var kenar = duvarlar.Where(s => Math.Abs(s.A.Y-s.B.Y)<.01 &&
                Math.Min(b.Sag,Math.Max(s.A.X,s.B.X))-Math.Max(a.Sol,Math.Min(s.A.X,s.B.X)) > .60*(b.Sag-a.Sol))
                .Select(s => s.A.Y).Where(y => alt ? y<q.Y && a.Y[0]-y is >= .8 and <= 2.5 :
                    y>q.Y && y-a.Y[^1] is >= .8 and <= 2.5).OrderBy(y => Math.Abs(y-q.Y)).ToList();
            if (kenar.Count == 0) continue;
            return Dortgen(a.Sol,alt ? kenar[0] : a.Y[0],b.Sag,alt ? a.Y[^1] : kenar[0]);
        }
        return null;
    }

    private static List<Point2D>? DikdortgenBosluk(Baglam ctx, Mahal m, List<(Point2D A,Point2D B)> duvarlar)
    {
        var q = ctx.M(m.Konum);
        double alan = m.YaziliAlanM2!.Value;
        if (alan > 20) return null;
        var dikey = duvarlar.Where(s => Math.Abs(s.A.X-s.B.X)<.01 && Math.Abs(s.A.X-q.X)<6 &&
            Math.Abs(s.A.Y-s.B.Y)>.7 && Math.Min(s.A.Y,s.B.Y) < q.Y+.65 && Math.Max(s.A.Y,s.B.Y) > q.Y-.65).ToList();
        var yatay = duvarlar.Where(s => Math.Abs(s.A.Y-s.B.Y)<.01 && Math.Abs(s.A.Y-q.Y)<6 &&
            Math.Abs(s.A.X-s.B.X)>.7 && Math.Min(s.A.X,s.B.X) < q.X && Math.Max(s.A.X,s.B.X) > q.X).ToList();
        // Rüzgârlıkta iki açıklık karşılıklıdır, cephe kenarında kesintisiz duvar olmayabilir.
        bool giris = m.Ad.Contains("RÜZGAR",StringComparison.OrdinalIgnoreCase) || m.Ad.Contains("RÜZGÂR",StringComparison.OrdinalIgnoreCase);
        var yler = yatay.Select(s => s.A.Y).ToList();
        if (giris) yler.AddRange(dikey.SelectMany(s => new[] {s.A.Y,s.B.Y}));
        var xler = dikey.Select(s=>s.A.X).Distinct().ToList();
        var sol = xler.Where(x=>x<q.X).OrderDescending().Take(4);
        var sag = xler.Where(x=>x>q.X).Order().Take(4);
        var alt = yler.Distinct().Where(y=>y<q.Y).OrderDescending().Take(4);
        var ust = yler.Distinct().Where(y=>y>q.Y).Order().Take(4);
        var adaylar = new List<(List<Point2D> P,double Hata)>();
        foreach (var x in sol)
        foreach (var u in sag)
        foreach (var y in alt)
        foreach (var v in ust)
        {
            double hata = Math.Abs((u-x)*(v-y)/alan-1);
            if (hata > .08 || u-x<1 || v-y<1) continue;
            var p = Dortgen(x,y,u,v);
            double destek = DuvarDestegi(p,duvarlar);
            if (giris)
            {
                bool Kapi(double yy) => ctx.T.Yaylar.Any(a => a.Merkez.X*ctx.S > x && a.Merkez.X*ctx.S < u &&
                    Math.Abs(a.Merkez.Y*ctx.S-yy)<.15 && a.R*ctx.S is >= .6 and <= 1.5);
                if (destek < .25 || !Kapi(y) || !Kapi(v)) continue;
            }
            else if (destek < .8 || !ctx.T.Insertler.Any(i => ctx.Yorum.Aciklik.Bloklar.Any(b=>b.Tip=="kapi" && b.Blok==i.Blok.Name) &&
                KenarUzakligi(ctx.M(i.Konum),p)<.18)) continue;
            adaylar.Add((p,hata+.05*(1-destek)));
        }
        return adaylar.OrderBy(a=>a.Hata).FirstOrDefault().P;
    }
}
