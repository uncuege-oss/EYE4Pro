using System.Globalization;
using System.Text.RegularExpressions;
using Kst.Acoustics.Core.Bina.Models;
using Toplayici = Kst.Acoustics.Core.Bina.Services.CizimOzetiServisi.Toplayici;

namespace Kst.Acoustics.Core.Bina.Services;

public static partial class CizimYorumuMotoru
{
    // 866.00(+4.50), 866,00 (+4,50) veya +4.50. Mutlak kot tek başına kat kotu değildir.
    private static readonly Regex KesitKot = new(
        @"^(?:(?<mutlak>\d+(?:[.,]\d+)?)\s*\(\s*(?<kot>[+±−-]\d+(?:[.,]\d+)?)\s*\)|(?<kot>[+±−-]\d+[.,]\d+))$",
        RegexOptions.CultureInvariant);
    private static readonly Regex KesitKat = new(
        @"^(?:(?<zemin>ZEM[İI]N)|(?:(?<no>\d{1,2})\s*\.?\s*)?(?<bodrum>BODRUM)|(?<no>\d{1,2})\s*\.?)\s*KAT(?:I)?$",
        RegexOptions.CultureInvariant);

    private sealed record KesitSeviyesi(double X, double Y, double Kot, double? Sifir);
    private sealed record KesitKaniti(string Kaynak, KesitSeviyesi Seviye, int Sira, double? Yukseklik);

    private static List<KesitKaniti> KesitleriOku(Toplayici t, CizimYorumu yorum,
        Dictionary<string, double[]> sinirlar, double olcek)
    {
        static double Oku(string s) => double.Parse(s.Replace(',', '.').Replace('−', '-').Replace('±', '+'), CultureInfo.InvariantCulture);
        var sonuc = new List<KesitKaniti>();
        var kullanilan = new List<double[]>();
        foreach (var p in yorum.Paftalar.Where(p => p.Tur == "kesit"))
        {
            if (!sinirlar.TryGetValue(p.Kaynak, out var cerceve) || cerceve.Length != 4) continue;
            var alan = p.Bolge is { Count: 4 } b ? b.ToArray() : cerceve;
            // İç içe paftalar aynı kesiti iki ayrı doğrulama gibi göstermesin.
            if (kullanilan.Any(s => Math.Min(s[2], alan[2]) > Math.Max(s[0], alan[0]) &&
                                    Math.Min(s[3], alan[3]) > Math.Max(s[1], alan[1]))) continue;
            kullanilan.Add(alan);
            var kotlar = new List<KesitSeviyesi>();
            var adlar = new List<(double X, double Y, int Sira)>();
            foreach (var m in t.Metinler.Where(m => Icerir(alan, m.Konum)))
            {
                string metin = m.Deger.Trim().ToUpperInvariant();
                var x = m.Konum.X * olcek;
                var y = m.Konum.Y * olcek;
                if (KesitKot.Match(metin) is { Success: true } k)
                {
                    double kot = Oku(k.Groups["kot"].Value);
                    kotlar.Add(new(x, y, kot, k.Groups["mutlak"].Success ? Math.Round(Oku(k.Groups["mutlak"].Value) - kot, 2) : null));
                }
                else if (KesitKat.Match(metin) is { Success: true } a)
                {
                    int no = a.Groups["no"].Success ? int.Parse(a.Groups["no"].Value, CultureInfo.InvariantCulture) : 1;
                    adlar.Add((x, y, a.Groups["zemin"].Success ? 0 : a.Groups["bodrum"].Success ? -no : no));
                }
            }
            foreach (var ad in adlar)
            {
                // Kat başlığı alt döşemenin üzerinde yer alır. Başka bir kot sütununa geçme.
                var alt = kotlar.Where(k => Math.Abs(k.X - ad.X) <= 4 && ad.Y - k.Y is >= -.1 and <= 3)
                    .OrderBy(k => Math.Abs(ad.Y - k.Y)).ThenBy(k => Math.Abs(ad.X - k.X)).FirstOrDefault();
                if (alt == null) continue;
                var ust = kotlar.Where(k => k.Sifir == alt.Sifir && Math.Abs(k.X - alt.X) <= 1 &&
                    k.Y > ad.Y && k.Kot - alt.Kot is >= 2 and <= 15 &&
                    Math.Abs(k.Y - alt.Y - (k.Kot - alt.Kot)) <= .1).MinBy(k => k.Y);
                sonuc.Add(new(p.Kaynak, alt, ad.Sira, ust == null ? null : Math.Round(ust.Kot - alt.Kot, 2)));
            }
        }
        return sonuc;
    }

