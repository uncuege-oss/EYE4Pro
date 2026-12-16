using System.Text.Json;

namespace Kst.Acoustics.Core.Common.DisProgramlar;

/// <summary>
/// Kullanıcının elle seçtiği program yolları ve ilk çalıştırma durumu.
/// <c>%LOCALAPPDATA%\EYE4PRO\dis-programlar.json</c>; Metraj da ODA yolunu buradan okur.
/// </summary>
public sealed class DisProgramAyarlari
{
    public Dictionary<string, string> ElleSecilenYollar { get; set; } = new(StringComparer.Ordinal);
    public bool IlkCalistirmaTamamlandi { get; set; }

    public static string VarsayilanYol { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "dis-programlar.json");

    private static readonly JsonSerializerOptions Secenekler = new() { WriteIndented = true };

    /// <summary>Okunamayan veya bozuk ayar dosyası programı durdurmaz; boş ayar döner.</summary>
    public static DisProgramAyarlari Yukle(string? yol = null)
    {
        yol ??= VarsayilanYol;
        try
        {
            if (!File.Exists(yol)) return new DisProgramAyarlari();
            var ayar = JsonSerializer.Deserialize<DisProgramAyarlari>(File.ReadAllText(yol)) ?? new DisProgramAyarlari();
            ayar.ElleSecilenYollar = new Dictionary<string, string>(ayar.ElleSecilenYollar ?? new(), StringComparer.Ordinal);
            return ayar;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new DisProgramAyarlari();
        }
    }

    public void Kaydet(string? yol = null)
    {
        yol ??= VarsayilanYol;
        Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
        GuvenliDosyaYazmaServisi.Yaz(yol, JsonSerializer.Serialize(this, Secenekler));
    }
}
