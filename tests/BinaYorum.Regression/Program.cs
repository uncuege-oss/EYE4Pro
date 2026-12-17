using System.Reflection;
using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

// M50 akıllı içe aktarma Faz 2: YORUM sözleşmesi ve yerel denetim regresyonu. API'ye çıkmaz.
int gecen = 0, kalan = 0;
void Kontrol(bool kosul, string ad)
{
    if (kosul) { gecen++; Console.WriteLine($"  ✓ {ad}"); }
    else { kalan++; Console.WriteLine($"  ✗ {ad}"); }
}

List<string> SemaSorunlari(JsonDocument sema)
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
    return sorunlar;
}

Console.WriteLine("Şema");
using (var sema = JsonDocument.Parse(CizimYorumuSozlesmesi.Sema))
{
    var sorunlar = SemaSorunlari(sema);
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
 "Cerceveler":[{"Id":"C6","Katman":"PAFTA"},{"Id":"C7","Katman":"PAFTA","Sinirlar":[0,0,1000,1000]},{"Id":"C11","Katman":"PAFTA"},{"Id":"C1","Katman":"PAFTA"}],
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
            new("C6", "kat_plani", "Bodrum Kat", -1, -5.0, "", null, "yuksek", "848.00 / -5.00 kotları."),
            new("C7", "kat_plani", "Zemin Kat", 0, 0.5, "", null, "yuksek", "+0.50 kotu."),
            new("C11", "kat_plani", "1. Kat", 1, 6.0, "", null, "orta", "+6.00 kotu."),
            new("C1", "cati_plani", "Çatı", 0, null, "", null, "yuksek", "ÇATI PLANI başlığı."),
        ],
        OdaKaynagi = new("kapali_poligon_katmani", ["00-Net Piyes Alani"], ["PEKA"], "yuksek", "109/109 etiketli."),
        AdKaynagi = new("blok_attribute", [new("AAMAHAL", "MAHAL", "MAHNO", "MAHAL#2")], [], "yuksek", "Mahal bloğu."),
        Aciklik = new([new("AAmuhamnmetYazisiz 100luk Dis Kapi", "kapi"), new("AAkapi180lik", "kapi")], ["gorhidden"],
            [new("blok_attribute", "PK ELIPS", "DIMPK", "KOD", "EN", "BOY")], "orta", "Kapı blokları ve doğrama etiketleri."),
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
var kimlik = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("C99", "kesit", "", 0, null, "", null, "dusuk", "")] }), ozet);
Kontrol(!kimlik.Gecerli && kimlik.Hatalar.Any(h => h.Contains("'C99'")), "Olmayan pafta kimliği hata");
var etiket = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { AdKaynagi = y.AdKaynagi with { Bloklar = [new("AAMAHAL", "ROOMNAME", "MAHNO", "")] } }), ozet);
Kontrol(!etiket.Gecerli && etiket.Hatalar.Any(h => h.Contains("'ROOMNAME' attribute")), "Olmayan attribute etiketi hata");
Kontrol(dogru.Gecerli, "Tekrarlı attribute için MAHAL#2 yazımı kabul");
var katmandanBlok = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Yoksay = new(["TEFRIS"], ["AAkol"]) }), ozet);
Kontrol(katmandanBlok.Gecerli, "Yalnız katman özetinde geçen blok ('AAkol ×489') tanınır");

var birim = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Birim = new("mm", "dusuk", "") }), ozet);
Kontrol(birim.Gecerli && birim.Uyarilar.Any(u => u.Contains("yerel kanıt 'cm'")), "Yerel kanıtla çelişen birim uyarı (hata değil)");
var cift = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("F3", "kat_plani", "Zemin", 0, 0.5, "", null, "dusuk", "")] }), ozet);
Kontrol(cift.Gecerli && cift.Uyarilar.Any(u => u.Contains("kat sırası 0")), "Aynı yapıda aynı kat sırası iki kez uyarı");
var ikiYapi = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, new("F3", "kat_plani", "Havuz Zemin", 0, 0.5, "Havuz", null, "orta", "")] }), ozet);
Kontrol(ikiYapi.Gecerli && ikiYapi.Uyarilar.Count == 0, "Farklı yapının zemin katı uyarı vermez");
var tekrar = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [.. y.Paftalar, y.Paftalar[0]] }), ozet);
Kontrol(tekrar.Uyarilar.Any(u => u.Contains("bölge verilmedi")), "Bölgesiz aynı pafta iki kez uyarı");
var ikiBolge = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [
    y.Paftalar[1] with { Bolge = [0, 0, 400, 1000], Bina = "Spor" },
    y.Paftalar[1] with { Bolge = [500, 0, 1000, 1000], Bina = "Kütüphane" }] }), ozet);
Kontrol(ikiBolge.Gecerli && ikiBolge.Uyarilar.Count == 0, "Bir pafta iki yapı: ayrı bölgelerle geçerli, uyarısız" +
    string.Concat(ikiBolge.Hatalar.Concat(ikiBolge.Uyarilar).Select(x => " | " + x)));
var tersBolge = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [y.Paftalar[1] with { Bolge = [400, 0, 0, 1000] }] }), ozet);
Kontrol(!tersBolge.Gecerli, "Bozuk bölge (min > max) hata");
var disBolge = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [y.Paftalar[1] with { Bolge = [5000, 0, 6000, 1000] }] }), ozet);
Kontrol(!disBolge.Gecerli && disBolge.Hatalar.Any(h => h.Contains("paftanın dışında")), "Pafta dışındaki bölge hata");
var ikiMahal = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { AdKaynagi = y.AdKaynagi with {
    Bloklar = [.. y.AdKaynagi.Bloklar, new("AAM-MAHAL", "MAHAL", "MAHNO", "MAHAL#2")] } }), ozet);
Kontrol(ikiMahal.Hatalar.Count == 1 && ikiMahal.Hatalar[0].Contains("'AAM-MAHAL' bloğu"), "Listedeki her mahal bloğu ayrı denetlenir");
var bosMahal = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { AdKaynagi = y.AdKaynagi with { Bloklar = [new("AAMAHAL", "", "", "MAHAL#2")] } }), ozet);
Kontrol(!bosMahal.Gecerli, "Ne ad ne numara etiketi olan mahal bloğu hata");
var duvarsiz = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { OdaKaynagi = y.OdaKaynagi with { DuvarKatmanlari = [] } }), ozet);
Kontrol(duvarsiz.Gecerli && duvarsiz.Uyarilar.Any(u => u.Contains("duvar katmanı verilmedi")), "Poligon stratejisinde duvar katmanı yoksa uyarı");
var katYok = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Paftalar = [y.Paftalar[3]] }), ozet);
Kontrol(!katYok.Gecerli, "Hiç kat planı yoksa hata");
var duvar = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { OdaKaynagi = new("duvar_boslugu", [], [], "dusuk", "") }), ozet);
Kontrol(!duvar.Gecerli, "Duvar boşluğu stratejisinde duvar katmanı zorunlu");
var celiski = CizimYorumuDogrulayici.Denetle(Yorum(y => y with { Yoksay = new(["00-Net Piyes Alani"], []) }), ozet);
Kontrol(!celiski.Gecerli, "Hem oda kaynağı hem yoksayılan katman hata");

Console.WriteLine("Okuma");
string json = JsonSerializer.Serialize(Yorum());
var geri = CizimYorumuSozlesmesi.Oku(json);
Kontrol(geri.Paftalar.Count == 4 && geri.Paftalar[3].TabanKotuM is null && geri.Paftalar[0].Bolge is null &&
    geri.Aciklik.DogramaEtiketleri.Single().KodEtiketi == "KOD" && geri.AdKaynagi.Bloklar.Single().AlanEtiketi == "MAHAL#2",
    "Yorum JSON'u geri okunur (null kot ve bölge, iç içe listeler)");
// Faz 2'de kaydedilen sürüm 1 biçimi: tek mahal bloğu, tek doğrama etiketi, bölgesiz pafta.
var v1 = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
foreach (var p in v1["Paftalar"]!.AsArray()) p!.AsObject().Remove("Bolge");
var adV1 = v1["AdKaynagi"]!.AsObject();
adV1.Remove("Bloklar");
adV1["Blok"] = "AAMAHAL"; adV1["AdEtiketi"] = "MAHAL"; adV1["NoEtiketi"] = "MAHNO"; adV1["AlanEtiketi"] = "MAHAL#2";
var acV1 = v1["Aciklik"]!.AsObject();
acV1["DogramaEtiketi"] = acV1["DogramaEtiketleri"]![0]!.DeepClone();
acV1.Remove("DogramaEtiketleri");
var yukseltilen = CizimYorumuSozlesmesi.Oku(v1.ToJsonString());
Kontrol(yukseltilen.AdKaynagi.Bloklar.Single() == new YorumMahalBlogu("AAMAHAL", "MAHAL", "MAHNO", "MAHAL#2") &&
    yukseltilen.Aciklik.DogramaEtiketleri.Single().Blok == "PK ELIPS" && yukseltilen.Paftalar.All(p => p.Bolge is null) &&
    CizimYorumuDogrulayici.Denetle(yukseltilen, ozet).Gecerli, "Sürüm 1 yorumu sürüm 2'ye yükseltilerek okunur");
acV1["DogramaEtiketi"] = null;
Kontrol(CizimYorumuSozlesmesi.Oku(v1.ToJsonString()).Aciklik.DogramaEtiketleri.Count == 0, "Sürüm 1'de null doğrama etiketi boş liste olur");
bool eksikAlanReddedildi;
try { CizimYorumuSozlesmesi.Oku("""{"Birim":{"Secim":"cm","Guven":"yuksek","Gerekce":""}}"""); eksikAlanReddedildi = false; }
catch (JsonException) { eksikAlanReddedildi = true; }
Kontrol(eksikAlanReddedildi, "Zorunlu alanı eksik yorum reddedilir");

