using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Kst.Acoustics.Core.Common.DisProgramlar;

public sealed record ImzaSonucu(bool Gecerli, string? Yayinci, string? Sha256, string Aciklama);

/// <summary>
/// İndirilen veya kullanıcının seçtiği kurulum dosyasını çalıştırmadan önce doğrular:
/// MSI biçimi, Windows Authenticode imzası (WinVerifyTrust) ve beklenen yayıncı adı.
/// </summary>
public static class KurulumDosyasiDogrulayici
{
    private static readonly byte[] MsiImzasi = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    public static ImzaSonucu Dogrula(string dosya, DisProgramKaydi kayit)
    {
        ArgumentNullException.ThrowIfNull(kayit);
        if (kayit.Kurulum != KurulumBicimi.Msi || kayit.BeklenenYayinci is null)
            return new ImzaSonucu(false, null, null, $"{kayit.Ad} EYE4PRO tarafından kurulmaz.");
        return Dogrula(dosya, kayit.BeklenenYayinci);
    }

    public static ImzaSonucu Dogrula(string dosya, string beklenenYayinci)
    {
        if (!File.Exists(dosya)) return new ImzaSonucu(false, null, null, "Kurulum dosyası bulunamadı.");
        string sha;
        using (var akis = File.OpenRead(dosya))
        {
            var bas = new byte[MsiImzasi.Length];
            if (akis.Read(bas, 0, bas.Length) != bas.Length || !bas.AsSpan().SequenceEqual(MsiImzasi))
                return new ImzaSonucu(false, null, null, "Dosya bir Windows Installer (MSI) paketi değil.");
            akis.Position = 0;
            sha = Convert.ToHexString(SHA256.HashData(akis));
        }
        if (!OperatingSystem.IsWindows())
            return new ImzaSonucu(false, null, sha, "İmza doğrulaması yalnız Windows'ta yapılabilir.");

        int sonuc = WinVerifyTrustCalistir(dosya);
        if (sonuc != 0)
            return new ImzaSonucu(false, null, sha, $"Dijital imza geçersiz veya yok (WinVerifyTrust 0x{sonuc:X8}). Dosya kurulmadı.");

        string? yayinci;
        try
        {
#pragma warning disable SYSLIB0057 // İmzalı dosyadan imzalayan sertifikayı okumanın tek yolu.
            using var sertifika = new X509Certificate2(X509Certificate.CreateFromSignedFile(dosya));
#pragma warning restore SYSLIB0057
            yayinci = sertifika.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        }
        catch (CryptographicException)
        {
            return new ImzaSonucu(false, null, sha, "İmzalayan sertifika okunamadı. Dosya kurulmadı.");
        }
        if (!string.Equals(yayinci, beklenenYayinci, StringComparison.OrdinalIgnoreCase))
            return new ImzaSonucu(false, yayinci, sha, $"İmza beklenen yayıncıya ait değil (bulunan: {yayinci ?? "-"}, beklenen: {beklenenYayinci}). Dosya kurulmadı.");
        return new ImzaSonucu(true, yayinci, sha, $"İmza geçerli: {yayinci}.");
    }

    // ---- WinVerifyTrust (wintrust.dll) ----
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, IntPtr pWVTData);

    private static int WinVerifyTrustCalistir(string dosya)
    {
        const uint WtdUiNone = 2, WtdRevokeNone = 0, WtdChoiceFile = 1, WtdStateActionVerify = 1, WtdStateActionClose = 2;
        const uint WtdCacheOnlyUrlRetrieval = 0x1000;
        var dosyaBilgisi = new WinTrustFileInfo { cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(), pcwszFilePath = dosya };
        IntPtr pDosya = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        IntPtr pVeri = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustData>());
        try
        {
            Marshal.StructureToPtr(dosyaBilgisi, pDosya, false);
            var veri = new WinTrustData {
                cbStruct = (uint)Marshal.SizeOf<WinTrustData>(), dwUIChoice = WtdUiNone, fdwRevocationChecks = WtdRevokeNone,
                dwUnionChoice = WtdChoiceFile, pFile = pDosya, dwStateAction = WtdStateActionVerify,
                dwProvFlags = WtdCacheOnlyUrlRetrieval
            };
            Marshal.StructureToPtr(veri, pVeri, false);
            int sonuc = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, pVeri);
            veri = Marshal.PtrToStructure<WinTrustData>(pVeri);
            veri.dwStateAction = WtdStateActionClose;
            Marshal.StructureToPtr(veri, pVeri, true);
            WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, pVeri);
            return sonuc;
        }
        finally
        {
            Marshal.DestroyStructure<WinTrustFileInfo>(pDosya);
            Marshal.FreeHGlobal(pDosya);
            Marshal.FreeHGlobal(pVeri);
        }
    }
}
