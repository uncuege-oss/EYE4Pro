using System.Net;
using Kst.Acoustics.Core.Common.DisProgramlar;

// Dış program yönetimi (m50 akıllı içe aktarma planı Faz 0) regresyonu.
// Ağa çıkmaz, program kurmaz: HTTP ve msiexec sahte nesnelerle taklit edilir.
int gecen = 0, kalan = 0;
void Kontrol(bool kosul, string ad)
{
    if (kosul) { gecen++; Console.WriteLine($"  ✓ {ad}"); }
    else { kalan++; Console.WriteLine($"  ✗ {ad}"); }
}

string kok = Path.Combine(Path.GetTempPath(), "eye4pro-disprogram-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(kok);
string Dosya(string yol, string icerik = "x")
{
    Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
    File.WriteAllText(yol, icerik);
    return yol;
}
var oda = DisProgramKatalogu.OdaFileConverter;
var acad = DisProgramKatalogu.AutoCadCoreConsole;

try
{
    Console.WriteLine("Katalog");
    Kontrol(oda.Gereklilik == DisProgramGerekliligi.Gerekli && oda.Kurulum == KurulumBicimi.Msi, "ODA gerekli ve MSI ile kurulur");
    Kontrol(oda.WindowsIndirme is { Scheme: "https", Host: "www.opendesign.com" }, "ODA indirme adresi resmi sitede ve https");
    Kontrol(oda.BeklenenYayinci == "OPEN DESIGN ALLIANCE", "ODA beklenen yayıncı tanımlı");
    Kontrol(acad.Kurulum == KurulumBicimi.YalnizAlgila && acad.WindowsIndirme is null, "AutoCAD yalnız algılanır, indirilmez");
    Kontrol(DisProgramKatalogu.Kayitlar.Select(k => k.Id).Distinct().Count() == DisProgramKatalogu.Kayitlar.Count, "Katalog kimlikleri benzersiz");

    Console.WriteLine("İzinli adres");
    Kontrol(DisProgramKurulumServisi.IzinliMi(new Uri("https://www.opendesign.com/guestfiles/get?filename=a.msi"), oda), "www.opendesign.com https kabul");
    Kontrol(DisProgramKurulumServisi.IzinliMi(new Uri("https://opendesign.com/a.msi"), oda), "opendesign.com https kabul");
    Kontrol(!DisProgramKurulumServisi.IzinliMi(new Uri("http://www.opendesign.com/a.msi"), oda), "http reddedilir");
    Kontrol(!DisProgramKurulumServisi.IzinliMi(new Uri("https://evilopendesign.com/a.msi"), oda), "Benzer ad (evilopendesign.com) reddedilir");
    Kontrol(!DisProgramKurulumServisi.IzinliMi(new Uri("https://opendesign.com.evil.example/a.msi"), oda), "Sonek hilesi reddedilir");

    Console.WriteLine("Algılama");
    string pf = Path.Combine(kok, "ProgramFiles");
    string eski = Dosya(Path.Combine(pf, "ODA", "ODAFileConverter 9.2.0", "ODAFileConverter.exe"));
    string yeni = Dosya(Path.Combine(pf, "ODA", "ODAFileConverter 27.11.0", "ODAFileConverter.exe"));
    var ortam = new AlgilamaOrtami { ProgramFilesKokleri = [pf], Windows = true };
    var bos = new DisProgramAyarlari();
    var s1 = new DisProgramAlgilayici(bos, ortam).Tara(oda);
    Kontrol(s1.Kurulu && s1.Yol == Path.GetFullPath(yeni), "Program Files'ta en yeni sürüm seçilir (27.11 > 9.2, metin sırasına rağmen)");
    Kontrol(s1.Kaynak == "Program Files" && s1.Surum == "27.11.0", "Kaynak ve sürüm klasör adından okunur");

    string elle = Dosya(Path.Combine(kok, "Elle", "ODAFileConverter.exe"));
    var elleAyar = new DisProgramAyarlari();
    elleAyar.ElleSecilenYollar[oda.Id] = elle;
    var s2 = new DisProgramAlgilayici(elleAyar, ortam).Tara(oda);
    Kontrol(s2.Yol == Path.GetFullPath(elle) && s2.Kaynak == "elle seçilen yol", "Elle seçilen yol önceliklidir");
    elleAyar.ElleSecilenYollar[oda.Id] = Path.Combine(kok, "silindi.exe");
    Kontrol(new DisProgramAlgilayici(elleAyar, ortam).Tara(oda).Yol == Path.GetFullPath(yeni), "Silinmiş elle yol atlanır");

    string yanlis = Dosya(Path.Combine(kok, "Baska", "notepad.exe"));
    var s3 = new DisProgramAlgilayici(bos, ortam with { CadDonusturucuDegiskeni = yanlis }).Tara(oda);
    Kontrol(s3.Yol == Path.GetFullPath(yeni), "Ortam değişkenindeki farklı ad ODA sayılmaz");

    string pathDizin = Path.Combine(kok, "PathDizini");
    string pathOda = Dosya(Path.Combine(pathDizin, "ODAFileConverter.exe"));
    var s4 = new DisProgramAlgilayici(bos, ortam with { PathDizinleri = [pathDizin] }).Tara(oda);
    Kontrol(s4.Yol == Path.GetFullPath(pathOda) && s4.Kaynak == "PATH", "PATH, Program Files'tan önce gelir");

    string metrajOda = Dosya(Path.Combine(kok, "MetrajOda", "ODAFileConverter.exe"));
    string metrajAyar = Dosya(Path.Combine(kok, "metraj", "config.json"),
        System.Text.Json.JsonSerializer.Serialize(new { OdaConverterPath = metrajOda }));
    var bosOrtam = new AlgilamaOrtami { Windows = true, MetrajAyarYolu = metrajAyar };
    var s5 = new DisProgramAlgilayici(bos, bosOrtam).Tara(oda);
    Kontrol(s5.Yol == Path.GetFullPath(metrajOda) && s5.Kaynak == "Metraj ayarı", "Metraj ayarındaki ODA yolu okunur");

    var s6 = new DisProgramAlgilayici(bos, new AlgilamaOrtami { Windows = true }).Tara(oda);
    Kontrol(!s6.Kurulu && s6.DurumMetni == "Eksik", "Bulunamayan gerekli program \"Eksik\"");
    var s7 = new DisProgramAlgilayici(bos, new AlgilamaOrtami { Windows = true }).Tara(acad);
    Kontrol(!s7.Kurulu && s7.DurumMetni.Contains("isteğe bağlı"), "Bulunamayan isteğe bağlı program eksik sayılmaz");
    string acadExe = Dosya(Path.Combine(pf, "Autodesk", "AutoCAD 2027", "accoreconsole.exe"));
    Kontrol(new DisProgramAlgilayici(bos, ortam).Tara(acad).Yol == Path.GetFullPath(acadExe), "AutoCAD Core Console algılanır");

    Console.WriteLine("Ayarlar");
    string ayarYolu = Path.Combine(kok, "ayar", "dis-programlar.json");
    var ayar = new DisProgramAyarlari { IlkCalistirmaTamamlandi = true };
    ayar.ElleSecilenYollar[oda.Id] = elle;
    ayar.Kaydet(ayarYolu);
    var okunan = DisProgramAyarlari.Yukle(ayarYolu);
    Kontrol(okunan.IlkCalistirmaTamamlandi && okunan.ElleSecilenYollar[oda.Id] == elle, "Ayar kaydedilip geri okunur");
    File.WriteAllText(ayarYolu, "{ bozuk json");
    var bozuk = DisProgramAyarlari.Yukle(ayarYolu);
    Kontrol(!bozuk.IlkCalistirmaTamamlandi && bozuk.ElleSecilenYollar.Count == 0, "Bozuk ayar dosyası programı durdurmaz");
    Kontrol(!DisProgramAyarlari.Yukle(Path.Combine(kok, "yok.json")).IlkCalistirmaTamamlandi, "Ayar dosyası yoksa ilk çalıştırma bekler");

    Console.WriteLine("Kurulum dosyası doğrulama");
    var duz = Dosya(Path.Combine(kok, "sahte.msi"), "bu bir msi değil");
    Kontrol(!KurulumDosyasiDogrulayici.Dogrula(duz, oda).Gecerli, "MSI olmayan dosya reddedilir");
    var imzasiz = Path.Combine(kok, "imzasiz.msi");
    File.WriteAllBytes(imzasiz, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[4096]]);
    var imzasizSonuc = KurulumDosyasiDogrulayici.Dogrula(imzasiz, oda);
    Kontrol(!imzasizSonuc.Gecerli && imzasizSonuc.Sha256 is { Length: 64 }, "İmzasız MSI reddedilir (SHA-256 yine hesaplanır)");
    Kontrol(!KurulumDosyasiDogrulayici.Dogrula(imzasiz, acad).Gecerli, "Yalnız algılanan program için kurulum doğrulanmaz");

    string? gercekMsi = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "../../../../../Eye4Pro Kullanıcı"))
        ? Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "../../../../../Eye4Pro Kullanıcı"), "ODAFileConverter*.msi").FirstOrDefault()
        : null;
    if (gercekMsi is not null && OperatingSystem.IsWindows())
    {
        var gercek = KurulumDosyasiDogrulayici.Dogrula(gercekMsi, oda);
        Kontrol(gercek.Gecerli && gercek.Yayinci == "OPEN DESIGN ALLIANCE", $"Gerçek ODA MSI imzası geçerli ({gercek.Yayinci})");
        Kontrol(!KurulumDosyasiDogrulayici.Dogrula(gercekMsi, "BASKA YAYINCI").Gecerli, "Yayıncı adı uyuşmazsa reddedilir");
    }
    else Console.WriteLine("  - Gerçek ODA MSI bulunamadı; imza testi atlandı");

    Console.WriteLine("İndirme ve kurulum (sahte ağ ve sahte msiexec)");
    string indirmeKlasoru = Path.Combine(kok, "indirilenler");
    byte[] msiIcerik = gercekMsi is not null ? File.ReadAllBytes(gercekMsi) : File.ReadAllBytes(imzasiz);

    var normal = new SahteAg(_ => Yanit(msiIcerik));
    var servis = new DisProgramKurulumServisi(new HttpClient(normal), indirmeKlasoru, (_, _) => Task.FromResult(0));
    double sonIlerleme = 0;
    string indirilen = await servis.IndirAsync(oda, new SenkronIlerleme(o => sonIlerleme = o));
    Kontrol(File.Exists(indirilen) && new FileInfo(indirilen).Length == msiIcerik.Length, "İndirilen dosya tam yazıldı");
    Kontrol(sonIlerleme == 1 && normal.Istekler.Single() == oda.WindowsIndirme, "İlerleme %100 ve yalnız katalog adresi istendi");
    Kontrol(!Directory.EnumerateFiles(indirmeKlasoru, "*.indiriliyor").Any(), "Yarım indirme dosyası kalmadı");
    File.Delete(indirilen);

    var yonlendiren = new SahteAg(istek => { var y = Yanit(msiIcerik); y.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://cdn.baska-site.example/a.msi"); return y; });
    var yonServis = new DisProgramKurulumServisi(new HttpClient(yonlendiren), indirmeKlasoru, (_, _) => Task.FromResult(0));
    Kontrol(await Atar<InvalidOperationException>(() => yonServis.IndirAsync(oda)), "Başka siteye yönlendirme reddedilir");

    var buyuk = new SahteAg(_ => { var y = Yanit([1, 2, 3]); y.Content.Headers.ContentLength = DisProgramKurulumServisi.MaksIndirmeBoyutu + 1; return y; });
    var buyukServis = new DisProgramKurulumServisi(new HttpClient(buyuk), indirmeKlasoru, (_, _) => Task.FromResult(0));
    Kontrol(await Atar<InvalidOperationException>(() => buyukServis.IndirAsync(oda)), "Aşırı büyük indirme reddedilir");
    Kontrol(await Atar<InvalidOperationException>(() => servis.IndirAsync(acad)), "AutoCAD indirilmeye çalışılmaz");

    var hata = new SahteAg(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
    var hataServis = new DisProgramKurulumServisi(new HttpClient(hata), indirmeKlasoru, (_, _) => Task.FromResult(0));
    var hataSonuc = await hataServis.IndirVeKurAsync(oda, new DisProgramAlgilayici(bos, new AlgilamaOrtami { Windows = true }));
    Kontrol(!hataSonuc.Basarili && hataSonuc.Mesaj.Contains("Kurulum Dosyasını Seç"), "404 kullanıcıya elle kurulum yolunu söyler");

    bool msiCagrildi = false;
    var imzasizKur = new DisProgramKurulumServisi(new HttpClient(new SahteAg(_ => Yanit(File.ReadAllBytes(imzasiz)))), indirmeKlasoru,
        (_, _) => { msiCagrildi = true; return Task.FromResult(0); });
    var imzasizKurSonuc = await imzasizKur.IndirVeKurAsync(oda, new DisProgramAlgilayici(bos, ortam));
    Kontrol(!imzasizKurSonuc.Basarili && !msiCagrildi, "İmzasız indirme asla çalıştırılmaz");
    Kontrol(!Directory.EnumerateFiles(indirmeKlasoru).Any(), "Başarısız kurulumdan sonra indirilen dosya silinir");

    if (gercekMsi is not null && OperatingSystem.IsWindows())
    {
        string? calistirilan = null;
        var kurServis = new DisProgramKurulumServisi(new HttpClient(new SahteAg(_ => Yanit(msiIcerik))), indirmeKlasoru,
            (yol, _) => { calistirilan = yol; return Task.FromResult(0); });
        var kurSonuc = await kurServis.IndirVeKurAsync(oda, new DisProgramAlgilayici(bos, ortam));
        Kontrol(kurSonuc.Basarili && calistirilan is not null && kurSonuc.Durum?.Yol == Path.GetFullPath(yeni), "İmzalı indirme kurulur ve yeniden taranır");
        Kontrol(!Directory.EnumerateFiles(indirmeKlasoru).Any(), "Kurulumdan sonra indirilen MSI silinir");

        var iptalServis = new DisProgramKurulumServisi(new HttpClient(new SahteAg(_ => Yanit(msiIcerik))), indirmeKlasoru, (_, _) => Task.FromResult(1602));
        var iptal = await iptalServis.DosyadanKurAsync(oda, gercekMsi, new DisProgramAlgilayici(bos, new AlgilamaOrtami { Windows = true }));
        Kontrol(!iptal.Basarili && iptal.Mesaj.Contains("iptal"), "Kullanıcı kurulumu iptal ederse (1602) bildirilir");
        Kontrol(File.Exists(gercekMsi), "Kullanıcının seçtiği kurulum dosyası silinmez");

        var sifirServis = new DisProgramKurulumServisi(null, indirmeKlasoru, (_, _) => Task.FromResult(0));
        var kuruldumu = await sifirServis.DosyadanKurAsync(oda, gercekMsi, new DisProgramAlgilayici(bos, new AlgilamaOrtami { Windows = true }));
        Kontrol(!kuruldumu.Basarili && kuruldumu.Mesaj.Contains("Yeniden Tara"), "Kurulum 0 döndü ama program yoksa başarılı sayılmaz");
    }
}
finally
{
    try { Directory.Delete(kok, recursive: true); } catch (IOException) { }
}

Console.WriteLine();
Console.WriteLine($"DisProgram regresyonu: {gecen}/{gecen + kalan} geçti");
return kalan == 0 ? 0 : 1;

static HttpResponseMessage Yanit(byte[] govde) =>
    new(HttpStatusCode.OK) { Content = new ByteArrayContent(govde) { Headers = { ContentLength = govde.Length } } };

static async Task<bool> Atar<T>(Func<Task> is_) where T : Exception
{
    try { await is_(); return false; }
    catch (T) { return true; }
}

sealed class SahteAg(Func<HttpRequestMessage, HttpResponseMessage> yanit) : HttpMessageHandler
{
    public List<Uri> Istekler { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Istekler.Add(request.RequestUri!);
        var y = yanit(request);
        y.RequestMessage ??= request;
        return Task.FromResult(y);
    }
}

sealed class SenkronIlerleme(Action<double> eylem) : IProgress<double>
{
    public void Report(double value) => eylem(value);
}
