using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;


/// <summary>
/// M50 akıllı içe aktarma: YORUM çağrısı. Claude (Anthropic) ya da ChatGPT (OpenAI) ile.
/// <code>
/// --yorum &lt;dwg|dxf|ozet.json&gt;                     ücretsiz: isteği hazırlar, boyutu ve iki sağlayıcı için tahmini tutarı yazar
/// --yorum &lt;...&gt; --say                             ücretsiz API: gerçek giriş token sayısı (yalnız Claude)
/// --yorum &lt;...&gt; --gonder [--effort medium]        ÜCRETLİ: tek çağrı; özetten sonra sağlayıcı sorulur
///         [--saglayici claude|chatgpt|gemini] [--model ad]  soruyu atlar / modeli değiştirir
/// --yorum &lt;...&gt; --yorum-dosyasi x.yorum.json      ücretsiz: kayıtlı yorumu özete göre yeniden denetler
/// </code>
/// Kimlik: ANTHROPIC_API_KEY (ya da `ant auth login` profili) ve OPENAI_API_KEY. Anahtar bu süreçte yoksa
/// Windows kullanıcı ortamından okunur; böylece anahtarı yeni tanımlayan kullanıcı uygulamayı yeniden başlatmak zorunda kalmaz.
/// </summary>
internal static class CizimYorumuKomutu
{
    private const int VarsayilanMaksCikis = 32000;

    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var degerliBayraklar = new[] { "--effort", "--yorum-dosyasi", "--cikti-klasoru", "--maks-cikis", "--saglayici", "--model" };
        int MaksCikis = int.TryParse(Deger("--maks-cikis"), out var mc) && mc > 0 ? mc : VarsayilanMaksCikis;
        var yol = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) &&
            !degerliBayraklar.Any(b => Array.IndexOf(args, a) > 0 && args[Array.IndexOf(args, a) - 1] == b));
        if (yol is null)
        {
            Console.Error.WriteLine("Kullanım: --yorum <dosya.dwg|dxf|ozet.json> [--say | --gonder [--saglayici claude|chatgpt|gemini] [--model ad] [--effort low|medium|high|xhigh|max] [--maks-cikis N] | --yorum-dosyasi x.json] [--cikti-klasoru klasör]");
            return 64;
        }
        yol = Path.GetFullPath(yol);
        string klasor = Path.GetFullPath(Deger("--cikti-klasoru") ?? Environment.CurrentDirectory);
        Directory.CreateDirectory(klasor);
        string ad = Path.GetFileNameWithoutExtension(yol).Replace(".cizim-ozeti", "");

        try
        {
            string ozetJson = await OzetiHazirlaAsync(yol, klasor, ad);
            string mesaj = CizimYorumuSozlesmesi.KullaniciMesaji(ozetJson);
            int karakter = CizimYorumuSozlesmesi.Talimat.Length + CizimYorumuSozlesmesi.Sema.Length + mesaj.Length;
            double tahminiGiris = karakter / 1.5; // Faz 2 ölçümü (Claude): Yeşilova 147.030 karakter = 96.421 token
            Console.WriteLine($"İstek: talimat {CizimYorumuSozlesmesi.Talimat.Length:N0} + şema {CizimYorumuSozlesmesi.Sema.Length:N0} + özet {ozetJson.Length:N0} karakter");
            Console.WriteLine($"Tahmini giriş ≈{tahminiGiris / 1000:F0} bin token (karakter/1,5; Claude ölçümü, ChatGPT ve Gemini için kaba). Çıkış üst sınırı {MaksCikis:N0} token.");
            foreach (var s in YapayZekaCagrisi.Saglayicilar)
                Console.WriteLine($"  {s.Ad,-20} {YapayZekaCagrisi.ModelSec(s),-18} giriş ≈${tahminiGiris * YapayZekaCagrisi.Giris(s) / 1e6:F2}, çıkış en fazla ${MaksCikis * YapayZekaCagrisi.Cikis(s) / 1e6:F2}");

            if (Deger("--yorum-dosyasi") is { } kayitli)
                return Denetle(CizimYorumuSozlesmesi.Oku(await File.ReadAllTextAsync(kayitli)), ozetJson);

            bool say = args.Contains("--say"), gonder = args.Contains("--gonder");
            if (!say && !gonder)
            {
                Console.WriteLine("API'ye bir şey gönderilmedi. Gerçek token sayısı için --say (ücretsiz), çağrı için --gonder (ücretli).");
                return 0;
            }

            var saglayici = YapayZekaCagrisi.Sec(Deger("--saglayici"), "YORUM çağrısı hangi sağlayıcıyla yapılsın?");
            if (saglayici is null) return 64;
            string model = Deger("--model") ?? YapayZekaCagrisi.ModelSec(saglayici);
            string effort = Deger("--effort") ?? YapayZekaCagrisi.EffortSec(saglayici, model);

            if (say)
            {
                if (saglayici == YapayZekaCagrisi.Claude)
                {
                    long sayim = await YapayZekaCagrisi.ClaudeSayAsync(model, CizimYorumuSozlesmesi.Talimat, CizimYorumuSozlesmesi.Sema, mesaj, []);
                    Console.WriteLine($"Gerçek giriş: {sayim:N0} token → ${sayim * YapayZekaCagrisi.Giris(saglayici, model) / 1e6:F3} (kaba tahmin {tahminiGiris:N0} idi)");
                }
                else Console.WriteLine("ChatGPT için ücretsiz token sayımı bu araçta yok; yukarıdaki kaba tahmin geçerli.");
                if (!gonder) return 0;
            }

            Console.WriteLine($"Gönderiliyor: {saglayici.Ad}, {model}, effort {effort}…");
            var sure = Stopwatch.StartNew();
            var sonuc = await YapayZekaCagrisi.CagirAsync(saglayici, model, effort, MaksCikis, CizimYorumuSozlesmesi.Talimat,
                CizimYorumuSozlesmesi.Sema, "cizim_yorumu", mesaj, [], sure);

            double tutar = (sonuc.Giris * YapayZekaCagrisi.Giris(saglayici, model) + sonuc.Cikis * YapayZekaCagrisi.Cikis(saglayici, model)) / 1e6;
            string ek = saglayici == YapayZekaCagrisi.Claude ? "" : "-" + saglayici.Kod;
            string yorumYolu = Path.Combine(klasor, ad + ".yorum" + ek + ".json");
            string raporYolu = Path.Combine(klasor, ad + ".yorum" + ek + "-rapor.txt");
            var rapor = new StringBuilder()
                .AppendLine($"Tarih: {DateTimeOffset.Now:O}")
                .AppendLine($"Sözleşme sürümü: {CizimYorumuSozlesmesi.Surum}")
                .AppendLine($"Sağlayıcı: {saglayici.Ad}  model: {sonuc.Model}  effort: {effort}  durma: {sonuc.Durma}")
                .AppendLine($"Süre: {sure.Elapsed.TotalSeconds:F1} sn {sonuc.Ayrinti}")
                .AppendLine($"Giriş: {sonuc.Giris:N0} token  Çıkış: {sonuc.Cikis:N0} token (düşünme dahil)")
                .AppendLine($"Tutar: ${tutar:F3} (liste fiyatı: giriş ${YapayZekaCagrisi.Giris(saglayici, model)}/M, çıkış ${YapayZekaCagrisi.Cikis(saglayici, model)}/M)");
            Console.Write(rapor);

            if (!sonuc.Tamam)
            {
                await File.WriteAllTextAsync(raporYolu, rapor.AppendLine("Ham çıktı:").AppendLine(sonuc.Metin).ToString());
                Console.Error.WriteLine(sonuc.Reddedildi
                    ? "Model isteği reddetti; yorum üretilmedi."
                    : $"Çağrı '{sonuc.Durma}' ile bitti; yorum eksik olabilir. Ham çıktı rapora yazıldı.");
                return 3;
            }
            await File.WriteAllTextAsync(yorumYolu, sonuc.Metin);
            var yorum = CizimYorumuSozlesmesi.Oku(sonuc.Metin);
            Console.WriteLine($"Yorum: {yorumYolu}");
            int kod = Denetle(yorum, ozetJson, rapor);
            await File.WriteAllTextAsync(raporYolu, rapor.ToString());
            Console.WriteLine($"Rapor: {raporYolu}");
            return kod;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"HATA ({ex.GetType().Name}): {ex.Message}");
            return 2;
        }
    }

    private static async Task<string> OzetiHazirlaAsync(string yol, string klasor, string ad)
    {
        if (Path.GetExtension(yol).Equals(".json", StringComparison.OrdinalIgnoreCase))
            return await File.ReadAllTextAsync(yol);
        using var cad = await MimariCadDosyasi.AcAsync(yol);
        string json = CizimOzetiServisi.Json(CizimOzetiServisi.Olustur(cad.DxfYolu));
        await File.WriteAllTextAsync(Path.Combine(klasor, ad + ".cizim-ozeti.json"), json);
        return json;
    }

    private static int Denetle(CizimYorumu yorum, string ozetJson, StringBuilder? rapor = null)
    {
        rapor ??= new StringBuilder();
        var d = CizimYorumuDogrulayici.Denetle(yorum, ozetJson);
        rapor.AppendLine($"Birim: {yorum.Birim.Secim} ({yorum.Birim.Guven}) — {yorum.Birim.Gerekce}");
        foreach (var p in yorum.Paftalar.OrderBy(p => p.Tur != "kat_plani").ThenBy(p => p.Bina).ThenBy(p => p.KatSirasi))
            rapor.AppendLine($"  {p.Kaynak,-4} {p.Tur,-10} {(p.Bina is "" ? "" : p.Bina + " · ")}{p.KatAdi} (sıra {p.KatSirasi}, kot {p.TabanKotuM?.ToString("+0.00;-0.00;±0.00") ?? "?"}){(p.Bolge is { Count: 4 } b ? $" bölge [{string.Join(", ", b.Select(v => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)))}]" : "")} [{p.Guven}] {p.Gerekce}");
        rapor.AppendLine($"Oda kaynağı: {yorum.OdaKaynagi.Strateji} [{string.Join(", ", yorum.OdaKaynagi.Katmanlar)}] duvar [{string.Join(", ", yorum.OdaKaynagi.DuvarKatmanlari)}] ({yorum.OdaKaynagi.Guven}) — {yorum.OdaKaynagi.Gerekce}");
        var a = yorum.AdKaynagi;
        rapor.AppendLine($"Ad kaynağı: {a.Strateji} ({a.Guven}) — {a.Gerekce}");
        foreach (var m in a.Bloklar)
            rapor.AppendLine($"  Mahal bloğu '{m.Blok}': ad '{m.AdEtiketi}' no '{m.NoEtiketi}' alan '{m.AlanEtiketi}'");
        rapor.AppendLine($"Açıklık: {string.Join(", ", yorum.Aciklik.Bloklar.Select(b => $"{b.Blok}={b.Tip}"))}; yay katmanları [{string.Join(", ", yorum.Aciklik.YayKatmanlari)}] ({yorum.Aciklik.Guven})");
        foreach (var de in yorum.Aciklik.DogramaEtiketleri)
            rapor.AppendLine($"  Doğrama etiketi: {de.Kaynak} blok '{de.Blok}' katman '{de.Katman}' kod '{de.KodEtiketi}' en '{de.EnEtiketi}' boy '{de.BoyEtiketi}'");
        rapor.AppendLine($"Kotlar: {yorum.Kotlar.Strateji} blok '{yorum.Kotlar.Blok}' etiket '{yorum.Kotlar.Etiket}' — {yorum.Kotlar.Gerekce}");
        rapor.AppendLine($"Yoksay: {yorum.Yoksay.Katmanlar.Count} katman, {yorum.Yoksay.Bloklar.Count} blok");
        foreach (var n in yorum.Notlar) rapor.AppendLine($"  NOT ({n.Tur}): {n.Metin}");
        rapor.AppendLine($"Yerel denetim: {(d.Gecerli ? "GEÇERLİ" : "HATALI")} — {d.Hatalar.Count} hata, {d.Uyarilar.Count} uyarı");
        foreach (var h in d.Hatalar) rapor.AppendLine($"  HATA: {h}");
        foreach (var u in d.Uyarilar) rapor.AppendLine($"  UYARI: {u}");
        Console.Write(rapor.ToString()[(rapor.ToString().IndexOf("Birim: ", StringComparison.Ordinal))..]);
        return d.Gecerli ? 0 : 4;
    }
}
