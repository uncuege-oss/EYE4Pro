using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;

namespace Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// YORUM çağrısının sabit parçaları: talimat, yapılandırılmış çıktı şeması ve kullanıcı mesajı.
/// API istemcisinden bağımsızdır; ücretsiz testlerde ve token sayımında da aynı metin kullanılır.
/// </summary>
public static class CizimYorumuSozlesmesi
{
    /// Talimat veya şema değişirse artırılır; yorum dosyasına yazılır ki sonuçlar karşılaştırılabilsin.
    public const int Surum = 1;

    public const string Talimat = """
        Sen EYE4PRO mühendislik programının mimari çizim yorumlayıcısısın. Sana bir mimari DWG
        projesinden programın otomatik çıkardığı özeti veriyorum. Programın C# motoru bu çizimden
        binayı kuracak: katlar, odalar ve mahal adları, kapı ve pencere açıklıkları. Senin görevin
        motorun hangi pafta, katman, blok ve attribute'ları kullanacağına karar vermek. Geometri
        üretmiyorsun; motor senin seçtiğin kaynaklardan üretecek ve sonucu kullanıcı denetleyecek.

        Özetin yapısı:
        - Aciklama ve Sutunlar: kimliklerin anlamı ve dizi satırlarının sütun sırası. Koordinatlar ham
          çizim birimindedir; M ya da M2 ile biten değerler önerilen birimle metreye çevrilmiştir.
        - Birim: bildirilen birim ve her aday birim için kanıt (yazılı alan eşleşmesi, kapı etiketi ile
          kapı yayı eşleşmesi, kapı yayı sayısı, yazı yüksekliği) ile önerilen birim.
        - Cerceveler (C kimlikleri): pafta çerçevesi olabilecek büyük dikdörtgenler ve içerikleri
          (başlıklar, kotlar, mahal örnekleri, oda/etiket/açıklık sayıları).
        - Kumeler (F kimlikleri): çizgilerin mekânsal kümeleri. Bir küme birden çok paftayı içerebilir.
        - Katmanlar, Bloklar: nesne tipleri, metin örnekleri, en sık bloklar, 90° yay sayısı.
        - OdaKatmanlari: kapalı poligon ve tarama taşıyan katmanlar; etiketli olanlar için aday satırları.
        - EtiketGruplari: attribute'lu bloklar (mahal, doğrama, kot) ve sınıflanmış metinler.
        - AciklikGruplari ve YayGruplari: kapı/pencere olabilecek bloklar ve serbest kapı yayları.
        - Kesintiler: özete sığmayıp kısaltılan listeler.

        Kurallar:
        - Yalnız özette geçen katman, blok ve attribute etiketi adlarını ve C/F kimliklerini kullan.
          Adları büyük/küçük harf, boşluk ve Türkçe karakterleriyle birebir yaz; ad uydurma.
        - Paftalar: kat planı olan her paftayı listele. Kesit, görünüş, çatı planı, vaziyet ve detay
          paftalarını da türleriyle listele ki motor onları atlasın. Aynı paftayı çizen iç içe
          çerçevelerden yalnız birini yaz. Pafta başlığı yoksa katı kotlardan (±0.00 zemin, eksi kotlar
          bodrum), mahal adlarından ve numaralarından çıkar. Birden çok yapı varsa (ör. ana bina ve
          havuz) Bina alanına yapının adını yaz; tek yapıysa boş bırak.
        - KatSirasi: bodrum -1, zemin 0, birinci kat 1 ve böyle devam eder; kat planı olmayan paftalarda 0.
          TabanKotuM: döşemenin ±0.00'a göre kotu, metre; bilinmiyorsa null.
        - OdaKaynagi: odaları en iyi temsil eden katmanları seç; mahal etiketi taşıyan poligon oranı
          yüksek katmanı tercih et. Uygun kapalı poligon ya da tarama yoksa duvar_boslugu stratejisini
          ve duvar katmanlarını seç.
        - AdKaynagi ve DogramaEtiketi: attribute'lu bloklarda attribute etiket adlarını (ör. KOD, EN, BOY)
          AttributeSirasi alanından al. Aynı etiket adı blokta birden çok kez geçiyorsa sırasını ekle
          (ör. ikinci MAHAL attribute'u için MAHAL#2). Kullanılmayan alanı boş metin bırak.
        - Aciklik.Bloklar: kapı ve pencere bloklarını ve tiplerini listele; tefriş, kolon ve sembol
          bloklarını yazma.
        - Birim: özetin önerdiği birime katılmıyorsan nedenini yaz.
        - Emin olmadığın her kararda Guven alanını düşür ve Notlar'a kısa bir belirsizlik notu ekle.
          Bu sözlükle ifade edilemeyen bir yöntem gerekiyorsa desteklenmeyen_kalip notu yaz.
        - Gerekçeleri bir iki cümleyle, somut kanıta (kimlik, sayı, başlık) dayanarak yaz.
        """;