Console.WriteLine("Strateji motoru (sentetik DXF, cm)");
{
    var dxf = new netDxf.DxfDocument();
    netDxf.Entities.Polyline2D Kutu(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, true) { Layer = new netDxf.Tables.Layer(katman) };
    var mahal = new netDxf.Blocks.Block("MAHAL");
    foreach (var tag in new[] { "AD", "NO", "ALAN" }) mahal.AttributeDefinitions.Add(new netDxf.Entities.AttributeDefinition(tag));
    // Tek kanat: menteşe tabanda, kapalı kanat +X boyunca 90 cm; kasa çizgileri kutuyu 110 cm'ye büyütür.
    var kapi = new netDxf.Blocks.Block("KAPI");
    kapi.Entities.Add(new netDxf.Entities.Arc(netDxf.Vector2.Zero, 90, 0, 90));
    kapi.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(0, 0), new netDxf.Vector2(0, 90)));
    kapi.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(-10, -10), new netDxf.Vector2(-10, 10)));
    kapi.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(100, -10), new netDxf.Vector2(100, 10)));
    // Çift kanat: 60 + 60 cm, menteşeler karşılıklı kasalarda.
    var ciftBlok = new netDxf.Blocks.Block("CIFT");
    ciftBlok.Entities.Add(new netDxf.Entities.Arc(netDxf.Vector2.Zero, 60, 0, 90));
    ciftBlok.Entities.Add(new netDxf.Entities.Arc(new netDxf.Vector2(120, 0), 60, 90, 180));
    ciftBlok.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(-15, -10), new netDxf.Vector2(135, -10)));
    // Pencere: 100 × 20 cm, uzun eksen yerel X.
    var pen = new netDxf.Blocks.Block("PEN");
    pen.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(0, 0), new netDxf.Vector2(100, 0)));
    pen.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(0, 20), new netDxf.Vector2(100, 20)));
    var dog = new netDxf.Blocks.Block("DOG");
    foreach (var tag in new[] { "KOD", "EN", "BOY" }) dog.AttributeDefinitions.Add(new netDxf.Entities.AttributeDefinition(tag));

    void Ekle(netDxf.Blocks.Block b, double x, double y, double aci, string katman, params (string Tag, string Deger)[] degerler)
    {
        var ins = new netDxf.Entities.Insert(b, new netDxf.Vector3(x, y, 0)) { Rotation = aci, Layer = new netDxf.Tables.Layer(katman) };
        foreach (var a in ins.Attributes)
            foreach (var d in degerler) if (a.Tag == d.Tag) a.Value = d.Deger;
        dxf.Entities.Add(ins);
    }
    for (int kat = 0; kat < 2; kat++)
    {
        double ox = kat * 4000;
        dxf.Entities.Add(Kutu(ox, 0, ox + 3000, 2000, "PAFTA"));
        dxf.Entities.Add(Kutu(ox + 100, 100, ox + 600, 500, "ODA"));     // A: 5 × 4 m
        dxf.Entities.Add(Kutu(ox + 620, 100, ox + 1020, 500, "ODA"));    // B: 4 × 4 m, 20 cm duvar
        Ekle(mahal, ox + 350, 300, 0, "MAHAL", ("AD", "OFİS"), ("NO", $"{kat}01"), ("ALAN", "20.00 m²"));
        Ekle(mahal, ox + 820, 300, 0, "MAHAL", ("AD", "ARŞİV"), ("NO", $"{kat}02"), ("ALAN", "16.00"));
        Ekle(kapi, ox + 600, 250, 90, "KAPI");                               // A–B arası, y 250 → 340
        Ekle(ciftBlok, ox + 200, 100, 0, "KAPI");                                // A alt cephesi, x 200 → 320
        Ekle(dog, ox + 560, 300, 0, "DIMPK", ("KOD", "K1"), ("EN", "90"), ("BOY", "210"));
    }
    // 1. katta 60 cm'lik kalın iç duvar: M08 bölmeyi duvar eksenine taşır, pencere oda yüzünde kalır.
    dxf.Entities.Add(Kutu(4000 + 1080, 100, 4000 + 1480, 500, "ODA"));
    Ekle(mahal, 4000 + 1280, 300, 0, "MAHAL", ("AD", "WC"), ("NO", "103"), ("ALAN", "16"));
    Ekle(pen, 4000 + 1040, 300, 90, "PENCERE");
    // 1. katta B odasının alt duvarından 1 m uzakta kalmış kapı: oturmaz, KONTROL adayı olur.
    Ekle(kapi, 4000 + 700, 0, 0, "KAPI");
    // Zemin katta poligonu çizilmemiş, yalnız duvarla kapanan mahal: duvar boşluğundan tamamlanmalı.
    dxf.Entities.Add(Kutu(100, 520, 600, 900, "DUVAR"));
    Ekle(mahal, 350, 710, 0, "MAHAL", ("AD", "DEPO"), ("NO", "003"), ("ALAN", "19"));

    var yorum = new CizimYorumu
    {
        Birim = new("cm", "yuksek", ""),
        Paftalar =
        [
            new("C1", "kat_plani", "Zemin Kat", 0, 0.0, "", null, "yuksek", ""),
            new("C2", "kat_plani", "1. Kat", 1, 3.2, "", null, "yuksek", ""),
        ],
        OdaKaynagi = new("kapali_poligon_katmani", ["ODA"], ["DUVAR"], "yuksek", ""),
        AdKaynagi = new("blok_attribute", [new("MAHAL", "AD", "NO", "ALAN")], [], "yuksek", ""),
        Aciklik = new([new("KAPI", "kapi"), new("CIFT", "kapi"), new("PEN", "pencere")], [], [new("blok_attribute", "DOG", "DIMPK", "KOD", "EN", "BOY")], "yuksek", ""),
        Kotlar = new("yok", "", "", [], ""),
        Yoksay = new([], []),
        Notlar = [],
    };
    var sonuc = CizimYorumuMotoru.Uygula(dxf, yorum);
    var denetim = CizimYorumuDogrulayici.Denetle(yorum, CizimOzetiServisi.Json(sonuc.Ozet));
    Kontrol(denetim.Gecerli, "Sentetik yorum kendi özetine göre geçerli" + string.Concat(denetim.Hatalar.Select(x => " | " + x)));
    var bina = sonuc.Binalar.Single();
    var geo = bina.Geometri;
    Kontrol(geo.Katlar.Select(k => k.Ad).SequenceEqual(["1. Kat", "Zemin Kat"]) && geo.Katlar[0].KatNo == 1,
        "Katlar üstten alta sıralanır (KatNo = sıra)");
    Kontrol(geo.Katlar.All(k => Math.Abs(k.KatYuksekligiM - 3.2) < 1e-6), "Kat yüksekliği ardışık kot farkından (3,20 m)");
    var zemin = geo.Katlar[1];
    var zRapor = bina.Katlar.Single(k => k.KatAdi == "Zemin Kat");
    Kontrol(zemin.Odalar.Any(o => o.Ad == "001 OFİS" && Math.Abs(o.AlanM2 - 20) < 0.01) && zemin.Odalar.Any(o => o.Ad == "002 ARŞİV"),
        "Oda adı mahal bloğundan 'No Ad' ve alan poligondan");
    Kontrol(zRapor.TamamlananOda == 1 && zemin.Odalar.Any(o => o.Ad == "003 DEPO" && Math.Abs(o.AlanM2 - 19) < 0.5),
        "Poligonu olmayan mahal duvar boşluğundan tamamlanır" + $" (tamamlanan {zRapor.TamamlananOda}; odalar: {string.Join(", ", zemin.Odalar.Select(o => $"{o.Ad} {o.AlanM2:0.#}"))})");
    var kapilar = zemin.Acikliklar.Where(a => !a.Kaynak.EndsWith("-yansima")).ToList();
    var tek = kapilar.FirstOrDefault(a => Math.Abs(a.Bas.X - a.Bit.X) < 0.01);
    Kontrol(tek is not null && Math.Abs(tek.GenislikM - 0.90) < 0.02,
        $"Tek kanat genişliği yaydan: 0,90 m (kutu 1,10 m) — bulunan {tek?.GenislikM:0.00}");
    var ciftKapi = kapilar.FirstOrDefault(a => Math.Abs(a.Bas.Y - a.Bit.Y) < 0.01);
    Kontrol(ciftKapi is not null && Math.Abs(ciftKapi.GenislikM - 1.20) < 0.02,
        $"Çift kanat genişliği iki menteşe arası: 1,20 m — bulunan {ciftKapi?.GenislikM:0.00}");
    Kontrol(tek is not null && tek.Kaynak == "yorum:K1" && Math.Abs(tek.YukseklikM - 2.10) < 0.01,
        "Doğrama etiketi açıklığa eşleşir (kod ve BOY yüksekliği)");
    Kontrol(zRapor.Yansima >= 1 && zemin.Acikliklar.Any(a => a.Kaynak == "yorum:K1-yansima"), "Ara duvardaki kapı komşu oda yüzüne yansıtılır");
    Kontrol(zRapor.YerlesmeyenAciklik == 0 && zRapor.YerlesmeyenMahalEtiketi == 0, "Zemin katta yerleşmeyen blok ya da mahal yok");
    Kontrol(geo.Katlar[0].Acikliklar.Count(a => a.Tip == BinaAciklikTipi.Pencere) == 2,
        "60 cm iç duvardaki pencere bir oda yüzüne oturur ve karşı yüze yansır");
    var m08 = Kst.Acoustics.Core.BuildingAcoustics.Geometry.BinaGeometriMekanAdapteri.Uygula(
        new Kst.Acoustics.Core.BuildingAcoustics.Models.BinaProje(), geo);
    Kontrol(m08.EslesmeyenAciklik == 0 && m08.AtananAciklik == geo.Katlar.Sum(k => k.Acikliklar.Count),
        $"M08 kuru çalıştırma: bütün açıklıklar bölmeye atanır ({m08.AtananAciklik} atandı, {m08.EslesmeyenAciklik} eşleşmedi)");

    Console.WriteLine("KONTROL paketi ve güvenlik ağı (Faz 4)");
    using (var ks = JsonDocument.Parse(CizimKontroluSozlesmesi.Sema))
    {
        var sorunlar = SemaSorunlari(ks);
        Kontrol(sorunlar.Count == 0, "KONTROL şeması yapılandırılmış çıktı kurallarına uyuyor" + (sorunlar.Count > 0 ? ": " + string.Join("; ", sorunlar) : ""));
        var islemler = ks.RootElement.GetProperty("properties").GetProperty("Duzeltmeler").GetProperty("items").GetProperty("properties")
            .GetProperty("Islem").GetProperty("enum").EnumerateArray().Select(x => x.GetString());
        Kontrol(islemler.SequenceEqual(CizimKontroluSozlesmesi.Islemler), "Şemadaki işlem listesi uygulayıcınınkiyle aynı");
    }
    var ustRapor = bina.Katlar.Single(k => k.KatAdi == "1. Kat");
    Kontrol(ustRapor.Adaylar.Count == 1 && ustRapor.YerlesmeyenAciklik == 1 && ustRapor.Adaylar[0].Tip == BinaAciklikTipi.Kapi &&
            Math.Abs(ustRapor.Adaylar[0].MesafeM - 1.0) < 0.05,
        $"Duvardan 1 m uzaktaki kapı oturmaz, gevşek toleransla aday olur (aday {ustRapor.Adaylar.Count}, mesafe {ustRapor.Adaylar.FirstOrDefault()?.MesafeM:0.00})");
    var ustKat = geo.Katlar[0];
    var aday = ustRapor.Adaylar.FirstOrDefault();
    Kontrol(aday is not null && ustKat.Odalar.Any(o => o.Poligon.Any(p => Math.Abs(p.Y - aday.Bas.Y) < 0.01)) && aday.Bas.Y >= -1e-6,
        "Aday ve etiket konumları katın normalize çerçevesinde (oda kenarıyla aynı Y)");
    Kontrol(zRapor.MahalEtiketleri.Count == 3 && zRapor.MahalEtiketleri.All(e => e.OdaId is not null && zemin.Odalar.Any(o => o.Id == e.OdaId)),
        "Zemin kattaki üç mahal etiketi düştükleri odayla kaydedilir");

    var paket = CizimKontrolPaketi.Olustur(sonuc);
    Kontrol(paket.Katlar.Select(k => k.Kod).SequenceEqual(["K1", "K2"]) && paket.Katlar[0].Kat == ustKat && paket.Katlar[0].Rapor == ustRapor,
        "Paket katları üstten alta K1, K2; kat raporu doğru kata bağlı");
    var k1 = paket.Katlar[0]; var k2 = paket.Katlar[1];
    string metin = paket.Metin();
    Kontrol(k1.Adaylar.ContainsKey("D1") && metin.Contains("D1 | kapi | 0.90 | KAPI") && metin.Contains("| 001 OFİS | 20 | 20 | 001 OFİS"),
        "Paket metni oda, açıklık ve aday satırlarını içerir");
    Kontrol(k2.Acikliklar.Values.All(a => !CizimKontrolPaketi.Yansima(a)) && k2.Acikliklar.Count == zemin.Acikliklar.Count(a => !CizimKontrolPaketi.Yansima(a)),
        "Açıklık kodları yalnız kaynak açıklıklara verilir (yansımalar kaynağıyla işlenir)");
    var png = CizimKontrolGorseli.Ciz(k1);
    int pw = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
    int ph = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
    Kontrol(png.Length > 1000 && png[1] == (byte)'P' && png[2] == (byte)'N' && png[3] == (byte)'G' && Math.Max(pw, ph) <= CizimKontrolGorseli.UzunKenar + 40 && Math.Max(pw, ph) >= 1000,
        $"Kat görüntüsü PNG, uzun kenar ≈{CizimKontrolGorseli.UzunKenar} px ({pw}×{ph})");

    string Kod(KontrolKati k, BinaOda o) => k.Odalar.First(x => x.Value == o).Key;
    string AKod(KontrolKati k, Func<BinaAciklik, bool> f) => k.Acikliklar.First(x => f(x.Value)).Key;
    var ofis = zemin.Odalar.Single(o => o.Ad == "001 OFİS");
    var arsiv = zemin.Odalar.Single(o => o.Ad == "002 ARŞİV");
    var depo = zemin.Odalar.Single(o => o.Ad == "003 DEPO");
    ofis.Ad = "Oda 1"; // adı kaybolmuş oda: KONTROL etiketten geri vermeli
    string k1Kapi = AKod(k2, a => a.Kaynak == "yorum:K1");
    string ciftKod = AKod(k2, a => a.Kaynak != "yorum:K1" && Math.Abs(a.Bas.Y - a.Bit.Y) < 0.01);
    KontrolDuzeltmesi D(string islem, string kat, string hedef, string deger = "", string guven = "yuksek") => new(islem, kat, hedef, deger, guven, "test");
    var cevap = new KontrolCevabi
    {
        Duzeltmeler =
        [
            D("oda_adi", "K2", Kod(k2, ofis), "001  ofis"),               // 0 uygulanır: boşluk/harf farkı tolere, ad etiketten yazılır
            D("oda_adi", "K2", Kod(k2, arsiv), "UYDURMA"),                 // 1 red: etiket yok
            D("oda_adi", "K2", Kod(k2, depo), "002 ARŞİV"),                // 2 red: etiket uzak
            D("oda_degil", "K2", Kod(k2, arsiv)),                          // 3 red: hedef zaten kullanıldı (aynı hedefe ikinci öneri)
            D("oda_degil", "K1", Kod(k1, ustKat.Odalar.Single(o => o.Ad == "101 OFİS"))), // 4 red: odada mahal etiketi var
            D("aciklik_tipi", "K2", k1Kapi, "pencere"),                    // 5 red: K1 kodu
            D("aciklik_iptal", "K2", k1Kapi),                              // 6 red: aynı hedef (ikinci öneri)
            D("aciklik_tipi", "K2", ciftKod, "pencere"),                   // 7 uygulanır
            D("aday_ekle", "K1", "D1"),                                    // 8 uygulanır, M08'de eşleşir
            D("oda_adi", "K1", Kod(k1, ustKat.Odalar.Single(o => o.Ad == "102 ARŞİV")), "101 OFİS", "dusuk"), // 9 red: düşük güven
            D("aciklik_iptal", "K3", "A1"),                                // 10 red: kat yok
            D("aday_ekle", "K1", "D7"),                                    // 11 red: aday yok
        ],
        KontrolListesi = [new("K2", "R1", "elle bakılacak")],
        Ozet = "test",
    };
    var uyg = CizimKontrolUygulayici.Uygula(paket, cevap);
    var u = uyg.Sonuclar.Select(s => s.Uygulandi).ToList();
    Kontrol(u.SequenceEqual([true, false, false, false, false, false, false, true, true, false, false, false]),
        "Güvenlik ağı: 3 güvenli öneri uygulanır, 9 bozuk/çelişkili öneri reddedilir — " +
        string.Join(" ", uyg.Sonuclar.Select((s, i) => $"[{i}:{(s.Uygulandi ? "+" : "-")} {s.Aciklama}]")));
    Kontrol(ofis.Ad == "001 OFİS", "Oda adı modelin yazdığından değil, çizimdeki etiketten alınır");
    Kontrol(zemin.Odalar.Contains(depo) && zemin.Odalar.Contains(arsiv) && arsiv.Ad == "002 ARŞİV", "Reddedilen öneriler modeli değiştirmez");
    var ciftSon = k2.Acikliklar[ciftKod];
    Kontrol(ciftSon.Tip == BinaAciklikTipi.Pencere && k2.Acikliklar[k1Kapi].Tip == BinaAciklikTipi.Kapi && !k2.Acikliklar[k1Kapi].IptalEdildi,
        "Kodsuz açıklığın tipi değişir; doğrama kodlu açıklık korunur");
    Kontrol(ustKat.Acikliklar.Any(a => a.Kaynak == "kontrol-aday:KAPI") && uyg.M08.All(m => m.Sonra == 0),
        $"Eklenen aday duvara oturur ve M08'de eşleşir ({string.Join(", ", uyg.M08.Select(m => $"{m.Once}→{m.Sonra}"))})");
    Kontrol(uyg.KontrolListesi.Count == 1 + uyg.Reddedilen && uyg.KontrolListesi[0].Metin == "elle bakılacak",
        "Reddedilen her öneri kontrol listesine düşer, modelin maddeleri korunur");

    // Oda değil: etiketli ama yazılı alanı uymayan (birleşik) poligon da silinmez — Yeşilova KONTROL ölçümü.
    var paket4 = CizimKontrolPaketi.Olustur(CizimYorumuMotoru.Uygula(dxf, yorum));
    var z4 = paket4.Katlar[1];
    var birlesik = z4.Kat.Odalar.Single(o => o.Ad == "001 OFİS");
    var et = z4.Rapor.MahalEtiketleri.FindIndex(e => e.OdaId == birlesik.Id);
    z4.Rapor.MahalEtiketleri[et] = z4.Rapor.MahalEtiketleri[et] with { YaziliAlanM2 = 45 };
    var birlesikSonuc = CizimKontrolUygulayici.Uygula(paket4, new KontrolCevabi { Duzeltmeler = [D("oda_degil", "K2", Kod(z4, birlesik))], KontrolListesi = [], Ozet = "" });
    Kontrol(birlesikSonuc.Uygulanan == 0 && z4.Kat.Odalar.Contains(birlesik) && birlesikSonuc.KontrolListesi.Count == 1,
        "Etiketli oda, alanı uymasa da silinmez; kontrol listesine düşer — " + birlesikSonuc.Sonuclar[0].Aciklama);

    // Oda değil: etiketsiz oda kaldırılır, yüzü kalmayan açıklık iptal edilir; M08 temiz kalır.
    var paket2 = CizimKontrolPaketi.Olustur(CizimYorumuMotoru.Uygula(dxf, yorum));
    var z2 = paket2.Katlar[1];
    var bOda = z2.Kat.Odalar.Single(o => o.Ad == "002 ARŞİV");
    z2.Rapor.MahalEtiketleri.RemoveAll(e => e.OdaId == bOda.Id); // etiketi olmayan oda gibi
    var sil = CizimKontrolUygulayici.Uygula(paket2, new KontrolCevabi { Duzeltmeler = [D("oda_degil", "K2", Kod(z2, bOda))], KontrolListesi = [], Ozet = "" });
    Kontrol(sil.Uygulanan == 1 && !z2.Kat.Odalar.Contains(bOda) && sil.M08.All(m => m.Sonra == 0),
        $"Etiketsiz oda kaldırılır, M08 eşleşmeyen açıklık 0 kalır — {sil.Sonuclar[0].Aciklama}; M08 {string.Join(", ", sil.M08.Select(m => $"{m.Once}→{m.Sonra}"))}");

    // Duvara oturmayan aday M08 kuru çalıştırmasında geri alınır.
    var paket3 = CizimKontrolPaketi.Olustur(CizimYorumuMotoru.Uygula(dxf, yorum));
    var k31 = paket3.Katlar[0];
    var eski = k31.Adaylar["D1"];
    k31.Adaylar["D1"] = eski with { Bas = new(eski.Bas.X, eski.Bas.Y - 3), Bit = new(eski.Bit.X, eski.Bit.Y - 3) }; // 3 m dışarı kaydır
    var geriAl = CizimKontrolUygulayici.Uygula(paket3, new KontrolCevabi { Duzeltmeler = [D("aday_ekle", "K1", "D1")], KontrolListesi = [], Ozet = "" });
    Kontrol(geriAl.Uygulanan == 0 && !k31.Kat.Acikliklar.Any(a => a.Kaynak?.StartsWith("kontrol-aday") == true) && geriAl.Sonuclar[0].Aciklama.Contains("geri alındı"),
        "Duvara eşleşmeyen aday M08 kuru çalıştırmasında geri alınır");

    // ── Faz 5: akıllı içe aktarma hattı (sahte sağlayıcı, API'ye çıkmaz) ──
    Console.WriteLine("Akıllı içe aktarma hattı (Faz 5, sahte sağlayıcı)");
    string gecici = Path.Combine(Path.GetTempPath(), "eye4pro-akilli-test-" + Guid.NewGuid().ToString("N")[..8]);
    Directory.CreateDirectory(gecici);
    try
    {
        string dxfYolu = Path.Combine(gecici, "sentetik.dxf");
        dxf.Save(dxfYolu);
        var onbellek = new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YorumOnbellegi(Path.Combine(gecici, "onbellek"));
        string yorumJson = JsonSerializer.Serialize(yorum);
        string kontrolJson = JsonSerializer.Serialize(new KontrolCevabi
        {
            Duzeltmeler = [D("aday_ekle", "K1", "D1")],
            KontrolListesi = [new("K2", "R1", "elle bakılacak")],
            Ozet = "sahte kontrol",
        });
        var sahte = new SahteSaglayici(i => i.SemaAdi == "cizim_yorumu" ? yorumJson : kontrolJson);

        var h1 = await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.HazirlaAsync(dxfYolu, onbellek);
        var sec = new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaSecenekleri { Saglayici = sahte };
        Kontrol(h1.OnbellekYorumu is null && h1.OzetJson.Length > 100 && h1.EnFazlaTutar(sahte, sec) > 0,
            "Hazırlık: özet çıkar, önbellek boş, en fazla tutar pozitif");
        var s1 = await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.CalistirAsync(h1, sec, onbellek);
        Kontrol(sahte.Istekler.Count == 2 && sahte.Istekler[0].Gorseller.Count == 0 && sahte.Istekler[1].Gorseller.Count == 2 &&
                s1.Cagrilar.Count == 2 && s1.Cagrilar.All(c => !c.Onbellek && c.Tutar > 0),
            $"İlk yükleme: YORUM (görüntüsüz) + KONTROL (2 kat görüntüsü), iki ücretli kayıt — istek {sahte.Istekler.Count}");
        var g1 = s1.Binalar.Single().Geometri;
        var ust1 = g1.Katlar[0];
        Kontrol(g1.Katlar.Count == 2 && ust1.Acikliklar.Any(a => a.Kaynak == "kontrol-aday:KAPI"), "KONTROL düzeltmesi (aday_ekle) modele uygulanır");
        Kontrol(s1.KontrolListesi.Any(k => k.Tur == KontrolOgesiTuru.Uygulandi && k.Kat == ust1 && k.Konum is not null) &&
                s1.KontrolListesi.Any(k => k.Tur == KontrolOgesiTuru.KontrolMaddesi && k.Oda is not null && k.Kat == g1.Katlar[1]) &&
                s1.KontrolListesi.Any(k => k.Tur == KontrolOgesiTuru.Uyari && k.Metin.Contains("duvara oturmadı")),
            "Kontrol listesi: uygulanan düzeltme, modelin maddesi (odaya bağlı) ve yerel uyarı");
        Kontrol(g1.Katlar.All(k => k.IceriAktarimNotlari.FirstOrDefault()?.StartsWith("Akıllı içe aktarma") == true) &&
                g1.Katlar[1].IceriAktarimNotlari.Any(n => n.Contains("elle bakılacak")),
            "Çağrı özeti ve kontrol maddeleri kat notlarına yazılır");

        var h2 = await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.HazirlaAsync(dxfYolu, onbellek);
        var bos = new SahteSaglayici(_ => throw new InvalidOperationException("çağrılmamalı"));
        var sec2 = new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaSecenekleri { Saglayici = bos };
        var s2 = await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.CalistirAsync(h2, sec2, onbellek);
        Kontrol(h2.OnbellekYorumu is not null && h2.OnbellekKaynagi?.Contains("Sahte") == true && bos.Istekler.Count == 0 &&
                s2.Cagrilar.All(c => c.Onbellek) && s2.ToplamTutar == 0 && s2.Binalar[0].Geometri.Katlar[0].Acikliklar.Any(a => a.Kaynak == "kontrol-aday:KAPI"),
            "Aynı çizim yeniden yüklenince yorum ve kontrol önbellekten gelir; çağrı ve ücret yok, sonuç aynı");
        Kontrol(h2.EnFazlaTutar(bos, new() { Saglayici = bos, KontrolYap = false }) == 0, "Kayıtlı yorum + kontrol kapalı: tahmini tutar 0");
        Kontrol(h2.OnbellekKontrolu && h2.EnFazlaTutar(bos, new() { Saglayici = bos }) == 0 &&
                h2.EnFazlaTutar(bos, new() { Saglayici = bos, OnbellegiKullan = false }) > 0,
            "Yorum ve kontrol kayıtlıysa tahmini tutar 0; önbellek kapatılınca pozitif");

        // API anahtarı ayarı: DPAPI ile şifreli kayıt, geri okuma, maskeleme, silme (ortamda olmayan sahte değişkenle).
        string ayarYolu = Path.Combine(gecici, "yapay-zeka.json");
        const string sahteDegisken = "EYE4PRO_TEST_SAHTE_ANAHTAR";
        const string sahteAnahtar = "sk-test-0123456789abcdef";
        var ayar = new Kst.Acoustics.YapayZeka.YapayZekaAyarlari { VarsayilanSaglayici = "chatgpt", Effort = "low" };
        ayar.AnahtarAyarla(sahteDegisken, sahteAnahtar);
        ayar.Kaydet(ayarYolu);
        string dosyaMetni = File.ReadAllText(ayarYolu);
        var okunan = Kst.Acoustics.YapayZeka.YapayZekaAyarlari.Yukle(ayarYolu);
        var (bulunan, kaynak) = okunan.AnahtarBul(sahteDegisken);
        Kontrol(!dosyaMetni.Contains(sahteAnahtar) && bulunan == sahteAnahtar && kaynak == Kst.Acoustics.YapayZeka.YapayZekaAyarlari.AnahtarKaynagi.Ayar &&
                okunan.VarsayilanSaglayici == "chatgpt" && okunan.Effort == "low",
            "API anahtarı dosyaya şifreli yazılır, aynı kullanıcı geri okur; diğer ayarlar korunur");
        string maske = Kst.Acoustics.YapayZeka.YapayZekaAyarlari.Maskele(sahteAnahtar);
        Kontrol(!maske.Contains("0123456789"), $"Maskeli anahtar gövdeyi göstermez ({maske.Length} karakter)");
        okunan.AnahtarAyarla(sahteDegisken, null);
        okunan.Kaydet(ayarYolu);
        Kontrol(Kst.Acoustics.YapayZeka.YapayZekaAyarlari.Yukle(ayarYolu).AnahtarBul(sahteDegisken).Kaynak == Kst.Acoustics.YapayZeka.YapayZekaAyarlari.AnahtarKaynagi.Yok,
            "Silinen anahtar bulunmaz");

        var reddeden = new SahteSaglayici(_ => "", ret: true);
        bool redHata = false;
        try { await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.CalistirAsync(h2, new() { Saglayici = reddeden, OnbellegiKullan = false }, null); }
        catch (Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaHatasi ex) { redHata = ex.Message.Contains("reddetti"); }
        Kontrol(redHata, "Sağlayıcı reddederse anlaşılır hata, model kurulmaz");

        var uydurmaYorum = JsonSerializer.Serialize(yorum with { OdaKaynagi = yorum.OdaKaynagi with { Katmanlar = ["A-ROOM"] } });
        var uyduran = new SahteSaglayici(_ => uydurmaYorum);
        var temizOnbellek = new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YorumOnbellegi(Path.Combine(gecici, "onbellek2"));
        bool uymazHata = false;
        try { await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.CalistirAsync(h1, new() { Saglayici = uyduran, OnbellegiKullan = false }, temizOnbellek); }
        catch (Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaHatasi ex) { uymazHata = ex.Message.Contains("uymuyor"); }
        Kontrol(uymazHata && !Directory.Exists(temizOnbellek.Klasor), "Çizime uymayan yorum reddedilir ve önbelleğe yazılmaz");

        bool iptalEdildi = false;
        try { await Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.AkilliIceAktarmaServisi.CalistirAsync(h1, new() { Saglayici = sahte, OnbellegiKullan = false }, null, null, new CancellationToken(true)); }
        catch (OperationCanceledException) { iptalEdildi = true; }
        Kontrol(iptalEdildi, "İptal edilen içe aktarma OperationCanceledException ile durur");

        // ── Faz 6: kalite döngüsü (arşiv, ölçütler, fark, test koşucusu; API'ye çıkmaz) ──
        Console.WriteLine("Kalite döngüsü (Faz 6)");
        var testArsivi = new AkilliArsiv(Path.Combine(gecici, "arsiv"));
        var h3 = await AkilliIceAktarmaServisi.HazirlaAsync(dxfYolu, onbellek);
        var s3 = await AkilliIceAktarmaServisi.CalistirAsync(h3, new() { Saglayici = bos, Arsiv = testArsivi }, onbellek);
        string? kayitKlasoru = s3.ArsivKlasoru;
        var g3 = s3.Binalar[0].Geometri;
        Kontrol(kayitKlasoru is not null && new[] { "kayit.json", "ozet.json", "yorum.json", "kontrol.json", "uretilen-1.e4bina" }.All(f => File.Exists(Path.Combine(kayitKlasoru, f))) &&
                testArsivi.Kayitlar().Count == 1 && g3.DosyaYolu is null && g3.GeometriRevizyon == 0,
            "Yükleme arşive yazılır (özet, yorum, kontrol, üretilen model); bellekteki modelin yolu ve revizyonu değişmez");
        var kayit3 = AkilliArsiv.Oku(kayitKlasoru!);
        Kontrol(kayit3.YorumTalimati == TalimatSurumu.Yorum && kayit3.KontrolTalimati == TalimatSurumu.Kontrol && TalimatSurumu.Yorum.StartsWith("yorum-v2-") &&
                kayit3.KaynakYolu == Path.GetFullPath(dxfYolu) && kayit3.CizimOzeti == h3.CizimOzeti && kayit3.KontrolYapildi &&
                !Directory.GetFiles(kayitKlasoru!).Any(f => f.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)),
            $"Arşiv kaydı talimat sürümlerini ({TalimatSurumu.Yorum}, {TalimatSurumu.Kontrol}) ve kaynak yolunu taşır; çizim dosyası kopyalanmaz");
        var olc = s3.Olcutler!.Binalar.Single();
        int asilKapi = g3.Katlar.Sum(k => k.Acikliklar.Count(a => AkilliOlcum.Asil(a) && a.Tip == BinaAciklikTipi.Kapi));
        Kontrol(olc.Oda == g3.Katlar.Sum(k => k.Odalar.Count) && olc.Kapi == asilKapi && olc.Kat == 2 && kayit3.Olcutler.Binalar.Single().Oda == olc.Oda &&
                s3.Olcutler.UygulananDuzeltme == 1 && s3.Olcutler.TutarUsd == 0,
            $"Ölçütler: oda {olc.Oda}, adlı {olc.AdliOda}, kapı {olc.Kapi} (yansımasız), M08 eşleşmeyen {olc.M08Eslesmeyen}/{olc.M08Aciklik}");

        Kontrol(BinaFarki.Hesapla(g3, BinaGeometriServisi.Ac(Path.Combine(kayitKlasoru!, "uretilen-1.e4bina"))).Toplam == 0, "Aynı modelin farkı 0");
        var duz = BinaGeometriServisi.Ac(Path.Combine(kayitKlasoru!, "uretilen-1.e4bina"));
        var dk = duz.Katlar.OrderByDescending(k => k.Odalar.Count).First();
        var asiller = dk.Acikliklar.Where(AkilliOlcum.Asil).ToList();
        int beklenenSilinenOda = dk.Odalar.Count >= 2 ? 1 : 0;
        dk.Odalar[0].Ad = "ELLE ADLANDIRILDI";
        if (beklenenSilinenOda == 1) dk.Odalar.RemoveAt(dk.Odalar.Count - 1);
        if (asiller.Count >= 1) asiller[0].IptalEdildi = true;
        if (asiller.Count >= 2)
        {
            var a = asiller[1];
            double l = Math.Max(1e-9, Math.Sqrt(Math.Pow(a.Bit.X - a.Bas.X, 2) + Math.Pow(a.Bit.Y - a.Bas.Y, 2)));
            double dx = (a.Bit.X - a.Bas.X) / l * 0.3, dy = (a.Bit.Y - a.Bas.Y) / l * 0.3;
            a.Bas = new(a.Bas.X + dx, a.Bas.Y + dy);
            a.Bit = new(a.Bit.X + dx, a.Bit.Y + dy);
        }
        var fark = AkilliArsiv.DuzeltmeyiKaydet(kayitKlasoru!, 0, duz, bakilanMadde: 3);
        var kayitD = AkilliArsiv.Oku(kayitKlasoru!);
        Kontrol(fark is not null && fark.AdiDegisenOda == 1 && fark.SilinenOda == beklenenSilinenOda && fark.SilinenAciklik == Math.Min(1, asiller.Count) &&
                fark.TasinanAciklik == (asiller.Count >= 2 ? 1 : 0) && fark.EklenenOda == 0 && fark.EklenenAciklik == 0 &&
                kayitD.Binalar[0].FarkToplami == fark.Toplam && kayitD.Binalar[0].BakilanMadde == 3 &&
                File.Exists(Path.Combine(kayitKlasoru!, "duzeltilmis-1.e4bina")) && File.Exists(Path.Combine(kayitKlasoru!, "fark-1.txt")) && duz.DosyaYolu?.EndsWith("uretilen-1.e4bina") == true,
            $"Kaydedilen düzeltme arşive eklenir ve fark ölçülür ({fark?.Ozet()})");

        var kuru = await AkilliTestKosucusu.KuruKosAsync(kayitKlasoru!);
        var tf = kuru.Farklar.SingleOrDefault();
        Kontrol(kuru.Olcutler.Count == 0 && !kuru.Kotulesti && tf is not null && tf.YeniFark == fark!.Toplam && tf.ReferansFark == fark.Toplam &&
                kuru.Sonuc.Cagrilar.All(c => c.Onbellek && c.Kaynak == "arşiv"),
            $"Kuru test koşusu: kayıtlı yorum + kontrol yeniden uygulanır, ölçütler aynı; yeni kimlikli modelin düzeltmeye farkı geometrik eşleşmeyle aynı ({tf?.YeniFark})");
        AkilliTestKosucusu.ReferansYaz(kuru, "test");
        var refOku = AkilliTestKosucusu.ReferansOku(kayitKlasoru!);
        Kontrol(refOku is not null && refOku.Olcutler.Binalar.Single().Oda == olc.Oda && refOku.Farklar.Values.Single() == fark!.Toplam && refOku.YorumTalimati == TalimatSurumu.Yorum,
            "Kabul edilen koşu referans.json olarak yazılır ve geri okunur");
        var kotu = olc with { AdliOda = olc.AdliOda - 1, M08Eslesmeyen = olc.M08Eslesmeyen + 2, Kapi = olc.Kapi + 1 };
        var kars = AkilliOlcum.Karsilastir(s3.Olcutler, s3.Olcutler with { Binalar = [kotu] });
        Kontrol(kars.Count(k => k.Kotulesti) == 2 && kars.Any(k => k.Olcut == "kapı" && !k.Kotulesti && !k.Iyilesti),
            "Karşılaştırma: adlı oda azalması ve M08 eşleşmeyen artışı kötüleşme; kapı sayısı değişimi tarafsız");
        var iyi = AkilliOlcum.Karsilastir(s3.Olcutler, s3.Olcutler with { Binalar = [olc with { DusmeyenEtiket = Math.Max(0, olc.DusmeyenEtiket - 1) }] });
        Kontrol(olc.DusmeyenEtiket == 0 || iyi.Single().Iyilesti, "Karşılaştırma: düşmeyen etiket azalması iyileşme");
        Kontrol(AkilliOlcum.Karsilastir(s3.Olcutler, new AkilliOlcutler()).Single().Kotulesti, "Karşılaştırma: kaybolan yapı kötüleşme");

        var cagrili = new SahteSaglayici(i => i.SemaAdi == "cizim_yorumu" ? yorumJson : kontrolJson);
        var ucretli = await AkilliTestKosucusu.KosAsync(kayitKlasoru!, cagrili, kontrolCagir: false);
        Kontrol(cagrili.Istekler.Count == 1 && cagrili.Istekler[0].SemaAdi == "cizim_yorumu" && ucretli.ReferansKaynagi.Contains("kuru") &&
                ucretli.Olcutler.Count == 0 && !ucretli.Kotulesti && ucretli.Sonuc.ToplamTutar > 0,
            "Çağrılı test koşusu: yalnız YORUM yeniden çağrılır, referans aynı ayarla kayıtlı yorumun kuru koşusudur");

        var oge = s3.KontrolListesi.First(k => k.Tur == KontrolOgesiTuru.KontrolMaddesi);
        string notOnce = oge.NotMetni;
        int notSira = oge.Kat.IceriAktarimNotlari.IndexOf(notOnce);
        oge.Bakildi = true;
        Kontrol(notSira >= 0 && oge.NotMetni == AkilliKontrolOgesi.BakildiOneki + notOnce, "Bakıldı işareti kat notunda önekle saklanır");
        // Bağımsız kabin kapısı ve üst katta ortak alan içindeki havuz.
        dxf.Entities.Add(Kutu(1250, 900, 1750, 1300, "DUVAR"));
        dxf.Entities.Add(Kutu(5100, 800, 6000, 1600, "ODA"));
        dxf.Entities.Add(Kutu(5200, 900, 5700, 1300, "SU"));
        Ekle(mahal, 5450, 1100, 0, "MAHAL", ("AD", "YÜZME HAVUZU"), ("NO", "105"), ("ALAN", "20"));
        Ekle(mahal, 5850, 1450, 0, "MAHAL", ("AD", "KORİDOR"), ("NO", "106"), ("ALAN", "52"));
        Ekle(dog, 300, 300, 0, "DIMPK", ("KOD", "LK"), ("EN", "85"), ("BOY", "210"));
        Ekle(dog, 450, 300, 0, "DIMPK", ("KOD", "LK"), ("EN", "85"), ("BOY", "210"));
        for (int n = 0; n < 2; n++)
            dxf.Entities.Add(new netDxf.Entities.Arc(new netDxf.Vector2(260, 300), 80, 0, 90) { Layer = new netDxf.Tables.Layer("YAY") });
        var ekYorum = yorum with { Aciklik = yorum.Aciklik with { YayKatmanlari = ["YAY"] } };
        var ekGeo = CizimYorumuMotoru.Uygula(dxf, ekYorum).Binalar.Single().Geometri;
        var altKat = ekGeo.Katlar.Last();
        Kontrol(altKat.Odalar.Count(o => o.Ad.Contains("havuz gövdesi") && o.AlanM2 == 20) == 1, "Havuz gövdesi alt katın kendi kapalı sınırından üretilir");
        Kontrol(ekGeo.Katlar.First().SuYuzeyleri.SingleOrDefault()?.AlanM2 == 20, "Su yüzeyi aynı salonda ikinci hava hacmi oluşturmaz");
        var salonKat = ekGeo.Katlar.First();
        var salon = salonKat.Odalar.Single(o => o.Ad == "106 KORİDOR");
        Kontrol(salon.AlanM2 == 72 && salonKat.NetZeminAlaniM2(salon) == 52,
            "Su yüzeyi dolaşım alanından düşer, ortak hava hacminin tabanı korunur");
        var salonBina = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single();
        Kontrol(AkilliOlcum.Olc(salonBina).OdaAlanSapmalari["1. Kat|106 KORİDOR"] == 0,
            "Yazılı havuz çevresi alanı net zeminle karşılaştırılır");
        Kontrol(altKat.IcBolmeKapilari.Count == 1 && altKat.IcBolmeKapilari[0].YukseklikM == 2.1, "Tekrarlı yay bir iç kapı üretir, tek başına LK etiketi üretmez");
        string ekYol = Path.Combine(gecici, "havuz.e4bina");
        BinaGeometriServisi.Kaydet(ekGeo, ekYol);
        var tekrarAc = BinaGeometriServisi.Ac(ekYol);
        Kontrol(tekrarAc.Katlar.First().SuYuzeyleri.Count == 1 && tekrarAc.Katlar.Last().IcBolmeKapilari.Count == 1, "İç kapı ve su yüzeyi kayıt sonrasında korunur");
        var ayrik = ekYorum with { Paftalar = [ekYorum.Paftalar[0], ekYorum.Paftalar[1] with { Bina = "Başka" }] };
        Kontrol(!CizimYorumuMotoru.Uygula(dxf, ayrik).Binalar.Single().Geometri.Katlar.Last().Odalar.Any(o => o.Ad.Contains("havuz gövdesi")), "Farklı bina kısımları arasında havuz aktarılmaz");
        dxf.Entities.Add(Kutu(1850, 900, 2050, 1200, "DUVAR"));
        dxf.Entities.Add(Kutu(5800, 900, 6000, 1200, "SU"));
        Ekle(mahal, 5900, 1000, 0, "MAHAL", ("AD", "KÜÇÜK HAVUZ"), ("NO", "107"), ("ALAN", "6"));
        var ikiHavuz = CizimYorumuMotoru.Uygula(dxf, ekYorum).Binalar.Single().Geometri;
        Kontrol(Math.Abs(ikiHavuz.Katlar.Last().OriginOffset.X - 0.5) < .001, "İki ortak sınır alt katın yarım metrelik pafta kaymasını düzeltir");
        Kontrol(ikiHavuz.Katlar.First().SuYuzeyleri.Count == 2 && ikiHavuz.Katlar.Last().Odalar.Count(o => o.Ad.Contains("havuz gövdesi")) == 2,
            "İki farklı havuz ayrı sınırlarla korunur");
        Kontrol(!ikiHavuz.Katlar.Last().Odalar.Any(o => o.IcSinirlar.Count > 0),
            "Çevre duvarı olmayan iki gövdeden sirkülasyon tahmin edilmez");
        var disDuvar = Kutu(1120, 750, 2180, 1500, "DUVAR");
        var havuzDuvari = Kutu(1225,875,1775,1325,"DUVAR");
        dxf.Entities.Add(disDuvar);
        dxf.Entities.Add(havuzDuvari);
        var halkaGeo = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single().Geometri;
        var cevre = halkaGeo.Katlar.Last().Odalar.SingleOrDefault(o => o.Ad.Contains("SİRKÜLASYON"));
        Kontrol(cevre is { IcSinirlar.Count: 2 } && Math.Abs(cevre.AlanM2-(79.5-24.75-6)) < .001 &&
            cevre.Icerir(cevre.Merkez), "Kapalı çevre iki havuzun dış yüzlerini çıkarır ve tek sirkülasyon mahalli oluşturur");
        string halkaYol = Path.Combine(gecici,"cevre.e4bina");
        BinaGeometriServisi.Kaydet(halkaGeo,halkaYol);
        var yuklenen = BinaGeometriServisi.Ac(halkaYol).Katlar.Last().Odalar.Single(o => o.IcSinirlar.Count==2);
        Kontrol(yuklenen.AlanM2 == 48.75 && Math.Abs(yuklenen.NetPoligonAlani()-48.75)<.001 &&
            yuklenen.Icerir(yuklenen.Merkez),"Kayıt sonrası iki boşluk, etiket yeri ve net alan korunur");
        dxf.Entities.Remove(disDuvar);
        dxf.Entities.Remove(havuzDuvari);
        void Ciz(double x, double y, double u, double v, string katman) =>
            dxf.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(x,y),new netDxf.Vector2(u,v))
                { Layer = new netDxf.Tables.Layer(katman) });
        // Yan odanın 80 cm dışında yazan merdiven, iki paralel kol ve sahanlık.
        Ekle(mahal, 1100, 250, 0, "MAHAL", ("AD", "MERDİVEN"), ("NO", "004"), ("ALAN", "14.85"));
        Ciz(1040, 100, 1370, 100, "DUVAR");
        for (int n = 0; n <= 10; n++)
        {
            Ciz(1040, 250+n*30,1190,250+n*30,"BASAMAK");
            Ciz(1220, 250+n*30,1370,250+n*30,"BASAMAK");
        }
        Ekle(dog, 100, 350, 0, "DIMPK", ("KOD", "P8"), ("EN", "100"), ("BOY", "70"));
        Ekle(pen, 4000+1550,300,90,"PEKA");
        Ciz(90,310,90,390,"PEKA");
        Ekle(dog, 800, 500, 0, "DIMPK", ("KOD", "AK"), ("EN", "180"), ("BOY", "240"));
        dxf.Entities.Add(new netDxf.Entities.Arc(new netDxf.Vector2(710,500),90,0,90) { Layer = new netDxf.Tables.Layer("YAY") });
        dxf.Entities.Add(new netDxf.Entities.Arc(new netDxf.Vector2(890,500),90,90,180) { Layer = new netDxf.Tables.Layer("YAY") });
        var deneme = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single().Geometri.Katlar.Last();
        Kontrol(deneme.Odalar.Any(o => o.Ad == "004 MERDİVEN" && Math.Abs(o.AlanM2-14.85)<.01) &&
            deneme.Odalar.Any(o => o.Ad=="002 ARŞİV"), "Merdiven etiketi yakındaki arşive taşınmaz, basamakların tamamı modellenir");
        Kontrol(deneme.Acikliklar.Count(a => a.Kaynak=="yorum:AK" && Math.Abs(a.GenislikM-1.8)<.01)==1,
            "İki karşılıklı yay ve tek ölçü etiketi bir çift kanatlı giriş oluşturur");
        Kontrol(!deneme.Acikliklar.Any(a => a.Kaynak=="yorum:P8"), "Tek çizgi pencere için yeterli değildir");
        Ciz(95,310,95,390,"PEKA");
        var pencereli = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single().Geometri.Katlar.Last();
        Kontrol(pencereli.Acikliklar.Any(a => a.Kaynak=="yorum:P8" && a.Tip==BinaAciklikTipi.Pencere &&
            a.GenislikM==1 && Math.Abs(a.YukseklikM-.7)<.001), "Paralel kasa çizgileri ve P etiketi pencereyi duvarda tamamlar");
        void OrtakDuvarlar(bool dikey)
        {
            foreach (double ofset in new[] { 0, 4200.0 })
                for (int i = 0; i < 6; i++)
                {
                    double x = ofset + 1600 + i * 150, y = 200 + i * 95;
                    if (dikey) Ciz(x,y,x,y+80+i*5,"DUVAR");
                    else Ciz(x,y,x+90+i*6,y,"DUVAR");
                }
        }
        OrtakDuvarlar(false);
        var tekYon = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single().Geometri.Katlar.First();
        Kontrol(!tekYon.IceriAktarimNotlari.Any(n => n.Contains("ortak duvar")), "Tek yönde tekrarlanan çizgiler katı kaydırmaz");
        OrtakDuvarlar(true);
        var ikiYon = CizimYorumuMotoru.Uygula(dxf,ekYorum).Binalar.Single().Geometri.Katlar.First();
        Kontrol(ikiYon.IceriAktarimNotlari.Any(n => n.Contains("ortak duvar")) &&
            Math.Abs(ikiYon.OriginOffset.X - tekYon.OriginOffset.X + 2) < .001, "İki yönde doğrulanan 2 m pafta kayması düzeltilir");
        var farkliBlok = CizimYorumuMotoru.Uygula(dxf,ayrik).Binalar.Single().Geometri.Katlar.First();
        Kontrol(!farkliBlok.IceriAktarimNotlari.Any(n => n.Contains("ortak duvar")), "Farklı bina kısımları ortak duvar eşleştirmesinden etkilenmez");
        // İki parça sıva hattı. Arada pencere ve kapı, içeride iki WC kabini var.
        var tarama = yorum with
        {
            Paftalar = [yorum.Paftalar[0] with { Bolge = [2100, 1000, 2950, 1900] }],
            OdaKaynagi = new("duvar_boslugu", [], ["SIVA"], "yuksek", "")
        };
        void Siva(params netDxf.Vector2[] noktalar) => dxf.Entities.Add(new netDxf.Entities.Polyline2D(noktalar, false)
            { Layer = new netDxf.Tables.Layer("SIVA") });
        Siva(new(2300,1200), new(2200,1200), new(2200,1600), new(2300,1600));
        Siva(new(2400,1200), new(2520,1200), new(2520,1320), new(2535,1320),
            new(2535,1200), new(2700,1200), new(2700,1600), new(2400,1600));
        Ekle(mahal, 2500, 1450, 0, "MAHAL", ("AD", "WC"), ("NO", "005"), ("ALAN", "19.82"));
        Ekle(pen, 2300, 1200, 0, "PEKA");
        Ekle(kapi, 2300, 1600, 0, "KAPI");
        var wc = CizimYorumuMotoru.Uygula(dxf,tarama).Binalar.Single().Geometri.Katlar.Single();
        Kontrol(wc.Odalar.Any(o => o.Ad == "005 WC" && Math.Abs(o.AlanM2 - 19.82) < .001),
            "Kapı ve pencere kasalarında kapanan sıva konturu dar kabin alanlarını korur");
        Kontrol(wc.Acikliklar.Any(a => a.Tip == BinaAciklikTipi.Kapi) && wc.Acikliklar.Any(a => a.Tip == BinaAciklikTipi.Pencere),
            "Ayrı duvar çizgileri arasındaki iki açıklık da odaya bağlanır");
        var camYorum = tarama with { OdaKaynagi = new("kapali_poligon_katmani", ["TESTODA"], [], "yuksek", "") };
        dxf.Entities.Add(Kutu(2150,1080,2850,1600,"TESTODA"));
        Ekle(dog,2400,1600,0,"DIMPK",("KOD","CK3"),("EN","700"),("BOY","280"));
        Ekle(dog,2550,1080,90,"DIMPK",("KOD","M1"),("EN","40"),("BOY","60"));
        Ekle(dog,2850,1330,0,"DIMPK",("KOD","C2"),("EN","280"),("BOY","280"));
        Ciz(2530,1080,2570,1080,"gorunus");
        Ciz(2150,1600,2300,1600,"PEKA");
        Ciz(2390,1600,2850,1600,"PEKA");
        var tekCizgi = CizimYorumuMotoru.Uygula(dxf,camYorum).Binalar.Single().Geometri.Katlar.Single();
        Kontrol(tekCizgi.OzelDogramalar.Count == 0, "Ölçü ve tek çizgi menfez veya cam grubu oluşturmaya yetmez");
        Ciz(2532.5,1082,2567.5,1082,"gorunus");
        Ciz(2150,1595,2300,1595,"PEKA");
        Ciz(2390,1595,2850,1595,"PEKA");
        Ciz(2850,1190,2850,1470,"PEKA");
        Ciz(2845,1190,2845,1470,"PEKA");
        var camBina = CizimYorumuMotoru.Uygula(dxf,camYorum).Binalar.Single();
        var camKat = camBina.Geometri.Katlar.Single();
        var menfez = camKat.OzelDogramalar.SingleOrDefault(d => d.Tur == DogramaTuru.Menfez);
        Kontrol(menfez is { GenislikM: .4, YukseklikM: .6 } && Math.Abs(menfez.Bas.Y)<.001 &&
            !camKat.Acikliklar.Any(a=>a.Kaynak=="yorum:M1"), "Menfez yerel koordinatta kalır ve akustik pencere sayılmaz");
        var ck = camKat.OzelDogramalar.SingleOrDefault(d => d.Kod == "CK3");
        var parcalar = camKat.Acikliklar.Where(a => ck?.AciklikIdleri.Contains(a.Id)==true).ToList();
        Kontrol(ck?.GenislikM == 7 && parcalar.Count(a => a.Tip==BinaAciklikTipi.Kapi)==1 &&
            parcalar.Count==3 && Math.Abs(parcalar.Sum(a=>a.GenislikM)-7)<.001,
            "Merkezden kaçık CK3 etiketi iki cam panel ve mevcut tek kapıyı kapsar");
        Kontrol(camKat.OzelDogramalar.Any(d => d.Kod == "C2" && d.Tur == DogramaTuru.SabitCam) &&
            camKat.Acikliklar.Any(a => a.Kaynak=="yorum:C2" && a.EtkinEsikYuksekligiM==0) &&
            camBina.Katlar.Single().EslesenDogramaEtiketi==3, "Sabit cam, kapı grubu ve menfez birer etiket olarak sayılır");
        string grupYol = Path.Combine(gecici,"grup.e4bina");
        BinaGeometriServisi.Kaydet(camBina.Geometri,grupYol);
        var acilan = BinaGeometriServisi.Ac(grupYol).Katlar.Single();
        Kontrol(acilan.OzelDogramalar.Count==3 && acilan.OzelDogramalar.SelectMany(d=>d.AciklikIdleri)
            .All(id=>acilan.Acikliklar.Any(a=>a.Id==id)), "Kayıtta doğrama ve panel kimlikleri korunur");
    }
    finally { try { Directory.Delete(gecici, true); } catch (IOException) { } }
}

