using System.Globalization;
using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// Talimat sürümleri (plan §6 "talimat sürümleme"): şema sürümü + talimat ve şema metninin özeti.
/// Metin değişirse sürüm kendiliğinden değişir; arşiv ve önbellek kayıtları hangi talimatla üretildiğini taşır.
public static class TalimatSurumu
{
    public static string Yorum { get; } = $"yorum-v{CizimYorumuSozlesmesi.Surum}-{YorumOnbellegi.MetinOzeti(CizimYorumuSozlesmesi.Talimat + CizimYorumuSozlesmesi.Sema)[..8]}";
    public static string Kontrol { get; } = $"kontrol-v{CizimKontroluSozlesmesi.Surum}-{YorumOnbellegi.MetinOzeti(CizimKontroluSozlesmesi.Talimat + CizimKontroluSozlesmesi.Sema)[..8]}";
}

/// Arşivlenen bir yapı: üretilen modelin dosyası ve (kullanıcı kaydettiyse) düzeltilmiş modelin farkı.
public sealed record AkilliArsivBinasi
{
    public string Ad { get; init; } = "";
    public string UretilenDosya { get; init; } = "";
    public string? DuzeltilmisDosya { get; init; }
    public DateTimeOffset? DuzeltmeTarihi { get; init; }
    public int? FarkToplami { get; init; }
    public string? FarkOzeti { get; init; }
    public int? BakilanMadde { get; init; }
    public int? KontrolMaddesi { get; init; }
}

public sealed record AkilliArsivCagrisi(string Asama, string Kaynak, string Model, long Giris, long Cikis, double Tutar, double SureSn, bool Onbellek);

/// `kayit.json`: bir yüklemenin kaydı. Kaynak DWG saklanmaz (plan §6, yalnız izinle); yolu test koşucusu için yazılır.
public sealed record AkilliArsivKaydi
{
    public int Surum { get; init; } = 1;
    public DateTimeOffset Tarih { get; init; }
    public string KaynakAdi { get; init; } = "";
    public string KaynakYolu { get; init; } = "";
    public string CizimOzeti { get; init; } = "";
    public string YorumTalimati { get; init; } = "";
    public string KontrolTalimati { get; init; } = "";
    /// Yorumu kim üretti: sağlayıcı · model · tarih, ya da önbellek kaynağı.
    public string YorumKaynagi { get; init; } = "";
    public string Effort { get; init; } = "";
    public bool KontrolYapildi { get; init; }
    public List<AkilliArsivCagrisi> Cagrilar { get; init; } = [];
    public AkilliOlcutler Olcutler { get; init; } = new();
    public List<AkilliArsivBinasi> Binalar { get; init; } = [];
    public List<string> Notlar { get; init; } = [];
}

/// <summary>
/// m50 akıllı içe aktarma Faz 6 (plan §6): her yüklemenin arşivi. Klasör <c>…\akilli-ice-aktarma\arsiv\&lt;tarih&gt;-&lt;çizim&gt;\</c>:
/// <c>kayit.json</c>, <c>ozet.json</c>, <c>yorum.json</c>, <c>kontrol.json</c>, yapı başına <c>uretilen-N.e4bina</c>; kullanıcı M50'de
/// kaydettikçe <c>duzeltilmis-N.e4bina</c> ve <c>fark-N.txt</c>. Bu klasörler test setidir (<see cref="AkilliTestKosucusu"/>).
/// Arşive yazılamaması içe aktarmayı durdurmaz.
/// </summary>
public sealed class AkilliArsiv
{
    public string Klasor { get; }

    public AkilliArsiv(string? klasor = null) =>
        Klasor = klasor ?? Path.Combine(new YorumOnbellegi().Klasor, "arsiv");

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public const string KayitDosyasi = "kayit.json";
    /// kontrol.json'un üretildiği kontrol paketi (kodları buna bağlıdır); paket.txt ise bu yüklemenin paketidir.
    public const string KontrolPaketiDosyasi = "kontrol-paketi.txt";

    /// Arşivdeki kayıt klasörleri, yeniden eskiye.
    public IReadOnlyList<string> Kayitlar() =>
        Directory.Exists(Klasor)
            ? Directory.GetDirectories(Klasor).Where(d => File.Exists(Path.Combine(d, KayitDosyasi))).OrderByDescending(d => d, StringComparer.Ordinal).ToList()
            : [];

    public static AkilliArsivKaydi Oku(string kayitKlasoru) =>
        JsonSerializer.Deserialize<AkilliArsivKaydi>(File.ReadAllText(Path.Combine(kayitKlasoru, KayitDosyasi)), Json)
        ?? throw new InvalidDataException("Arşiv kaydı boş.");

    private static void KayitYaz(string kayitKlasoru, AkilliArsivKaydi k) =>
        GuvenliDosyaYazmaServisi.Yaz(Path.Combine(kayitKlasoru, KayitDosyasi), JsonSerializer.Serialize(k, Json));

