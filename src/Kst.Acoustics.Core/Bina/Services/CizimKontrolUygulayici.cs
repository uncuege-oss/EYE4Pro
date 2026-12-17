using System.Globalization;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Geometry;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services;

/// M08 kuru çalıştırmada bir yapının eşleşmeyen açıklık sayısı, düzeltmelerden önce ve sonra.
public sealed record KontrolM08Olcumu(string Bina, int Once, int Sonra);

public sealed record KontrolUygulamaSonucu(List<KontrolSonucu> Sonuclar, List<KontrolMaddesi> KontrolListesi, List<KontrolM08Olcumu> M08)
{
    public int Uygulanan => Sonuclar.Count(s => s.Uygulandi);
    public int Reddedilen => Sonuclar.Count(s => !s.Uygulandi);
}

/// <summary>
/// m50 akıllı içe aktarma §4.5 (Faz 4): güvenlik ağı. KONTROL önerilerini tek tek kurallardan geçirir, geçenleri
/// modele uygular, sonra M08 kuru çalıştırmasıyla doğrular. Eklenen bir aday duvara eşleşmezse geri alınır.
/// Reddedilen ve düşük güvenli öneriler kontrol listesine düşer. Geometri (oda sınırı) hiçbir öneriyle değişmez.
/// </summary>
public static class CizimKontrolUygulayici
{
    private const double EtiketYakinligiM = 1.5;
    private const double TekrarMesafesiM = 0.25;

    public static KontrolUygulamaSonucu Uygula(CizimKontrolPaketi paket, KontrolCevabi cevap)
    {
        var sonuclar = new List<KontrolSonucu>();
        var liste = new List<KontrolMaddesi>(cevap.KontrolListesi);
        var geometriler = paket.Katlar.Select(k => (k.BinaAdi, k.Geometri)).DistinctBy(x => x.Geometri).ToList();
        var once = geometriler.ToDictionary(g => g.Geometri, g => M08(g.Geometri).Eslesmeyen);
        var islenen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var eklenenler = new List<(KontrolDuzeltmesi Oneri, KontrolKati Kat, List<BinaAciklik> Acikliklar)>();

        foreach (var o in cevap.Duzeltmeler)
        {
            void Ret(string neden)
            {
                sonuclar.Add(new KontrolSonucu(o, false, neden));
                liste.Add(new KontrolMaddesi(o.Kat, o.Hedef, $"Uygulanmayan öneri ({o.Islem}{(o.YeniDeger is "" ? "" : " → " + o.YeniDeger)}): {neden}. Gerekçe: {o.Gerekce}"));
            }
            if (!CizimKontroluSozlesmesi.Islemler.Contains(o.Islem)) { Ret($"bilinmeyen işlem '{o.Islem}'"); continue; }
            if (o.Guven is not ("yuksek" or "orta")) { Ret("düşük güven; otomatik uygulanmaz"); continue; }
            var kat = paket.Katlar.FirstOrDefault(k => k.Kod.Equals(o.Kat.Trim(), StringComparison.OrdinalIgnoreCase));
            if (kat is null) { Ret($"'{o.Kat}' kodlu kat yok"); continue; }
            if (!islenen.Add(kat.Kod + "|" + o.Hedef.Trim())) { Ret("aynı hedefe ikinci öneri"); continue; }

            string? neden = o.Islem switch
            {
                "oda_adi" => OdaAdi(kat, o),
                "oda_degil" => OdaDegil(kat, o),
                "aciklik_tipi" => AciklikTipi(kat, o),
                "aciklik_iptal" => AciklikIptal(kat, o),
                _ => AdayEkle(kat, o, eklenenler),
            };
            if (neden is not null && neden.StartsWith('!')) sonuclar.Add(new KontrolSonucu(o, true, neden[1..]));
            else if (neden is null) sonuclar.Add(new KontrolSonucu(o, true, "uygulandı"));
            else Ret(neden);
        }

        // M08 kuru çalıştırma: eklenen aday bir duvara atanamadıysa geri alınır.
        var olcumler = new List<KontrolM08Olcumu>();
        foreach (var (binaAdi, geo) in geometriler)
        {
            var (_, atanan) = M08(geo);
            foreach (var e in eklenenler.Where(e => e.Kat.Geometri == geo && !atanan.Contains(e.Acikliklar[0].Id)))
            {
                foreach (var a in e.Acikliklar) e.Kat.Kat.Acikliklar.Remove(a);
                int i = sonuclar.FindIndex(s => ReferenceEquals(s.Oneri, e.Oneri));
                sonuclar[i] = sonuclar[i] with { Uygulandi = false, Aciklama = "M08 kuru çalıştırmada bir duvara eşleşmedi; geri alındı" };
                liste.Add(new KontrolMaddesi(e.Oneri.Kat, e.Oneri.Hedef, "Aday açıklık M08'de duvara eşleşmediği için eklenmedi; elle yerleştirin."));
            }
            olcumler.Add(new KontrolM08Olcumu(binaAdi, once[geo], M08(geo).Eslesmeyen));
        }
        return new KontrolUygulamaSonucu(sonuclar, liste, olcumler);
    }