// ── Faz 7: metin katmanından mahal adı ve duvar boşluğunda çerçeve/antet hücreleri (sentetik, cm) ──
Console.WriteLine("Metin katmanı mahal okuyucusu ve çerçeve hücreleri (Faz 7)");
{
    netDxf.Entities.Polyline2D Kutu(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, true) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Text Yazi(string s, double x, double y, double h) => new(s, new netDxf.Vector2(x, y), h) { Layer = new netDxf.Tables.Layer("YAZI") };
    CizimYorumu MetinYorumu(string strateji, string[] odaKatmanlari) => new()
    {
        Birim = new("cm", "yuksek", ""),
        Paftalar = [new("C1", "kat_plani", "Zemin Kat", 0, 0.0, "", null, "yuksek", "")],
        OdaKaynagi = new(strateji, [.. odaKatmanlari], ["DUVAR"], "orta", ""),
        AdKaynagi = new("metin_katmani", [], ["YAZI"], "orta", ""),
        Aciklik = new([], [], [], "dusuk", ""),
        Kotlar = new("yok", "", "", [], ""),
        Yoksay = new([], []),
        Notlar = [],
    };

    // İç içe üç alan ve bağımsız ikinci bir boşluk. Koordinatları orijinden uzak tut.
    var icDxf = new netDxf.DxfDocument();
    icDxf.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    icDxf.Entities.Add(Kutu(300,300,2300,1500,"ODA"));
    icDxf.Entities.Add(Kutu(500,500,1300,1300,"ODA"));
    icDxf.Entities.Add(Kutu(700,700,900,900,"ODA"));
    icDxf.Entities.Add(Kutu(1600,500,2100,1300,"ODA"));
    foreach (var yazi in new[]{Yazi("KORİDOR",1200,1400,20), Yazi("DEPO",1000,1100,20),
                 Yazi("ŞAFT",800,800,20),Yazi("TEKNİK ODA",1800,1000,20),
                 Yazi("136,00 m2",1200,1370,15), Yazi("60,00 m2",1000,1070,15),
                 Yazi("4,00 m2",800,770,15), Yazi("40,00 m2",1800,970,15)})
        icDxf.Entities.Add(yazi);
    var icGeo = CizimYorumuMotoru.Uygula(icDxf,MetinYorumu("kapali_poligon_katmani",["ODA"])).Binalar.Single().Geometri;
    var icKat = icGeo.Katlar.Single();
    var halka = icKat.Odalar.Single(o => o.Ad == "KORİDOR");
    Kontrol(icKat.Odalar.Count == 4 && halka.IcSinirlar.Count == 2 && halka.AlanM2 == 136 &&
        icKat.Odalar.Single(o => o.Ad == "DEPO").AlanM2 == 60 && icKat.Odalar.Sum(o => o.AlanM2) == 240,
        "İç içe odalarda her boşluk yalnız doğrudan çevreleyen alandan düşer");
    Kontrol(halka.Icerir(new(1,1)) && !halka.Icerir(new(5,5)) && !halka.Icerir(new(15,5)) &&
        icKat.Odalar.Count(o => o.Icerir(new(5,5))) == 1, "Seçim ve normalizasyon iç halkaları korur");
    var yuzeyler = Bina3DGorunumServisi.YuzeyleriOlustur(icGeo).Where(s => s.OwnerId == halka.Id).ToList();
    double TabanAlani(string kategori) => yuzeyler.Where(s => s.Category == kategori).Sum(s =>
        Kst.Acoustics.Core.Common.Geometry.PoligonYardimci.Alan(s.Vertices.Select(p =>
            new Kst.Acoustics.Core.Common.Geometry.Point2D(p.X,p.Y)).ToList()));
    Kontrol(Math.Abs(TabanAlani("Doseme")-136) < .001 && Math.Abs(TabanAlani("Tavan")-136) < .001 &&
        yuzeyler.Count(s => s.Category=="Duvar")==12, "3B iç sınırlar boyunca duvar üretir, boşluklara döşeme ve tavan koymaz");
    var icProje = new Kst.Acoustics.Core.BuildingAcoustics.Models.BinaProje();
    icKat.Acikliklar.Add(new BinaAciklik { Bas=new(1.81,4),Bit=new(1.81,5),GenislikM=1, Kaynak="yorum:K1-yansima" });
    icKat.Acikliklar.Add(new BinaAciklik { Bas=new(2,4),Bit=new(2,5),GenislikM=1, Kaynak="yorum:K1" });
    Kst.Acoustics.Core.BuildingAcoustics.Geometry.BinaGeometriMekanAdapteri.Uygula(icProje,icGeo);
    var koridor = icProje.Katlar.Single().Mekanlar.Single(m => m.Ad=="KORİDOR");
    var icGeri = Kst.Acoustics.Core.BuildingAcoustics.Geometry.BinaGeometriM08ExportServisi.GeometriyeCevir(icProje);
    Kontrol(koridor.IcSinirlar.Count == 2 && koridor.Alan == 136 && koridor.Bolmeler.Count == 12 &&
        icGeri.Katlar.Single().Odalar.Single(o=>o.Ad=="KORİDOR").IcSinirlar.Count==2,
        "M08'e gidiş ve dönüşte tek mekân, iki iç sınır ve net alan korunur");
    Kontrol(koridor.Bolmeler.Sum(b => b.Acikliklar.Count) == 1 &&
        icProje.Katlar.Single().Mekanlar.Single(m => m.Ad=="DEPO").Bolmeler.Sum(b=>b.Acikliklar.Count)==1,
        "İç duvardaki kapı ve yansıması M08'de her yüzde yalnız bir kez sayılır");
    var teknik = icKat.Odalar.Single(o => o.Ad=="TEKNİK ODA");
    var dar = teknik.Poligon.Select(p => p with { X = p.X>15 ? p.X-1 : p.X }).ToList();
    Kontrol(IcAlanServisi.OrtakSiniriGuncelle(icKat.Odalar,teknik,dar) && halka.AlanM2==144,
        "İç odanın daraltılması yalnız doğrudan çevreleyen odaya alan kazandırır");
    teknik.Poligon = dar;
    Kontrol(IcAlanServisi.OrtakSiniriGuncelle(icKat.Odalar,teknik,null) &&
        halka.IcSinirlar.Count == 1 && halka.AlanM2 == 176,"İç oda silindiğinde diğer boşluk korunur");
    // 1) Kapalı poligon + metin adları. Ad yazıları 20 cm; notlar 10 cm; kodlar ve alanlar 15 cm.
    var dxf = new netDxf.DxfDocument();
    dxf.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    dxf.Entities.Add(Kutu(100, 100, 600, 500, "ODA"));     // 20 m²
    dxf.Entities.Add(Kutu(620, 100, 1020, 500, "ODA"));    // 16 m²
    dxf.Entities.Add(Kutu(100, 520, 600, 900, "DUVAR"));   // poligonsuz mahal, 19 m²
    foreach (var t in new[]
             {
                 Yazi("OFİS", 330, 320, 20), Yazi("ALAN: 20,00 m2", 300, 290, 15),
                 Yazi("ARŞİV", 790, 330, 20), Yazi("ODASI", 795, 302, 20),
                 Yazi("DEPO", 330, 720, 20), Yazi("19,00 m2", 330, 690, 15),
                 Yazi("SERAMİK KAPLAMA", 150, 150, 10), Yazi("SERAMİK KAPLAMA", 700, 150, 10), Yazi("SERAMİK KAPLAMA", 150, 600, 10),
                 Yazi("DVR 01", 560, 450, 15), Yazi("K3 90/220", 900, 450, 10),
                 Yazi("LOBİ", 2500, 1500, 20), // mahal listesi tablosu gibi, binanın dışında
             })
        dxf.Entities.Add(t);
    var s1 = CizimYorumuMotoru.Uygula(dxf, MetinYorumu("kapali_poligon_katmani", ["ODA"]));
    var k1 = s1.Binalar.Single().Geometri.Katlar.Single();
    var r1 = s1.Binalar.Single().Katlar.Single();
    string Odalar1() => string.Join(", ", k1.Odalar.Select(o => $"{o.Ad} {o.AlanM2:0.#}"));
    Kontrol(k1.Odalar.Any(o => o.Ad == "OFİS" && Math.Abs(o.AlanM2 - 20) < 0.01) && k1.Odalar.Any(o => o.Ad == "ARŞİV ODASI"),
        $"Metin katmanından ad; alt alta iki satır birleşir ({Odalar1()})");
    Kontrol(r1.MahalEtiketleri.Any(e => e.Etiket == "OFİS" && e.YaziliAlanM2 == 20),
        "Adın yakınındaki 'ALAN: 20,00 m2' yazılı alan olur");
    Kontrol(r1.TamamlananOda == 1 && k1.Odalar.Any(o => o.Ad == "DEPO" && Math.Abs(o.AlanM2 - 19) < 0.5),
        $"Poligonu olmayan metin mahali yazılı alanla duvar boşluğundan tamamlanır (tamamlanan {r1.TamamlananOda})");
    Kontrol(!k1.Odalar.Any(o => o.Ad.Contains("SERAMİK") || o.Ad.Contains("DVR") || o.Ad.Contains("K3") || o.Ad == "LOBİ"),
        "Not, kod ve tablo yazıları oda adı olmaz");
    Kontrol(r1.MahalEtiketi == 3 && r1.YerlesmeyenMahalEtiketi == 0,
        $"Odaların dışındaki yazı (LOBİ) etiket sayılmaz: etiket {r1.MahalEtiketi}, düşmeyen {r1.YerlesmeyenMahalEtiketi}");

    // Kesitlerin her birinde iki farklı kot sistemi aynı +0,50 değerini içeriyor.
    MotorSonucu KesitDene(int sayi, bool celiski = false, bool eksik = false)
    {
        var doc = new netDxf.DxfDocument();
        var y = MetinYorumu("kapali_poligon_katmani", ["ODA"]);
        y.Paftalar.Clear();
        for (int i = 0; i < 2 + sayi; i++)
        {
            int x = 4000 * i;
            doc.Entities.Add(Kutu(x, 0, x + 3000, 2000, "PAFTA"));
            if (i < 2)
            {
                doc.Entities.Add(Kutu(x + 100, 100, x + 600, 500, "ODA"));
                doc.Entities.Add(Yazi("OFİS", x + 300, 250, 20));
                doc.Entities.Add(Yazi("20.00 m²", x + 300, 220, 16));
                y.Paftalar.Add(new($"C{i+1}", "kat_plani", i == 0 ? "Zemin Kat" : "1. Kat", i,
                    .5 + i * 4, "A", null, "orta", ""));
                continue;
            }
            y.Paftalar.Add(new($"C{i+1}", "kesit", "Kesit", 0, null, "", null, "yuksek", ""));
            bool ters = celiski && i == 3;
            void Yaz(string metin, int dx, int dy) => doc.Entities.Add(Yazi(metin, x + dx, dy, 20));
            Yaz("853.50(+0.50)", 300, 300);
            Yaz("ZEMİN KAT", 300, 400);
            if (!eksik)
            {
                Yaz("862,00 (+0,50)", 1800, 300);
                Yaz(ters ? "ZEMİN KAT" : "1. KAT", 1800, 400);
            }
            Yaz("866.00(+4.50)", 1800, 700);
            Yaz(ters ? "1. KAT" : "2. KAT", 1800, 800);
            Yaz("869.50(+8.00)", 1800, 1050);
        }
        return CizimYorumuMotoru.Uygula(doc, y);
    }
    var kesitKatlari = KesitDene(2).Binalar.Single().Geometri.Katlar;
    Kontrol(kesitKatlari.First().Ad == "2. Kat" && kesitKatlari.Last().Ad == "1. Kat" &&
        kesitKatlari.First().TabanKotuM == 4.5, "Ortak kotlu iki blokta kesitler kat adını ve sırasını düzeltir, kotu korur");
    Kontrol(kesitKatlari.First().KatYuksekligiM == 3.5 && kesitKatlari.Last().KatYuksekligiM == 4,
        "Son kat yüksekliği kesitteki üst sınırdan alınır");
    Kontrol(KesitDene(1).Binalar.Single().Geometri.Katlar.First().Ad == "1. Kat", "Tek kesit planın kat adını değiştirmez");
    Kontrol(KesitDene(2, celiski: true).Binalar.Single().Geometri.Katlar.First().Ad == "1. Kat", "Çelişen kesitlerden otomatik düzeltme yapılmaz");
    Kontrol(KesitDene(2, eksik: true).Binalar.Single().Geometri.Katlar.First().Ad == "1. Kat", "Başka bir kot sisteminden eksik kat tamamlanmaz");

    // 2) Duvar boşluğu: pafta çerçevesi ve antet bölmeleri de duvar katmanında; yalnız binanın odaları kalmalı.
    var dxf2 = new netDxf.DxfDocument();
    dxf2.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    dxf2.Entities.Add(Kutu(20, 20, 2980, 1980, "DUVAR"));      // duvar katmanında iç pafta çerçevesi
    dxf2.Entities.Add(Kutu(2500, 20, 2980, 300, "DUVAR"));     // antet bölmeleri
    dxf2.Entities.Add(Kutu(2500, 300, 2980, 600, "DUVAR"));
    dxf2.Entities.Add(Kutu(500, 500, 1000, 900, "DUVAR"));     // 20 m²
    dxf2.Entities.Add(Kutu(1020, 500, 1420, 900, "DUVAR"));    // 16 m²
    foreach (var t in new[] { Yazi("OFİS", 700, 700, 20), Yazi("ALAN: 20,00 m2", 680, 670, 15), Yazi("ARŞİV", 1150, 700, 20), Yazi("MUTFAK", 2000, 1200, 20),
                              Yazi("PROJE ADI", 2600, 150, 20), Yazi("ÇİZEN", 2600, 450, 10) })
        dxf2.Entities.Add(t);
    var s2 = CizimYorumuMotoru.Uygula(dxf2, MetinYorumu("duvar_boslugu", []));
    var k2 = s2.Binalar.Single().Geometri.Katlar.Single();
    string Odalar2() => string.Join(", ", k2.Odalar.Select(o => $"{o.Ad} {o.AlanM2:0.#}"));
    Kontrol(k2.Odalar.Any(o => o.Ad == "OFİS" && Math.Abs(o.AlanM2 - 20) < 0.5) && k2.Odalar.Any(o => o.Ad == "ARŞİV") &&
            k2.Odalar.All(o => o.AlanM2 < 100),
        $"Duvar boşluğu: çerçeve ve antet hücreleri ayıklanır, içerideki odalar kalır ({Odalar2()})");
}

