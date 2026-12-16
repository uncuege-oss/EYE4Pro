using System.Reflection;
using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;

// M50 akıllı içe aktarma Faz 2: YORUM sözleşmesi ve yerel denetim regresyonu. API'ye çıkmaz.
int gecen = 0, kalan = 0;
void Kontrol(bool kosul, string ad)
{
    if (kosul) { gecen++; Console.WriteLine($"  ✓ {ad}"); }
    else { kalan++; Console.WriteLine($"  ✗ {ad}"); }
}

Console.WriteLine("Şema");
using (var sema = JsonDocument.Parse(CizimYorumuSozlesmesi.Sema))
{
    var sorunlar = new List<string>();
    void Gez(JsonElement e, string yol)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            if (e.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "object")
            {
                if (!e.TryGetProperty("additionalProperties", out var ap) || ap.ValueKind != JsonValueKind.False)
                    sorunlar.Add($"{yol}: additionalProperties false değil");
                var ozellikler = e.GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(x => x).ToList();
                var zorunlu = e.GetProperty("required").EnumerateArray().Select(x => x.GetString()!).OrderBy(x => x).ToList();
                if (!ozellikler.SequenceEqual(zorunlu)) sorunlar.Add($"{yol}: required ≠ properties");
            }
            foreach (var y in new[] { "minimum", "maximum", "minLength", "maxLength", "minItems", "maxItems", "pattern" })
                if (e.TryGetProperty(y, out _)) sorunlar.Add($"{yol}: desteklenmeyen kısıt {y}");
            foreach (var p in e.EnumerateObject()) Gez(p.Value, yol + "/" + p.Name);
        }
        else if (e.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (var x in e.EnumerateArray()) Gez(x, $"{yol}[{i++}]");
        }
    }
    Gez(sema.RootElement, "#");
    Kontrol(sorunlar.Count == 0, "Şema yapılandırılmış çıktı kurallarına uyuyor (kapalı nesne, tüm alanlar zorunlu, sayı/metin kısıtı yok)" +
        (sorunlar.Count > 0 ? ": " + string.Join("; ", sorunlar) : ""));

    var kokAlanlari = sema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(x => x);
    var kayitAlanlari = typeof(CizimYorumu).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).OrderBy(x => x);
    Kontrol(kokAlanlari.SequenceEqual(kayitAlanlari), "Şema kök alanları CizimYorumu kaydıyla birebir aynı");
}
Kontrol(CizimYorumuSozlesmesi.KullaniciMesaji("{}").Contains("<cizim_ozeti>\n{}\n</cizim_ozeti>"), "Özet kullanıcı mesajında etiketle sarılı");

// Yeşilova biçiminde küçük bir özet.
const string ozet = """
{"Birim":{"OnerilenMetreBirim":0.01},
 "Cerceveler":[{"Id":"C6","Katman":"PAFTA"},{"Id":"C7","Katman":"PAFTA"},{"Id":"C11","Katman":"PAFTA"},{"Id":"C1","Katman":"PAFTA"}],
 "Kumeler":[{"Id":"F3"}],
 "Katmanlar":[{"Ad":"00-Net Piyes Alani"},{"Ad":"TEFRIS","Bloklar":["AAkol ×489"]},{"Ad":"PEKA"},{"Ad":"DIMPK"},{"Ad":"TEXT"},{"Ad":"gorhidden"},{"Ad":"KOT"}],
 "Bloklar":[{"Ad":"AAMAHAL","Katmanlar":["TEXT"],"Attributeler":["MAHAL: TEMİZLİK ODASI / 4.42 m²","MAHNO: 106"]},
            {"Ad":"AAkapi180lik","Katmanlar":["PEKA"]}],
 "EtiketGruplari":[{"Tur":"dograma","Katman":"DIMPK","Blok":"PK ELIPS","AttributeSirasi":"KOD | BOY | EN"},
                   {"Tur":"mahal","Katman":"TEXT","Blok":"AAMAHAL","AttributeSirasi":"MAHAL | MAHAL | MAHNO"},
                   {"Tur":"kot","Katman":"KOT","Blok":"AAM-M_KOT PLAN","AttributeSirasi":"KOT"}],
 "AciklikGruplari":[{"Blok":"AAmuhamnmetYazisiz 100luk Dis Kapi","Katman":"PEKA"}],
 "YayGruplari":[{"Katman":"gorhidden"}]}
""";

CizimYorumu Yorum(Func<CizimYorumu, CizimYorumu>? degistir = null)
{
    var y = new CizimYorumu
    {
        Birim = new("cm", "yuksek", "Alan ve kapı kanıtı."),
        Paftalar =
        [
            new("C6", "kat_plani", "Bodrum Kat", -1, -5.0, "", "yuksek", "848.00 / -5.00 kotları."),
            new("C7", "kat_plani", "Zemin Kat", 0, 0.5, "", "yuksek", "+0.50 kotu."),
            new("C11", "kat_plani", "1. Kat", 1, 6.0, "", "orta", "+6.00 kotu."),
            new("C1", "cati_plani", "Çatı", 0, null, "", "yuksek", "ÇATI PLANI başlığı."),
        ],
        OdaKaynagi = new("kapali_poligon_katmani", ["00-Net Piyes Alani"], [], "yuksek", "109/109 etiketli."),
        AdKaynagi = new("blok_attribute", "AAMAHAL", "MAHAL", "MAHNO", "MAHAL#2", [], "yuksek", "Mahal bloğu."),
        Aciklik = new([new("AAmuhamnmetYazisiz 100luk Dis Kapi", "kapi"), new("AAkapi180lik", "kapi")], ["gorhidden"],
            new("blok_attribute", "PK ELIPS", "DIMPK", "KOD", "EN", "BOY"), "orta", "Kapı blokları ve doğrama etiketleri."),
        Kotlar = new("blok_attribute", "AAM-M_KOT PLAN", "KOT", [], "Kot bloğu."),
        Yoksay = new(["TEFRIS"], ["AAkol"]),
        Notlar = [],
    };
    return degistir is null ? y : degistir(y);
}