    // ── İşlemler: null = uygulandı, "!…" = uygulandı (açıklamalı), diğer metin = ret nedeni ──────────────

    private static string? OdaAdi(KontrolKati k, KontrolDuzeltmesi o)
    {
        if (!k.Odalar.TryGetValue(o.Hedef.Trim(), out var oda) || !k.Kat.Odalar.Contains(oda)) return $"'{o.Hedef}' kodlu oda yok";
        string yeni = Sade(o.YeniDeger);
        if (yeni.Length == 0) return "yeni ad boş";
        var adaylar = k.Rapor.MahalEtiketleri.Where(e => Ayni(Sade(e.Etiket), yeni)).ToList();
        if (adaylar.Count == 0) return $"'{o.YeniDeger}' bu katın mahal etiketlerinde yok (uydurma ad kabul edilmez)";
        var etiket = adaylar.FirstOrDefault(e => CizimKontrolPaketi.KenarUzakligi(e.Konum, oda) <= EtiketYakinligiM);
        if (etiket is null)
            return $"'{adaylar[0].Etiket}' etiketi bu odadan uzak ({CizimKontrolPaketi.KenarUzakligi(adaylar[0].Konum, oda):0.0} m)";
        if (Ayni(Sade(oda.Ad), Sade(etiket.Etiket))) return "oda zaten bu adı taşıyor";
        var diger = k.Odalar.FirstOrDefault(x => !ReferenceEquals(x.Value, oda) && k.Kat.Odalar.Contains(x.Value) && Ayni(Sade(x.Value.Ad), Sade(etiket.Etiket)));
        if (diger.Value is not null) return $"{diger.Key} bu adı zaten taşıyor";
        string eski = oda.Ad;
        oda.Ad = etiket.Etiket;
        return $"!'{eski}' → '{etiket.Etiket}'";
    }

    private static string? OdaDegil(KontrolKati k, KontrolDuzeltmesi o)
    {
        if (!k.Odalar.TryGetValue(o.Hedef.Trim(), out var oda) || !k.Kat.Odalar.Contains(oda)) return $"'{o.Hedef}' kodlu oda yok";
        // İçinde mahal etiketi olan poligon gerçek bir hacmi kapsıyor: sınırı yanlış olsa bile silmek hacmi M08'den
        // düşürür (Yeşilova ölçümü 2026-12-16: birleşik bodrum poligonları). Yalnız etiketsiz poligon kaldırılabilir.
        var etiketli = k.Rapor.MahalEtiketleri.Where(e => e.OdaId == oda.Id).ToList();
        if (etiketli.Count > 0)
            return $"odada mahal etiketi var ({string.Join("; ", etiketli.Select(e => e.Etiket).Distinct().Take(3))}); " +
                   "yanlış sınır silinerek değil yeniden çizilerek düzeltilir";
        if (oda.IcSinirlar.Count > 0)
            return "İç sınırlarla doğrulanan çevre mahalli, etiketi olmadığı için otomatik silinemez.";
        k.Kat.Odalar.Remove(oda);
        // Kaldırılan odanın kenarında olup kalan hiçbir odanın kenarında olmayan açıklıklar (o odanın yüzündeki
        // kapılar ve komşu odadan yansıyan eşleri) iptal edilir; yoksa M08'de duvarsız kalırlar.
        int iptal = 0;
        foreach (var a in k.Kat.Acikliklar.Where(a => !a.IptalEdildi))
        {
            var orta = Orta(a.Bas, a.Bit);
            if (CizimKontrolPaketi.KenarUzakligiSinir(orta, oda.Poligon) > 0.05) continue;
            if (k.Kat.Odalar.Any(o => o.Sinirlar().Any(h => CizimKontrolPaketi.KenarUzakligiSinir(orta,h) <= 0.05))) continue;
            a.IptalEdildi = true;
            iptal++;
        }
        return $"!'{oda.Ad}' ({oda.AlanM2:0.##} m²) kaldırıldı" + (iptal > 0 ? $"; yüzü kalmayan {iptal} açıklık iptal edildi" : "");
    }