// ── Faz 7: kapı boşluğu kapatma (iki ölçekli, etiket tohumlu) ve açıklık katmanının sınır sayılması ──
Console.WriteLine("Kapı boşluğu kapatma (Faz 7)");
{
    netDxf.Entities.Polyline2D Kutu(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, true) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Line Cizgi(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2(x0, y0), new netDxf.Vector2(x1, y1)) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Text Yazi(string s, double x, double y, double h) => new(s, new netDxf.Vector2(x, y), h) { Layer = new netDxf.Tables.Layer("YAZI") };
    CizimYorumu BoslukYorumu(params string[] yayKatmanlari) => new()
    {
        Birim = new("cm", "yuksek", ""),
        Paftalar = [new("C1", "kat_plani", "Zemin Kat", 0, 0.0, "", null, "yuksek", "")],
        OdaKaynagi = new("duvar_boslugu", [], ["DUVAR"], "orta", ""),
        AdKaynagi = new("metin_katmani", [], ["YAZI"], "orta", ""),
        Aciklik = new([], [.. yayKatmanlari], [], "dusuk", ""),
        Kotlar = new("yok", "", "", [], ""),
        Yoksay = new([], []),
        Notlar = [],
    };
    var dxf = new netDxf.DxfDocument();
    dxf.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    // 10 × 6 m dış duvar; x = 1000'deki ara duvarda yaysız 1 m geçit (y 750–850). Üst cephe y = 1100'de yalnız CAM çizgisi.
    dxf.Entities.Add(Cizgi(500, 500, 1500, 500, "DUVAR"));
    dxf.Entities.Add(Cizgi(500, 500, 500, 1100, "DUVAR"));
    dxf.Entities.Add(Cizgi(1500, 500, 1500, 1100, "DUVAR"));
    dxf.Entities.Add(Cizgi(500, 1100, 1500, 1100, "CAM"));
    dxf.Entities.Add(Cizgi(1000, 500, 1000, 750, "DUVAR"));
    dxf.Entities.Add(Cizgi(1000, 850, 1000, 1100, "DUVAR"));
    dxf.Entities.Add(Kutu(1410, 500, 1500, 750, "DUVAR"));   // 0,9 × 2,5 m WC kabini (taramanın en küçük odası 2 m²)
    dxf.Entities.Add(Kutu(2000, 200, 2500, 600, "NOT"));      // birim kanıtı: 20 m² kutu ve alan yazısı (binanın dışında)
    dxf.Entities.Add(Yazi("ALAN: 20,00 m2", 2200, 400, 15));
    foreach (var t in new[] { Yazi("OFİS", 700, 800, 20), Yazi("ARŞİV", 1200, 900, 20), Yazi("WC", 1440, 560, 20), Yazi("ALAN: 30,00 m2", 680, 770, 15) })
        dxf.Entities.Add(t);
    var acik = CizimYorumuMotoru.Uygula(dxf, BoslukYorumu());
    Kontrol(acik.Binalar.SelectMany(b => b.Geometri.Katlar).Count() == 1 && acik.Binalar.SelectMany(b => b.Geometri.Katlar).SelectMany(k => k.Odalar).All(o => o.Ad != "OFİS"),
        "Cephe yalnız açıklık (CAM) katmanındaysa ve bu katman verilmezse oda kapanmaz");
    var kapali = CizimYorumuMotoru.Uygula(dxf, BoslukYorumu("CAM"));
    var k3 = kapali.Binalar.Single().Geometri.Katlar.Single();
    string Odalar3() => string.Join(", ", k3.Odalar.Select(o => $"{o.Ad} {o.AlanM2:0.#}"));
    var ofis = k3.Odalar.FirstOrDefault(o => o.Ad == "OFİS");
    var arsiv = k3.Odalar.FirstOrDefault(o => o.Ad == "ARŞİV");
    Kontrol(ofis is not null && arsiv is not null && Math.Abs(ofis.AlanM2 - 30) < 1.5 && arsiv.AlanM2 is > 25 and < 30.5,
        $"Açıklık katmanı sınırdır; yaysız 1 m geçit kapanır ve iki oda ayrılır ({Odalar3()})");
    Kontrol(k3.Odalar.Any(o => o.Ad == "WC" && Math.Abs(o.AlanM2 - 2.25) < 0.4),
        "0,9 m genişliğindeki WC kabini kaba kapatmada kaybolmaz (ince ölçek)");

    // Ölçüt karşılaştırması: yeni bulunan oda tarafsız, ortak odanın alanının bozulması kötüleşme.
    var once = new AkilliOlcutler { Binalar = [new AkilliBinaOlcutu { Bina = "B", OdaAlanSapmalari = new() { ["K|A"] = 0.02, ["K|B"] = 0.30 } }] };
    var yeniOda = new AkilliOlcutler { Binalar = [new AkilliBinaOlcutu { Bina = "B", OdaAlanSapmalari = new() { ["K|A"] = 0.02, ["K|B"] = 0.30, ["K|C"] = 0.40 } }] };
    var bozuk = new AkilliOlcutler { Binalar = [new AkilliBinaOlcutu { Bina = "B", OdaAlanSapmalari = new() { ["K|A"] = 0.25, ["K|B"] = 0.10 } }] };
    var f1 = AkilliOlcum.Karsilastir(once, yeniOda);
    var f2 = AkilliOlcum.Karsilastir(once, bozuk);
    Kontrol(f1.Count == 1 && !f1[0].Kotulesti && f1[0].Olcut.StartsWith("yeni"),
        "Yeni bulunan ve alanı sapan oda kötüleşme sayılmaz, ayrıca raporlanır");
    Kontrol(f2.Any(f => f.Kotulesti && f.Olcut.StartsWith("alanı bozulan") && f.Yeni.Contains("K|A")) && f2.Any(f => f.Iyilesti && f.Yeni.Contains("K|B")),
        "Ortak odada alanın bozulması kötüleşme, düzelmesi iyileşme; oda adları raporda");
}