Console.WriteLine("Yerel denetim");
var dogru = CizimYorumuDogrulayici.Denetle(Yorum(), ozet);
Kontrol(dogru.Gecerli && dogru.Uyarilar.Count == 0, "Doğru yorum geçerli, uyarısız" + string.Concat(dogru.Hatalar.Concat(dogru.Uyarilar).Select(x => " | " + x)));

var uydurma = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { OdaKaynagi = y.OdaKaynagi with { Katmanlar = ["A-ROOM"] } }), ozet);
Kontrol(!uydurma.Gecerli && uydurma.Hatalar.Any(h => h.Contains("'A-ROOM' katmanı")), "Uydurma katman adı hata");
var harf = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { OdaKaynagi = y.OdaKaynagi with { Katmanlar = ["00-NET PIYES ALANI"] } }), ozet);
Kontrol(!harf.Gecerli, "Büyük/küçük harfi farklı katman adı hata (birebir yazım şart)");
var blok = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Aciklik = y.Aciklik with { Bloklar = [new("DOOR-90", "kapi")] } }), ozet);
Kontrol(!blok.Gecerli && blok.Hatalar.Any(h => h.Contains("'DOOR-90' bloğu")), "Uydurma blok adı hata");
var kimlik = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("C99", "kesit", "", 0, null, "", "dusuk", "")] }), ozet);
Kontrol(!kimlik.Gecerli && kimlik.Hatalar.Any(h => h.Contains("'C99'")), "Olmayan pafta kimliği hata");
var etiket = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { AdKaynagi = y.AdKaynagi with { AdEtiketi = "ROOMNAME" } }), ozet);
Kontrol(!etiket.Gecerli && etiket.Hatalar.Any(h => h.Contains("'ROOMNAME' attribute")), "Olmayan attribute etiketi hata");
Kontrol(dogru.Gecerli, "Tekrarlı attribute için MAHAL#2 yazımı kabul");
var katmandanBlok = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Yoksay = new(["TEFRIS"], ["AAkol"]) }), ozet);
Kontrol(katmandanBlok.Gecerli, "Yalnız katman özetinde geçen blok ('AAkol ×489') tanınır");

var birim = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Birim = new("mm", "dusuk", "") }), ozet);
Kontrol(birim.Gecerli && birim.Uyarilar.Any(u => u.Contains("yerel kanıt 'cm'")), "Yerel kanıtla çelişen birim uyarı (hata değil)");
var cift = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("F3", "kat_plani", "Zemin", 0, 0.5, "", "dusuk", "")] }), ozet);
Kontrol(cift.Gecerli && cift.Uyarilar.Any(u => u.Contains("kat sırası 0")), "Aynı yapıda aynı kat sırası iki kez uyarı");
var ikiYapi = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("F3", "kat_plani", "Havuz Zemin", 0, 0.5, "Havuz", "orta", "")] }), ozet);
Kontrol(ikiYapi.Gecerli && ikiYapi.Uyarilar.Count == 0, "Farklı yapının zemin katı uyarı vermez");
var tekrar = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, y.Paftalar[0]] }), ozet);
Kontrol(tekrar.Uyarilar.Any(u => u.Contains("birden çok kez")), "Aynı pafta iki kez uyarı");
var katYok = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [y.Paftalar[3]] }), ozet);
Kontrol(!katYok.Gecerli, "Hiç kat planı yoksa hata");
var duvar = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { OdaKaynagi = new("duvar_boslugu", [], [], "dusuk", "") }), ozet);
Kontrol(!duvar.Gecerli, "Duvar boşluğu stratejisinde duvar katmanı zorunlu");
var celiski = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Yoksay = new(["00-Net Piyes Alani"], []) }), ozet);
Kontrol(!celiski.Gecerli, "Hem oda kaynağı hem yoksayılan katman hata");

Console.WriteLine("Okuma");
string json = JsonSerializer.Serialize(Yorum());
var geri = CizimYorumuSozlesmesi.Oku(json);
Kontrol(geri.Paftalar.Count == 4 && geri.Paftalar[3].TabanKotuM is null && geri.Aciklik.DogramaEtiketi?.KodEtiketi == "KOD", "Yorum JSON'u geri okunur (null kot, iç içe nesne)");
string nullDograma = json.Replace(JsonSerializer.Serialize(Yorum().Aciklik.DogramaEtiketi), "null");
Kontrol(CizimYorumuSozlesmesi.Oku(nullDograma).Aciklik.DogramaEtiketi is null, "Doğrama etiketi null olabilir");
bool eksikAlanReddedildi;
try { CizimYorumuSozlesmesi.Oku("""{"Birim":{"Secim":"cm","Guven":"yuksek","Gerekce":""}}"""); eksikAlanReddedildi = false; }
catch (JsonException) { eksikAlanReddedildi = true; }
Kontrol(eksikAlanReddedildi, "Zorunlu alanı eksik yorum reddedilir");

Console.WriteLine();
Console.WriteLine($"BinaYorum regresyonu: {gecen}/{gecen + kalan} geçti");
return kalan == 0 ? 0 : 1;
