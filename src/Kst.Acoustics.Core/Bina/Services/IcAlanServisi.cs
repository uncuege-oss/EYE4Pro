using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

/// Aynı katta iç içe çizilen bağımsız odalar. Kısmi kesişmeler kalite denetimine kalır.
public static class IcAlanServisi
{
    public static bool TamIcinde(List<Point2D> dis, List<Point2D> ic)
    {
        if (ic.Count < 3 || dis.Count < 3 ||
            !ic.All(q => PoligonYardimci.IsPointInside(q,dis))) return false;
        // İçbükey bir çevrede iki köşe içeride olsa bile aradaki kenar dışarı taşabilir.
        return ClipperAdaptor.Fark(ic,[dis]).Count == 0;
    }

    /// Aynı kotta yalnız en yakın üst odayı del. Örneğin bir oda içindeki şaft,
    /// o odanın çevresindeki koridordan ikinci kez düşülmez.
    public static int Uygula(IReadOnlyList<BinaOda> odalar)
    {
        var adaylar = odalar.Where(o => o.Poligon.Count >= 3)
            .Select(o => (Oda:o, Alan:Math.Abs(ClipperAdaptor.IsaretliAlan(o.Poligon)),
                Sol:o.Poligon.Min(p=>p.X), Sag:o.Poligon.Max(p=>p.X),
                Alt:o.Poligon.Min(p=>p.Y), Ust:o.Poligon.Max(p=>p.Y)))
            .OrderBy(t => t.Alan).ToList();
        var gruplar = new Dictionary<BinaOda,List<List<Point2D>>>();
        foreach (var k in adaylar)
        {
            foreach (var b in adaylar)
            {
                if (b.Alan <= k.Alan || b.Sol >= k.Sol || b.Sag <= k.Sag || b.Alt >= k.Alt || b.Ust <= k.Ust ||
                    b.Oda.TabanKotuOverrideM != k.Oda.TabanKotuOverrideM ||
                    !TamIcinde(b.Oda.Poligon,k.Oda.Poligon)) continue;
                if (!gruplar.TryGetValue(b.Oda, out var ic)) gruplar[b.Oda] = ic = [];
                ic.Add(k.Oda.Poligon);
                break;
            }
        }
        int adet = 0;
        foreach (var (oda, ic) in gruplar)
            if (SinirlariUygula(oda, ic.Concat(oda.IcSinirlar))) adet++;
        return adet;
    }

    // Elle eklenen bir iç oda taşındığında veya silindiğinde yalnız birebir ortak
    // sınırı güncelle. Ayrı bir dış duvarın çevrelediği boşluğu kapatma.
    public static bool OrtakSiniriGuncelle(IEnumerable<BinaOda> odalar, BinaOda oda, List<Point2D>? yeni)
    {
        if (yeni != null && oda.IcSinirlar.Any(h => !TamIcinde(yeni,h))) return false;
        foreach (var ust in odalar.Where(o => o != oda && o.TabanKotuOverrideM == oda.TabanKotuOverrideM))
        {
            int i = ust.IcSinirlar.FindIndex(h => ClipperAdaptor.Fark(h,[oda.Poligon]).Count == 0 &&
                ClipperAdaptor.Fark(oda.Poligon,[h]).Count == 0);
            if (i < 0) continue;
            if (yeni == null)
            {
                ust.IcSinirlar.RemoveAt(i);
                ust.AlanM2 = Math.Round(ust.NetPoligonAlani(),2);
            }
            else
            {
                if (!TamIcinde(ust.Poligon,yeni)) return false;
                var ic = ust.IcSinirlar.ToList();
                ic[i] = yeni;
                if (ic.Where((_,j) => j != i).Any(h => ClipperAdaptor.Kesisim([yeni],[h]).Count != 0) ||
                    !SinirlariUygula(ust,ic)) return false;
            }
            break;
        }
        return true;
    }

    internal static bool SinirlariUygula(BinaOda oda, IEnumerable<List<Point2D>> ic)
    {
        var kes = ic.Select(h => ClipperAdaptor.IsaretliAlan(h) < 0 ? h.AsEnumerable().Reverse().ToList() : h);
        var sonuc = ClipperAdaptor.Fark(oda.Poligon, kes);
        var dis = sonuc.Where(h => ClipperAdaptor.IsaretliAlan(h) > 0).ToList();
        var delikler = sonuc.Where(h => ClipperAdaptor.IsaretliAlan(h) < 0).ToList();
        if (dis.Count != 1 || delikler.Count == 0 ||
            Math.Abs(ClipperAdaptor.IsaretliAlan(dis[0]) - Math.Abs(ClipperAdaptor.IsaretliAlan(oda.Poligon))) > .01)
            return false;
        var yuzey = ClipperAdaptor.YatayParcalar(dis[0], delikler);
        double alan = ClipperAdaptor.NetAlan(sonuc);
        if (alan < .5 || Math.Abs(yuzey.Sum(t => Math.Abs(ClipperAdaptor.IsaretliAlan(t))) - alan) > .001)
            return false;
        oda.Poligon = dis[0];
        oda.IcSinirlar = delikler;
        oda.AlanM2 = Math.Round(alan,2);
        return true;
    }
}