// ── Faz 7: uzak orijinli kapı bloğu, cam katmanından pencere, düz yazı doğrama etiketi ──
Console.WriteLine("Açıklıklar: uzak orijinli blok, cam katmanı, doğrama yazısı (Faz 7)");
{
    netDxf.Entities.Polyline2D Kutu(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, true) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Line Cizgi(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2(x0, y0), new netDxf.Vector2(x1, y1)) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Text Yazi(string s, double x, double y, double h) => new(s, new netDxf.Vector2(x, y), h) { Layer = new netDxf.Tables.Layer("YAZI") };
    var dxf = new netDxf.DxfDocument();
    dxf.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    dxf.Entities.Add(Kutu(2000, 200, 2500, 600, "NOT"));
    dxf.Entities.Add(Yazi("ALAN: 20,00 m2", 2200, 400, 15));
    // İki oda: x 500–1000 ve 1000–1500, y 500–1100; ara duvarda y 800–890 kapı boşluğu.
    dxf.Entities.Add(Cizgi(500, 500, 1500, 500, "DUVAR"));
    dxf.Entities.Add(Cizgi(500, 1100, 1500, 1100, "DUVAR"));
    dxf.Entities.Add(Cizgi(500, 500, 500, 1100, "DUVAR"));
    dxf.Entities.Add(Cizgi(1500, 500, 1500, 1100, "DUVAR"));
    dxf.Entities.Add(Cizgi(1000, 500, 1000, 800, "DUVAR"));
    dxf.Entities.Add(Cizgi(1000, 890, 1000, 1100, "DUVAR"));
    // Kapı bloğu geometrisi orijinden 100.000 birim uzakta tanımlı ve ters yönde eklenmiş (berecik KP8, K3-).
    var uzak = new netDxf.Blocks.Block("UZAKKAPI");
    uzak.Entities.Add(new netDxf.Entities.Arc(new netDxf.Vector2(100000, 100000), 90, 0, 90));
    uzak.Entities.Add(new netDxf.Entities.Line(new netDxf.Vector2(100000, 100000), new netDxf.Vector2(100000, 100090)));
    dxf.Entities.Add(new netDxf.Entities.Insert(uzak, new netDxf.Vector3(1000 + 100000, 800 - 100000, 0)) { Rotation = 90, Layer = new netDxf.Tables.Layer("KAPI") });
    dxf.Entities.Add(Cizgi(600, 1100, 900, 1100, "CAM"));       // üst cephede 3 m cam
    foreach (var t in new[] { Yazi("OFİS", 700, 800, 20), Yazi("ARŞİV", 1200, 800, 20), Yazi("K1 90/210", 960, 850, 12), Yazi("P1", 750, 1140, 12) })
        dxf.Entities.Add(t);
    var yorum = new CizimYorumu
    {
        Birim = new("cm", "yuksek", ""),
        Paftalar = [new("C1", "kat_plani", "Zemin Kat", 0, 0.0, "", null, "yuksek", "")],
        OdaKaynagi = new("duvar_boslugu", [], ["DUVAR"], "orta", ""),
        AdKaynagi = new("metin_katmani", [], ["YAZI"], "orta", ""),
        Aciklik = new([new("UZAKKAPI", "kapi")], [], [new("metin", "", "YAZI", "", "", "")], "orta", ""),
        Kotlar = new("yok", "", "", [], ""),
        Yoksay = new([], []),
        Notlar = [],
    };
    var s = CizimYorumuMotoru.Uygula(dxf, yorum);
    var kat = s.Binalar.Single().Geometri.Katlar.Single();
    var asil = kat.Acikliklar.Where(AkilliOlcum.Asil).ToList();
    string Liste() => string.Join(", ", asil.Select(a => $"{a.Tip} {a.GenislikM:0.00} {a.Kaynak}"));
    var kapi = asil.FirstOrDefault(a => a.Tip == BinaAciklikTipi.Kapi);
    Kontrol(kapi is not null && Math.Abs(kapi.GenislikM - 0.9) < 0.05 && Math.Abs(kapi.Bas.X - kapi.Bit.X) < 0.01,
        $"Geometrisi uzakta tanımlı kapı bloğu kata yerleşir (yay merkezi blok sınırına katılır) ({Liste()})");
    var pencere = asil.FirstOrDefault(a => a.Tip == BinaAciklikTipi.Pencere);
    Kontrol(pencere is not null && Math.Abs(pencere.GenislikM - 3.0) < 0.1 && Math.Abs(pencere.Bas.Y - pencere.Bit.Y) < 0.01,
        "Cam katmanındaki çizgi en yakın oda kenarında 3 m pencere olur");
    Kontrol(kapi?.Kaynak == "yorum:K1" && Math.Abs(kapi.YukseklikM - 2.10) < 0.01 && pencere?.Kaynak == "yorum:P1",
        $"Düz yazı doğrama etiketi: 'K1 90/210' kapıya kod ve yükseklik, ölçüsüz 'P1' pencereye kod verir ({Liste()})");
}

