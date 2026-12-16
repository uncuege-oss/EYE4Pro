using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using OpenAI.Responses;

// OpenAI Responses API paketi 2.15.0'da [Experimental] işaretli; yalnız bu araçta kullanılıyor.
#pragma warning disable OPENAI001

/// <summary>
/// M50 akıllı içe aktarma: YORUM çağrısı. Claude (Anthropic) ya da ChatGPT (OpenAI) ile.
/// <code>
/// --yorum &lt;dwg|dxf|ozet.json&gt;                     ücretsiz: isteği hazırlar, boyutu ve iki sağlayıcı için tahmini tutarı yazar
/// --yorum &lt;...&gt; --say                             ücretsiz API: gerçek giriş token sayısı (yalnız Claude)
/// --yorum &lt;...&gt; --gonder [--effort medium]        ÜCRETLİ: tek çağrı; özetten sonra sağlayıcı sorulur
///         [--saglayici claude|chatgpt] [--model ad]  soruyu atlar / modeli değiştirir
/// --yorum &lt;...&gt; --yorum-dosyasi x.yorum.json      ücretsiz: kayıtlı yorumu özete göre yeniden denetler
/// </code>
/// Kimlik: ANTHROPIC_API_KEY (ya da `ant auth login` profili) ve OPENAI_API_KEY. Anahtar bu süreçte yoksa
/// Windows kullanıcı ortamından okunur; böylece anahtarı yeni tanımlayan kullanıcı uygulamayı yeniden başlatmak zorunda kalmaz.
/// </summary>
internal static class CizimYorumuKomutu
{
    /// Liste fiyatları USD / milyon token. Claude: 2026-11-03 SDK belgesi. ChatGPT: developers.openai.com fiyat sayfası
    /// (2026-12-16, gpt-6.2-sol standart hız; kullanıcı kararı: sol + medium + standart hız).
    private sealed record Saglayici(string Kod, string Ad, string VarsayilanModel, double GirisFiyati, double CikisFiyati, string AnahtarDegiskeni);

    private static readonly Saglayici Claude = new("claude", "Claude (Anthropic)", "claude-opus-5-5", 4.0, 20.0, "ANTHROPIC_API_KEY");
    private static readonly Saglayici ChatGpt = new("chatgpt", "ChatGPT (OpenAI)", "gpt-6.2-sol", 2.0, 10.0, "OPENAI_API_KEY");
    private static readonly Saglayici[] Saglayicilar = [Claude, ChatGpt];
    private const int VarsayilanMaksCikis = 32000;

