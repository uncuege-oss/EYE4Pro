using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kst.Acoustics.Core.Common.DisProgramlar;

/// <summary>Algılamanın baktığı yerler. Testler sahte klasörlerle çalışır.</summary>
public sealed record AlgilamaOrtami
{
    public IReadOnlyList<string> ProgramFilesKokleri { get; init; } = [];
    public IReadOnlyList<string> PathDizinleri { get; init; } = [];
    /// <summary>EYE4PRO_CAD_CONVERTER ortam değişkeni (DWG dönüştürücü için açık yol).</summary>
    public string? CadDonusturucuDegiskeni { get; init; }
    /// <summary>Metraj uygulamasının ayar dosyası (OdaConverterPath).</summary>
    public string? MetrajAyarYolu { get; init; }
    public bool Windows { get; init; } = OperatingSystem.IsWindows();

    public static AlgilamaOrtami Sistem()
    {
        var kokler = new[] {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        }.Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new AlgilamaOrtami {
            ProgramFilesKokleri = kokler,
            PathDizinleri = (Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim('"')).ToList(),
            CadDonusturucuDegiskeni = Environment.GetEnvironmentVariable("EYE4PRO_CAD_CONVERTER"),
            MetrajAyarYolu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".kst-metraj", "config.json")
        };
    }
}

public sealed record AlgilamaSonucu(DisProgramKaydi Kayit, string? Yol, string? Surum, string? Kaynak)
{
    public bool Kurulu => Yol is not null;

    public string DurumMetni => Kurulu
        ? $"Kurulu{(Surum is null ? "" : $" · sürüm {Surum}")} · {Kaynak}"
        : Kayit.Gereklilik == DisProgramGerekliligi.Gerekli ? "Eksik" : "Kurulu değil (isteğe bağlı)";
}

/// <summary>Katalogdaki programların bu bilgisayarda kurulu olup olmadığını bulur.</summary>
public sealed class DisProgramAlgilayici
{
    private readonly DisProgramAyarlari _ayarlar;
    private readonly AlgilamaOrtami _ortam;

    public DisProgramAlgilayici(DisProgramAyarlari? ayarlar = null, AlgilamaOrtami? ortam = null)
    {
        _ayarlar = ayarlar ?? DisProgramAyarlari.Yukle();
        _ortam = ortam ?? AlgilamaOrtami.Sistem();
    }

    public IReadOnlyList<AlgilamaSonucu> HepsiniTara() => DisProgramKatalogu.Kayitlar.Select(Tara).ToList();

    /// <summary>Arama sırası: elle seçilen yol → ortam değişkeni → PATH → Program Files (en yeni sürüm) → Metraj ayarı → macOS.</summary>
    public AlgilamaSonucu Tara(DisProgramKaydi kayit)
    {
        AlgilamaSonucu Bulundu(string yol, string kaynak) => new(kayit, Path.GetFullPath(yol), Surum(yol), kaynak);
        bool Uygun(string? yol) => !string.IsNullOrWhiteSpace(yol) && File.Exists(yol) &&
            Path.GetFileName(yol).Equals(Path.GetFileName(kayit.ExeAdi), StringComparison.OrdinalIgnoreCase);

        if (_ayarlar.ElleSecilenYollar.TryGetValue(kayit.Id, out var elle) && File.Exists(elle))
            return Bulundu(elle, "elle seçilen yol");
        if (Uygun(_ortam.CadDonusturucuDegiskeni))
            return Bulundu(_ortam.CadDonusturucuDegiskeni!, "EYE4PRO_CAD_CONVERTER");
        string exe = _ortam.Windows ? kayit.ExeAdi : Path.GetFileNameWithoutExtension(kayit.ExeAdi);
        foreach (var dizin in _ortam.PathDizinleri)
        {
            string aday = Path.Combine(dizin, exe);
            if (File.Exists(aday)) return Bulundu(aday, "PATH");
        }
        foreach (var kok in _ortam.ProgramFilesKokleri)
            foreach (var ust in kayit.ProgramFilesKlasorleri)
            {
                string klasor = Path.Combine(kok, ust);
                if (!Directory.Exists(klasor)) continue;
                var aday = Directory.EnumerateDirectories(klasor)
                    .Select(d => Path.Combine(d, kayit.ExeAdi)).Where(File.Exists)
                    .OrderByDescending(p => KlasorSurumu(p)).ThenByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (aday is not null) return Bulundu(aday, "Program Files");
            }
        if (kayit.Id == DisProgramKatalogu.OdaFileConverter.Id && MetrajYolu() is string metraj && Uygun(metraj))
            return Bulundu(metraj, "Metraj ayarı");
        if (!_ortam.Windows && kayit.MacYolu is not null && File.Exists(kayit.MacYolu))
            return Bulundu(kayit.MacYolu, "Uygulamalar");
        return new AlgilamaSonucu(kayit, null, null, null);
    }

    private string? MetrajYolu()
    {
        if (_ortam.MetrajAyarYolu is not { } yol || !File.Exists(yol)) return null;
        try
        {
            using var belge = JsonDocument.Parse(File.ReadAllText(yol));
            return belge.RootElement.TryGetProperty("OdaConverterPath", out var p) ? p.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// "ODAFileConverter 27.11.0" ya da "AutoCAD 2027" klasör adından sıralanabilir sürüm.
    private static Version KlasorSurumu(string exeYolu)
    {
        var ad = Path.GetFileName(Path.GetDirectoryName(exeYolu)) ?? "";
        var m = Regex.Match(ad, @"(\d+(?:\.\d+){0,3})");
        return m.Success && Version.TryParse(m.Value.Contains('.') ? m.Value : m.Value + ".0", out var v) ? v : new Version(0, 0);
    }

    private static string? Surum(string yol)
    {
        try
        {
            var bilgi = FileVersionInfo.GetVersionInfo(yol);
            var surum = bilgi.ProductVersion ?? bilgi.FileVersion;
            if (!string.IsNullOrWhiteSpace(surum)) return surum.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var v = KlasorSurumu(yol);
        return v.Major == 0 && v.Minor == 0 ? null : v.ToString();
    }
}
