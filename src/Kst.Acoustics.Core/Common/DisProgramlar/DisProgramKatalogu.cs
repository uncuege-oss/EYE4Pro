namespace Kst.Acoustics.Core.Common.DisProgramlar;

public enum DisProgramGerekliligi { Gerekli, IstegeBagli }

public enum KurulumBicimi
{
    /// <summary>Resmi MSI kurulum dosyası indirilip Windows Installer ile kurulur.</summary>
    Msi,
    /// <summary>Program yalnız algılanır; lisanslı olduğu için EYE4PRO kurmaz.</summary>
    YalnizAlgila
}

/// <summary>EYE4PRO'nun kullandığı bir dış programın kaydı. Kurulum dosyası programa gömülmez.</summary>
public sealed record DisProgramKaydi
{
    public required string Id { get; init; }
    public required string Ad { get; init; }
    public required string Amac { get; init; }
    public required DisProgramGerekliligi Gereklilik { get; init; }
    public required IReadOnlyList<string> KullananModuller { get; init; }
    /// <summary>Windows çalıştırılabilir dosya adı.</summary>
    public required string ExeAdi { get; init; }
    /// <summary>Program Files altında sürüm klasörlerinin arandığı üst klasör adları.</summary>
    public IReadOnlyList<string> ProgramFilesKlasorleri { get; init; } = [];
    /// <summary>macOS uygulama paketi içindeki çalıştırılabilir yol.</summary>
    public string? MacYolu { get; init; }
    public required KurulumBicimi Kurulum { get; init; }
    public required Uri IndirmeSayfasi { get; init; }
    public Uri? WindowsIndirme { get; init; }
    /// <summary>İndirmenin (yönlendirmeler dahil) yalnız bu alan adları ve alt alan adlarından yapılmasına izin verilir.</summary>
    public IReadOnlyList<string> IzinliAlanAdlari { get; init; } = [];
    /// <summary>Authenticode imzasındaki yayıncı ortak adı (CN) bununla birebir eşleşmelidir.</summary>
    public string? BeklenenYayinci { get; init; }
    public string? KurulumNotu { get; init; }
}

/// <summary>m50 akıllı içe aktarma planı §5.1: programın ihtiyaç duyduğu dış programlar.</summary>
public static class DisProgramKatalogu
{
    public static DisProgramKaydi OdaFileConverter { get; } = new()
    {
        Id = "oda-file-converter",
        Ad = "ODA File Converter",
        Amac = "DWG dosyalarını DXF'e çevirir. DWG mimari proje yüklemek için gereklidir; DXF dosyaları için gerekmez.",
        Gereklilik = DisProgramGerekliligi.Gerekli,
        KullananModuller = ["M50 Bina Geometrisi", "Metraj"],
        ExeAdi = "ODAFileConverter.exe",
        ProgramFilesKlasorleri = ["ODA", "Open Design Alliance"],
        MacYolu = "/Applications/ODAFileConverter.app/Contents/MacOS/ODAFileConverter",
        Kurulum = KurulumBicimi.Msi,
        IndirmeSayfasi = new Uri("https://www.opendesign.com/guestfiles/oda_file_converter"),
        // Resmi sayfadaki Windows x64 bağlantısı sürüm numarası taşımaz; her zaman güncel sürümü verir.
        WindowsIndirme = new Uri("https://www.opendesign.com/guestfiles/get?filename=ODAFileConverter_QT6_vc16_amd64dll.msi"),
        IzinliAlanAdlari = ["opendesign.com"],
        BeklenenYayinci = "OPEN DESIGN ALLIANCE",
        KurulumNotu = "Ücretsiz program. Kurulum sihirbazı lisans koşullarını gösterir; Windows yönetici izni ister."
    };

    public static DisProgramKaydi AutoCadCoreConsole { get; } = new()
    {
        Id = "autocad-core-console",
        Ad = "AutoCAD Core Console",
        Amac = "Kuruluysa ODA yerine DWG → DXF dönüşümünde kullanılabilir.",
        Gereklilik = DisProgramGerekliligi.IstegeBagli,
        KullananModuller = ["M50 Bina Geometrisi"],
        ExeAdi = "accoreconsole.exe",
        ProgramFilesKlasorleri = ["Autodesk"],
        Kurulum = KurulumBicimi.YalnizAlgila,
        IndirmeSayfasi = new Uri("https://www.autodesk.com/products/autocad"),
        KurulumNotu = "Lisanslı programdır; EYE4PRO kurmaz, yalnız kuruluysa algılar."
    };

    public static IReadOnlyList<DisProgramKaydi> Kayitlar { get; } = [OdaFileConverter, AutoCadCoreConsole];

    public static DisProgramKaydi? Bul(string id) => Kayitlar.FirstOrDefault(k => k.Id == id);
}
