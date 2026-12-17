using System.Globalization;
using System.Text;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;
using Kst.Acoustics.YapayZeka;

/// <summary>
/// M50 akıllı içe aktarma Faz 6: kalite döngüsünün test koşucusu (plan §6).
/// <code>
/// --test-seti [--arsiv klasör]                       arşivdeki kayıtları listeler
/// --test-seti --ekle &lt;dwg|dxf&gt;                       ücretsiz: önbellekteki yorum/kontrolle yükleyip arşive kayıt ekler
///             [--yorum-dosyasi x.json [--duzeltme-dosyasi k.json]]   önbellek yerine kayıtlı yorum (ve kontrol) dosyası
/// --test-seti --kos [--kayit ad]                      ücretsiz: kayıtlı yorum + kontrolü bugünkü motorla yeniden uygular, referansla karşılaştırır
///             [--gonder --saglayici claude|chatgpt|gemini [--kontrol-cagir] [--effort medium]]   ÜCRETLİ: YORUM'u bugünkü talimatla yeniden çağırır
///             [--referans-guncelle]                   kötüleşme yoksa sonucu yeni referans yapar
///             [--referans-zorla]                      kötüleşme olsa da yeni referans yapar (yalnız kullanıcı inceleyip kabul ettiyse)
/// </code>
/// Çıkış kodu: 0 kötüleşme yok, 5 en az bir kayıtta kötüleşme var (değişiklik yayınlanmamalı), 64 kullanım, 2 hata.
/// </summary>
internal static class TestSetiKomutu
{
    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var arsiv = new AkilliArsiv(Deger("--arsiv"));
        var c = CultureInfo.GetCultureInfo("tr-TR");
        Console.WriteLine($"Arşiv: {arsiv.Klasor}");
        Console.WriteLine($"Talimat sürümleri: {TalimatSurumu.Yorum}, {TalimatSurumu.Kontrol}");

