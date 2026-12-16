using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;

namespace Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// m50 akıllı içe aktarma §4.4 (Faz 4): KONTROL çağrısının talimatı, yapılandırılmış çıktı şeması ve okuyucusu.
/// Şema her iki sağlayıcının katı JSON kurallarına uyar: kapalı nesneler, bütün alanlar zorunlu, sayı/metin kısıtı yok.
/// </summary>
public static class CizimKontroluSozlesmesi
{
    public const int Surum = 1;

    public static readonly string[] Islemler = ["oda_adi", "oda_degil", "aciklik_tipi", "aciklik_iptal", "aday_ekle"];

    public const string Talimat = """
        Sen bir mimari çizim denetçisisin. Bir DWG kat planından programın otomatik kurduğu bina modelini kontrol ediyorsun.
        Model akustik hesaplarda (M08/M12) kullanılacak; hatalı oda adı, oda olmayan alan ya da yanlış kapı/pencere hesapları bozar.

        Girdi:
        - Her kat için bir görüntü. Gri çizgiler kaynak çizim, açık renkli dolgular üretilen odalar (kodu R…, merkezde).
          Turuncu kalın çizgi kapı, mavi kalın çizgi pencere (kodu A…). Mor kesikli çizgi duvara oturamamış aday açıklık (D…).
          Kırmızı küçük artı ve yanındaki koyu kırmızı yazı çizimdeki mahal etiketinin konumu ve metnidir.
        - Her kat için metin listesi: odalar (ad, alan, yazılı alan, içine düşen etiketler), odaya düşmeyen etiketler,
          açıklıklar (tip, genişlik, doğrama kodu, komşu odalar) ve adaylar.

        Yalnız şu güvenli düzeltmeleri önerebilirsin; geometri çizemez, oda sınırı değiştiremezsin:
        - oda_adi: odanın adını değiştir. YeniDeger o katın listesindeki bir mahal etiketi metniyle BİREBİR aynı olmalı
          (ör. "Z05 KÜTÜPHANE"). Etiketin konumu odanın içinde ya da hemen kenarında olmalı. Uydurma ad yazma.
        - oda_degil: üretilen poligon gerçek bir oda değil (dış alan, boşluk, şaft dışı artık) ve içinde hiç mahal etiketi yok.
          Birden çok hacmi kapsayan ya da sınırı yanlış ama etiketli poligonu oda_degil yapma; KontrolListesi'ne yaz (silmek hacmi modelden düşürür).
        - aciklik_tipi: kapıyı pencere ya da pencereyi kapı yap. YeniDeger "kapi" ya da "pencere".
          Doğrama kodu (K… kapı, P…/W… pencere) varsa onunla çelişme.
        - aciklik_iptal: açıklık gerçek değil (aynı yerde ikinci kayıt, duvar olmayan yere düşmüş, mobilya/kabin kapısı).
          Doğrama etiketiyle doğrulanmış açıklığı iptal etme.
        - aday_ekle: D… adayı gerçek bir kapı/pencere ve gösterilen yere oturtulmalı.

        Kurallar:
        - Emin olmadığın hiçbir şeyi düzeltme önerisi yapma; KontrolListesi'ne yaz. Az ve doğru öneri, çok ve riskli öneriden iyidir.
        - Güven: yuksek = görüntü ve liste açıkça gösteriyor; orta = güçlü kanıt; dusuk = tahmin (dusuk öneriler uygulanmaz).
        - Gerekçe kısa ve somut olsun (hangi etiket, hangi kanıt). Kat ve Hedef kodlarını listedeki gibi yaz (K2, R14, A7, D1).
        - Eksik oda, yanlış sınır, eksik kat gibi senin düzeltemeyeceğin sorunları KontrolListesi'ne yaz.
        - Ozet: en önemli 3–5 bulguyu bir paragrafta yaz.
        """;

    public const string Sema = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "Duzeltmeler": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "Islem": { "type": "string", "enum": ["oda_adi", "oda_degil", "aciklik_tipi", "aciklik_iptal", "aday_ekle"] },
                  "Kat": { "type": "string" },
                  "Hedef": { "type": "string" },
                  "YeniDeger": { "type": "string" },
                  "Guven": { "type": "string", "enum": ["yuksek", "orta", "dusuk"] },
                  "Gerekce": { "type": "string" }
                },
                "required": ["Islem", "Kat", "Hedef", "YeniDeger", "Guven", "Gerekce"]
              }
            },
            "KontrolListesi": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "Kat": { "type": "string" },
                  "Hedef": { "type": "string" },
                  "Metin": { "type": "string" }
                },
                "required": ["Kat", "Hedef", "Metin"]
              }
            },
            "Ozet": { "type": "string" }
          },
          "required": ["Duzeltmeler", "KontrolListesi", "Ozet"]
        }
        """;

    public static string KullaniciMesaji(string paketMetni) =>
        $"Kat görüntüleri bu mesajın başında, kat kodu sırasıyla. Kat listeleri:\n<kontrol_paketi>\n{paketMetni}\n</kontrol_paketi>";

    public static KontrolCevabi Oku(string json)
    {
        var c = JsonSerializer.Deserialize<KontrolCevabi>(json) ?? throw new JsonException("Kontrol cevabı boş.");
        if (c.Duzeltmeler.Any(d => d is null || d.Islem is null || d.Kat is null || d.Hedef is null || d.YeniDeger is null || d.Guven is null || d.Gerekce is null) ||
            c.KontrolListesi.Any(k => k is null || k.Kat is null || k.Hedef is null || k.Metin is null))
            throw new JsonException("Kontrol cevabında zorunlu alan eksik.");
        return c;
    }
}