// ── Gemini sağlayıcısı: istek gövdesi (ağa çıkmaz) ──
Console.WriteLine("Gemini isteği");
{
    var t = Kst.Acoustics.YapayZeka.YapayZekaSaglayicilari.Bul("gemini");
    Kontrol(t is not null && t.VarsayilanModel == "gemini-4-carbon" && t.AnahtarDegiskeni == "GEMINI_API_KEY" && t.GirisFiyati == 4.0 && t.CikisFiyati == 20.0 &&
            Kst.Acoustics.YapayZeka.YapayZekaSaglayicilari.Tum.Length == 3,
        "Gemini üçüncü sağlayıcı: gemini-4-carbon, GEMINI_API_KEY, $4 / $20");
    var istek = new YapayZekaIstegi("TALİMAT", CizimKontroluSozlesmesi.Sema, "cizim_kontrolu", "MESAJ",
        [new YapayZekaGorseli("K1 · Zemin", [1, 2, 3])], "medium", 16000);
    var (icerik, ayar) = Kst.Acoustics.YapayZeka.GeminiSaglayicisi.IstekKur(istek);
    string ayarJson = JsonSerializer.Serialize(ayar);
    var parcalar = icerik.Single().Parts!;
    Kontrol(ayarJson.Contains("\"thinkingLevel\":\"MEDIUM\"") && ayarJson.Contains("\"responseMimeType\":\"application/json\"") &&
            ayarJson.Contains("\"responseJsonSchema\"") && ayarJson.Contains("\"maxOutputTokens\":16000") && ayar.SystemInstruction!.Parts![0].Text == "TALİMAT",
        "Ayar: sistem talimatı, katı JSON şeması, düşünme düzeyi medium, çıkış sınırı");
    Kontrol(parcalar.Count == 3 && parcalar[0].Text == "K1 · Zemin" && parcalar[1].InlineData?.MimeType == "image/png" &&
            parcalar[1].InlineData!.Data!.SequenceEqual(new byte[] { 1, 2, 3 }) && parcalar[2].Text == "MESAJ",
        "İçerik: her görüntünün önünde başlığı, mesaj en sonda");
    var (_, yuksek) = Kst.Acoustics.YapayZeka.GeminiSaglayicisi.IstekKur(istek with { Effort = "max" });
    Kontrol(JsonSerializer.Serialize(yuksek).Contains("\"thinkingLevel\":\"HIGH\""), "Carbon'un desteklemediği xhigh/max, high'a iner");
}

