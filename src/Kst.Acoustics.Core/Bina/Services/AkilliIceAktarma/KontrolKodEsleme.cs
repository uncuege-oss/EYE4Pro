using Kst.Acoustics.Core.Bina.Models;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// <summary>
/// m50 akıllı içe aktarma: kayıtlı bir KONTROL cevabını, başka bir motor sürümünün ürettiği kontrol paketine taşır.
/// KONTROL cevabı kat ve öğe kodlarına (K1, R5, A3, D1) bağlıdır; motor oda listesini değiştirince kodlar kayar ve eski
/// düzeltme yanlış odaya gider ya da kaybolur. Eski ve yeni paket metni satır satır eşlenir: kat başlığıyla, oda ad ve
/// alanıyla, açıklık tip/genişlik/doğrama kodu ve komşu oda adlarıyla, aday tip/genişlik/blok/uzaklıkla. Eşlenemeyen
/// hedefe giden düzeltme düşürülür; kontrol listesi maddesi katı eşlenirse hedefsiz olarak kalır.
/// </summary>
public static class KontrolKodEsleme
{
    public sealed record Sonuc(KontrolCevabi Cevap, int Eslenen, int Dusen, bool Ayni);

    private sealed class Kat
    {
        public string Kod = "";
        public readonly Dictionary<string, string> AnahtardanKod = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> KoddanAnahtar = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> OdaAdi = new(StringComparer.OrdinalIgnoreCase);
    }

    public static Sonuc Esle(string eskiPaket, string yeniPaket, KontrolCevabi cevap)
    {
        if (Normal(eskiPaket) == Normal(yeniPaket))
            return new Sonuc(cevap, cevap.Duzeltmeler.Count + cevap.KontrolListesi.Count, 0, true);
        var eski = Coz(eskiPaket);
        var yeni = Coz(yeniPaket);
        // Katlar arası yedek: bir anahtar bütün yeni pakette tek yerdeyse oraya gider (kısımlar birleşince kat başlıkları değişir).
        var genel = new Dictionary<string, List<(Kat Kat, string Kod)>>(StringComparer.Ordinal);
        foreach (var y in yeni.Values)
            foreach (var (anahtar, kod) in y.AnahtardanKod)
                (genel.TryGetValue(anahtar, out var l) ? l : genel[anahtar] = []).Add((y, kod));
        (Kat Kat, string Kod)? Tek(string anahtar) => genel.TryGetValue(anahtar, out var l) && l.Count == 1 ? l[0] : null;

        var katEslesme = new Dictionary<string, Kat>(StringComparer.OrdinalIgnoreCase);
        foreach (var (baslik, k) in eski)
        {
            if (yeni.TryGetValue(baslik, out var y)) { katEslesme[k.Kod] = y; continue; }
            // Başlık yoksa: eski katın öğelerinin çoğunun gittiği yeni kat.
            var oy = k.KoddanAnahtar.Values.Select(Tek).OfType<(Kat Kat, string Kod)>().GroupBy(x => x.Kat).MaxBy(g => g.Count());
            if (oy is not null) katEslesme[k.Kod] = oy.Key;
        }
        Kat? EskiKat(string kod) => eski.Values.FirstOrDefault(k => k.Kod.Equals(kod.Trim(), StringComparison.OrdinalIgnoreCase));

        string? Hedef(string katKod, string hedef, out string? yeniKat)
        {
            yeniKat = null;
            var e = EskiKat(katKod);
            if (e is null) return null;
            katEslesme.TryGetValue(e.Kod, out var y);
            if (string.IsNullOrWhiteSpace(hedef))
            {
                yeniKat = y?.Kod;
                return y is null ? null : "";
            }
            if (!e.KoddanAnahtar.TryGetValue(hedef.Trim(), out var anahtar)) return null;
            if (y is not null && y.AnahtardanKod.TryGetValue(anahtar, out var yk)) { yeniKat = y.Kod; return yk; }
            if (Tek(anahtar) is { } t) { yeniKat = t.Kat.Kod; return t.Kod; }
            return null;
        }

        int eslenen = 0, dusen = 0;
        var duzeltmeler = new List<KontrolDuzeltmesi>();
        foreach (var d in cevap.Duzeltmeler)
        {
            var h = Hedef(d.Kat, d.Hedef, out var k);
            if (h is null || k is null) { dusen++; continue; }
            eslenen++;
            duzeltmeler.Add(d with { Kat = k, Hedef = h });
        }
        var liste = new List<KontrolMaddesi>();
        foreach (var m in cevap.KontrolListesi)
        {
            var h = Hedef(m.Kat, m.Hedef, out var k);
            if (k is null) { dusen++; continue; }
            eslenen++;
            liste.Add(m with { Kat = k, Hedef = h ?? "" });
        }
        return new Sonuc(new KontrolCevabi { Duzeltmeler = duzeltmeler, KontrolListesi = liste, Ozet = cevap.Ozet }, eslenen, dusen, false);
    }

