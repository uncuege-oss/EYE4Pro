using System.Security.Cryptography;
using System.Text;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// <summary>
/// Aynı çizim yeniden yüklendiğinde yapay zekâ çağrısını tekrar ödememek için YORUM ve KONTROL cevaplarını
/// saklar. Anahtar dosya içeriğinin SHA-256 özetidir (ad değişse de aynı çizim tanınır).
/// Konum: <c>%LOCALAPPDATA%\EYE4PRO\akilli-ice-aktarma\</c>. Cevaplar çizimden türetilmiş yorumdur; anahtar içermez.
/// </summary>
public sealed class YorumOnbellegi
{
    public string Klasor { get; }

    public YorumOnbellegi(string? klasor = null) =>
        Klasor = klasor ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "akilli-ice-aktarma");

    public static string DosyaOzeti(string yol)
    {
        using var akis = File.OpenRead(yol);
        return Convert.ToHexString(SHA256.HashData(akis)).ToLowerInvariant();
    }

    public static string MetinOzeti(string metin) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(metin))).ToLowerInvariant()[..16];

    private string YorumYolu(string cizim) => Path.Combine(Klasor, $"{cizim}.yorum.json");
    private string KontrolYolu(string cizim, string yorumJson) => Path.Combine(Klasor, $"{cizim}.{MetinOzeti(yorumJson)}.kontrol.json");
    private string PaketYolu(string cizim, string yorumJson) => Path.Combine(Klasor, $"{cizim}.{MetinOzeti(yorumJson)}.kontrol-paketi.txt");
    private string BilgiYolu(string yol) => Path.ChangeExtension(yol, ".kaynak.txt");

    public string? YorumOku(string cizim) => Oku(YorumYolu(cizim));
    public string? KontrolOku(string cizim, string yorumJson) => Oku(KontrolYolu(cizim, yorumJson));
    /// Önbellekteki yorumu hangi sağlayıcı/modelin ürettiği (yoksa null).
    public string? YorumKaynagi(string cizim) => Oku(BilgiYolu(YorumYolu(cizim)));

    public void YorumYaz(string cizim, string json, string kaynak) => Yaz(YorumYolu(cizim), json, kaynak);
    /// <paramref name="paket"/>: cevabın üretildiği kontrol paketi metni (motor değişince kodlar eşlenebilsin diye).
    public void KontrolYaz(string cizim, string yorumJson, string json, string kaynak, string? paket = null)
    {
        Yaz(KontrolYolu(cizim, yorumJson), json, kaynak);
        if (paket is null) return;
        try { GuvenliDosyaYazmaServisi.Yaz(PaketYolu(cizim, yorumJson), paket); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* önbellek isteğe bağlı */ }
    }

    public string? KontrolPaketiOku(string cizim, string yorumJson) => Oku(PaketYolu(cizim, yorumJson));

    /// Bozuk ya da geçersiz çıkan önbellek kaydını siler; sonraki yüklemede yeniden çağrı yapılır.
    public void YorumSil(string cizim)
    {
        foreach (var y in new[] { YorumYolu(cizim), BilgiYolu(YorumYolu(cizim)) })
            try { File.Delete(y); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string? Oku(string yol)
    {
        try { return File.Exists(yol) ? File.ReadAllText(yol) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private void Yaz(string yol, string json, string kaynak)
    {
        try
        {
            Directory.CreateDirectory(Klasor);
            GuvenliDosyaYazmaServisi.Yaz(yol, json);
            GuvenliDosyaYazmaServisi.Yaz(BilgiYolu(yol), kaynak);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* önbellek isteğe bağlı */ }
    }
}
