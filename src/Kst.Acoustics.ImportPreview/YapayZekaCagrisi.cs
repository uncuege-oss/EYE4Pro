using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using OpenAI.Responses;

// OpenAI Responses API paketi 2.15.0'da [Experimental] işaretli; yalnız bu araçta kullanılıyor.
#pragma warning disable OPENAI001

/// <summary>
/// YORUM ve KONTROL çağrılarının ortak sağlayıcı katmanı: Claude (Anthropic) ya da ChatGPT (OpenAI),
/// yapılandırılmış JSON çıktısı, akış, isteğe bağlı PNG görüntüler.
/// Kimlik: ANTHROPIC_API_KEY (ya da `ant auth login` profili) ve OPENAI_API_KEY; süreçte yoksa Windows kullanıcı ortamından okunur.
/// </summary>
internal static class YapayZekaCagrisi
{
    /// Liste fiyatları USD / milyon token. Claude: 2026-11-03 SDK belgesi. ChatGPT: developers.openai.com fiyat sayfası
    /// (2026-12-16, gpt-6.2-sol standart hız; kullanıcı kararı: sol + medium + standart hız).
    internal sealed record Saglayici(string Kod, string Ad, string VarsayilanModel, double GirisFiyati, double CikisFiyati, string AnahtarDegiskeni);

    internal static readonly Saglayici Claude = new("claude", "Claude (Anthropic)", "claude-opus-5-5", 4.0, 20.0, "ANTHROPIC_API_KEY");
    internal static readonly Saglayici ChatGpt = new("chatgpt", "ChatGPT (OpenAI)", "gpt-6.2-sol", 2.0, 10.0, "OPENAI_API_KEY");
    internal static readonly Saglayici[] Saglayicilar = [Claude, ChatGpt];

    /// Çağrının sağlayıcıdan bağımsız sonucu.
    internal sealed record CagriSonucu(string Metin, bool Tamam, string Durma, string Model, long Giris, long Cikis, string Ayrinti, bool Reddedildi);

    /// Bir görüntü ve hemen önüne konacak kısa başlık (ör. "K3").
    internal sealed record Gorsel(string Baslik, byte[] Png);

    internal static string? Anahtar(string degisken) =>
        Environment.GetEnvironmentVariable(degisken) is { Length: > 0 } s ? s
        : OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(degisken, EnvironmentVariableTarget.User) is { Length: > 0 } u ? u
        : null;

