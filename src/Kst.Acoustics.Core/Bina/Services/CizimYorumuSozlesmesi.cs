using System.Text.Json;
using System.Text.Json.Nodes;
using Kst.Acoustics.Core.Bina.Models;

namespace Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// YORUM çağrısının sabit parçaları: talimat, yapılandırılmış çıktı şeması ve kullanıcı mesajı.
/// API istemcisinden bağımsızdır; ücretsiz testlerde ve token sayımında da aynı metin kullanılır.
/// </summary>
public static class CizimYorumuSozlesmesi
{
    /// Talimat veya şema değişirse artırılır; yorum dosyasına yazılır ki sonuçlar karşılaştırılabilsin.
    /// Sürüm 2: pafta bölgesi, birden çok mahal bloğu ve doğrama etiketi bloğu (Faz 3).
    public const int Surum = 2;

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
        - Bolge: paftanın tamamı tek kat planıysa null. Aynı pafta iki yapının ya da iki katın planını
          taşıyorsa paftayı her biri için ayrı listele ve her kayda o planı çevreleyen dikdörtgeni
          [minX, minY, maxX, maxY] olarak ham çizim biriminde yaz; sınırı etiket ve oda adayı
          koordinatlarından çıkar, planın tamamını içine al. Motor her odayı, etiketi ve açıklığı onu
          içeren en küçük kat bölgesine atar; iç içe kat çerçevelerinde de bu kural geçerlidir.
        - KatSirasi: bodrum -1, zemin 0, birinci kat 1 ve böyle devam eder; kat planı olmayan paftalarda 0.
          TabanKotuM: döşemenin ±0.00'a göre kotu, metre; bilinmiyorsa null.
        - OdaKaynagi: odaları en iyi temsil eden katmanları seç; mahal etiketi taşıyan poligon oranı
          yüksek katmanı tercih et. Uygun kapalı poligon ya da tarama yoksa duvar_boslugu stratejisini
          seç. DuvarKatmanlari'nı her durumda doldur: seçilen katmanda poligonu olmayan katlarda motor
          bu duvar katmanlarıyla duvar boşluğu yöntemine düşer.
        - AdKaynagi.Bloklar ve Aciklik.DogramaEtiketleri: aynı bilgiyi taşıyan bütün blokları listele
          (ör. yapılar farklı mahal blokları kullanıyorsa her birini). Attribute etiket adlarını
          (ör. KOD, EN, BOY) AttributeSirasi alanından al. Aynı etiket adı blokta birden çok kez
          geçiyorsa sırasını ekle (ör. ikinci MAHAL attribute'u için MAHAL#2). Kullanılmayan alanı boş
          metin bırak.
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
                "required": ["Kaynak", "Tur", "KatAdi", "KatSirasi", "TabanKotuM", "Bina", "Bolge", "Guven", "Gerekce"],
                "properties": {
                  "Kaynak": { "type": "string", "description": "Cerceveler'deki C kimliği ya da Kumeler'deki F kimliği" },
                  "Tur": { "type": "string", "enum": ["kat_plani", "cati_plani", "kesit", "gorunus", "vaziyet", "detay", "diger"] },
                  "KatAdi": { "type": "string" },
                  "KatSirasi": { "type": "integer" },
                  "TabanKotuM": { "anyOf": [{ "type": "number" }, { "type": "null" }] },
                  "Bina": { "type": "string" },
                  "Bolge": {
                    "anyOf": [{ "type": "null" }, { "type": "array", "items": { "type": "number" } }],
                    "description": "[minX, minY, maxX, maxY] ham çizim biriminde; paftanın tamamı tek plansa null"
                  },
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
              "required": ["Strateji", "Bloklar", "MetinKatmanlari", "Guven", "Gerekce"],
              "properties": {
                "Strateji": { "type": "string", "enum": ["blok_attribute", "metin_katmani", "yok"] },
                "Bloklar": {
                  "type": "array",
                  "items": {
                    "type": "object", "additionalProperties": false,
                    "required": ["Blok", "AdEtiketi", "NoEtiketi", "AlanEtiketi"],
                    "properties": {
                      "Blok": { "type": "string" },
                      "AdEtiketi": { "type": "string" },
                      "NoEtiketi": { "type": "string" },
                      "AlanEtiketi": { "type": "string" }
                    }
                  }
                },
                "MetinKatmanlari": { "type": "array", "items": { "type": "string" } },
                "Guven": { "$ref": "#/$defs/guven" },
                "Gerekce": { "type": "string" }
              }
            },
            "Aciklik": {
              "type": "object", "additionalProperties": false,
              "required": ["Bloklar", "YayKatmanlari", "DogramaEtiketleri", "Guven", "Gerekce"],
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
                "DogramaEtiketleri": {
                  "type": "array",
                  "items": {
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

    /// Sürüm 1 yorumları (tek mahal bloğu, tek doğrama etiketi, bölgesiz pafta) sürüm 2'ye yükseltilerek okunur.
    public static CizimYorumu Oku(string json)
    {
        var kok = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Yorum boş.");
        if (kok["AdKaynagi"] is JsonObject ad && ad["Bloklar"] is null)
        {
            var blok = ad["Blok"]?.GetValue<string>() ?? "";
            var liste = new JsonArray();
            if (blok.Length > 0)
                liste.Add(new JsonObject {
                    ["Blok"] = blok, ["AdEtiketi"] = ad["AdEtiketi"]?.GetValue<string>() ?? "",
                    ["NoEtiketi"] = ad["NoEtiketi"]?.GetValue<string>() ?? "", ["AlanEtiketi"] = ad["AlanEtiketi"]?.GetValue<string>() ?? ""
                });
            foreach (var eski in new[] { "Blok", "AdEtiketi", "NoEtiketi", "AlanEtiketi" }) ad.Remove(eski);
            ad["Bloklar"] = liste;
        }
        if (kok["Aciklik"] is JsonObject ac && ac["DogramaEtiketleri"] is null)
        {
            var liste = new JsonArray();
            if (ac["DogramaEtiketi"] is JsonObject d) liste.Add(d.DeepClone());
            ac.Remove("DogramaEtiketi");
            ac["DogramaEtiketleri"] = liste;
        }
        return kok.Deserialize<CizimYorumu>(Okuma) ?? throw new JsonException("Yorum boş.");
    }
}
