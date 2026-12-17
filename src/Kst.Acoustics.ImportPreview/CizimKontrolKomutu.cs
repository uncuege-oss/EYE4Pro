using System.Diagnostics;
using System.Text;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// M50 akıllı içe aktarma Faz 4: KONTROL çağrısı ve güvenlik ağı.
/// <code>
/// --kontrol &lt;dwg|dxf&gt; --yorum-dosyasi x.yorum.json                 ücretsiz: modeli kurar, kat görüntülerini ve listeyi yazar, tutarı tahmin eder
///           [--duzeltme-dosyasi x.kontrol.json]                         ücretsiz: kayıtlı KONTROL cevabını güvenlik ağından geçirip uygular
///           [--gonder [--saglayici claude|chatgpt|gemini] [--model ad] [--effort medium] [--maks-cikis N]]   ÜCRETLİ: tek çağrı
///           [--cikti-klasoru klasör] [--onbellege-yaz]                     yorum ve cevabı uygulamanın akıllı içe aktarma önbelleğine koyar
/// </code>
/// Çıktılar: &lt;ad&gt;-kontrol/ klasöründe kat görüntüleri (önce/sonra), paket metni, cevap, rapor ve düzeltilmiş `.e4bina`.
/// </summary>
internal static class CizimKontrolKomutu
{
    private const int VarsayilanMaksCikis = 16000;
    /// Görüntü başına kaba token tahmini: Claude ≈ genişlik×yükseklik/750 (1568 px uzun kenar → ~1.600–3.300).
    private static double GorselToken(byte[] png)
    {
        int w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        int h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return w * (double)h / 750;
    }

    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var degerli = new[] { "--yorum-dosyasi", "--cikti-klasoru", "--duzeltme-dosyasi", "--saglayici", "--model", "--effort", "--maks-cikis" };
        var yol = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !degerli.Contains(args[i - 1]))).FirstOrDefault();
        var yorumYolu = Deger("--yorum-dosyasi");
        if (yol is null || yorumYolu is null)
        {
            Console.Error.WriteLine("Kullanım: --kontrol <dosya.dwg|dxf> --yorum-dosyasi x.yorum.json [--duzeltme-dosyasi x.kontrol.json | --gonder [--saglayici claude|chatgpt|gemini] [--model ad] [--effort medium] [--maks-cikis N]] [--cikti-klasoru klasör]");
            return 64;
        }
        int maksCikis = int.TryParse(Deger("--maks-cikis"), out var mc) && mc > 0 ? mc : VarsayilanMaksCikis;
        yol = Path.GetFullPath(yol);
        string ad = Path.GetFileNameWithoutExtension(yol);
        string klasor = Path.Combine(Path.GetFullPath(Deger("--cikti-klasoru") ?? Environment.CurrentDirectory), ad + "-kontrol");
        Directory.CreateDirectory(klasor);
        var rapor = new StringBuilder();
        void Yaz(string satir = "") { rapor.AppendLine(satir); Console.WriteLine(satir); }

        try
        {
            var yorum = CizimYorumuSozlesmesi.Oku(await File.ReadAllTextAsync(yorumYolu));
            using var cad = await MimariCadDosyasi.AcAsync(yol);
            var sonuc = CizimYorumuMotoru.Uygula(cad.DxfYolu, yorum);
            var denetim = CizimYorumuDogrulayici.Denetle(yorum, CizimOzetiServisi.Json(sonuc.Ozet));
            if (!denetim.Gecerli)
            {
                foreach (var h in denetim.Hatalar) Console.Error.WriteLine($"HATA: {h}");
                Console.Error.WriteLine("Yorum bu çizime uymuyor; kontrol yapılmadı.");
                return 4;
            }

            var paket = CizimKontrolPaketi.Olustur(sonuc);
            string paketMetni = paket.Metin();
            await File.WriteAllTextAsync(Path.Combine(klasor, "paket.txt"), paketMetni);
            var gorseller = new List<YapayZekaCagrisi.Gorsel>();
            foreach (var k in paket.Katlar)
            {
                var png = CizimKontrolGorseli.Ciz(k);
                await File.WriteAllBytesAsync(Path.Combine(klasor, $"{k.Kod}-once.png"), png);
                gorseller.Add(new YapayZekaCagrisi.Gorsel($"{k.Kod} · {(k.BinaAdi is "" ? "" : k.BinaAdi + " · ")}{k.Kat.Ad}", png));
            }

            Yaz($"Çizim: {yol}");
            Yaz($"Yorum: {Path.GetFullPath(yorumYolu)}");
            Yaz($"Paket: {paket.Katlar.Count} kat, {paket.Katlar.Sum(k => k.Odalar.Count)} oda, {paket.Katlar.Sum(k => k.Acikliklar.Count)} açıklık, " +
                $"{paket.Katlar.Sum(k => k.Adaylar.Count)} aday, {paket.Katlar.Sum(k => k.Rapor.MahalEtiketleri.Count(e => e.OdaId is null))} odaya düşmeyen etiket");
            string mesaj = CizimKontroluSozlesmesi.KullaniciMesaji(paketMetni);
            double metinToken = (CizimKontroluSozlesmesi.Talimat.Length + CizimKontroluSozlesmesi.Sema.Length + mesaj.Length) / 1.5;
            double gorselToken = gorseller.Sum(g => GorselToken(g.Png));
            Yaz($"Tahmini giriş ≈{(metinToken + gorselToken) / 1000:F0} bin token (metin ≈{metinToken / 1000:F0} bin + {gorseller.Count} görüntü ≈{gorselToken / 1000:F0} bin). Çıkış üst sınırı {maksCikis:N0}.");
            foreach (var s in YapayZekaCagrisi.Saglayicilar)
                Yaz($"  {s.Ad,-20} {YapayZekaCagrisi.ModelSec(s),-18} giriş ≈${(metinToken + gorselToken) * YapayZekaCagrisi.Giris(s) / 1e6:F2}, çıkış en fazla ${maksCikis * YapayZekaCagrisi.Cikis(s) / 1e6:F2}");
            Yaz($"Görüntüler ve liste: {klasor}");

            string? cevapJson = null;
            string cevapKaynagi;
            if (Deger("--duzeltme-dosyasi") is { } kayitli)
            {
                cevapJson = await File.ReadAllTextAsync(kayitli);
                cevapKaynagi = Path.GetFullPath(kayitli);
            }
            else if (args.Contains("--gonder"))
            {
                var saglayici = YapayZekaCagrisi.Sec(Deger("--saglayici"), "KONTROL çağrısı hangi sağlayıcıyla yapılsın?");
                if (saglayici is null) return 64;
                string model = Deger("--model") ?? YapayZekaCagrisi.ModelSec(saglayici);
                string effort = Deger("--effort") ?? YapayZekaCagrisi.EffortSec(saglayici, model);
                Yaz($"Gönderiliyor: {saglayici.Ad}, {model}, effort {effort}…");
                var sure = Stopwatch.StartNew();
                var c = await YapayZekaCagrisi.CagirAsync(saglayici, model, effort, maksCikis, CizimKontroluSozlesmesi.Talimat,
                    CizimKontroluSozlesmesi.Sema, "cizim_kontrolu", mesaj, gorseller, sure);
                sure.Stop();
                double tutar = (c.Giris * YapayZekaCagrisi.Giris(saglayici, model) + c.Cikis * YapayZekaCagrisi.Cikis(saglayici, model)) / 1e6;
                Yaz($"Sağlayıcı: {saglayici.Ad}  model: {c.Model}  effort: {effort}  durma: {c.Durma}");
                Yaz($"Süre: {sure.Elapsed.TotalSeconds:F1} sn {c.Ayrinti}");
                Yaz($"Giriş: {c.Giris:N0} token  Çıkış: {c.Cikis:N0} token  Tutar: ${tutar:F3}");
                string cevapYolu = Path.Combine(klasor, $"kontrol-{saglayici.Kod}.json");
                await File.WriteAllTextAsync(cevapYolu, c.Metin);
                if (!c.Tamam)
                {
                    Yaz(c.Reddedildi ? "Model isteği reddetti." : $"Çağrı '{c.Durma}' ile bitti; cevap eksik. Ham çıktı: {cevapYolu}");
                    await File.WriteAllTextAsync(Path.Combine(klasor, "rapor.txt"), rapor.ToString());
                    return 3;
                }
                cevapJson = c.Metin;
                cevapKaynagi = cevapYolu;
            }
            else
            {
                Yaz("API'ye bir şey gönderilmedi. Çağrı için --gonder (ücretli), kayıtlı cevap için --duzeltme-dosyasi.");
                await File.WriteAllTextAsync(Path.Combine(klasor, "rapor.txt"), rapor.ToString());
                return 0;
            }

            if (args.Contains("--onbellege-yaz"))
            {
                // Uygulamanın akıllı içe aktarması bu çizimi yeniden yüklerken çağrı yapmasın (YorumOnbellegi, plan §15).
                var onbellek = new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YorumOnbellegi();
                string cizimOzeti = Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YorumOnbellegi.DosyaOzeti(yol);
                string yorumMetni = await File.ReadAllTextAsync(yorumYolu);
                onbellek.YorumYaz(cizimOzeti, yorumMetni, "kayıtlı yorum: " + Path.GetFileName(yorumYolu));
                // Kayıtlı cevabın paketi: --duzeltme-dosyasi ile gelen cevap bu çalıştırmanın paketine aitse doğrudur; değilse kodlar kayabilir.
                onbellek.KontrolYaz(cizimOzeti, yorumMetni, cevapJson, "kayıtlı kontrol: " + Path.GetFileName(cevapKaynagi), paketMetni);
                Yaz($"Önbelleğe yazıldı: {onbellek.Klasor}");
            }
            var cevap = CizimKontroluSozlesmesi.Oku(cevapJson);
            Yaz();
            Yaz($"Cevap: {cevapKaynagi}");
            Yaz($"Özet: {cevap.Ozet}");
            var uygulama = CizimKontrolUygulayici.Uygula(paket, cevap);
            Yaz();
            Yaz($"Öneri {uygulama.Sonuclar.Count}: {uygulama.Uygulanan} uygulandı, {uygulama.Reddedilen} reddedildi.");
            foreach (var s in uygulama.Sonuclar)
                Yaz($"  {(s.Uygulandi ? "UYGULANDI" : "RED      ")} {s.Oneri.Kat,-3} {s.Oneri.Hedef,-5} {s.Oneri.Islem,-13} {s.Oneri.YeniDeger,-24} [{s.Oneri.Guven}] {s.Aciklama}" +
                    $"\n             gerekçe: {s.Oneri.Gerekce}");
            Yaz();
            Yaz($"Kontrol listesi ({uygulama.KontrolListesi.Count}):");
            foreach (var m in uygulama.KontrolListesi) Yaz($"  {m.Kat,-3} {m.Hedef,-5} {m.Metin}");
            Yaz();
            foreach (var m in uygulama.M08) Yaz($"M08 kuru çalıştırma {(m.Bina is "" ? ad : m.Bina)}: eşleşmeyen açıklık {m.Once} → {m.Sonra}");

            // Notlar kata yazılır (kullanıcı M50'de görür); görüntüler düzeltme sonrası yeniden çizilir.
            foreach (var k in paket.Katlar)
            {
                foreach (var s in uygulama.Sonuclar.Where(s => s.Oneri.Kat.Trim().Equals(k.Kod, StringComparison.OrdinalIgnoreCase)))
                    k.Kat.IceriAktarimNotlari.Add($"KONTROL {(s.Uygulandi ? "uygulandı" : "uygulanmadı")}: {s.Oneri.Islem} {s.Oneri.Hedef} " +
                        $"{s.Oneri.YeniDeger} — {s.Aciklama}. Gerekçe: {s.Oneri.Gerekce}");
                foreach (var m in cevap.KontrolListesi.Where(m => m.Kat.Trim().Equals(k.Kod, StringComparison.OrdinalIgnoreCase)))
                    k.Kat.IceriAktarimNotlari.Add($"KONTROL listesi: {m.Hedef} {m.Metin}");
                await File.WriteAllBytesAsync(Path.Combine(klasor, $"{k.Kod}-sonra.png"), CizimKontrolGorseli.Ciz(k));
            }
            foreach (var bina in sonuc.Binalar)
            {
                string dosya = Path.Combine(klasor, bina.Ad is "" ? $"{ad}.kontrollu.e4bina" : $"{ad}.{DosyaAdi(bina.Ad)}.kontrollu.e4bina");
                bina.Geometri.BinaAdi = bina.Ad is "" ? ad : bina.Ad;
                BinaGeometriServisi.Kaydet(bina.Geometri, dosya);
                Yaz($"Yazıldı: {dosya}");
            }
            await File.WriteAllTextAsync(Path.Combine(klasor, "rapor.txt"), rapor.ToString());
            Console.WriteLine($"Rapor: {Path.Combine(klasor, "rapor.txt")}");
            return 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"HATA ({ex.GetType().Name}): {ex.Message}");
            return 2;
        }
    }

    private static string DosyaAdi(string s)
    {
        var gecersiz = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => gecersiz.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray()).ToLowerInvariant();
    }
}
