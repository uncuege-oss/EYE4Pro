using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.YapayZeka;

/// <summary>
/// Yapay zekâ ayarları: varsayılan sağlayıcı, effort, kontrol çağrısı ve API anahtarları.
/// <c>%LOCALAPPDATA%\EYE4PRO\yapay-zeka.json</c>. Anahtarlar Windows DPAPI ile (yalnız bu kullanıcı)
/// şifreli saklanır; düz metin hiçbir yere yazılmaz (plan §4.6). Ortam değişkeni varsa önce o kullanılır.
/// </summary>
public sealed class YapayZekaAyarlari
{
    /// "claude" / "chatgpt"; boşsa her yüklemede sorulur.
    public string VarsayilanSaglayici { get; set; } = "";
    public string Effort { get; set; } = "medium";
    public bool KontrolYap { get; set; } = true;
    /// Faz 6: her yüklemeyi kalite döngüsü arşivine yaz (özet, yorum, kontrol, üretilen ve düzeltilmiş model; DWG yazılmaz).
    public bool ArsiveYaz { get; set; } = true;
    /// Değişken adı → DPAPI ile şifrelenmiş anahtarın Base64'ü.
    public Dictionary<string, string> SifreliAnahtarlar { get; set; } = new(StringComparer.Ordinal);

    public static string VarsayilanYol { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "yapay-zeka.json");

    private static readonly JsonSerializerOptions Secenekler = new() { WriteIndented = true };
    private static readonly byte[] Entropi = Encoding.UTF8.GetBytes("EYE4PRO.YapayZeka.v1");

    public static YapayZekaAyarlari Yukle(string? yol = null)
    {
        yol ??= VarsayilanYol;
        try
        {
            if (!File.Exists(yol)) return new YapayZekaAyarlari();
            var a = JsonSerializer.Deserialize<YapayZekaAyarlari>(File.ReadAllText(yol)) ?? new YapayZekaAyarlari();
            a.SifreliAnahtarlar = new Dictionary<string, string>(a.SifreliAnahtarlar ?? new(), StringComparer.Ordinal);
            return a;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new YapayZekaAyarlari();
        }
    }

    public void Kaydet(string? yol = null)
    {
        yol ??= VarsayilanYol;
        Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
        GuvenliDosyaYazmaServisi.Yaz(yol, JsonSerializer.Serialize(this, Secenekler));
    }

    /// Anahtarın nereden geldiği: ortam (süreç ya da Windows kullanıcı ortamı) ya da program ayarı.
    public enum AnahtarKaynagi { Yok, Ortam, Ayar }

    public (string? Anahtar, AnahtarKaynagi Kaynak) AnahtarBul(string degisken)
    {
        if (Environment.GetEnvironmentVariable(degisken) is { Length: > 0 } s) return (s, AnahtarKaynagi.Ortam);
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(degisken, EnvironmentVariableTarget.User) is { Length: > 0 } u)
            return (u, AnahtarKaynagi.Ortam);
        if (OperatingSystem.IsWindows() && SifreliAnahtarlar.TryGetValue(degisken, out var b64))
        {
            try
            {
                var acik = ProtectedData.Unprotect(Convert.FromBase64String(b64), Entropi, DataProtectionScope.CurrentUser);
                return (Encoding.UTF8.GetString(acik), AnahtarKaynagi.Ayar);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException) { /* başka kullanıcı/bozuk: yok say */ }
        }
        return (null, AnahtarKaynagi.Yok);
    }

    /// Anahtarı şifreleyip ayara koyar; boş değer kaydı siler. Dosyaya yazmak için ardından <see cref="Kaydet"/>.
    public void AnahtarAyarla(string degisken, string? anahtar)
    {
        if (string.IsNullOrWhiteSpace(anahtar)) { SifreliAnahtarlar.Remove(degisken); return; }
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Anahtar saklama yalnız Windows'ta desteklenir.");
        var sifreli = ProtectedData.Protect(Encoding.UTF8.GetBytes(anahtar.Trim()), Entropi, DataProtectionScope.CurrentUser);
        SifreliAnahtarlar[degisken] = Convert.ToBase64String(sifreli);
    }

    /// Ekranda göstermek için: yalnız ilk 3 ve son 4 karakter.
    public static string Maskele(string anahtar) =>
        anahtar.Length <= 10 ? new string('•', anahtar.Length) : $"{anahtar[..3]}…{anahtar[^4..]}";
}
