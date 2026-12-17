using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    private static double EtiketCarpani(double en) => en > 400 ? .001 : en > 5 ? .01 : 1;

    // Ortada birleşen iki yay bir çift kanatlı kapıya aittir. Yakında ölçülü tek
    // doğrama etiketi yoksa iki ayrı kapıyı birleştirme.
    private static void CiftKanatlariBirlestir(Baglam ctx, Func<P,bool> bende, BinaKat kat,
        List<(string Kod, double? En, double? Boy, Point2D Konum)> etiketler,
        HashSet<int> kullanilan, HashSet<BinaAciklik> dolu, MotorKatRaporu rapor)
    {
        var duvarlar = kat.Odalar.SelectMany(o => o.Sinirlar()).ToList();
        var yaylar = ctx.T.Yaylar.Where(y => y.Ebeveyn < 0 && y.R*ctx.S is >= .55 and <= 1.5 &&
            ctx.Yorum.Aciklik.YayKatmanlari.Contains(y.Katman,StringComparer.OrdinalIgnoreCase)).ToList();
        int bulunan = 0;
        for (int i = 0; i < etiketler.Count; i++)
        {
            var e = etiketler[i];
            if (kullanilan.Contains(i) || e.En is not > 0 || e.Boy is not > 0 ||
                !(e.Kod.StartsWith("K",StringComparison.OrdinalIgnoreCase) || e.Kod.StartsWith("AK",StringComparison.OrdinalIgnoreCase))) continue;
            double s = EtiketCarpani(e.En.Value), en = e.En.Value*s, boy = e.Boy.Value*s;
            if (en is < 1.4 or > 3 || boy is < 1.65 or > 4) continue;
            var yakin = yaylar.Where(y => Uzaklik(ctx.M(y.Merkez),e.Konum) < en+.3).ToList();
            var secim = new List<(Point2D A,Point2D B,double Mesafe)>();
            foreach (var a in yakin)
            foreach (var b in yakin)
            {
                var p = ctx.M(a.Merkez); var q = ctx.M(b.Merkez);
                double d = Uzaklik(p,q);
                if (Math.Abs(d-en) > .2 || Math.Abs(d-(a.R+b.R)*ctx.S) > .08 ||
                    Uzaklik(Orta(p,q),e.Konum) > .75) continue;
                bool Karsiliyor(double bas, double bit, double aci) =>
                    new[] {bas,bit}.Any(t => Math.Cos(t*Math.PI/180 - aci) > .98);
                double aci = Math.Atan2(q.Y-p.Y,q.X-p.X);
                if (!Karsiliyor(a.Bas,a.Bit,aci) || !Karsiliyor(b.Bas,b.Bit,aci+Math.PI)) continue;
                // Pafta sınırının birkaç cm dışında kalan menteşe, yalnız içerideki
                // etiket ve doğrulanmış oda kenarı ile birlikte kullanılır.
                if (Yapistir(p,q,duvarlar,.15) is not { } z || Math.Abs(Uzaklik(z.Bas,z.Bit)-d) > .05 ||
                    !bende(new P(Orta(z.Bas,z.Bit).X/ctx.S,Orta(z.Bas,z.Bit).Y/ctx.S))) continue;
                secim.Add((z.Bas,z.Bit,Uzaklik(Orta(p,q),e.Konum)));
            }
            // Blok içinden gelen serbest kanatlar da aynı oda kenarında birleşebilir.
            var kanatlar = kat.Acikliklar.Where(a => a.Kaynak == "yorum-yay" && !dolu.Contains(a) &&
                Uzaklik(Orta(a.Bas,a.Bit),e.Konum) < en*.8).ToList();
            for (int j = 0; j < kanatlar.Count; j++)
                foreach (var diger in kanatlar.Skip(j+1))
                {
                    var a = kanatlar[j];
                    if (Uzaklik(a.Bit,diger.Bit) > .06) continue;
                    double d = Uzaklik(a.Bas,diger.Bas);
                    if (Math.Abs(d-en)>.20 || Math.Abs(d-a.GenislikM-diger.GenislikM)>.05) continue;
                    double uzaklik = Uzaklik(Orta(a.Bas,diger.Bas),e.Konum);
                    if (uzaklik < .75) secim.Add((a.Bas,diger.Bas,uzaklik));
                }
            if (secim.Count == 0) continue;
            var sec = secim.MinBy(x => x.Mesafe);
            var eski = kat.Acikliklar.Where(a => PoligonYardimci.SegmentMesafesi(Orta(a.Bas,a.Bit),sec.A,sec.B) < .2).ToList();
            if (eski.Any(a => a.Kaynak != "yorum-yay" || dolu.Contains(a) ||
                PoligonYardimci.SegmentMesafesi(a.Bas,sec.A,sec.B) > .2 ||
                PoligonYardimci.SegmentMesafesi(a.Bit,sec.A,sec.B) > .2)) continue;
            foreach (var a in eski) kat.Acikliklar.Remove(a);
            var kapi = new BinaAciklik { Bas=sec.A, Bit=sec.B, Tip=BinaAciklikTipi.Kapi, Kaynak="yorum:"+e.Kod,
                GenislikM=Math.Round(Uzaklik(sec.A,sec.B),3), YukseklikM=boy };
            kat.Acikliklar.Add(kapi);
            dolu.Add(kapi);
            kullanilan.Add(i);
            rapor.Kapi += 1-eski.Count;
            rapor.YayKapisi += 1-eski.Count;
            bulunan++;
        }
        if (bulunan>0) rapor.Notlar.Add($"{bulunan} çift kanatlı kapı, karşılıklı yaylar ve ölçü etiketiyle doğrulandı.");
    }

    // Blok yerine çizgilerle gösterilmiş pencereler. Etiketten başka aynı
    // doğrultuda, birbirine yakın en az iki farklı kasa/cam çizgisi gerekir.
    private static void CizgidenPencereleriTamamla(Baglam ctx, Func<P,bool> bende, BinaKat kat,
        List<(string Kod, double? En, double? Boy, Point2D Konum)> etiketler, HashSet<int> kullanilan, MotorKatRaporu rapor)
    {
        var katmanlar = ctx.T.Insertler.Where(i => ctx.Yorum.Aciklik.Bloklar.Any(b => b.Tip=="pencere" &&
            b.Blok.Equals(i.Blok.Name,StringComparison.OrdinalIgnoreCase))).Select(i => i.Katman).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cizgiler = ctx.T.Katmanlar.Where(k => katmanlar.Contains(k.Key) || CamKatmani.IsMatch(k.Key))
            .SelectMany(k => k.Value.Segmentler).Where(s => bende(new P((s.A.X+s.B.X)/2,(s.A.Y+s.B.Y)/2)))
            .Select(s => (A:ctx.M(s.A), B:ctx.M(s.B))).Where(s => Uzaklik(s.A,s.B) >= .35).ToList();
        if (cizgiler.Count == 0) return;
        var duvarlar = kat.Odalar.SelectMany(o => o.Sinirlar()).ToList();
        int bulunan = 0;
        for (int i=0; i<etiketler.Count; i++)
        {
            var e=etiketler[i];
            if (kullanilan.Contains(i) || e.En is not > 0 || e.Boy is not > 0 ||
                !(e.Kod.StartsWith('P') || e.Kod.StartsWith('W'))) continue;
            double s=EtiketCarpani(e.En.Value), en=e.En.Value*s, boy=e.Boy.Value*s;
            if (en is < .45 or > 4 || boy is < .3 or > 4) continue;
            var yakin = cizgiler.Where(c => Uzaklik(Orta(c.A,c.B),e.Konum)<.48 &&
                Uzaklik(c.A,c.B)>=en*.7 && Uzaklik(c.A,c.B)<=en*1.05).OrderBy(c => Uzaklik(Orta(c.A,c.B),e.Konum)).ToList();
            foreach (var c in yakin)
            {
                var m = Orta(c.A,c.B);
                double l=Uzaklik(c.A,c.B), ux=(c.B.X-c.A.X)/l, uy=(c.B.Y-c.A.Y)/l;
                if (!yakin.Any(y => Uzaklik(Orta(y.A,y.B),m)<.13 &&
                    PoligonYardimci.SegmentMesafesi(Orta(y.A,y.B),c.A,c.B) is >= .01 and <= .12 &&
                    Math.Abs(ux*(y.B.Y-y.A.Y)-uy*(y.B.X-y.A.X)) < .02)) continue;
                var a=new Point2D(m.X-ux*en/2,m.Y-uy*en/2);
                var b=new Point2D(m.X+ux*en/2,m.Y+uy*en/2);
                if (Yapistir(a,b,duvarlar,.25) is not { } yer || Math.Abs(Uzaklik(yer.Bas,yer.Bit)-en)>.05 ||
                    kat.Acikliklar.Any(x => Uzaklik(Orta(x.Bas,x.Bit),Orta(yer.Bas,yer.Bit)) < (en+x.GenislikM)*.5-.01)) continue;
                kat.Acikliklar.Add(new BinaAciklik {Bas=yer.Bas, Bit=yer.Bit, Tip=BinaAciklikTipi.Pencere,
                    GenislikM=Math.Round(Uzaklik(yer.Bas,yer.Bit),3), YukseklikM=boy, Kaynak="yorum:"+e.Kod});
                rapor.Pencere++;
                kullanilan.Add(i);
                bulunan++;
                break;
            }
        }
        if (bulunan>0) rapor.Notlar.Add($"{bulunan} pencere, paralel çizgiler ve ölçü etiketiyle doğrulandı.");
    }
}
