using System.ComponentModel;
using System.Diagnostics;

namespace Kst.Acoustics.Core.Common.DisProgramlar;

public sealed record KurulumSonucu(bool Basarili, string Mesaj, AlgilamaSonucu? Durum = null);

/// <summary>
/// Katalogdaki resmi bağlantıdan kurulum dosyasını indirir, imzasını doğrular ve Windows Installer'ı
/// kullanıcının gözü önünde başlatır (lisans ekranı ve yönetici izni kurulum programına aittir).
/// Yalnız kullanıcı "İndir ve Kur" ya da "Kurulum Dosyasını Seç" dediğinde çağrılır.
/// </summary>
public sealed class DisProgramKurulumServisi
{
    public const long MaksIndirmeBoyutu = 500L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly string _indirmeKlasoru;
    private readonly Func<string, CancellationToken, Task<int>> _msiCalistir;

    public DisProgramKurulumServisi(HttpClient? http = null, string? indirmeKlasoru = null,
        Func<string, CancellationToken, Task<int>>? msiCalistir = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _indirmeKlasoru = indirmeKlasoru ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "indirilenler");
        _msiCalistir = msiCalistir ?? MsiCalistirAsync;
    }

    /// <summary>Yalnız https ve katalogdaki alan adı (veya alt alan adı) kabul edilir.</summary>
    public static bool IzinliMi(Uri adres, DisProgramKaydi kayit) =>
        adres.Scheme == Uri.UriSchemeHttps && kayit.IzinliAlanAdlari.Any(a =>
            adres.Host.Equals(a, StringComparison.OrdinalIgnoreCase) ||
            adres.Host.EndsWith("." + a, StringComparison.OrdinalIgnoreCase));

    public async Task<string> IndirAsync(DisProgramKaydi kayit, IProgress<double>? ilerleme = null, CancellationToken ct = default)
    {
        if (kayit.Kurulum != KurulumBicimi.Msi || kayit.WindowsIndirme is null)
            throw new InvalidOperationException($"{kayit.Ad} EYE4PRO tarafından indirilmez.");
        if (!IzinliMi(kayit.WindowsIndirme, kayit))
            throw new InvalidOperationException("Katalogdaki indirme adresi izinli değil.");
        Directory.CreateDirectory(_indirmeKlasoru);
        string dosyaAdi = kayit.Id + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".msi";
        string hedef = Path.Combine(_indirmeKlasoru, dosyaAdi), gecici = hedef + ".indiriliyor";
        try
        {
            using var yanit = await _http.GetAsync(kayit.WindowsIndirme, HttpCompletionOption.ResponseHeadersRead, ct);
            // Yönlendirme sonrası son adres de izinli alan adında ve https olmalı.
            var son = yanit.RequestMessage?.RequestUri ?? kayit.WindowsIndirme;
            if (!IzinliMi(son, kayit))
                throw new InvalidOperationException($"İndirme izinli olmayan bir adrese yönlendirildi ({son.Host}). İndirme durduruldu.");
            yanit.EnsureSuccessStatusCode();
            long? toplam = yanit.Content.Headers.ContentLength;
            if (toplam > MaksIndirmeBoyutu) throw new InvalidOperationException("Kurulum dosyası beklenenden büyük. İndirme durduruldu.");
            await using (var kaynak = await yanit.Content.ReadAsStreamAsync(ct))
            await using (var cikti = new FileStream(gecici, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var tampon = new byte[81920];
                long okunan = 0; int n;
                while ((n = await kaynak.ReadAsync(tampon, ct)) > 0)
                {
                    okunan += n;
                    if (okunan > MaksIndirmeBoyutu) throw new InvalidOperationException("Kurulum dosyası beklenenden büyük. İndirme durduruldu.");
                    await cikti.WriteAsync(tampon.AsMemory(0, n), ct);
                    if (toplam > 0) ilerleme?.Report((double)okunan / toplam.Value);
                }
            }
            File.Move(gecici, hedef, overwrite: true);
            ilerleme?.Report(1);
            return hedef;
        }
        finally
        {
            try { if (File.Exists(gecici)) File.Delete(gecici); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>İndir → imzayı doğrula → kurulum programını aç → indirilen dosyayı sil → yeniden tara.</summary>
    public async Task<KurulumSonucu> IndirVeKurAsync(DisProgramKaydi kayit, DisProgramAlgilayici algilayici,
        IProgress<string>? durum = null, IProgress<double>? ilerleme = null, CancellationToken ct = default)
    {
        string? dosya = null;
        try
        {
            durum?.Report($"{kayit.Ad} resmi siteden indiriliyor…");
            dosya = await IndirAsync(kayit, ilerleme, ct);
            return await DosyadanKurAsync(kayit, dosya, algilayici, durum, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or TaskCanceledException)
        {
            return new KurulumSonucu(false, ex is TaskCanceledException && ct.IsCancellationRequested
                ? "İndirme iptal edildi."
                : $"İndirilemedi: {ex.Message} İndirme sayfasını açıp dosyayı elle indirebilir, sonra \"Kurulum Dosyasını Seç\" ile kurabilirsiniz.");
        }
        finally
        {
            if (dosya is not null)
                try { File.Delete(dosya); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Kullanıcının seçtiği veya indirilen MSI'yi doğrulayıp kurar. Kullanıcının dosyası silinmez.</summary>
    public async Task<KurulumSonucu> DosyadanKurAsync(DisProgramKaydi kayit, string msiYolu, DisProgramAlgilayici algilayici,
        IProgress<string>? durum = null, CancellationToken ct = default)
    {
        durum?.Report("Dijital imza doğrulanıyor…");
        var imza = KurulumDosyasiDogrulayici.Dogrula(msiYolu, kayit);
        if (!imza.Gecerli) return new KurulumSonucu(false, imza.Aciklama);

        durum?.Report($"{imza.Aciklama} Kurulum programı açılıyor; lisans koşullarını okuyup kurulumu tamamlayın.");
        int kod;
        try { kod = await _msiCalistir(msiYolu, ct); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new KurulumSonucu(false, "Yönetici izni verilmediği için kurulum yapılmadı.");
        }
        var yeni = algilayici.Tara(kayit);
        string mesaj = kod switch {
            0 => yeni.Kurulu ? $"{kayit.Ad} kuruldu: {yeni.Yol}" : "Kurulum tamamlandı fakat program bulunamadı. \"Yeniden Tara\" ya da \"Yolu Elle Seç\" kullanın.",
            3010 => $"{kayit.Ad} kuruldu; Windows yeniden başlatma istiyor.",
            1602 => "Kurulum kullanıcı tarafından iptal edildi.",
            1223 => "Yönetici izni verilmediği için kurulum yapılmadı.",
            _ => $"Kurulum programı {kod} koduyla sonlandı."
        };
        return new KurulumSonucu(kod is 0 or 3010 && yeni.Kurulu, mesaj, yeni);
    }

    /// Windows Installer kendi arayüzüyle açılır; lisans ekranı ve UAC kullanıcıya görünür.
    private static async Task<int> MsiCalistirAsync(string msiYolu, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("MSI kurulumu yalnız Windows'ta yapılabilir.");
        var bilgi = new ProcessStartInfo("msiexec.exe") { UseShellExecute = true };
        foreach (var arg in new[] { "/i", msiYolu, "/norestart" }) bilgi.ArgumentList.Add(arg);
        using var surec = Process.Start(bilgi) ?? throw new InvalidOperationException("Windows Installer başlatılamadı.");
        await surec.WaitForExitAsync(ct);
        return surec.ExitCode;
    }
}