        try
        {
            if (Deger("--ekle") is { } ekle) return await EkleAsync(arsiv, Path.GetFullPath(ekle), Deger("--yorum-dosyasi"), Deger("--duzeltme-dosyasi"));

            var kayitlar = arsiv.Kayitlar();
            if (Deger("--kayit") is { } secim)
                kayitlar = kayitlar.Where(k => Path.GetFileName(k).Contains(secim, StringComparison.OrdinalIgnoreCase)).ToList();
            if (kayitlar.Count == 0)
            {
                Console.WriteLine("Arşivde kayıt yok. Uygulamada bir mimari proje yükleyin ya da --ekle <dwg> kullanın.");
                return args.Contains("--kos") ? 64 : 0;
            }
            if (!args.Contains("--kos"))
            {
                foreach (var k in kayitlar) Console.WriteLine("  " + AkilliArsiv.KayitSatiri(k, AkilliArsiv.Oku(k)));
                Console.WriteLine("Koşmak için --kos (ücretsiz) ya da --kos --gonder --saglayici x (ücretli).");
                return 0;
            }

            IYapayZekaSaglayicisi? saglayici = null;
            bool kontrolCagir = args.Contains("--kontrol-cagir");
            string effort = Deger("--effort") ?? "medium";
            if (args.Contains("--gonder"))
            {
                var tanim = YapayZekaCagrisi.Sec(Deger("--saglayici"), "Test seti hangi sağlayıcıyla yeniden çağrılsın?");
                if (tanim is null) return 64;
                saglayici = YapayZekaSaglayicilari.Olustur(tanim, YapayZekaCagrisi.Ayar, Deger("--model") ?? YapayZekaCagrisi.ModelSec(tanim), profilDene: true);
                if (saglayici is not null) effort = Deger("--effort") ?? YapayZekaCagrisi.EffortSec(tanim, saglayici.Model);
                if (saglayici is null) { Console.Error.WriteLine($"{tanim.AnahtarDegiskeni} bulunamadı."); return 64; }
                // Her koşu gerçek ücret doğurur (plan §6): tahmin gösterilir, açık onay istenir.
                double tahmin = 0;
                foreach (var k in kayitlar)
                {
                    string ozet = await File.ReadAllTextAsync(Path.Combine(k, "ozet.json"));
                    double giris = (CizimYorumuSozlesmesi.Talimat.Length + CizimYorumuSozlesmesi.Sema.Length + CizimYorumuSozlesmesi.KullaniciMesaji(ozet).Length) / 1.5;
                    tahmin += YapayZekaFiyat.Tutar(saglayici, (long)giris, 32000);
                    if (kontrolCagir) tahmin += YapayZekaFiyat.Tutar(saglayici, (long)AkilliIceAktarmaHazirligi.KontrolGirisTahmini, 16000);
                }
                Console.WriteLine($"ÜCRETLİ: {kayitlar.Count} kayıt × YORUM{(kontrolCagir ? " + KONTROL" : "")}, {saglayici.Ad} {saglayici.Model}, effort {effort}. En fazla ≈${tahmin:F2}.");
                if (Console.IsInputRedirected) { Console.Error.WriteLine("Etkileşimsiz çalıştırmada ücretli test koşusu yapılmaz."); return 64; }
                Console.Write("Onaylıyor musunuz? (evet yazın): ");
                if (!string.Equals(Console.ReadLine()?.Trim(), "evet", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Vazgeçildi; API'ye bir şey gönderilmedi.");
                    return 0;
                }
            }

            int kotu = 0, iyi = 0, atlanan = 0;
            double toplamTutar = 0;
            var rapor = new StringBuilder();
            void Yaz(string s = "") { rapor.AppendLine(s); Console.WriteLine(s); }
            Yaz($"Koşu: {DateTimeOffset.Now:yyyy-MM-dd HH:mm}, {(saglayici is null ? "kuru (ücretsiz)" : $"çağrılı: {saglayici.Ad} {saglayici.Model}")}");
            foreach (var k in kayitlar)
            {
                Yaz();
                Yaz("== " + AkilliArsiv.KayitSatiri(k, AkilliArsiv.Oku(k)));
                AkilliTestSonucu t;
                try { t = await AkilliTestKosucusu.KosAsync(k, saglayici, kontrolCagir, effort: effort); }
                catch (AkilliIceAktarmaHatasi ex) { Yaz("  ATLANDI: " + ex.Message); atlanan++; continue; }
                toplamTutar += t.Sonuc.ToplamTutar;
                Yaz($"  Referans: {t.ReferansKaynagi}");
                foreach (var n in t.Sonuc.Notlar.Where(n => n.StartsWith("Kayıtlı kontrol", StringComparison.Ordinal))) Yaz("  " + n);
                foreach (var b in t.Sonuc.Olcutler?.Binalar ?? []) Yaz("  " + AkilliOlcum.Satir(b));
                foreach (var cg in t.Sonuc.Cagrilar.Where(x => !x.Onbellek))
                    Yaz($"  Çağrı {cg.Asama}: {cg.Model}, {cg.Giris:N0}/{cg.Cikis:N0} token, {cg.Sure.TotalSeconds:F0} sn, ${cg.Tutar:F3}");
                foreach (var kat in t.Sonuc.Binalar.SelectMany(b => b.Geometri.Katlar))
                {
                    var govdeler = kat.Odalar.Where(o => o.Ad.Contains("(havuz gövdesi)")).ToList();
                    if (kat.IcBolmeKapilari.Count + kat.SuYuzeyleri.Count + govdeler.Count == 0) continue;
                    var kodlar = string.Join(", ", kat.IcBolmeKapilari.GroupBy(a => a.Kaynak).Select(g => $"{g.Key} × {g.Count()}"));
                    Yaz($"  {kat.Ad} · {kat.IcBolmeKapilari.Count} iç bölme kapısı ({kodlar}), {kat.SuYuzeyleri.Count} su yüzeyi, {govdeler.Count} havuz gövdesi ({govdeler.Sum(o => o.AlanM2):0.##} m²)");
                }
                if (t.Olcutler.Count == 0) Yaz("  Ölçütler referansla aynı.");
                foreach (var o in t.Olcutler)
                    Yaz($"  {(o.Kotulesti ? "KÖTÜ " : o.Iyilesti ? "İYİ  " : "     ")} {o.Bina}: {o.Olcut} {o.Onceki} → {o.Yeni}");
                foreach (var f in t.Farklar)
                    Yaz($"  Düzeltilmiş modele fark ({f.Bina}): {(f.ReferansFark is { } r ? r.ToString(c) + " → " : "")}{f.YeniFark}  [{f.Ozet}]");
                if (t.Kotulesti)
                {
                    kotu++;
                    Yaz("  SONUÇ: KÖTÜLEŞTİ");
                    if (args.Contains("--referans-zorla"))
                    {
                        // Kullanıcı kötüleşmeyi inceleyip kabul etti (plan §6): referans yine de yenilenir.
                        AkilliTestKosucusu.ReferansYaz(t, (saglayici is null ? "kuru koşu" : $"{saglayici.Ad} {saglayici.Model}") + ", kullanıcı kabulüyle");
                        Yaz("  Referans kullanıcı kabulüyle güncellendi.");
                    }
                }
                else
                {
                    if (t.Iyilesti) iyi++;
                    Yaz(t.Iyilesti ? "  SONUÇ: iyileşti" : "  SONUÇ: değişmedi");
                    if (args.Contains("--referans-guncelle"))
                    {
                        AkilliTestKosucusu.ReferansYaz(t, saglayici is null ? "kuru koşu" : $"{saglayici.Ad} {saglayici.Model}");
                        Yaz("  Referans güncellendi.");
                    }
                }
            }
            Yaz();
            Yaz($"Toplam: {kayitlar.Count} kayıt, {kotu} kötüleşen, {iyi} iyileşen, {atlanan} atlanan" + (saglayici is null ? "" : $"; ödenen ${toplamTutar:F3}"));
            if (kotu > 0 && args.Contains("--referans-guncelle") && !args.Contains("--referans-zorla")) Yaz("Kötüleşen kayıtların referansı güncellenmedi (inceleyip kabul ediyorsanız --referans-zorla).");
            string raporKlasoru = Path.Combine(arsiv.Klasor, "test-kosulari");
            Directory.CreateDirectory(raporKlasoru);
            string raporYolu = Path.Combine(raporKlasoru, $"{DateTimeOffset.Now:yyyyMMdd-HHmmss}-{(saglayici is null ? "kuru" : saglayici.Kod)}.txt");
            await File.WriteAllTextAsync(raporYolu, rapor.ToString());
            Console.WriteLine($"Rapor: {raporYolu}");
            return kotu > 0 ? 5 : 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"HATA ({ex.GetType().Name}): {ex.Message}");
            return 2;
        }
    }

    /// Önbellekteki yorum (ve kontrol) ile ücretsiz yükleme yapıp arşive kayıt ekler. Önbellekte yorum yoksa çağrı yapılmaz.
    private static async Task<int> EkleAsync(AkilliArsiv arsiv, string yol, string? yorumDosyasi, string? kontrolDosyasi)
    {
        var onbellek = new YorumOnbellegi();
        var h = await AkilliIceAktarmaServisi.HazirlaAsync(yol, onbellek);
        if (yorumDosyasi is not null)
        {
            // Kayıtlı yorum (ve varsa kontrol cevabı) dosyadan; önbelleğe yazılmaz.
            string? kontrol = kontrolDosyasi is null ? null : await File.ReadAllTextAsync(kontrolDosyasi);
            var d = await AkilliIceAktarmaServisi.CalistirAsync(h, new AkilliIceAktarmaSecenekleri
            {
                KayitliYorum = await File.ReadAllTextAsync(yorumDosyasi), KayitliKontrol = kontrol, KontrolYap = kontrol is not null, OnbellegiKullan = false, Arsiv = arsiv,
            });
            if (d.ArsivKlasoru is null) { Console.Error.WriteLine("Arşive yazılamadı."); return 2; }
            Console.WriteLine($"Eklendi: {d.ArsivKlasoru}");
            foreach (var b in d.Olcutler?.Binalar ?? []) Console.WriteLine("  " + AkilliOlcum.Satir(b));
            return 0;
        }
        if (h.OnbellekYorumu is null)
        {
            Console.Error.WriteLine("Bu çizim için önbellekte yorum yok. Önce uygulamada yükleyin ya da --kontrol … --onbellege-yaz kullanın.");
            return 64;
        }
        var s = await AkilliIceAktarmaServisi.CalistirAsync(h, new AkilliIceAktarmaSecenekleri { Saglayici = null, Arsiv = arsiv }, onbellek);
        if (s.ArsivKlasoru is null) { Console.Error.WriteLine("Arşive yazılamadı."); return 2; }
        Console.WriteLine($"Eklendi: {s.ArsivKlasoru}");
        foreach (var b in s.Olcutler?.Binalar ?? []) Console.WriteLine("  " + AkilliOlcum.Satir(b));
        return 0;
    }
}
