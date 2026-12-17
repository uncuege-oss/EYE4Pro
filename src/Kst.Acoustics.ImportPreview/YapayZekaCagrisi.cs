using System.Diagnostics;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;
using Kst.Acoustics.YapayZeka;

/// <summary>
/// Komut satırı araçlarının sağlayıcı katmanı: <c>Kst.Acoustics.YapayZeka</c> üzerine ince sarmalayıcı
/// (sağlayıcı sorusu, anahtar durumu, çağrı sonucu). Anahtar önce ortamdan (süreç, Windows kullanıcı ortamı),
/// yoksa programın şifreli ayarından okunur.
/// </summary>
internal static class YapayZekaCagrisi
{
    internal static readonly YapayZekaAyarlari Ayar = YapayZekaAyarlari.Yukle();
    internal static SaglayiciTanimi Claude => YapayZekaSaglayicilari.Claude;
    internal static SaglayiciTanimi ChatGpt => YapayZekaSaglayicilari.ChatGpt;
    internal static SaglayiciTanimi[] Saglayicilar => YapayZekaSaglayicilari.Tum;

    /// Ekrandan (Yapay Zekâ Ayarları) seçilen model ve effort; komut satırında --model / --effort önceliklidir.
    internal static string ModelSec(SaglayiciTanimi s) => Ayar.ModelSec(s);
    internal static string EffortSec(SaglayiciTanimi s, string model) => Ayar.EffortSec(s, model);
    internal static double Giris(SaglayiciTanimi s, string? model = null) => s.ModelBul(model ?? ModelSec(s))?.GirisFiyati ?? s.GirisFiyati;
    internal static double Cikis(SaglayiciTanimi s, string? model = null) => s.ModelBul(model ?? ModelSec(s))?.CikisFiyati ?? s.CikisFiyati;

    /// Çağrının sağlayıcıdan bağımsız sonucu.
    internal sealed record CagriSonucu(string Metin, bool Tamam, string Durma, string Model, long Giris, long Cikis, string Ayrinti, bool Reddedildi);

    /// Bir görüntü ve hemen önüne konacak kısa başlık (ör. "K3").
    internal sealed record Gorsel(string Baslik, byte[] Png);

    internal static string? Anahtar(string degisken) => Ayar.AnahtarBul(degisken).Anahtar;

    internal static SaglayiciTanimi? Sec(string? bayrak, string soru)
    {
        if (bayrak is not null)
        {
            var s = Saglayicilar.FirstOrDefault(x => x.Kod.Equals(bayrak, StringComparison.OrdinalIgnoreCase));
            if (s is null) Console.Error.WriteLine($"Bilinmeyen sağlayıcı '{bayrak}'. Seçenekler: {string.Join(", ", Saglayicilar.Select(x => x.Kod))}.");
            else if (s != Claude && Anahtar(s.AnahtarDegiskeni) is null) { Console.Error.WriteLine($"{s.AnahtarDegiskeni} tanımlı değil."); return null; }
            return s;
        }

        Console.WriteLine();
        Console.WriteLine(soru);
        for (int i = 0; i < Saglayicilar.Length; i++)
        {
            var s = Saglayicilar[i];
            string durum = Anahtar(s.AnahtarDegiskeni) is not null ? "anahtar hazır"
                : s == Claude ? $"{s.AnahtarDegiskeni} yok (ant profili varsa çalışır)" : $"{s.AnahtarDegiskeni} yok";
            Console.WriteLine($"  [{i + 1}] {s.Ad,-20} {ModelSec(s),-18} {durum}");
        }
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Etkileşimsiz çalıştırma: sağlayıcıyı --saglayici claude|chatgpt|gemini ile verin.");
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
            if (s != Claude && Anahtar(s.AnahtarDegiskeni) is null)
            {
                Console.WriteLine($"{s.AnahtarDegiskeni} tanımlı değil; başka bir seçim yapın.");
                continue;
            }
            return s;
        }
    }

    private static IYapayZekaSaglayicisi Olustur(SaglayiciTanimi s, string model) =>
        YapayZekaSaglayicilari.Olustur(s, Ayar, model, profilDene: true)
        ?? throw new InvalidOperationException($"{s.AnahtarDegiskeni} bulunamadı.");

    private static IReadOnlyList<YapayZekaGorseli> Donustur(IReadOnlyList<Gorsel> g) => g.Select(x => new YapayZekaGorseli(x.Baslik, x.Png)).ToList();

    /// Yalnız Claude: ücretsiz token sayımı.
    internal static Task<long> ClaudeSayAsync(string model, string talimat, string sema, string mesaj, IReadOnlyList<Gorsel> gorseller) =>
        ((ClaudeSaglayicisi)Olustur(Claude, model)).SayAsync(new YapayZekaIstegi(talimat, sema, "", mesaj, Donustur(gorseller), "medium", 1));

    internal static async Task<CagriSonucu> CagirAsync(SaglayiciTanimi s, string model, string effort, int maksCikis,
        string talimat, string sema, string semaAdi, string mesaj, IReadOnlyList<Gorsel> gorseller, Stopwatch sure)
    {
        var c = await Olustur(s, model).CagirAsync(new YapayZekaIstegi(talimat, sema, semaAdi, mesaj, Donustur(gorseller), effort, maksCikis));
        return new CagriSonucu(c.Metin, c.Tamam, c.Durma, c.Model, c.Giris, c.Cikis, c.Ayrinti, c.Reddedildi);
    }
}