    /// Yüklemeyi arşive yazar; klasör yolunu döndürür (yazılamazsa null).
    public string? Yaz(AkilliIceAktarmaHazirligi h, AkilliIceAktarmaSonucu sonuc, string yorumJson, string? kontrolJson, string? kontrolPaketi,
        AkilliIceAktarmaSecenekleri o, string yorumKaynagi)
    {
        try
        {
            var tarih = DateTimeOffset.Now;
            string klasor = Path.Combine(Klasor, $"{tarih:yyyyMMdd-HHmmss}-{h.CizimOzeti[..8]}");
            for (int i = 2; Directory.Exists(klasor); i++) klasor = Path.Combine(Klasor, $"{tarih:yyyyMMdd-HHmmss}-{h.CizimOzeti[..8]}-{i}");
            Directory.CreateDirectory(klasor);
            GuvenliDosyaYazmaServisi.Yaz(Path.Combine(klasor, "ozet.json"), h.OzetJson);
            GuvenliDosyaYazmaServisi.Yaz(Path.Combine(klasor, "yorum.json"), yorumJson);
            if (kontrolJson is not null) GuvenliDosyaYazmaServisi.Yaz(Path.Combine(klasor, "kontrol.json"), kontrolJson);
            if (kontrolJson is not null && kontrolPaketi is not null) GuvenliDosyaYazmaServisi.Yaz(Path.Combine(klasor, KontrolPaketiDosyasi), kontrolPaketi);
            if (sonuc.PaketMetni is not null) GuvenliDosyaYazmaServisi.Yaz(Path.Combine(klasor, "paket.txt"), sonuc.PaketMetni);
            var binalar = new List<AkilliArsivBinasi>();
            for (int i = 0; i < sonuc.Binalar.Count; i++)
            {
                string dosya = $"uretilen-{i + 1}.e4bina";
                Kopyala(sonuc.Binalar[i].Geometri, Path.Combine(klasor, dosya), sonuc.Binalar[i].Ad);
                binalar.Add(new AkilliArsivBinasi
                {
                    Ad = sonuc.Binalar[i].Ad, UretilenDosya = dosya,
                    KontrolMaddesi = sonuc.KontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi && sonuc.Binalar[i].Geometri.Katlar.Contains(k.Kat)),
                });
            }
            KayitYaz(klasor, new AkilliArsivKaydi
            {
                Tarih = tarih, KaynakAdi = Path.GetFileName(h.KaynakYolu), KaynakYolu = Path.GetFullPath(h.KaynakYolu), CizimOzeti = h.CizimOzeti,
                YorumTalimati = TalimatSurumu.Yorum, KontrolTalimati = TalimatSurumu.Kontrol, YorumKaynagi = yorumKaynagi,
                Effort = o.Effort, KontrolYapildi = kontrolJson is not null,
                Cagrilar = sonuc.Cagrilar.Select(c => new AkilliArsivCagrisi(c.Asama, c.Kaynak, c.Model, c.Giris, c.Cikis, Math.Round(c.Tutar, 4), Math.Round(c.Sure.TotalSeconds, 1), c.Onbellek)).ToList(),
                Olcutler = sonuc.Olcutler ?? new AkilliOlcutler(), Binalar = binalar, Notlar = sonuc.Notlar.Take(200).ToList(),
            });
            return klasor;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>
    /// Kullanıcının M50'de kaydettiği modeli arşive "düzeltilmiş" olarak ekler ve üretilen modelle farkını yazar
    /// (plan §6: her kullanıcı düzeltmesi bir test örneğine dönüşür). Her kayıtta üzerine yazılır; son hali geçerlidir.
    /// </summary>
    public static BinaFarki? DuzeltmeyiKaydet(string kayitKlasoru, int binaSirasi, BinaGeometri duzeltilmis, int bakilanMadde)
    {
        try
        {
            var kayit = Oku(kayitKlasoru);
            if (binaSirasi < 0 || binaSirasi >= kayit.Binalar.Count) return null;
            var b = kayit.Binalar[binaSirasi];
            var uretilen = BinaGeometriServisi.Ac(Path.Combine(kayitKlasoru, b.UretilenDosya));
            string dosya = $"duzeltilmis-{binaSirasi + 1}.e4bina";
            Kopyala(duzeltilmis, Path.Combine(kayitKlasoru, dosya), duzeltilmis.BinaAdi);
            var fark = BinaFarki.Hesapla(uretilen, duzeltilmis);
            GuvenliDosyaYazmaServisi.Yaz(Path.Combine(kayitKlasoru, $"fark-{binaSirasi + 1}.txt"),
                fark.Ozet() + Environment.NewLine + string.Join(Environment.NewLine, fark.Ayrinti));
            var binalar = kayit.Binalar.ToList();
            binalar[binaSirasi] = b with
            {
                DuzeltilmisDosya = dosya, DuzeltmeTarihi = DateTimeOffset.Now, FarkToplami = fark.Toplam, FarkOzeti = fark.Ozet(), BakilanMadde = bakilanMadde,
            };
            KayitYaz(kayitKlasoru, kayit with { Binalar = binalar });
            return fark;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return null; }
    }

    /// Modeli, bellekteki nesnenin dosya yolunu ve revizyonunu değiştirmeden ayrı bir dosyaya yazar.
    private static void Kopyala(BinaGeometri geo, string yol, string binaAdi)
    {
        string? eskiYol = geo.DosyaYolu;
        int eskiRev = geo.GeometriRevizyon;
        string eskiAd = geo.BinaAdi;
        try
        {
            if (string.IsNullOrWhiteSpace(geo.BinaAdi)) geo.BinaAdi = binaAdi;
            BinaGeometriServisi.Kaydet(geo, yol);
        }
        finally
        {
            geo.DosyaYolu = eskiYol;
            geo.GeometriRevizyon = eskiRev;
            geo.BinaAdi = eskiAd;
        }
    }

    public static string KayitSatiri(string klasor, AkilliArsivKaydi k)
    {
        var c = CultureInfo.GetCultureInfo("tr-TR");
        int duzeltilen = k.Binalar.Count(b => b.DuzeltilmisDosya is not null);
        return $"{Path.GetFileName(klasor)}  {k.KaynakAdi}  {k.Tarih.ToString("yyyy-MM-dd HH:mm", c)}  {k.YorumTalimati}  " +
               $"{k.Binalar.Count} yapı, {duzeltilen} düzeltilmiş" + (File.Exists(k.KaynakYolu) ? "" : "  [kaynak çizim yok]");
    }
}
