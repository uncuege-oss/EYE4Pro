using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// M50 akıllı içe aktarma Faz 2: YORUM çağrısının fizibilitesi.
/// <code>
/// --yorum &lt;dwg|dxf|ozet.json&gt;                     ücretsiz: isteği hazırlar, boyutu ve tahmini tutarı yazar
/// --yorum &lt;...&gt; --say                             ücretsiz API: gerçek giriş token sayısı (kimlik gerekir)
/// --yorum &lt;...&gt; --gonder [--effort medium]        ÜCRETLİ: tek çağrı; yorum + kullanım raporu yazar
/// --yorum &lt;...&gt; --yorum-dosyasi x.yorum.json      ücretsiz: kayıtlı yorumu özete göre yeniden denetler
/// </code>
/// Kimlik: ANTHROPIC_API_KEY ortam değişkeni ya da `ant auth login` profili.
/// </summary>
internal static class CizimYorumuKomutu
{
    private const string Model = "claude-opus-5-5";
    // claude-opus-5-5 liste fiyatı (USD / milyon token), 2026-11-03 tarihli SDK belgesinden.
    private const double GirisFiyati = 4.0, CikisFiyati = 20.0;
    private const int VarsayilanMaksCikis = 32000;

    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var degerliBayraklar = new[] { "--effort", "--yorum-dosyasi", "--cikti-klasoru", "--maks-cikis" };
        int MaksCikis = int.TryParse(Deger("--maks-cikis"), out var mc) && mc > 0 ? mc : VarsayilanMaksCikis;
        var yol = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) &&
            !degerliBayraklar.Any(b => Array.IndexOf(args, a) > 0 && args[Array.IndexOf(args, a) - 1] == b));
        if (yol is null)
        {
            Console.Error.WriteLine("Kullanım: --yorum <dosya.dwg|dxf|ozet.json> [--say | --gonder [--effort low|medium|high|xhigh|max] [--maks-cikis N] | --yorum-dosyasi x.json] [--cikti-klasoru klasör]");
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
            double tahminiGiris = karakter / 1.5; // Faz 2 ölçümü: Yeşilova 147.030 karakter = 96.421 token
            Console.WriteLine($"İstek: talimat {CizimYorumuSozlesmesi.Talimat.Length:N0} + şema {CizimYorumuSozlesmesi.Sema.Length:N0} + özet {ozetJson.Length:N0} karakter");
            Console.WriteLine($"Tahmini giriş ≈{tahminiGiris / 1000:F0} bin token (karakter/1,5; Faz 2 ölçümü) → giriş tutarı ≈${tahminiGiris * GirisFiyati / 1e6:F2}; çıkış {MaksCikis:N0} token üst sınırında en fazla ${MaksCikis * CikisFiyati / 1e6:F2}");

            if (Deger("--yorum-dosyasi") is { } kayitli)
                return Denetle(CizimYorumuSozlesmesi.Oku(await File.ReadAllTextAsync(kayitli)), ozetJson);

            bool say = args.Contains("--say"), gonder = args.Contains("--gonder");
            if (!say && !gonder)
            {
                Console.WriteLine("API'ye bir şey gönderilmedi. Gerçek token sayısı için --say (ücretsiz), çağrı için --gonder (ücretli).");
                return 0;
            }

            AnthropicClient client = new();
            var sistem = new List<BetaTextBlockParam> { new() { Text = CizimYorumuSozlesmesi.Talimat } };
            var sema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(CizimYorumuSozlesmesi.Sema)!;

            if (say)
            {
                var sayim = await client.Beta.Messages.CountTokens(new MessageCountTokensParams
                {
                    Model = Model,
                    System = sistem,
                    Messages = [new BetaUserMessageParam { Content = mesaj }],
                    OutputConfig = new BetaOutputConfig { Format = new BetaJsonOutputFormat { Schema = sema } },
                });
                Console.WriteLine($"Gerçek giriş: {sayim.InputTokens:N0} token → ${sayim.InputTokens * GirisFiyati / 1e6:F3} (kaba tahmin {tahminiGiris:N0} idi)");
                if (!gonder) return 0;
            }

            string effort = Deger("--effort") ?? "medium";
            var parametre = new MessageCreateParams
            {
                Model = Model,
                MaxTokens = MaksCikis,
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
                System = sistem,
                Messages = [new BetaUserMessageParam { Content = mesaj }],
                OutputConfig = new BetaOutputConfig
                {
                    Effort = effort switch
                    {
                        "low" => Effort.Low, "high" => Effort.High, "xhigh" => Effort.Xhigh, "max" => Effort.Max, _ => Effort.Medium
                    },
                    Format = new BetaJsonOutputFormat { Schema = sema },
                },
            };

            Console.WriteLine($"Gönderiliyor: {Model}, effort {effort}…");
            var sure = Stopwatch.StartNew();
            var metin = new StringBuilder();
            long giris = 0, cikis = 0, onbellekOku = 0, onbellekYaz = 0;
            string? durma = null, model = null;
            TimeSpan? ilkToken = null;
            await foreach (var olay in client.Beta.Messages.CreateStreaming(parametre))
            {
                if (olay.TryPickStart(out var bas))
                {
                    model = bas.Message.Model;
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
            sure.Stop();

            double tutar = (giris * GirisFiyati + cikis * CikisFiyati) / 1e6;
            string yorumYolu = Path.Combine(klasor, ad + ".yorum.json");
            string raporYolu = Path.Combine(klasor, ad + ".yorum-rapor.txt");
            var rapor = new StringBuilder()
                .AppendLine($"Tarih: {DateTimeOffset.Now:O}")
                .AppendLine($"Sözleşme sürümü: {CizimYorumuSozlesmesi.Surum}")
                .AppendLine($"Model: {model ?? Model}  effort: {effort}  durma: {durma}")
                .AppendLine($"Süre: {sure.Elapsed.TotalSeconds:F1} sn (ilk metin {ilkToken?.TotalSeconds:F1} sn)")
                .AppendLine($"Giriş: {giris:N0} token (önbellekten okunan {onbellekOku:N0}, yazılan {onbellekYaz:N0})")
                .AppendLine($"Çıkış: {cikis:N0} token (düşünme dahil)")
                .AppendLine($"Tutar: ${tutar:F3} (liste fiyatı: giriş ${GirisFiyati}/M, çıkış ${CikisFiyati}/M)");
            Console.Write(rapor);

            if (durma != "end_turn")
            {
                await File.WriteAllTextAsync(raporYolu, rapor.AppendLine("Ham çıktı:").AppendLine(metin.ToString()).ToString());
                Console.Error.WriteLine(durma == "refusal"
                    ? "Model isteği reddetti; yorum üretilmedi."
                    : $"Çağrı '{durma}' ile bitti; yorum eksik olabilir. Ham çıktı rapora yazıldı.");
                return 3;
            }
            await File.WriteAllTextAsync(yorumYolu, metin.ToString());
            var yorum = CizimYorumuSozlesmesi.Oku(metin.ToString());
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
