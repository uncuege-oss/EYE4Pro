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

/// Seçim listesinde gösterilecek sağlayıcı tanımı ve anahtar durumu.
public sealed record SaglayiciTanimi(string Kod, string Ad, string VarsayilanModel, double GirisFiyati, double CikisFiyati, string AnahtarDegiskeni);

/// <summary>
/// Sağlayıcı kataloğu. Liste fiyatları USD / milyon token. Claude: 2026-11-03 SDK belgesi.
/// ChatGPT: developers.openai.com fiyat sayfası (2026-12-16, gpt-6.2-sol standart hız; kullanıcı kararı: sol + medium + standart hız).
/// </summary>
public static class YapayZekaSaglayicilari
{
    public static readonly SaglayiciTanimi Claude = new("claude", "Claude (Anthropic)", "claude-opus-5-5", 4.0, 20.0, "ANTHROPIC_API_KEY");
    public static readonly SaglayiciTanimi ChatGpt = new("chatgpt", "ChatGPT (OpenAI)", "gpt-6.2-sol", 2.0, 10.0, "OPENAI_API_KEY");
    public static readonly SaglayiciTanimi[] Tum = [Claude, ChatGpt];

    public static SaglayiciTanimi? Bul(string? kod) => Tum.FirstOrDefault(t => t.Kod.Equals(kod, StringComparison.OrdinalIgnoreCase));

    /// Anahtar bulunamazsa null. Claude için anahtar yoksa `ant auth login` profili denenebilir (<paramref name="profilDene"/>).
    public static IYapayZekaSaglayicisi? Olustur(SaglayiciTanimi t, YapayZekaAyarlari ayar, string? model = null, bool profilDene = false)
    {
        var (anahtar, _) = ayar.AnahtarBul(t.AnahtarDegiskeni);
        if (anahtar is null && !(profilDene && t == Claude)) return null;
        return t == Claude ? new ClaudeSaglayicisi(t, model ?? t.VarsayilanModel, anahtar) : new ChatGptSaglayicisi(t, model ?? t.VarsayilanModel, anahtar!);
    }
}

public abstract class SaglayiciTemeli(SaglayiciTanimi tanim, string model) : IYapayZekaSaglayicisi
{
    public SaglayiciTanimi Tanim { get; } = tanim;
    public string Kod => Tanim.Kod;
    public string Ad => Tanim.Ad;
    public string Model { get; } = model;
    public double GirisFiyati => Tanim.GirisFiyati;
    public double CikisFiyati => Tanim.CikisFiyati;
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
        var parametre = new MessageCreateParams
        {
            Model = Model,
            MaxTokens = istek.MaksCikis,
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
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
