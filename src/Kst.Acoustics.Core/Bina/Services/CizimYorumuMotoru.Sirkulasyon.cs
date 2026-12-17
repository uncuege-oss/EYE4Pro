using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    // Gövde alt katta doğrulanmış olsa bile etrafındaki dolaşımın net mahal
    // poligonu bulunmayabilir. Çevreyi yalnız bu kata ait kapalı boşluklardan seç.
    private static void HavuzCevresiniTamamla(Baglam ctx, Func<P,bool> bende,
        HashSet<string> katmanlar, List<BinaOda> odalar, MotorKatRaporu rapor)
    {
        var govdeler = odalar.Where(o => o.Ad.EndsWith("(havuz gövdesi)",StringComparison.Ordinal)).ToList();
        if (govdeler.Count == 0 || katmanlar.Count == 0) return;
        var duvar = ctx.T.Katmanlar.Where(k => katmanlar.Contains(k.Key)).SelectMany(k => k.Value.Segmentler)
            .Where(s => bende(new P((s.A.X+s.B.X)/2,(s.A.Y+s.B.Y)/2)))
            .Select(s => (ctx.M(s.A),ctx.M(s.B))).ToList();
        var uclar = ctx.T.AcikDuvarAdaylari.Where(y => katmanlar.Contains(y.Katman) &&
            bende(y.Noktalar[0]) && bende(y.Noktalar[^1]))
            .SelectMany(y => new[] { ctx.M(y.Noktalar[0]), ctx.M(y.Noktalar[^1]) }).Distinct().ToList();
        duvar.AddRange(KasaAraliklariniBul(ctx,bende,uclar));

        // Açık sıva hatlarını ve bitişik odaları tek engel kümesine dönüştür.
        // Sadece uç birleştirmede kullanılan 3 mm'yi iki duvar yüzünde geri al.
        const double pay = .003;
        var engeller = new List<List<Point2D>>();
        foreach (var (a,b) in duvar)
        {
            double l = Uzaklik(a,b);
            if (l < pay) continue;
            double x = (b.X-a.X)*pay/l, y = (b.Y-a.Y)*pay/l;
            engeller.Add([new(a.X-x+y,a.Y-y-x),new(b.X+x+y,b.Y+y-x),
                new(b.X+x-y,b.Y+y+x),new(a.X-x-y,a.Y-y+x)]);
        }
        foreach (var oda in odalar.Except(govdeler))
            engeller.AddRange(ClipperAdaptor.Tampon(oda.Poligon,pay));
        var halkalar = ClipperAdaptor.Birlestir(engeller);
        var adalar = halkalar.Where(h => ClipperAdaptor.IsaretliAlan(h) > .01).ToList();
        var bosluklar = halkalar.Where(h => ClipperAdaptor.IsaretliAlan(h) < -MinOdaM2)
            .OrderByDescending(h => ClipperAdaptor.IsaretliAlan(h));
        var tamam = new HashSet<BinaOda>();
        foreach (var sinir in bosluklar)
        {
            var dis = ClipperAdaptor.Tampon(sinir,pay);
            if (dis.Count != 1 || ClipperAdaptor.NetAlan(dis) > MaksOdaM2) continue;
            var icinde = govdeler.Where(g => !tamam.Contains(g) &&
                IcAlanServisi.TamIcinde(dis[0],g.Poligon)).ToList();
            if (icinde.Count == 0) continue;
            // Her bağlı adanın yalnız en dış yüzü dolaşım sınırıdır. Gövde
            // duvarları ve aralarında geçit olmayan kapalı bölmeler adada kalır.
            var ic = adalar.Where(h => IcAlanServisi.TamIcinde(sinir,h))
                .SelectMany(h => ClipperAdaptor.Tampon(h,-pay)).Where(h => ClipperAdaptor.IsaretliAlan(h) > .01).ToList();
            var cevre = new BinaOda { Ad = "HAVUZ ÇEVRESİ SİRKÜLASYON", Poligon = dis[0] };
            if (!IcAlanServisi.SinirlariUygula(cevre,ic) ||
                !icinde.All(g => cevre.IcSinirlar.Any(h => OrtakAlan(h,g.Poligon) >= g.AlanM2-.01))) continue;
            double uzunluk = cevre.Sinirlar().Sum(h => h.Select((q,i) => Uzaklik(q,h[(i+1)%h.Count])).Sum());
            if (2*cevre.AlanM2/uzunluk < .50 ||
                odalar.Any(o => ClipperAdaptor.NetAlan(ClipperAdaptor.Kesisim(cevre.Sinirlar(),o.Sinirlar())) > .005)) continue;
            odalar.Add(cevre);
            tamam.UnionWith(icinde);
            rapor.TamamlananOda++;
            rapor.Notlar.Add($"{cevre.Ad} yerel duvar ve kasa sınırlarından üretildi. " +
                $"Dış sınır {ClipperAdaptor.NetAlan(dis):0.##} m², iç sınırlar {cevre.IcSinirlar.Sum(h => Math.Abs(ClipperAdaptor.IsaretliAlan(h))):0.##} m², " +
                $"net {cevre.AlanM2:0.##} m². Adı çizimde yazılı değil.");
        }
    }
}