// ── Sağlayıcı başına model ve effort seçimi ──
Console.WriteLine("Model ve effort seçimi");
{
    var Y = Kst.Acoustics.YapayZeka.YapayZekaSaglayicilari.Tum;
    Kontrol(Y.All(t => t.ModelBul(t.VarsayilanModel) is { } m && m.GirisFiyati == t.GirisFiyati && m.CikisFiyati == t.CikisFiyati) &&
            Y.SelectMany(t => t.Modeller).All(m => m.Effortlar.Contains(m.VarsayilanEffort)) && Y.All(t => t.Modeller.Count >= 4),
        $"Katalog tutarlı: varsayılan model listede ve fiyatı aynı, her modelin varsayılan effort'u kendi listesinde ({Y.Sum(t => t.Modeller.Count)} model)");
    var g = Kst.Acoustics.YapayZeka.YapayZekaSaglayicilari.Gemini;
    var c = Kst.Acoustics.YapayZeka.YapayZekaSaglayicilari.Claude;
    var a = new Kst.Acoustics.YapayZeka.YapayZekaAyarlari { Effort = "high" };
    Kontrol(a.ModelSec(g) == "gemini-4-carbon" && a.EffortSec(c) == "high" && a.EffortSec(g, "gemini-3.5-flash-lite") == "high" &&
            new Kst.Acoustics.YapayZeka.YapayZekaAyarlari { Effort = "xhigh" }.EffortSec(g) == "medium",
        "Tercih yoksa varsayılan model; eski tek effort destekleniyorsa kullanılır, desteklenmiyorsa modelin varsayılanı");
    a.TercihAyarla(g, "gemini-3.8-flash", "high");
    a.TercihAyarla(c, "olmayan-model", "max");
    Kontrol(a.ModelSec(g) == "gemini-3.8-flash" && a.EffortSec(g) == "high" && a.ModelSec(c) == "claude-opus-5-5" && a.EffortSec(g, "gemini-4-carbon") == "high",
        "Tercih edilen model ve effort; katalogda olmayan model varsayılana döner");
    a.TercihAyarla(g, "gemini-4-carbon", "xhigh");
    Kontrol(a.EffortSec(g) == "medium", "Modelin desteklemediği effort (Carbon'da xhigh) modelin varsayılanına iner");
    string yol = Path.Combine(Path.GetTempPath(), "eye4pro-tercih-" + Guid.NewGuid().ToString("N")[..8] + ".json");
    try
    {
        a.TercihAyarla(g, "gemini-4-neon", "xhigh");
        a.Kaydet(yol);
        var b = Kst.Acoustics.YapayZeka.YapayZekaAyarlari.Yukle(yol);
        Kontrol(b.ModelSec(g) == "gemini-4-neon" && b.EffortSec(g) == "xhigh" && b.ModelSec(c) == "claude-opus-5-5",
            "Tercihler dosyaya yazılıp geri okunur");
    }
    finally { File.Delete(yol); }
    var flash = new Kst.Acoustics.YapayZeka.GeminiSaglayicisi(g, "gemini-3.8-flash", "test");
    var sonnet = new Kst.Acoustics.YapayZeka.ClaudeSaglayicisi(c, "claude-sonnet-5-5", "test");
    Kontrol(flash.GirisFiyati == 0.75 && flash.CikisFiyati == 3.75 && sonnet.GirisFiyati == 2.0 && sonnet.CikisFiyati == 10.0,
        "Tutar seçilen modelin fiyatıyla hesaplanır");
    var ist = new YapayZekaIstegi("T", "{\"type\":\"object\"}", "x", "M", [], "xhigh", 100);
    string Duzey(string model, string effort) => JsonSerializer.Serialize(Kst.Acoustics.YapayZeka.GeminiSaglayicisi.IstekKur(ist with { Effort = effort }, model).Ayar.ThinkingConfig);
    Kontrol(Duzey("gemini-4-neon", "xhigh").Contains("XHIGH") && Duzey("gemini-4-carbon", "xhigh").Contains("\"HIGH\"") &&
            Duzey("gemini-3.5-flash-lite", "minimal").Contains("MINIMAL"),
        "Gemini düşünme düzeyi modele göre: Neon xhigh, Carbon xhigh→high, Flash-Lite minimal");
}