    private static string Normal(string s) => s.Replace("\r\n", "\n").Trim();

    /// Paket metnini katlara ayırır; her kodun içerik anahtarı (kod hariç satır, komşu kodları oda adlarına çevrilmiş).
    private static Dictionary<string, Kat> Coz(string paket)
    {
        var katlar = new Dictionary<string, Kat>(StringComparer.Ordinal);
        Kat? kat = null;
        string bolum = "";
        var tekrar = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var ham in Normal(paket).Split('\n'))
        {
            var satir = ham.TrimEnd();
            if (satir.StartsWith("## ", StringComparison.Ordinal))
            {
                int nokta = satir.IndexOf(" · ", StringComparison.Ordinal);
                string kod = nokta > 3 ? satir[3..nokta] : satir[3..];
                string baslik = nokta > 3 ? satir[(nokta + 3)..] : satir;
                // Başlıkta oda yöntemi de yazar; yöntem değişse de kat aynı kattır.
                int yontem = baslik.IndexOf(", oda yöntemi", StringComparison.Ordinal);
                if (yontem > 0) baslik = baslik[..yontem];
                kat = new Kat { Kod = kod.Trim() };
                katlar.TryAdd(baslik, kat);
                tekrar.Clear();
                bolum = "";
                continue;
            }
            if (kat is null || satir.Length == 0) continue;
            if (satir.StartsWith("ODALAR:", StringComparison.Ordinal)) { bolum = "R"; continue; }
            if (satir.StartsWith("ODAYA DÜŞMEYEN", StringComparison.Ordinal)) { bolum = ""; continue; }
            if (satir.StartsWith("AÇIKLIKLAR:", StringComparison.Ordinal)) { bolum = "A"; continue; }
            if (satir.StartsWith("ADAYLAR:", StringComparison.Ordinal)) { bolum = "D"; continue; }
            if (bolum == "") continue;
            var p = satir.Split(" | ");
            if (p.Length < 3) continue;
            string anahtar = bolum switch
            {
                "R" => $"R|{p[1]}|{p[2]}",
                "A" => $"A|{p[1]}|{p[2]}|{p[3]}|{Komsular(kat, p[^1])}",
                _ => $"D|{string.Join("|", p.Skip(1).Take(p.Length - 2))}|{Komsular(kat, p[^1])}",
            };
            if (bolum == "R") kat.OdaAdi[p[0].Trim()] = p[1];
            int n = tekrar[anahtar] = tekrar.GetValueOrDefault(anahtar) + 1;
            if (n > 1) anahtar += "#" + n;
            kat.AnahtardanKod[anahtar] = p[0].Trim();
            kat.KoddanAnahtar[p[0].Trim()] = anahtar;
        }
        return katlar;
    }

    private static string Komsular(Kat kat, string alan) =>
        string.Join("/", alan.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => kat.OdaAdi.TryGetValue(k, out var ad) ? ad : k).Order(StringComparer.Ordinal));
}