    private static string? AciklikTipi(KontrolKati k, KontrolDuzeltmesi o)
    {
        if (!k.Acikliklar.TryGetValue(o.Hedef.Trim(), out var a) || a.IptalEdildi) return $"'{o.Hedef}' kodlu açıklık yok";
        BinaAciklikTipi? yeni = Sade(o.YeniDeger).ToLowerInvariant() switch { "kapi" or "kapı" => BinaAciklikTipi.Kapi, "pencere" => BinaAciklikTipi.Pencere, _ => null };
        if (yeni is not { } tip) return $"tip '{o.YeniDeger}' anlaşılmadı (kapi/pencere)";
        if (a.Tip == tip) return "açıklık zaten bu tipte";
        if (CizimKontrolPaketi.DogramaKodu(a) is { Length: > 0 } kod)
        {
            char c = char.ToUpperInvariant(kod[0]);
            if (c == 'K' && tip == BinaAciklikTipi.Pencere || (c is 'P' or 'W') && tip == BinaAciklikTipi.Kapi)
                return $"doğrama kodu {kod} bu tiple çelişiyor";
        }
        foreach (var x in Esleri(k.Kat, a).Prepend(a)) x.Tip = tip;
        return null;
    }

    private static string? AciklikIptal(KontrolKati k, KontrolDuzeltmesi o)
    {
        if (!k.Acikliklar.TryGetValue(o.Hedef.Trim(), out var a) || a.IptalEdildi) return $"'{o.Hedef}' kodlu açıklık yok";
        if (CizimKontrolPaketi.DogramaKodu(a) is { } kod) return $"doğrama etiketi {kod} açıklığı doğruluyor";
        foreach (var x in Esleri(k.Kat, a).Prepend(a)) x.IptalEdildi = true;
        return null;
    }

    private static string? AdayEkle(KontrolKati k, KontrolDuzeltmesi o, List<(KontrolDuzeltmesi, KontrolKati, List<BinaAciklik>)> eklenenler)
    {
        if (!k.Adaylar.TryGetValue(o.Hedef.Trim(), out var d)) return $"'{o.Hedef}' kodlu aday yok";
        double w = Uzaklik(d.Bas, d.Bit);
        if (d.Tip == BinaAciklikTipi.Kapi ? w is < 0.6 or > 3.0 : w is < 0.3 or > 8.0)
            return $"genişlik {w:0.00} m {(d.Tip == BinaAciklikTipi.Kapi ? "kapı (0,6–3 m)" : "pencere (0,3–8 m)")} aralığı dışında";
        var orta = Orta(d.Bas, d.Bit);
        if (k.Kat.Acikliklar.Any(a => !a.IptalEdildi && Uzaklik(Orta(a.Bas, a.Bit), orta) < TekrarMesafesiM)) return "aynı yerde zaten açıklık var";
        var yeni = new BinaAciklik { Bas = d.Bas, Bit = d.Bit, Tip = d.Tip, GenislikM = Math.Round(w, 3), Kaynak = "kontrol-aday:" + d.Blok };
        k.Kat.Acikliklar.Add(yeni);
        var eklenen = new List<BinaAciklik> { yeni };
        if (AciklikYardimci.KomsuDuvaraYansit(k.Kat, yeni) is { } yansima) eklenen.Add(yansima);
        eklenenler.Add((o, k, eklenen));
        return null;
    }

    // ── Yardımcılar ────────────────────────────────────────────────────────────

    /// Açıklığın komşu oda yüzündeki yansıması: aynı kaynak + "-yansima", paralel, orta noktası ≤1 m.
    private static IEnumerable<BinaAciklik> Esleri(BinaKat kat, BinaAciklik a)
    {
        string kaynak = (a.Kaynak ?? "") + "-yansima";
        var orta = Orta(a.Bas, a.Bit);
        double ux = a.Bit.X - a.Bas.X, uy = a.Bit.Y - a.Bas.Y, u = Math.Sqrt(ux * ux + uy * uy);
        return kat.Acikliklar.Where(x => !ReferenceEquals(x, a) && x.Kaynak == kaynak && Uzaklik(Orta(x.Bas, x.Bit), orta) <= 1.0 &&
            Math.Abs(ux * (x.Bit.Y - x.Bas.Y) - uy * (x.Bit.X - x.Bas.X)) <= 0.15 * u * Uzaklik(x.Bas, x.Bit)).ToList();
    }

    public static (int Eslesmeyen, HashSet<string> Atanan) M08(BinaGeometri geo)
    {
        var proje = new BinaProje();
        var sonuc = BinaGeometriMekanAdapteri.Uygula(proje, geo);
        var atanan = proje.Katlar.SelectMany(k => k.Mekanlar).SelectMany(m => m.Bolmeler).SelectMany(b => b.Acikliklar)
            .Select(a => a.AciklikId).OfType<string>().ToHashSet();
        return (sonuc.EslesmeyenAciklik, atanan);
    }

    private static string Sade(string s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static bool Ayni(string a, string b) => string.Compare(a, b, CultureInfo.GetCultureInfo("tr-TR"), CompareOptions.IgnoreCase) == 0;
    private static double Uzaklik(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static Point2D Orta(Point2D a, Point2D b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
}