    private static void KesitleriUygula(List<Bolge> bolgeler, List<KesitKaniti> kanitlar, List<string> notlar)
    {
        if (kanitlar.Count == 0) return;
        foreach (var grup in Enumerable.Range(0, bolgeler.Count).GroupBy(i => bolgeler[i].Pafta.Bina))
        {
            var indisler = grup.OrderBy(i => bolgeler[i].Pafta.TabanKotuM).ToArray();
            var planlar = indisler.Select(i => bolgeler[i].Pafta).ToArray();
            if (planlar.Length < 2 || planlar.Any(p => p.TabanKotuM == null) ||
                planlar.Select(p => p.TabanKotuM).Distinct().Count() != planlar.Length) continue;
            // Ortak kot (+0.50 gibi) tek başına bloğu belirlemez. Aynı kesitte bütün katların
            // artan sırayla ve aynı sıra farkıyla eşleşmesini, iki bağımsız paftada ara.
            var oylar = new List<(string Kaynak, int Fark, double? UstH)>();
            foreach (var kesit in kanitlar.GroupBy(k => k.Kaynak))
            {
                // Bir kesitte birden çok blok olabilir. Tek kot sütununda kal, aynı
                // kesitin sağ ve sol tarafında tekrarlanan yazıları bir oy say.
                var adaylar = new List<(int Fark, double? UstH)>();
                foreach (var ilk in kesit.Where(k => Math.Abs(k.Seviye.Kot - planlar[0].TabanKotuM!.Value) < .02))
                {
                    int delta = ilk.Sira - planlar[0].KatSirasi;
                    var sutun = kesit.Where(k => k.Seviye.Sifir == ilk.Seviye.Sifir &&
                        Math.Abs(k.Seviye.X - ilk.Seviye.X) <= 1).ToList();
                    var eslesen = planlar.Select(p => sutun.FirstOrDefault(k => k.Sira == p.KatSirasi + delta &&
                        Math.Abs(k.Seviye.Kot - p.TabanKotuM!.Value) < .02 &&
                        Math.Abs(k.Seviye.Y - ilk.Seviye.Y - (k.Seviye.Kot - ilk.Seviye.Kot)) < .15)).ToList();
                    if (eslesen.All(k => k != null)) adaylar.Add((delta, eslesen[^1]!.Yukseklik));
                }
                if (adaylar.Count == 0) continue;
                if (adaylar.Select(a => a.Fark).Distinct().Count() != 1) { oylar.Clear(); break; }
                var yukseklikler = adaylar.Where(a => a.UstH.HasValue).Select(a => a.UstH).Distinct().ToList();
                oylar.Add((kesit.Key, adaylar[0].Fark, yukseklikler.Count == 1 ? yukseklikler[0] : null));
            }
            if (oylar.Count < 2 || oylar.Select(o => o.Fark).Distinct().Count() != 1 ||
                planlar.Zip(planlar.Skip(1)).Any(x => x.First.KatSirasi >= x.Second.KatSirasi)) continue;
            int fark = oylar[0].Fark;
            var h = oylar.Where(o => o.UstH.HasValue).Select(o => o.UstH).ToList();
            double? ustH = h.Count >= 2 && h.Distinct().Count() == 1 ? h[0] : null;
            string kaynak = string.Join(", ", oylar.Select(o => o.Kaynak));
            foreach (int i in indisler)
            {
                var bolge = bolgeler[i];
                var p = bolge.Pafta;
                int sira = p.KatSirasi + fark;
                string ad = sira switch { 0 => "Zemin Kat", -1 => "Bodrum Kat", < -1 => $"{-sira}. Bodrum Kat", _ => $"{sira}. Kat" };
                string? aciklama = fark == 0 ? null : $"Kesitler ({kaynak}): {p.KatAdi} → {ad}, kot {p.TabanKotuM:0.00} m.";
                if (aciklama != null) notlar.Add($"{grup.Key} {aciklama}");
                bolgeler[i] = bolge with
                {
                    Pafta = fark == 0 ? p : p with { KatSirasi = sira, KatAdi = ad },
                    KesitNotu = aciklama,
                    KesitYuksekligi = i == indisler[^1] ? ustH : null
                };
            }
        }
    }
}
