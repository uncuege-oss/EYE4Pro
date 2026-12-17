using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    private static bool OzelDogramaKodu(string kod) =>
        kod.Length >= 2 && kod[0] is 'M' or 'C' && kod.AsSpan(kod.StartsWith("CK", StringComparison.Ordinal) ? 2 : 1)
            .IndexOfAnyExceptInRange('0', '9') < 0;

    private static void OzelDogramalariBul(Baglam ctx, Func<P, bool> bende, BinaKat kat,
        List<(string Kod, double? En, double? Boy, Point2D Konum)> etiketler,
        HashSet<int> kullanilan, HashSet<BinaAciklik> dolu, MotorKatRaporu rapor)
    {
        var secili = Enumerable.Range(0, etiketler.Count).Where(i => !kullanilan.Contains(i) &&
            OzelDogramaKodu(etiketler[i].Kod) && etiketler[i].En > 0 && etiketler[i].Boy > 0).ToList();
        if (secili.Count == 0) return;
        var duvarlar = kat.Odalar.SelectMany(o => o.Sinirlar()).ToList();
        var katmanlar = ctx.T.Insertler.Where(i => ctx.Yorum.Aciklik.Bloklar.Any(b => b.Tip == "pencere" &&
            b.Blok.Equals(i.Blok.Name, StringComparison.OrdinalIgnoreCase))).Select(i => i.Katman).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var camlar = new List<(Point2D A, Point2D B)>();
        var menfezler = new List<(Point2D A, Point2D B)>();
        foreach (var (ad, katman) in ctx.T.Katmanlar)
        {
            bool cam = katmanlar.Contains(ad) || CamKatmani.IsMatch(ad);
            bool menfez = ad.Contains("menfez", StringComparison.OrdinalIgnoreCase) ||
                ad.Equals("gorunus", StringComparison.OrdinalIgnoreCase) || ad.Equals("görünüş", StringComparison.OrdinalIgnoreCase);
            if (!cam && !menfez) continue;
            foreach (var (a,b) in katman.Segmentler)
            {
                if (!bende(new P((a.X+b.X)/2, (a.Y+b.Y)/2))) continue;
                var s = (ctx.M(a),ctx.M(b));
                if (cam) camlar.Add(s);
                if (menfez) menfezler.Add(s);
            }
        }
        foreach (int i in secili)
        {
            var e = etiketler[i];
            // CK3 700/280 cm gibi geniş gruplarda birimi yalnız en ile seçmek 7 m'yi 70 cm yapar.
            bool menfez = e.Kod[0] == 'M';
            double carpan = EtiketCarpani(e.Boy!.Value);
            double en = Math.Round(e.En!.Value * carpan, 3), boy = Math.Round(e.Boy.Value * carpan, 3);
            if (menfez ? en is < .30 or > 1 || boy is < .2 or > 1.5 : en is < 1 or > 8 || boy is < 1.6 or > 4) continue;
            var dograma = menfez
                ? MenfezBul(e.Kod,e.Konum,en,boy,menfezler,duvarlar)
                : CamGrubuBul(e.Kod,e.Konum,en,boy,camlar,duvarlar,kat,dolu,rapor);
            if (dograma == null) continue;
            if (menfez && kat.OzelDogramalar.Any(d => Uzaklik(Orta(d.Bas,d.Bit), Orta(dograma.Bas,dograma.Bit)) < .1)) continue;
            kat.OzelDogramalar.Add(dograma);
            kullanilan.Add(i);
        }
        int adet = kat.OzelDogramalar.Count(d => d.Tur == DogramaTuru.Menfez);
        if (adet > 0) rapor.Notlar.Add($"{adet} menfez, kasa çizgileriyle doğrulandı ve mor gösterildi. Kapı ve pencere sayıları dışında tutuldu.");
        if (kat.OzelDogramalar.Count > adet)
            rapor.Notlar.Add($"{kat.OzelDogramalar.Count-adet} cam doğramanın toplam eni doğrulandı. Mevcut kapılar korundu, sabit paneller sıfır eşikli cam olarak işlendi.");
    }

    private static BinaDograma? MenfezBul(string kod, Point2D q, double en, double boy,
        List<(Point2D A,Point2D B)> cizgiler, List<List<Point2D>> duvarlar)
    {
        // Etiketin merkezinde ölçüyle örtüşen kasa, daha kısa iç çizgi ve gerçek oda kenarı gerekir.
        var yakin = cizgiler.Where(c => Uzaklik(Orta(c.A,c.B),q) < .08).ToList();
        foreach (var (a,b) in yakin.Where(c => Math.Abs(Uzaklik(c.A,c.B)-en) < .01))
        {
            bool ic = yakin.Any(c => Uzaklik(c.A,c.B) / en is >= .75 and <= .96 &&
                Uzaklik(Orta(c.A,c.B), Orta(a,b)) < .05 &&
                Math.Abs((b.X-a.X)*(c.B.Y-c.A.Y)-(b.Y-a.Y)*(c.B.X-c.A.X)) < .01*en &&
                PoligonYardimci.SegmentMesafesi(Orta(c.A,c.B),a,b) > .005);
            if (!ic || Yapistir(a,b,duvarlar,.13) is not { } z || Math.Abs(Uzaklik(z.Bas,z.Bit)-en) > .01) continue;
            return new(kod, DogramaTuru.Menfez, z.Bas, z.Bit, en, boy, []);
        }
        return null;
    }

    private static BinaDograma? CamGrubuBul(string kod, Point2D q, double en, double boy,
        List<(Point2D A,Point2D B)> camlar, List<List<Point2D>> duvarlar, BinaKat kat,
        HashSet<BinaAciklik> dolu, MotorKatRaporu rapor)
    {
        // Doğrama kodu tüm kasanın enini verir. Ölçüyle aynı uzunluktaki duvar
        // kenarını veya daha uzun bir duvardaki etiket merkezli aralığı dene.
        var yerler = new List<(Point2D A, Point2D B, double D)>();
        foreach (var p in duvarlar)
        for (int i=0; i<p.Count; i++)
        {
            var a = p[i]; var b = p[(i+1)%p.Count];
            double l = Uzaklik(a,b), d = PoligonYardimci.SegmentMesafesi(q,a,b);
            if (l < en-.005 || d > .09) continue;
            double t = ((q.X-a.X)*(b.X-a.X)+(q.Y-a.Y)*(b.Y-a.Y))/l;
            double start = Math.Clamp(t-en/2, 0, Math.Max(0,l-en));
            // Kapının üstüne yazılan CK etiketi, iki kolona dayanan cam şeridin
            // ortasında olmayabilir. Kaydırmaya ancak iki uç da doğrulanırsa izin ver.
            double sapma = Math.Abs(l-en) < .01 ? Math.Min(1.2,en*.2) : .1;
            if (Math.Abs(t-start-en/2) > sapma) continue;
            Point2D Uc(double s) => new(a.X+(b.X-a.X)*s/l,a.Y+(b.Y-a.Y)*s/l);
            yerler.Add((Uc(start), Uc(start+en), d));
        }
        foreach (var (a,b,_) in yerler.OrderBy(z => z.D))
        {
            double ux = (b.X-a.X)/en, uy = (b.Y-a.Y)/en;
            double T(Point2D p) => (p.X-a.X)*ux + (p.Y-a.Y)*uy;
            double N(Point2D p) => (p.Y-a.Y)*ux - (p.X-a.X)*uy;
            Point2D P(double t) => new(a.X+ux*t,a.Y+uy*t);
            bool Yakin(Point2D s, Point2D t) => Math.Abs(N(s)) < .09 && Math.Abs(N(t)) < .09 &&
                Math.Abs(N(s)-N(t)) < .012 && Math.Max(T(s),T(t)) > .005 && Math.Min(T(s),T(t)) < en-.005;
            var profil = camlar.Where(c => Yakin(c.A,c.B) && Uzaklik(c.A,c.B) > .20)
                .Select(c => (Sol:Math.Min(T(c.A),T(c.B)), Sag:Math.Max(T(c.A),T(c.B)), Ofset:N(c.A))).ToList();
            if (profil.Count < 2) continue;
            var mevcut = kat.Acikliklar.Where(x => !x.IptalEdildi && Yakin(x.Bas,x.Bit)).ToList();
            if (mevcut.Any(x => dolu.Contains(x) || x.Tip != BinaAciklikTipi.Kapi ||
                Math.Min(T(x.Bas),T(x.Bit)) < -.01 || Math.Max(T(x.Bas),T(x.Bit)) > en+.01)) continue;
            if (mevcut.Count > 0 && !kod.StartsWith("CK", StringComparison.Ordinal)) continue;
            var araliklar = new List<(double Sol,double Sag)>();
            double son = 0;
            foreach (var x in mevcut.OrderBy(x => Math.Min(T(x.Bas),T(x.Bit))))
            {
                araliklar.Add((son, Math.Min(T(x.Bas),T(x.Bit))));
                son = Math.Max(T(x.Bas),T(x.Bit));
            }
            araliklar.Add((son,en));
            if (araliklar.Any(t => t.Sag-t.Sol < MinAciklikM)) continue;
            // Her sabit bölümde en az iki paralel cam/kasa çizgisi boyunca sürekliliği doğrula.
            bool CamVar(double sol, double sag)
            {
                int toplam = (int)Math.Ceiling((sag-sol)/.04), uygun = 0;
                for (int j=0; j<toplam; j++)
                {
                    double t = sol + (j+.5)*(sag-sol)/toplam;
                    double alt = double.MaxValue, ust = double.MinValue;
                    foreach (var c in profil.Where(c => c.Sol <= t && c.Sag >= t))
                    {
                        alt = Math.Min(alt,c.Ofset);
                        ust = Math.Max(ust,c.Ofset);
                    }
                    if (ust-alt >= .01) uygun++;
                }
                return uygun >= .8*toplam;
            }
            if (!araliklar.All(t => CamVar(t.Sol,t.Sag))) continue;
            var ids = new List<string>();
            foreach (var x in mevcut)
            {
                x.Kaynak = "yorum:" + kod;
                dolu.Add(x);
                ids.Add(x.Id);
            }
            // T duvarında karşı tarafta iki ayrı oda bulunur. Tek bir uzun
            // panelin ortasıyla yalnız bir odaya atanmasını önle.
            var karsi = new List<(double Sol,double Sag)>();
            foreach (var p in duvarlar)
            for (int i = 0; i < p.Count; i++)
            {
                var s = p[i]; var t = p[(i+1)%p.Count];
                if (Yakin(s,t) && Math.Abs(N(s)) > .015 && Uzaklik(s,t) >= MinAciklikM)
                    karsi.Add((Math.Min(T(s),T(t)), Math.Max(T(s),T(t))));
            }
            var ekler = (from x in karsi from y in karsi where y.Sol-x.Sag is >= -.001 and <= .10
                         select (y.Sol+x.Sag)/2).Order().ToList();
            var paneller = new List<(double Sol,double Sag)>();
            foreach (var (sol,sag) in araliklar)
            {
                double sinir = sol;
                foreach (double ek in ekler.Where(t => t-sol >= MinAciklikM && sag-t >= MinAciklikM))
                {
                    if (ek-sinir < MinAciklikM) continue;
                    paneller.Add((sinir,ek));
                    sinir = ek;
                }
                paneller.Add((sinir,sag));
            }
            foreach (var (sol,sag) in paneller)
            {
                var cam = new BinaAciklik
                {
                    Bas = P(sol), Bit = P(sag), Tip = BinaAciklikTipi.Pencere, Kaynak = "yorum:" + kod,
                    GenislikM = Math.Round(sag-sol,3), YukseklikM = boy, EsikYuksekligiBelirtildi = true
                };
                kat.Acikliklar.Add(cam);
                dolu.Add(cam);
                ids.Add(cam.Id);
                rapor.Pencere++;
            }
            return new(kod, mevcut.Count > 0 ? DogramaTuru.CamKapiGrubu : DogramaTuru.SabitCam, a,b,en,boy,ids);
        }
        return null;
    }
}
