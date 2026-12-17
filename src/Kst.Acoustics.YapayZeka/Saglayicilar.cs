using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;
using OpenAI.Responses;

// OpenAI Responses API paketi 2.15.0'da [Experimental] işaretli.
#pragma warning disable OPENAI001

namespace Kst.Acoustics.YapayZeka;

/// Bir sağlayıcının seçilebilir modeli: liste fiyatı (USD / milyon token), desteklenen effort düzeyleri ve varsayılanı.
public sealed record ModelTanimi(string Kod, string Ad, double GirisFiyati, double CikisFiyati, string[] Effortlar, string VarsayilanEffort, string Not = "")
{
    public string Etiket => $"{Ad} · ${F(GirisFiyati)} / ${F(CikisFiyati)}" + (Not.Length > 0 ? $" · {Not}" : "");
    private static string F(double x) => x.ToString(x % 1 == 0 ? "0" : "0.00", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
}

/// Seçim listesinde gösterilecek sağlayıcı tanımı. Fiyatlar varsayılan modelindir; seçilen modelin fiyatı <see cref="Modeller"/>'den gelir.
public sealed record SaglayiciTanimi(string Kod, string Ad, string VarsayilanModel, double GirisFiyati, double CikisFiyati, string AnahtarDegiskeni)
{
    public IReadOnlyList<ModelTanimi> Modeller { get; init; } = [];
    public ModelTanimi? ModelBul(string? kod) => Modeller.FirstOrDefault(m => m.Kod.Equals(kod, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Sağlayıcı ve model kataloğu. Liste fiyatları USD / milyon token, standart katman.
/// Claude: Claude API belgesi (model tablosu 2026-11-03). ChatGPT: developers.openai.com modeller ve fiyat sayfası (2026-12-17;
/// 272 bin giriş token'ının üstünde uzun bağlam fiyatı uygulanır, bizim isteklerimiz altında kalır). Gemini: aistudio.google.com
/// modeller, düşünme ve fiyat sayfaları (2026-12-17). Varsayılan modeller kullanıcı kararıdır: claude-opus-5-5,
/// gpt-6.2-sol (2026-12-16), gemini-4-carbon (2026-12-17); hepsinde effort medium.
/// </summary>
public static class YapayZekaSaglayicilari
{
    private static readonly string[] DusukMaks = ["low", "medium", "high", "xhigh", "max"];

    public static readonly SaglayiciTanimi Claude = new("claude", "Claude (Anthropic)", "claude-opus-5-5", 4.0, 20.0, "ANTHROPIC_API_KEY")
    {
        Modeller =
        [
            new("claude-opus-5-5", "Claude Opus 5.5", 4.0, 20.0, DusukMaks, "medium"),
            new("claude-sonnet-5-5", "Claude Sonnet 5.5", 2.0, 10.0, DusukMaks, "high"),
            new("claude-haiku-5-5", "Claude Haiku 5.5", 0.10, 0.50, DusukMaks, "medium", "100 bin token üstünde $0,50 / $2,50"),
            new("claude-fable-5-2", "Claude Fable 5.2", 8.0, 40.0, DusukMaks, "high", "en yetenekli, uzun sürebilir"),
        ],
    };

    public static readonly SaglayiciTanimi ChatGpt = new("chatgpt", "ChatGPT (OpenAI)", "gpt-6.2-sol", 2.0, 10.0, "OPENAI_API_KEY")
    {
        Modeller =
        [
            new("gpt-6.3-astra", "GPT-6.3 Astra", 8.0, 40.0, DusukMaks, "medium"),
            new("gpt-6.2-sol", "GPT-6.2 Sol", 2.0, 10.0, DusukMaks, "medium"),
            new("gpt-6.1-terra", "GPT-6.1 Terra", 1.0, 5.0, DusukMaks, "medium"),
            new("gpt-6-luna", "GPT-6 Luna", 0.10, 0.50, DusukMaks, "medium"),
        ],
    };

    public static readonly SaglayiciTanimi Gemini = new("gemini", "Gemini (Google)", "gemini-4-carbon", 4.0, 20.0, "GEMINI_API_KEY")
    {
        Modeller =
        [
            new("gemini-4-carbon", "Gemini 4 Carbon", 4.0, 20.0, ["low", "medium", "high"], "medium"),
            new("gemini-4-neon", "Gemini 4 Neon", 3.0, 15.0, ["low", "medium", "high", "xhigh"], "high"),
            new("gemini-4-hydrogen", "Gemini 4 Hydrogen", 1.5, 7.5, ["low", "medium", "high", "xhigh"], "high"),
            new("gemini-3.8-flash", "Gemini 3.8 Flash", 0.75, 3.75, ["low", "medium", "high"], "medium", "1 Ocak 2027'den itibaren $1,50 / $7,50"),
            new("gemini-3.5-flash-lite", "Gemini 3.5 Flash-Lite", 0.30, 2.50, ["minimal", "low", "medium", "high"], "minimal"),
        ],
    };

    public static readonly SaglayiciTanimi[] Tum = [Claude, ChatGpt, Gemini];

    public static SaglayiciTanimi? Bul(string? kod) => Tum.FirstOrDefault(t => t.Kod.Equals(kod, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Anahtar bulunamazsa null. Model verilmezse ayardaki seçim (yoksa varsayılan). Claude için anahtar yoksa
    /// `ant auth login` profili denenebilir (<paramref name="profilDene"/>).
    /// </summary>
    public static IYapayZekaSaglayicisi? Olustur(SaglayiciTanimi t, YapayZekaAyarlari ayar, string? model = null, bool profilDene = false)
    {
        var (anahtar, _) = ayar.AnahtarBul(t.AnahtarDegiskeni);
        if (anahtar is null && !(profilDene && t == Claude)) return null;
        model ??= ayar.ModelSec(t);
        if (t == Claude) return new ClaudeSaglayicisi(t, model, anahtar);
        return t == Gemini ? new GeminiSaglayicisi(t, model, anahtar!) : new ChatGptSaglayicisi(t, model, anahtar!);
    }
}

public abstract class SaglayiciTemeli(SaglayiciTanimi tanim, string model) : IYapayZekaSaglayicisi
{
    public SaglayiciTanimi Tanim { get; } = tanim;
    public string Kod => Tanim.Kod;
    public string Ad => Tanim.Ad;
    public string Model { get; } = model;
    /// Seçilen modelin fiyatı; katalogda olmayan model (komut satırında --model) sağlayıcının varsayılan fiyatıyla tahmin edilir.
    public double GirisFiyati => Tanim.ModelBul(Model)?.GirisFiyati ?? Tanim.GirisFiyati;
    public double CikisFiyati => Tanim.ModelBul(Model)?.CikisFiyati ?? Tanim.CikisFiyati;
    public abstract Task<YapayZekaCevabi> CagirAsync(YapayZekaIstegi istek, CancellationToken iptal = default);

    protected static Dictionary<string, JsonElement> Sema(string sema) => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(sema)!;
}

/// Claude: beta Messages, katı JSON çıktı biçimi, sunucu tarafı yedek model, akış.
public sealed class ClaudeSaglayicisi(SaglayiciTanimi tanim, string model, string? anahtar) : SaglayiciTemeli(tanim, model)
{
    private AnthropicClient Istemci() => anahtar is not null ? new AnthropicClient { ApiKey = anahtar } : new AnthropicClient();

    private static BetaUserMessageParam Mesaj(string mesaj, IReadOnlyList<YapayZekaGorseli> gorseller)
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

    /// Ücretsiz token sayımı.
    public async Task<long> SayAsync(YapayZekaIstegi istek, CancellationToken iptal = default)
    {
        var sayim = await Istemci().Beta.Messages.CountTokens(new MessageCountTokensParams
        {
            Model = Model,
            System = new List<BetaTextBlockParam> { new() { Text = istek.Talimat } },
            Messages = [Mesaj(istek.Mesaj, istek.Gorseller)],
            OutputConfig = new BetaOutputConfig { Format = new BetaJsonOutputFormat { Schema = Sema(istek.Sema) } },
        }, iptal);
        return sayim.InputTokens;
    }

    public override async Task<YapayZekaCevabi> CagirAsync(YapayZekaIstegi istek, CancellationToken iptal = default)
    {
        var sure = Stopwatch.StartNew();
        // Sunucu tarafı yedek model (ret durumunda): Opus 5.5, Sonnet 5.5, Fable 5.2 destekler; Haiku 5.5 desteklemez.
        bool yedek = !Model.StartsWith("claude-haiku", StringComparison.OrdinalIgnoreCase);
        var parametre = new MessageCreateParams
        {
            Model = Model,
            MaxTokens = istek.MaksCikis,
            Betas = yedek ? ["server-side-fallback-2026-07-01"] : null,
            Fallbacks = yedek ? new Default() : null,
            System = new List<BetaTextBlockParam> { new() { Text = istek.Talimat } },
            Messages = [Mesaj(istek.Mesaj, istek.Gorseller)],
            OutputConfig = new BetaOutputConfig
            {
                Effort = istek.Effort switch
                {
                    "low" => Effort.Low, "high" => Effort.High, "xhigh" => Effort.Xhigh, "max" => Effort.Max, _ => Effort.Medium
                },
                Format = new BetaJsonOutputFormat { Schema = Sema(istek.Sema) },
            },
        };
        var metin = new StringBuilder();
        long giris = 0, cikis = 0, onbellekOku = 0, onbellekYaz = 0;
        string? durma = null, gercekModel = null;
        TimeSpan? ilkToken = null;
        await foreach (var olay in Istemci().Beta.Messages.CreateStreaming(parametre, iptal))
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
        return new YapayZekaCevabi(metin.ToString(), durma == "end_turn", durma ?? "?", gercekModel ?? Model, giris, cikis, sure.Elapsed,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; önbellekten okunan {onbellekOku:N0}, yazılan {onbellekYaz:N0} token)", durma == "refusal");
    }
}

/// ChatGPT: Responses API, katı JSON şeması, standart hız, akış, saklama kapalı.
public sealed class ChatGptSaglayicisi(SaglayiciTanimi tanim, string model, string anahtar) : SaglayiciTemeli(tanim, model)
{
    public override async Task<YapayZekaCevabi> CagirAsync(YapayZekaIstegi istek, CancellationToken iptal = default)
    {
        var sure = Stopwatch.StartNew();
        var istemci = new ResponsesClient(anahtar);
        var secenek = new CreateResponseOptions
        {
            Model = Model,
            MaxOutputTokenCount = istek.MaksCikis,
            StoredOutputEnabled = false,
            ReasoningOptions = new ResponseReasoningOptions
            {
                ReasoningEffortLevel = istek.Effort switch
                {
                    "low" => ResponseReasoningEffortLevel.Low, "high" => ResponseReasoningEffortLevel.High,
                    "xhigh" => ResponseReasoningEffortLevel.ExtraHigh, "max" => ResponseReasoningEffortLevel.Max,
                    _ => ResponseReasoningEffortLevel.Medium
                },
            },
            TextOptions = new ResponseTextOptions
            {
                TextFormat = ResponseTextFormat.CreateJsonSchemaFormat(istek.SemaAdi, BinaryData.FromString(istek.Sema),
                    jsonSchemaFormatDescription: null, jsonSchemaIsStrict: true),
            },
            StreamingEnabled = true,
            // Standart hız (kullanıcı kararı 2026-12-16): öncelikli ya da hızlı katman istenmez.
            ServiceTier = ResponseServiceTier.Default,
        };
        secenek.InputItems.Add(ResponseItem.CreateSystemMessageItem(istek.Talimat));
        if (istek.Gorseller.Count == 0) secenek.InputItems.Add(ResponseItem.CreateUserMessageItem(istek.Mesaj));
        else
        {
            var parcalar = new List<ResponseContentPart>();
            foreach (var g in istek.Gorseller)
            {
                parcalar.Add(ResponseContentPart.CreateInputTextPart(g.Baslik));
                parcalar.Add(ResponseContentPart.CreateInputImagePart(BinaryData.FromBytes(g.Png, "image/png"), ResponseImageDetailLevel.High));
            }
            parcalar.Add(ResponseContentPart.CreateInputTextPart(istek.Mesaj));
            secenek.InputItems.Add(ResponseItem.CreateUserMessageItem(parcalar));
        }

        var metin = new StringBuilder();
        ResponseResult? son = null;
        TimeSpan? ilkToken = null;
        bool ret = false;
        await foreach (var g in await istemci.CreateResponseStreamingAsync(secenek, iptal))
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
        return new YapayZekaCevabi(metin.ToString(), durma == "completed", durma, son?.Model ?? Model,
            son?.Usage?.InputTokenCount ?? 0, son?.Usage?.OutputTokenCount ?? 0, sure.Elapsed,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; düşünme {dusunme:N0}, önbellekten {onbellek:N0} token)", ret);
    }
}

/// <summary>
/// Gemini (Google): Google.GenAI, generateContent akışı, katı JSON şeması (ResponseJsonSchema), düşünme düzeyi.
/// Kullanıcı kararı (2026-12-17): gemini-4-carbon, düşünme düzeyi medium. Düşünme token'ları çıkış olarak ücretlendirilir;
/// UsageMetadata.CandidatesTokenCount düşünmeyi içermez, bu yüzden çıkışa ThoughtsTokenCount eklenir.
/// </summary>
public sealed class GeminiSaglayicisi(SaglayiciTanimi tanim, string model, string anahtar) : SaglayiciTemeli(tanim, model)
{
    public override async Task<YapayZekaCevabi> CagirAsync(YapayZekaIstegi istek, CancellationToken iptal = default)
    {
        var sure = Stopwatch.StartNew();
        // Büyük özet + görüntüler + düşünme uzun sürebilir: istek zaman aşımı 15 dk.
        var istemci = new Google.GenAI.Client(apiKey: anahtar, httpOptions: new Google.GenAI.Types.HttpOptions { Timeout = 15 * 60 * 1000 });
        var (icerik, ayar) = IstekKur(istek, Model);
        return await CagirAsync(istemci, icerik, ayar, sure, iptal);
    }

    /// İstek gövdesi (içerik + ayar); ağa çıkmadan test edilebilsin diye ayrı.
    public static (List<Google.GenAI.Types.Content> Icerik, Google.GenAI.Types.GenerateContentConfig Ayar) IstekKur(YapayZekaIstegi istek, string model = "gemini-4-carbon")
    {
        bool xhighVar = YapayZekaSaglayicilari.Gemini.ModelBul(model)?.Effortlar.Contains("xhigh") == true;
        var parcalar = new List<Google.GenAI.Types.Part>();
        foreach (var g in istek.Gorseller)
        {
            parcalar.Add(new Google.GenAI.Types.Part { Text = g.Baslik });
            parcalar.Add(new Google.GenAI.Types.Part { InlineData = new Google.GenAI.Types.Blob { MimeType = "image/png", Data = g.Png } });
        }
        parcalar.Add(new Google.GenAI.Types.Part { Text = istek.Mesaj });
        var icerik = new List<Google.GenAI.Types.Content> { new() { Role = "user", Parts = parcalar } };
        var ayar = new Google.GenAI.Types.GenerateContentConfig
        {
            SystemInstruction = new Google.GenAI.Types.Content { Parts = [new Google.GenAI.Types.Part { Text = istek.Talimat }] },
            MaxOutputTokens = istek.MaksCikis,
            ResponseMimeType = "application/json",
            ResponseJsonSchema = JsonSerializer.Deserialize<JsonElement>(istek.Sema),
            ThinkingConfig = new Google.GenAI.Types.ThinkingConfig
            {
                // Modelin desteklemediği düzey (ör. Carbon'da xhigh) bir alttakine iner; seçim listesi zaten modele göre süzülür.
                ThinkingLevel = istek.Effort switch
                {
                    "minimal" => Google.GenAI.Types.ThinkingLevel.Minimal, "low" => Google.GenAI.Types.ThinkingLevel.Low,
                    "high" => Google.GenAI.Types.ThinkingLevel.High,
                    "xhigh" or "max" => xhighVar ? Google.GenAI.Types.ThinkingLevel.Xhigh : Google.GenAI.Types.ThinkingLevel.High,
                    _ => Google.GenAI.Types.ThinkingLevel.Medium,
                },
            },
        };
        return (icerik, ayar);
    }

    private async Task<YapayZekaCevabi> CagirAsync(Google.GenAI.Client istemci, List<Google.GenAI.Types.Content> icerik,
        Google.GenAI.Types.GenerateContentConfig ayar, Stopwatch sure, CancellationToken iptal)
    {

        var metin = new StringBuilder();
        TimeSpan? ilkToken = null;
        Google.GenAI.Types.GenerateContentResponseUsageMetadata? kullanim = null;
        Google.GenAI.Types.FinishReason? bitis = null;
        string? gercekModel = null, engel = null;
        await foreach (var p in istemci.Models.GenerateContentStreamAsync(Model, icerik, ayar, iptal))
        {
            gercekModel ??= p.ModelVersion;
            if (p.UsageMetadata is { } u) kullanim = u;
            if (p.PromptFeedback?.BlockReason is { } b) engel = b.ToString();
            var aday = p.Candidates?.FirstOrDefault();
            if (aday?.FinishReason is { } f) bitis = f;
            foreach (var parca in aday?.Content?.Parts ?? [])
            {
                if (parca.Thought == true || parca.Text is null) continue;
                ilkToken ??= sure.Elapsed;
                metin.Append(parca.Text);
            }
        }
        string durma = engel is not null ? "engellendi: " + engel : bitis?.ToString() ?? "akış bitmedi";
        bool tamam = engel is null && Equals(bitis, Google.GenAI.Types.FinishReason.Stop);
        bool ret = engel is not null || new[] { Google.GenAI.Types.FinishReason.Safety, Google.GenAI.Types.FinishReason.ProhibitedContent,
            Google.GenAI.Types.FinishReason.Blocklist, Google.GenAI.Types.FinishReason.Spii, Google.GenAI.Types.FinishReason.Recitation }.Any(x => Equals(bitis, x));
        long giris = kullanim?.PromptTokenCount ?? 0, dusunme = kullanim?.ThoughtsTokenCount ?? 0;
        long cikis = (kullanim?.CandidatesTokenCount ?? 0) + dusunme;
        return new YapayZekaCevabi(metin.ToString(), tamam, durma, gercekModel ?? Model, giris, cikis, sure.Elapsed,
            $"(ilk metin {ilkToken?.TotalSeconds:F1} sn; düşünme {dusunme:N0}, önbellekten {kullanim?.CachedContentTokenCount ?? 0:N0} token)", ret);
    }
}