    /// Bayrak verilmişse onu kullanır; yoksa sağlayıcıları anahtar durumlarıyla listeler ve kullanıcıya sorar.
    internal static Saglayici? Sec(string? bayrak, string soru)
    {
        if (bayrak is not null)
        {
            var s = Saglayicilar.FirstOrDefault(x => x.Kod.Equals(bayrak, StringComparison.OrdinalIgnoreCase));
            if (s is null) Console.Error.WriteLine($"Bilinmeyen sağlayıcı '{bayrak}'. Seçenekler: {string.Join(", ", Saglayicilar.Select(x => x.Kod))}.");
            else if (s == ChatGpt && Anahtar(s.AnahtarDegiskeni) is null) { Console.Error.WriteLine($"{s.AnahtarDegiskeni} tanımlı değil."); return null; }
            return s;
        }

        Console.WriteLine();
        Console.WriteLine(soru);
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

    private static Dictionary<string, JsonElement> Sema(string sema) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(sema)!;

    private static AnthropicClient ClaudeIstemcisi() =>
        Anahtar(Claude.AnahtarDegiskeni) is { } k ? new AnthropicClient { ApiKey = k } : new AnthropicClient();

    private static BetaUserMessageParam ClaudeMesaji(string mesaj, IReadOnlyList<Gorsel> gorseller)
    {
        if (gorseller.Count == 0) return new BetaUserMessageParam { Content = mesaj };
        var icerik = new List<BetaContentBlockParam>();
        foreach (var g in gorseller)
        {
            icerik.Add(new BetaTextBlockParam { Text = g.Baslik });
            icerik.Add(new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(g.Png), MediaType = MediaType.ImagePng } });
        }
        icerik.Add(new BetaTextBlockParam { Text = mesaj });
        return new BetaUserMessageParam { Content = icerik };
    }

    /// Yalnız Claude: ücretsiz token sayımı.
    internal static async Task<long> ClaudeSayAsync(string model, string talimat, string sema, string mesaj, IReadOnlyList<Gorsel> gorseller)
    {
        var sayim = await ClaudeIstemcisi().Beta.Messages.CountTokens(new MessageCountTokensParams
        {
            Model = model,
            System = new List<BetaTextBlockParam> { new() { Text = talimat } },
            Messages = [ClaudeMesaji(mesaj, gorseller)],
            OutputConfig = new BetaOutputConfig { Format = new BetaJsonOutputFormat { Schema = Sema(sema) } },
        });
        return sayim.InputTokens;
    }

    internal static Task<CagriSonucu> CagirAsync(Saglayici s, string model, string effort, int maksCikis,
        string talimat, string sema, string semaAdi, string mesaj, IReadOnlyList<Gorsel> gorseller, Stopwatch sure) =>
        s == Claude ? ClaudeCagirAsync(model, effort, maksCikis, talimat, sema, mesaj, gorseller, sure)
                    : ChatGptCagirAsync(model, effort, maksCikis, talimat, sema, semaAdi, mesaj, gorseller, sure);

    private static async Task<CagriSonucu> ClaudeCagirAsync(string model, string effort, int maksCikis, string talimat, string sema,
        string mesaj, IReadOnlyList<Gorsel> gorseller, Stopwatch sure)
    {
        var parametre = new MessageCreateParams
        {
            Model = model,
            MaxTokens = maksCikis,
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            System = new List<BetaTextBlockParam> { new() { Text = talimat } },
            Messages = [ClaudeMesaji(mesaj, gorseller)],
            OutputConfig = new BetaOutputConfig
            {
                Effort = effort switch
                {
                    "low" => Effort.Low, "high" => Effort.High, "xhigh" => Effort.Xhigh, "max" => Effort.Max, _ => Effort.Medium
                },
                Format = new BetaJsonOutputFormat { Schema = Sema(sema) },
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

    private static async Task<CagriSonucu> ChatGptCagirAsync(string model, string effort, int maksCikis, string talimat, string sema,
        string semaAdi, string mesaj, IReadOnlyList<Gorsel> gorseller, Stopwatch sure)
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
                TextFormat = ResponseTextFormat.CreateJsonSchemaFormat(semaAdi, BinaryData.FromString(sema),
                    jsonSchemaFormatDescription: null, jsonSchemaIsStrict: true),
            },
            StreamingEnabled = true,
            // Standart hız (kullanıcı kararı 2026-12-16): öncelikli ya da hızlı katman istenmez.
            ServiceTier = ResponseServiceTier.Default,
        };
        secenek.InputItems.Add(ResponseItem.CreateSystemMessageItem(talimat));
        if (gorseller.Count == 0) secenek.InputItems.Add(ResponseItem.CreateUserMessageItem(mesaj));
        else
        {
            var parcalar = new List<ResponseContentPart>();
            foreach (var g in gorseller)
            {
                parcalar.Add(ResponseContentPart.CreateInputTextPart(g.Baslik));
                parcalar.Add(ResponseContentPart.CreateInputImagePart(BinaryData.FromBytes(g.Png, "image/png"), ResponseImageDetailLevel.High));
            }
            parcalar.Add(ResponseContentPart.CreateInputTextPart(mesaj));
            secenek.InputItems.Add(ResponseItem.CreateUserMessageItem(parcalar));
        }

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
            { } st => st.ToString(),
            null => "akış bitmedi",
        };
        int dusunme = son?.Usage?.OutputTokenDetails?.ReasoningTokenCount ?? 0;
        int onbellek = son?.Usage?.InputTokenDetails?.CachedTokenCount ?? 0;
        return new CagriSonucu(metin.ToString(), durma == "completed", durma, son?.Model ?? model,
            son?.Usage?.InputTokenCount ?? 0, son?.Usage?.OutputTokenCount ?? 0,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; düşünme {dusunme:N0}, önbellekten {onbellek:N0} token)", ret);
    }
}