    /// Çağrının sağlayıcıdan bağımsız sonucu.
    private sealed record CagriSonucu(string Metin, bool Tamam, string Durma, string Model, long Giris, long Cikis, string Ayrinti, bool Reddedildi);

    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var degerliBayraklar = new[] { "--effort", "--yorum-dosyasi", "--cikti-klasoru", "--maks-cikis", "--saglayici", "--model" };
        int MaksCikis = int.TryParse(Deger("--maks-cikis"), out var mc) && mc > 0 ? mc : VarsayilanMaksCikis;
        var yol = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) &&
            !degerliBayraklar.Any(b => Array.IndexOf(args, a) > 0 && args[Array.IndexOf(args, a) - 1] == b));
        if (yol is null)
        {
            Console.Error.WriteLine("Kullanım: --yorum <dosya.dwg|dxf|ozet.json> [--say | --gonder [--saglayici claude|chatgpt] [--model ad] [--effort low|medium|high|xhigh|max] [--maks-cikis N] | --yorum-dosyasi x.json] [--cikti-klasoru klasör]");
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
            Console.WriteLine($"Tahmini giriş ≈{tahminiGiris / 1000:F0} bin token (karakter/1,5; Claude ölçümü, ChatGPT için kaba). Çıkış üst sınırı {MaksCikis:N0} token.");
            foreach (var s in Saglayicilar)
                Console.WriteLine($"  {s.Ad,-20} {s.VarsayilanModel,-16} giriş ≈${tahminiGiris * s.GirisFiyati / 1e6:F2}, çıkış en fazla ${MaksCikis * s.CikisFiyati / 1e6:F2}");

            if (Deger("--yorum-dosyasi") is { } kayitli)
                return Denetle(CizimYorumuSozlesmesi.Oku(await File.ReadAllTextAsync(kayitli)), ozetJson);

            bool say = args.Contains("--say"), gonder = args.Contains("--gonder");
            if (!say && !gonder)
            {
                Console.WriteLine("API'ye bir şey gönderilmedi. Gerçek token sayısı için --say (ücretsiz), çağrı için --gonder (ücretli).");
                return 0;
            }

            var saglayici = SaglayiciSec(Deger("--saglayici"));
            if (saglayici is null) return 64;
            string model = Deger("--model") ?? saglayici.VarsayilanModel;
            string effort = Deger("--effort") ?? "medium";

            if (say)
            {
                if (saglayici == Claude)
                {
                    var sayim = await ClaudeIstemcisi().Beta.Messages.CountTokens(new MessageCountTokensParams
                    {
                        Model = model,
                        System = new List<BetaTextBlockParam> { new() { Text = CizimYorumuSozlesmesi.Talimat } },
                        Messages = [new BetaUserMessageParam { Content = mesaj }],
                        OutputConfig = new BetaOutputConfig { Format = new BetaJsonOutputFormat { Schema = Sema() } },
                    });
                    Console.WriteLine($"Gerçek giriş: {sayim.InputTokens:N0} token → ${sayim.InputTokens * saglayici.GirisFiyati / 1e6:F3} (kaba tahmin {tahminiGiris:N0} idi)");
                }
                else Console.WriteLine("ChatGPT için ücretsiz token sayımı bu araçta yok; yukarıdaki kaba tahmin geçerli.");
                if (!gonder) return 0;
            }

            Console.WriteLine($"Gönderiliyor: {saglayici.Ad}, {model}, effort {effort}…");
            var sure = Stopwatch.StartNew();
            var sonuc = saglayici == Claude
                ? await ClaudeCagirAsync(model, effort, MaksCikis, mesaj, sure)
                : await ChatGptCagirAsync(model, effort, MaksCikis, mesaj, sure);
            sure.Stop();

            double tutar = (sonuc.Giris * saglayici.GirisFiyati + sonuc.Cikis * saglayici.CikisFiyati) / 1e6;
            string ek = saglayici == Claude ? "" : "-" + saglayici.Kod;
            string yorumYolu = Path.Combine(klasor, ad + ".yorum" + ek + ".json");
            string raporYolu = Path.Combine(klasor, ad + ".yorum" + ek + "-rapor.txt");
            var rapor = new StringBuilder()
                .AppendLine($"Tarih: {DateTimeOffset.Now:O}")
                .AppendLine($"Sözleşme sürümü: {CizimYorumuSozlesmesi.Surum}")
                .AppendLine($"Sağlayıcı: {saglayici.Ad}  model: {sonuc.Model}  effort: {effort}  durma: {sonuc.Durma}")
                .AppendLine($"Süre: {sure.Elapsed.TotalSeconds:F1} sn {sonuc.Ayrinti}")
                .AppendLine($"Giriş: {sonuc.Giris:N0} token  Çıkış: {sonuc.Cikis:N0} token (düşünme dahil)")
                .AppendLine($"Tutar: ${tutar:F3} (liste fiyatı: giriş ${saglayici.GirisFiyati}/M, çıkış ${saglayici.CikisFiyati}/M)");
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

    // ── Sağlayıcı seçimi ───────────────────────────────────────────────────────

    private static string? Anahtar(string degisken) =>
        Environment.GetEnvironmentVariable(degisken) is { Length: > 0 } s ? s
        : OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(degisken, EnvironmentVariableTarget.User) is { Length: > 0 } u ? u
        : null;

    /// Bayrak verilmişse onu kullanır; yoksa sağlayıcıları anahtar durumlarıyla listeler ve kullanıcıya sorar.
    private static Saglayici? SaglayiciSec(string? bayrak)
    {
        if (bayrak is not null)
        {
            var s = Saglayicilar.FirstOrDefault(x => x.Kod.Equals(bayrak, StringComparison.OrdinalIgnoreCase));
            if (s is null) Console.Error.WriteLine($"Bilinmeyen sağlayıcı '{bayrak}'. Seçenekler: {string.Join(", ", Saglayicilar.Select(x => x.Kod))}.");
            else if (s == ChatGpt && Anahtar(s.AnahtarDegiskeni) is null) { Console.Error.WriteLine($"{s.AnahtarDegiskeni} tanımlı değil."); return null; }
            return s;
        }

        Console.WriteLine();
        Console.WriteLine("Yorumu hangi yapay zekâ yapsın?");
        for (int i = 0; i < Saglayicilar.Length; i++)
        {
            var s = Saglayicilar[i];
            string durum = Anahtar(s.AnahtarDegiskeni) is not null ? "anahtar hazır"
                : s == Claude ? $"{s.AnahtarDegiskeni} yok (ant profili varsa çalışır)" : $"{s.AnahtarDegiskeni} yok";
            Console.WriteLine($"  [{i + 1}] {s.Ad,-20} {s.VarsayilanModel,-16} {durum}");
        }
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Etkileşimsiz çalıştırma: sağlayıcıyı --saglayici claude|chatgpt ile verin.");
            return null;
        }
        while (true)
        {
            Console.Write($"Seçiminiz (1-{Saglayicilar.Length}, boş = vazgeç): ");
            string? cevap = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(cevap)) { Console.WriteLine("Vazgeçildi; API'ye bir şey gönderilmedi."); return null; }
            var s = int.TryParse(cevap, out int n) && n >= 1 && n <= Saglayicilar.Length ? Saglayicilar[n - 1]
                : Saglayicilar.FirstOrDefault(x => x.Kod.Equals(cevap, StringComparison.OrdinalIgnoreCase));
            if (s is null) continue;
            if (s == ChatGpt && Anahtar(s.AnahtarDegiskeni) is null)
            {
                Console.WriteLine($"{s.AnahtarDegiskeni} tanımlı değil; başka bir seçim yapın.");
                continue;
            }
            return s;
        }
    }

    private static Dictionary<string, JsonElement> Sema() =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(CizimYorumuSozlesmesi.Sema)!;

    private static AnthropicClient ClaudeIstemcisi() =>
        Anahtar(Claude.AnahtarDegiskeni) is { } k ? new AnthropicClient { ApiKey = k } : new AnthropicClient();

    // ── Claude ─────────────────────────────────────────────────────────────────

    private static async Task<CagriSonucu> ClaudeCagirAsync(string model, string effort, int maksCikis, string mesaj, Stopwatch sure)
    {
        var parametre = new MessageCreateParams
        {
            Model = model,
            MaxTokens = maksCikis,
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            System = new List<BetaTextBlockParam> { new() { Text = CizimYorumuSozlesmesi.Talimat } },
            Messages = [new BetaUserMessageParam { Content = mesaj }],
            OutputConfig = new BetaOutputConfig
            {
                Effort = effort switch
                {
                    "low" => Effort.Low, "high" => Effort.High, "xhigh" => Effort.Xhigh, "max" => Effort.Max, _ => Effort.Medium
                },
                Format = new BetaJsonOutputFormat { Schema = Sema() },
            },
        };
        var metin = new StringBuilder();
        long giris = 0, cikis = 0, onbellekOku = 0, onbellekYaz = 0;
        string? durma = null, gercekModel = null;
        TimeSpan? ilkToken = null;
        await foreach (var olay in ClaudeIstemcisi().Beta.Messages.CreateStreaming(parametre))
        {
            if (olay.TryPickStart(out var bas))
            {
                gercekModel = bas.Message.Model;
                giris = bas.Message.Usage.InputTokens;
                onbellekOku = bas.Message.Usage.CacheReadInputTokens ?? 0;
                onbellekYaz = bas.Message.Usage.CacheCreationInputTokens ?? 0;
            }
            else if (olay.TryPickContentBlockDelta(out var parca) && parca.Delta.TryPickText(out var t))
            {
                ilkToken ??= sure.Elapsed;
                metin.Append(t.Text);
            }
            else if (olay.TryPickDelta(out var son))
            {
                // ApiEnum.ToString() JSON biçiminde döner ("\"end_turn\""); tırnaklar atılır.
                durma = son.Delta.StopReason?.ToString()?.Trim('"');
                cikis = son.Usage.OutputTokens;
                if (son.Usage.InputTokens is long g && g > 0) giris = g;
            }
        }
        return new CagriSonucu(metin.ToString(), durma == "end_turn", durma ?? "?", gercekModel ?? model, giris, cikis,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; önbellekten okunan {onbellekOku:N0}, yazılan {onbellekYaz:N0} token)",
            durma == "refusal");
    }

    // ── ChatGPT ────────────────────────────────────────────────────────────────

    private static async Task<CagriSonucu> ChatGptCagirAsync(string model, string effort, int maksCikis, string mesaj, Stopwatch sure)
    {
        var istemci = new ResponsesClient(Anahtar(ChatGpt.AnahtarDegiskeni)!);
        var secenek = new CreateResponseOptions
        {
            Model = model,
            MaxOutputTokenCount = maksCikis,
            StoredOutputEnabled = false,
            ReasoningOptions = new ResponseReasoningOptions
            {
                ReasoningEffortLevel = effort switch
                {
                    "low" => ResponseReasoningEffortLevel.Low, "high" => ResponseReasoningEffortLevel.High,
                    "xhigh" => ResponseReasoningEffortLevel.ExtraHigh, "max" => ResponseReasoningEffortLevel.Max,
                    _ => ResponseReasoningEffortLevel.Medium
                },
            },
            TextOptions = new ResponseTextOptions
            {
                TextFormat = ResponseTextFormat.CreateJsonSchemaFormat("cizim_yorumu", BinaryData.FromString(CizimYorumuSozlesmesi.Sema),
                    jsonSchemaFormatDescription: null, jsonSchemaIsStrict: true),
            },
            StreamingEnabled = true,
            // Standart hız (kullanıcı kararı 2026-12-16): öncelikli ya da hızlı katman istenmez.
            ServiceTier = ResponseServiceTier.Default,
        };
        secenek.InputItems.Add(ResponseItem.CreateSystemMessageItem(CizimYorumuSozlesmesi.Talimat));
        secenek.InputItems.Add(ResponseItem.CreateUserMessageItem(mesaj));

        var metin = new StringBuilder();
        ResponseResult? son = null;
        TimeSpan? ilkToken = null;
        bool ret = false;
        await foreach (var g in await istemci.CreateResponseStreamingAsync(secenek))
        {
            switch (g)
            {
                case StreamingResponseOutputTextDeltaUpdate d:
                    ilkToken ??= sure.Elapsed;
                    metin.Append(d.Delta);
                    break;
                case StreamingResponseRefusalDeltaUpdate:
                    ret = true;
                    break;
                case StreamingResponseCompletedUpdate c: son = c.Response; break;
                case StreamingResponseIncompleteUpdate i: son = i.Response; break;
                case StreamingResponseFailedUpdate f: son = f.Response; break;
            }
        }
        string durma = son?.Status switch
        {
            ResponseStatus.Completed => ret ? "refusal" : "completed",
            ResponseStatus.Incomplete => "incomplete: " + son.IncompleteStatusDetails?.Reason,
            ResponseStatus.Failed => "failed: " + son.Error?.Message,
            { } s => s.ToString(),
            null => "akış bitmedi",
        };
        int dusunme = son?.Usage?.OutputTokenDetails?.ReasoningTokenCount ?? 0;
        int onbellek = son?.Usage?.InputTokenDetails?.CachedTokenCount ?? 0;
        return new CagriSonucu(metin.ToString(), durma == "completed", durma, son?.Model ?? model,
            son?.Usage?.InputTokenCount ?? 0, son?.Usage?.OutputTokenCount ?? 0,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; düşünme {dusunme:N0}, önbellekten {onbellek:N0} token)", ret);
    }

    // ── Ortak ──────────────────────────────────────────────────────────────────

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
