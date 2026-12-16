using System.Text.Json;

namespace Kst.Acoustics.Metraj.Config;

public class AppConfig
{
    public string? OdaConverterPath { get; set; }
}

public static class ConfigStore
{
    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 
        ".kst-metraj");
    
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

    public static AppConfig Load()
    {
        if (!File.Exists(ConfigPath)) return new AppConfig();
        try
        {
            string json = File.ReadAllText(ConfigPath);
            return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
        }
        catch { return new AppConfig(); }
    }

    /// <summary>
    /// Metraj ayarındaki yol yoksa EYE4PRO "Gerekli Programlar" penceresinde seçilen yolu,
    /// o da yoksa Program Files altındaki en yeni ODA kurulumunu kullanır.
    /// </summary>
    public static string? EtkinOdaYolu(AppConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.OdaConverterPath) && File.Exists(config.OdaConverterPath))
            return config.OdaConverterPath;
        try
        {
            string ortak = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "dis-programlar.json");
            if (File.Exists(ortak))
            {
                using var belge = JsonDocument.Parse(File.ReadAllText(ortak));
                if (belge.RootElement.TryGetProperty("ElleSecilenYollar", out var yollar) &&
                    yollar.ValueKind == JsonValueKind.Object &&
                    yollar.TryGetProperty("oda-file-converter", out var yol) &&
                    yol.GetString() is { } secilen && File.Exists(secilen))
                    return secilen;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        if (OperatingSystem.IsWindows())
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var ust in new[] { "ODA", "Open Design Alliance" })
            {
                string klasor = Path.Combine(pf, ust);
                if (!Directory.Exists(klasor)) continue;
                var aday = Directory.EnumerateDirectories(klasor)
                    .Select(d => Path.Combine(d, "ODAFileConverter.exe")).Where(File.Exists)
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (aday is not null) return aday;
            }
        }
        string mac = "/Applications/ODAFileConverter.app/Contents/MacOS/ODAFileConverter";
        return File.Exists(mac) ? mac : config.OdaConverterPath;
    }

    public static void Save(AppConfig config)
    {
        if (!Directory.Exists(ConfigDir)) Directory.CreateDirectory(ConfigDir);
        string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigPath, json);
    }
}
