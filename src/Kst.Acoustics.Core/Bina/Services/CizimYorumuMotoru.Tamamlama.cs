using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;
using P = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.P;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    // İki bağımsız sınır aynı ötelemeyi doğrulamadan pafta hizasını değiştirme.
    private static void HavuzlariHizala(List<KurulanKat> katlar)
    {
        foreach (var alt in katlar)
        {
            var ustler = katlar.Where(k => k.Rapor.Bina == alt.Rapor.Bina &&
                k.Rapor.KatSirasi == alt.Rapor.KatSirasi + 1 && k.Kat.SuYuzeyleri.Count >= 2).ToList();
            if (ustler.Count != 1) continue;
            var ust = ustler[0].Kat;
            var farklar = new List<Point2D>();
            foreach (var oda in alt.Kat.Odalar.Where(o => o.Ad.EndsWith("(havuz gövdesi)", StringComparison.Ordinal)))
            {
                var es = ust.SuYuzeyleri.Where(s => Math.Abs(s.AlanM2 - oda.AlanM2) < .01).ToList();
                if (es.Count != 1) continue;
                var a = PoligonYardimci.Centroid(oda.Poligon);
                var b = PoligonYardimci.Centroid(es[0].Poligon);
                var tasinan = oda.Poligon.Select(p => new Point2D(p.X + b.X - a.X, p.Y + b.Y - a.Y)).ToList();
                if (OrtakAlan(tasinan, es[0].Poligon) < oda.AlanM2 * .999) continue;
                farklar.Add(new Point2D(b.X + ust.OriginOffset.X - a.X, b.Y + ust.OriginOffset.Y - a.Y));
            }
            if (farklar.Count < 2 || farklar.Any(d => Uzaklik(d, farklar[0]) > .02)) continue;
            var hedef = farklar[0];
            double mesafe = Uzaklik(hedef, alt.Kat.OriginOffset);
            if (mesafe is < .01 or > 3) continue;
            alt.Kat.OriginOffset = hedef;
            alt.Kat.IceriAktarimNotlari.Add($"{farklar.Count} havuz sınırıyla kat hizası {mesafe:0.###} m düzeltildi. Aksları doğrulayın.");
        }
    }

    private static double OrtakAlan(List<Point2D> a, List<Point2D> b) =>
        ClipperAdaptor.NetAlan(ClipperAdaptor.Kesisim([a], [b]));

    // Yalnız bütün etiketler ayrı, ölçüsü tutan duvar hücreleriyle açıklanabiliyorsa değiştir.
    private static void MahalleriAyir(Baglam ctx, List<OdaTaslagi> odalar, List<OdaTaslagi> hucreler, MotorKatRaporu rapor)
    {
        foreach (var ana in odalar.Where(o => o.Mahaller.Count > 1).ToList())
        {
            var parcalar = new List<OdaTaslagi>();
            foreach (var m in ana.Mahaller)
            {
                if (m.YaziliAlanM2 is not > 0) break;
                double alan = m.YaziliAlanM2.Value;
                var q = ctx.M(m.Konum);
                var h = hucreler.Where(x => x.AlanM2 >= MinOdaM2 && Math.Abs(x.AlanM2 - alan) <= alan * .12 &&
                        PoligonYardimci.IsPointInside(q, x.Poligon))
                    .OrderBy(x => Math.Abs(x.AlanM2 - alan)).FirstOrDefault();
                if (h == null || OrtakAlan(ana.Poligon, h.Poligon) < h.AlanM2 - .01 ||
                    parcalar.Any(p => OrtakAlan(p.Poligon, h.Poligon) > .01)) break;
                parcalar.Add(new OdaTaslagi(h.Poligon) { Mahaller = { m } });
            }
            if (parcalar.Count != ana.Mahaller.Count || parcalar.Sum(x => x.AlanM2) < .92 * ana.AlanM2) continue;
            odalar.Remove(ana);
            odalar.AddRange(parcalar);
            rapor.Notlar.Add($"Ortak sınır duvar ve yazılı alanla doğrulandı, {parcalar.Count} mahale ayrıldı.");
        }
    }

    private static List<BinaOda> DuseySinirlariBul(Baglam ctx, int no, List<OdaTaslagi> odalar,
        List<Mahal> mahaller, HashSet<string> duvar, MotorKatRaporu rapor)
    {
        var sonuc = new List<BinaOda>();
        var bolge = ctx.Bolgeler[no];
        static bool Havuz(Mahal m) => m.Ad.Contains("HAVUZ", StringComparison.OrdinalIgnoreCase) &&
            !m.Ad.Contains("ÇEVRE", StringComparison.OrdinalIgnoreCase) && !m.Ad.Contains("KORİDOR", StringComparison.OrdinalIgnoreCase);
        var sinirlar = ctx.T.Poligonlar.Where(h => h.Kaynak == "polyline" && h.AlanHam * ctx.S * ctx.S >= MinOdaM2 &&
            ctx.BolgeBul(CizimOzetiServisi.Agirlik(h.Noktalar)) == no).ToList();
        foreach (var m in mahaller.Where(m => Havuz(m) && m.YaziliAlanM2 > 0))
        {
            var h = sinirlar.Where(h => CizimOzetiServisi.Icinde(h, m.Konum) &&
                Math.Abs(h.AlanHam * ctx.S * ctx.S - m.YaziliAlanM2!.Value) < .01 * m.YaziliAlanM2.Value)
                .MinBy(h => Math.Abs(h.AlanHam * ctx.S * ctx.S - m.YaziliAlanM2!.Value));
            if (h == null) continue;
            var su = new OdaTaslagi(Temizle(h.Noktalar.Select(ctx.M).ToList()));
            if (!odalar.Any(o => o.Mahaller.Count > 1 && o.Mahaller.Contains(m) && OrtakAlan(o.Poligon, su.Poligon) >= su.AlanM2 - .01)
                || sonuc.Any(o => OrtakAlan(o.Poligon, su.Poligon) > .01)) continue;
            sonuc.Add(new BinaOda { Ad = m.Etiket, Poligon = su.Poligon, AlanM2 = Math.Round(su.AlanM2, 2) });
        }
        // Katlar arasında yalnız isim taşınır. Alt katın kendi kapalı sınırı şarttır.
        foreach (var ust in ctx.Bolgeler.Where(b => b.Pafta.Bina == bolge.Pafta.Bina && b.Pafta.KatSirasi == bolge.Pafta.KatSirasi + 1))
        {
            var etiketler = MahalleriOku(ctx, q => ctx.BolgeBul(q) == ctx.Bolgeler.IndexOf(ust));
            foreach (var m in etiketler.Where(m => m.YaziliAlanM2 > 0 && (Havuz(m) ||
                m.Ad.Contains("ASANSÖR", StringComparison.OrdinalIgnoreCase) || m.Ad.Contains("MERDİVEN", StringComparison.OrdinalIgnoreCase) ||
                m.Ad.Contains("GALERİ", StringComparison.OrdinalIgnoreCase))))
            {
                var q = new P(m.Konum.X - ust.HizaKosesi.X + bolge.HizaKosesi.X, m.Konum.Y - ust.HizaKosesi.Y + bolge.HizaKosesi.Y);
                double alan = m.YaziliAlanM2!.Value;
                var eslesen = sinirlar.Where(h => duvar.Contains(h.Katman) && CizimOzetiServisi.Icinde(h, q) &&
                    Math.Abs(h.AlanHam * ctx.S * ctx.S - alan) <= .015 * alan).ToList();
                if (eslesen.Count != 1 || alan > MaksOdaM2) continue;
                var oda = new OdaTaslagi(Temizle(eslesen[0].Noktalar.Select(ctx.M).ToList()));
                if (oda.Poligon.Count < 3 || odalar.Any(o => OrtakAlan(o.Poligon, oda.Poligon) > .01 &&
                    !(Havuz(m) && IcAlanServisi.TamIcinde(o.Poligon,oda.Poligon)))) continue;
                if (!Havuz(m) || mahaller.Any(x => PoligonYardimci.IsPointInside(ctx.M(x.Konum), oda.Poligon)))
                {
                    rapor.Notlar.Add($"Düşey sınır adayı {m.Etiket} ({alan:0.##} m²), kat boşluğunu kontrol edin.");
                    continue;
                }
                var merkez = PoligonYardimci.Centroid(oda.Poligon);
                oda.Mahaller.Add(new Mahal(m.Ad + " (havuz gövdesi)", "", alan, new P(merkez.X / ctx.S, merkez.Y / ctx.S), []));
                odalar.Add(oda);
                rapor.TamamlananOda++;
                rapor.Notlar.Add($"Üst kat ve yerel sınırdan {m.Ad} ({alan:0.##} m²) oluşturuldu. Gövde kotunu ve yüksekliğini kontrol edin.");
            }
        }
        return sonuc;
    }

    private static void BosluktanKapilariTamamla(Baglam ctx, Func<P, bool> bende, BinaKat kat,
        List<(string Kod, double? En, double? Boy, Point2D Konum)> etiketler, HashSet<int> kullanilan, MotorKatRaporu rapor)
    {
        var kalan = Enumerable.Range(0, etiketler.Count).Where(i => !kullanilan.Contains(i) &&
            etiketler[i].En > 0 && etiketler[i].Boy > 0 && etiketler[i].Kod.StartsWith("K", StringComparison.OrdinalIgnoreCase)).ToList();
        if (kalan.Count == 0) return;
        var katmanlar = ctx.Yorum.OdaKaynagi.DuvarKatmanlari.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cizgiler = ctx.T.Katmanlar.Where(k => katmanlar.Contains(k.Key)).SelectMany(k => k.Value.Segmentler)
            .Where(s => bende(OrtaHam(s.Item1, s.Item2))).Select(s => (ctx.M(s.Item1), ctx.M(s.Item2))).ToList();
        static P OrtaHam(P a, P b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var bosluklar = AciklikTespitServisi.Bul(cizgiler, [], []);
        var duvarlar = kat.Odalar.SelectMany(o => o.Sinirlar()).ToList();
        foreach (int i in kalan)
        {
            var e = etiketler[i];
            double s = e.En > 400 ? .001 : e.En > 5 ? .01 : 1;
            double en = e.En!.Value * s, boy = e.Boy!.Value * s;
            if (en is < .6 or > 2.5 || boy is < 1.6 or > 3.5) continue;
            var adaylar = bosluklar.Where(b => Math.Abs(b.GenislikM - en) < .12 &&
                Uzaklik(Orta(b.Bas,b.Bit), e.Konum) < .55).ToList();
            if (adaylar.Count != 1 || Yapistir(adaylar[0].Bas, adaylar[0].Bit, duvarlar, .2) is not { } yer) continue;
            var q = Orta(yer.Bas, yer.Bit);
            if (Math.Abs(Uzaklik(yer.Bas, yer.Bit) - en) > .12 ||
                kat.Acikliklar.Concat(kat.IcBolmeKapilari).Any(a => Uzaklik(Orta(a.Bas,a.Bit),q) < .5 * (a.GenislikM + en))) continue;
            kat.Acikliklar.Add(new BinaAciklik { Bas = yer.Bas, Bit = yer.Bit, Tip = BinaAciklikTipi.Kapi,
                Kaynak = "yorum:" + e.Kod, GenislikM = Math.Round(Uzaklik(yer.Bas,yer.Bit),3), YukseklikM = boy });
            kullanilan.Add(i);
            rapor.Kapi++;
        }
    }

    private static void IcKapilariBul(Baglam ctx, Func<P, bool> bende, BinaKat kat,
        List<(string Kod, double? En, double? Boy, Point2D Konum)> etiketler,
        HashSet<int> kullanilan, HashSet<BinaAciklik> dolu, MotorKatRaporu rapor,
        Dictionary<Point2D, List<BinaAciklik>> yayKaynaklari)
    {
        var adaylar = new List<(double D, int E, Point2D A, Point2D B, double H)>();
        foreach (var yay in ctx.T.Yaylar)
        {
            double r = yay.R * ctx.S;
            if (yay.Ebeveyn >= 0 || r is < .45 or > 1.6 || !bende(yay.Merkez) ||
                !ctx.Yorum.Aciklik.YayKatmanlari.Contains(yay.Katman, StringComparer.OrdinalIgnoreCase) ||
                (yay.Bit - yay.Bas + 360) % 360 is < 65 or > 115) continue;
            var a = ctx.M(yay.Merkez);
            foreach (double aci in new[] { yay.Bas, yay.Bit })
            {
                double t = aci * Math.PI / 180;
                var b = new Point2D(a.X + r * Math.Cos(t), a.Y + r * Math.Sin(t));
                for (int i = 0; i < etiketler.Count; i++)
                {
                    var e = etiketler[i];
                    if (e.En is not > 0 || e.Boy is not > 0 || !e.Kod.StartsWith("K", StringComparison.OrdinalIgnoreCase) &&
                        !e.Kod.StartsWith("LK", StringComparison.OrdinalIgnoreCase)) continue;
                    double s = e.En.Value > 400 ? .001 : e.En.Value > 5 ? .01 : 1;
                    double d = Uzaklik(e.Konum, Orta(a,b));
                    if (d <= .45 && Math.Abs(r - e.En.Value * s) <= .15 && e.Boy.Value * s is >= 1.6 and <= 3.5)
                        adaylar.Add((d, i, a, b, e.Boy.Value * s));
                }
            }
        }
        var duvarlar = kat.Odalar.SelectMany(o => o.Sinirlar()).ToList();
        var menteseler = new List<Point2D>();
        foreach (var (_, i, a, b, h) in adaylar.OrderBy(x => x.D))
        {
            if (kullanilan.Contains(i) || menteseler.Any(p => Uzaklik(p,a) < .05)) continue;
            var orta = Orta(a,b);
            var yer = Yapistir(a,b,duvarlar,.18);
            var kapi = kat.Acikliklar.Where(x => x.Tip == BinaAciklikTipi.Kapi &&
                Uzaklik(Orta(x.Bas,x.Bit),orta) < .25 && Math.Abs(x.GenislikM - Uzaklik(a,b)) < .18).MinBy(x => Uzaklik(Orta(x.Bas,x.Bit),orta));
            if (kapi == null)
            {
                if (kat.IcBolmeKapilari.Concat(kat.Acikliklar).Any(x => Uzaklik(Orta(x.Bas,x.Bit),orta) < .25)) continue;
                if (yer == null && !duvarlar.Any(p => PoligonYardimci.IsPointInside(orta,p) && PoligonYardimci.IsPointInside(a,p) && PoligonYardimci.IsPointInside(b,p))) continue;
                kapi = new BinaAciklik { Bas = yer?.Bas ?? a, Bit = yer?.Bit ?? b, Tip = BinaAciklikTipi.Kapi };
                kapi.GenislikM = Math.Round(Uzaklik(kapi.Bas,kapi.Bit),3);
                if (kapi.GenislikM < .45) continue;
                if (yer == null) kat.IcBolmeKapilari.Add(kapi);
                else { kat.Acikliklar.Add(kapi); rapor.Kapi++; }
            }
            if (!dolu.Add(kapi)) continue;
            kapi.Kaynak = "yorum:" + etiketler[i].Kod;
            kapi.YukseklikM = Math.Round(h,3);
            kullanilan.Add(i);
            menteseler.Add(a);
            // Aynı yayın açık kanadı daha önce başka bir oda kenarına yapışmış olabilir.
            if (yayKaynaklari.TryGetValue(a, out var eski))
                foreach (var yanlis in eski.Where(x => x != kapi && !dolu.Contains(x)))
                    if (kat.Acikliklar.Remove(yanlis)) { rapor.Kapi--; rapor.YayKapisi--; }
        }
        if (kat.IcBolmeKapilari.Count > 0)
            rapor.Notlar.Add($"{kat.IcBolmeKapilari.Count} iç bölme kapısı yay ve ölçü etiketiyle bulundu. Oda duvarı açıklıklarından ayrı gösterilir.");
    }
}