// ── Kısımlar tek binada (kullanıcı kararı 2026-12-17) ──
Console.WriteLine("Kısımların tek binada birleşmesi");
{
    netDxf.Entities.Polyline2D Kutu(double x0, double y0, double x1, double y1, string katman) =>
        new(new netDxf.Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }, true) { Layer = new netDxf.Tables.Layer(katman) };
    netDxf.Entities.Text Yazi(string s, double x, double y, double h) => new(s, new netDxf.Vector2(x, y), h) { Layer = new netDxf.Tables.Layer("YAZI") };
    var dxf = new netDxf.DxfDocument();
    dxf.Entities.Add(Kutu(0, 0, 3000, 2000, "PAFTA"));
    dxf.Entities.Add(Kutu(200, 200, 700, 600, "ODA"));      // A kısmı: 20 m²
    dxf.Entities.Add(Kutu(1700, 300, 2100, 700, "ODA"));    // B kısmı: 16 m²
    foreach (var t in new[] { Yazi("OFİS", 400, 400, 20), Yazi("ALAN: 20,00 m2", 380, 370, 15), Yazi("SALON", 1850, 500, 20), Yazi("ALAN: 16,00 m2", 1830, 470, 15),
                              Yazi("DEPO", 300, 300, 20), Yazi("ARŞİV", 1800, 350, 20) })
        dxf.Entities.Add(t);
    var yorum = new CizimYorumu
    {
        Birim = new("cm", "yuksek", ""),
        Paftalar =
        [
            new("C1", "kat_plani", "Zemin Kat", 0, 0.0, "A Bloğu", [0, 0, 1500, 2000], "yuksek", ""),
            new("C1", "kat_plani", "Yükseltilmiş Zemin", 0, 1.5, "B Bloğu", [1500, 0, 3000, 2000], "yuksek", ""),
        ],
        OdaKaynagi = new("kapali_poligon_katmani", ["ODA"], [], "yuksek", ""),
        AdKaynagi = new("metin_katmani", [], ["YAZI"], "orta", ""),
        Aciklik = new([], [], [], "dusuk", ""),
        Kotlar = new("yok", "", "", [], ""),
        Yoksay = new([], []),
        Notlar = [],
    };
    var s = CizimYorumuMotoru.Uygula(dxf, yorum);
    var bina = s.Binalar.SingleOrDefault();
    var kat = bina?.Geometri.Katlar.SingleOrDefault();
    var ofis = kat?.Odalar.FirstOrDefault(o => o.Ad == "OFİS");
    var salon = kat?.Odalar.FirstOrDefault(o => o.Ad == "SALON");
    Kontrol(s.Binalar.Count == 1 && bina!.Ad == "" && kat is not null && kat.TabanKotuM == 0.0 && bina.Katlar.Count == 1,
        $"İki kısım tek binada, aynı kat sırası tek M50 katında ({s.Binalar.Count} yapı, {bina?.Geometri.Katlar.Count} kat)");
    Kontrol(ofis is not null && salon is not null && ofis.TabanKotuOverrideM is null && salon.TabanKotuOverrideM == 1.5,
        "Ana kısmın odası katın kotunda; diğer kısmın odası kendi kotunu (+1,50) oda başı taşır");
    Kontrol(ofis is not null && salon is not null && Math.Abs(Kst.Acoustics.Core.Common.Geometry.PoligonYardimci.Centroid(salon.Poligon).X - Kst.Acoustics.Core.Common.Geometry.PoligonYardimci.Centroid(ofis.Poligon).X - 14.5) < 0.05 &&
            kat!.Odalar.SelectMany(o => o.Poligon).Min(q => q.X) >= -1e-9,
        "Kısımlar paftadaki göreli konumlarını korur (merkezler arası 14,5 m); kat sol alt köşesi sıfırda");
    Kontrol(kat?.IceriAktarimNotlari.Any(n => n.StartsWith("Bu kat birden çok kısımdan birleşti", StringComparison.Ordinal)) == true &&
            s.Notlar.Any(n => n.Contains("tek bina olarak birleştirildi")),
        "Birleşme kat notuna ve sonuç notlarına yazılır");
}

// ── Kayıtlı KONTROL cevabının kodlarını yeni pakete taşıma ──
Console.WriteLine("Kontrol kodu eşleme");
{
    const string eskiPaket = """
        ## K1 · Bina · 1. Kat (pafta C18, kot +4.50, oda yöntemi poligon)
        3 oda, 1 açıklık, 0 aday.
        ODALAR: kod | ad | alan m² | yazılı alan m² | içindeki etiketler
        R1 | 101 OFİS | 20 | 20 | 101 OFİS
        R2 | 104 MERDİVEN | 22.62 | 17.9 | 104 MERDİVEN; 106 BAY WC
        R3 | Oda 1 | 5 | - | -
        AÇIKLIKLAR: kod | tip | genişlik m | doğrama kodu | komşu odalar
        A1 | kapi | 0.90 | K1 | R1/R2

        """;
    // Yeni motor araya bir oda ekledi (kodlar kaydı), "Oda 1" artık yok, yöntem duvar boşluğu oldu.
    const string yeniPaket = """
        ## K1 · Bina · 1. Kat (pafta C18, kot +4.50, oda yöntemi duvar_boslugu)
        3 oda, 1 açıklık, 0 aday.
        ODALAR: kod | ad | alan m² | yazılı alan m² | içindeki etiketler
        R1 | 109 MERDİVEN | 10.89 | 17.9 | 109 MERDİVEN
        R2 | 101 OFİS | 20 | 20 | 101 OFİS
        R3 | 104 MERDİVEN | 22.62 | 17.9 | 104 MERDİVEN; 106 BAY WC
        AÇIKLIKLAR: kod | tip | genişlik m | doğrama kodu | komşu odalar
        A1 | kapi | 0.90 | K1 | R2/R3

        """;
    var cevap = new KontrolCevabi
    {
        Duzeltmeler = [new("oda_adi", "K1", "R2", "106 BAY WC", "yuksek", ""), new("oda_degil", "K1", "R3", "", "yuksek", ""), new("aciklik_tipi", "K1", "A1", "pencere", "orta", "")],
        KontrolListesi = [new("K1", "R1", "ofis bakılacak"), new("K1", "", "genel not"), new("K9", "R1", "olmayan kat")],
        Ozet = "",
    };
    var e = KontrolKodEsleme.Esle(eskiPaket, yeniPaket, cevap);
    Kontrol(!e.Ayni && e.Cevap.Duzeltmeler.Count == 2 && e.Cevap.Duzeltmeler[0].Hedef == "R3" && e.Cevap.Duzeltmeler[1].Hedef == "A1" && e.Dusen == 2,
        $"Düzeltme kodları içerikle taşınır (R2→R3, A1→A1), karşılığı olmayan oda düşer (taşınan {e.Eslenen}, düşen {e.Dusen})");
    Kontrol(e.Cevap.KontrolListesi.Count == 2 && e.Cevap.KontrolListesi[0].Hedef == "R2" && e.Cevap.KontrolListesi[1].Hedef == "",
        "Kontrol listesi maddeleri taşınır; olmayan kattaki madde düşer");
    Kontrol(KontrolKodEsleme.Esle(eskiPaket, eskiPaket, cevap).Ayni, "Aynı pakette cevap değişmeden uygulanır");
}

Console.WriteLine();
Console.WriteLine($"BinaYorum regresyonu: {gecen}/{gecen + kalan} geçti");
return kalan == 0 ? 0 : 1;

/// Faz 5 testleri için sahte sağlayıcı: istekleri kaydeder, verilen metni "tamamlanmış" cevap olarak döner.
sealed class SahteSaglayici(Func<Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YapayZekaIstegi, string> cevap, bool ret = false)
    : Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.IYapayZekaSaglayicisi
{
    public List<Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YapayZekaIstegi> Istekler { get; } = new();
    public string Kod => "sahte";
    public string Ad => "Sahte";
    public string Model => "sahte-1";
    public double GirisFiyati => 1.0;
    public double CikisFiyati => 2.0;
    public Task<Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YapayZekaCevabi> CagirAsync(
        Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YapayZekaIstegi istek, CancellationToken iptal = default)
    {
        iptal.ThrowIfCancellationRequested();
        Istekler.Add(istek);
        return Task.FromResult(new Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma.YapayZekaCevabi(
            cevap(istek), !ret, ret ? "refusal" : "completed", Model, 1000, 100, TimeSpan.FromSeconds(1), "", ret));
    }
}