    /// <summary>Yapılandırılmış çıktı (output_config.format) şeması. Tüm nesneler kapalı, tüm alanlar zorunlu.</summary>
    public const string Sema = """
        {
          "type": "object", "additionalProperties": false,
          "required": ["Birim", "Paftalar", "OdaKaynagi", "AdKaynagi", "Aciklik", "Kotlar", "Yoksay", "Notlar"],
          "properties": {
            "Birim": {
              "type": "object", "additionalProperties": false, "required": ["Secim", "Guven", "Gerekce"],
              "properties": {
                "Secim": { "type": "string", "enum": ["mm", "cm", "m"] },
                "Guven": { "$ref": "#/$defs/guven" },
                "Gerekce": { "type": "string" }
              }
            },
            "Paftalar": {
              "type": "array",
              "items": {
                "type": "object", "additionalProperties": false,
                "required": ["Kaynak", "Tur", "KatAdi", "KatSirasi", "TabanKotuM", "Bina", "Guven", "Gerekce"],
                "properties": {
                  "Kaynak": { "type": "string", "description": "Cerceveler'deki C kimliği ya da Kumeler'deki F kimliği" },
                  "Tur": { "type": "string", "enum": ["kat_plani", "cati_plani", "kesit", "gorunus", "vaziyet", "detay", "diger"] },
                  "KatAdi": { "type": "string" },
                  "KatSirasi": { "type": "integer" },
                  "TabanKotuM": { "anyOf": [{ "type": "number" }, { "type": "null" }] },
                  "Bina": { "type": "string" },
                  "Guven": { "$ref": "#/$defs/guven" },
                  "Gerekce": { "type": "string" }
                }
              }
            },
            "OdaKaynagi": {
              "type": "object", "additionalProperties": false,
              "required": ["Strateji", "Katmanlar", "DuvarKatmanlari", "Guven", "Gerekce"],
              "properties": {
                "Strateji": { "type": "string", "enum": ["kapali_poligon_katmani", "tarama_katmani", "duvar_boslugu", "birlesik"] },
                "Katmanlar": { "type": "array", "items": { "type": "string" } },
                "DuvarKatmanlari": { "type": "array", "items": { "type": "string" } },
                "Guven": { "$ref": "#/$defs/guven" },
                "Gerekce": { "type": "string" }
              }
            },
            "AdKaynagi": {
              "type": "object", "additionalProperties": false,
              "required": ["Strateji", "Blok", "AdEtiketi", "NoEtiketi", "AlanEtiketi", "MetinKatmanlari", "Guven", "Gerekce"],
              "properties": {
                "Strateji": { "type": "string", "enum": ["blok_attribute", "metin_katmani", "yok"] },
                "Blok": { "type": "string" },
                "AdEtiketi": { "type": "string" },
                "NoEtiketi": { "type": "string" },
                "AlanEtiketi": { "type": "string" },
                "MetinKatmanlari": { "type": "array", "items": { "type": "string" } },
                "Guven": { "$ref": "#/$defs/guven" },
                "Gerekce": { "type": "string" }
              }
            },
            "Aciklik": {
              "type": "object", "additionalProperties": false,
              "required": ["Bloklar", "YayKatmanlari", "DogramaEtiketi", "Guven", "Gerekce"],
              "properties": {
                "Bloklar": {
                  "type": "array",
                  "items": {
                    "type": "object", "additionalProperties": false, "required": ["Blok", "Tip"],
                    "properties": {
                      "Blok": { "type": "string" },
                      "Tip": { "type": "string", "enum": ["kapi", "pencere", "kapi_pencere", "diger"] }
                    }
                  }
                },
                "YayKatmanlari": { "type": "array", "items": { "type": "string" } },
                "DogramaEtiketi": {
                  "anyOf": [
                    { "type": "null" },
                    {
                      "type": "object", "additionalProperties": false,
                      "required": ["Kaynak", "Blok", "Katman", "KodEtiketi", "EnEtiketi", "BoyEtiketi"],
                      "properties": {
                        "Kaynak": { "type": "string", "enum": ["blok_attribute", "metin"] },
                        "Blok": { "type": "string" },
                        "Katman": { "type": "string" },
                        "KodEtiketi": { "type": "string" },
                        "EnEtiketi": { "type": "string" },
                        "BoyEtiketi": { "type": "string" }
                      }
                    }
                  ]
                },
                "Guven": { "$ref": "#/$defs/guven" },
                "Gerekce": { "type": "string" }
              }
            },
            "Kotlar": {
              "type": "object", "additionalProperties": false,
              "required": ["Strateji", "Blok", "Etiket", "MetinKatmanlari", "Gerekce"],
              "properties": {
                "Strateji": { "type": "string", "enum": ["blok_attribute", "metin", "yok"] },
                "Blok": { "type": "string" },
                "Etiket": { "type": "string" },
                "MetinKatmanlari": { "type": "array", "items": { "type": "string" } },
                "Gerekce": { "type": "string" }
              }
            },
            "Yoksay": {
              "type": "object", "additionalProperties": false, "required": ["Katmanlar", "Bloklar"],
              "properties": {
                "Katmanlar": { "type": "array", "items": { "type": "string" } },
                "Bloklar": { "type": "array", "items": { "type": "string" } }
              }
            },
            "Notlar": {
              "type": "array",
              "items": {
                "type": "object", "additionalProperties": false, "required": ["Tur", "Metin"],
                "properties": {
                  "Tur": { "type": "string", "enum": ["belirsizlik", "desteklenmeyen_kalip", "dusuk_guven"] },
                  "Metin": { "type": "string" }
                }
              }
            }
          },
          "$defs": { "guven": { "type": "string", "enum": ["yuksek", "orta", "dusuk"] } }
        }
        """;

    public static string KullaniciMesaji(string ozetJson) =>
        "Aşağıdaki çizim özetini yorumla ve kararlarını şemaya uygun JSON olarak ver.\n\n<cizim_ozeti>\n" + ozetJson + "\n</cizim_ozeti>";

    private static readonly JsonSerializerOptions Okuma = new() { PropertyNameCaseInsensitive = false };

    public static CizimYorumu Oku(string json) =>
        JsonSerializer.Deserialize<CizimYorumu>(json, Okuma) ?? throw new JsonException("Yorum boş.");
}
