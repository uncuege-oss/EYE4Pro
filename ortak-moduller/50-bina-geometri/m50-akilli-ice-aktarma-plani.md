# M50 — Tek Hamlede DWG → Bina Geometrisi Planı (B yolu: yerel dönüşüm + özet + Claude API)

> **Durum:** Sürüm 9 (2026-12-17). **Faz 1 (çizim özeti)**, **Faz 0 (dış program yönetimi)**, **Faz 2 (YORUM fizibilitesi)**
> ve **Faz 3 (strateji motoru)** tamamlandı — sonuçlar §10–§13 ve codex50 §17–§20. **Faz 4 (KONTROL çağrısı + güvenlik ağı)** tamamlandı (§15, codex50 §22). **Faz 5 (M50 arayüzü)** tamamlandı (§16, codex50 §23). **Faz 6 (kalite döngüsü)** tamamlandı (§17, codex50 §24). **Faz 7 (zor dosyalar)** sürüyor: metinden mahal, kapı boşluğu, kontrol kodu eşleme, açıklıklar ve kısımların tek binada birleşmesi (§18–§21, codex50 §25–§28).
> **Seçilen yol (B):** DWG bilgisayarda ODA File Converter ile DXF'e çevrilir. Programın C# motoru
> çizimin özetini çıkarır. Yorum gerektiren kararları Claude API verir. Modeli yine C# motoru kurar.
> `.e4bina` formatı değişmez.

## 1. Kullanıcı kararları

| Tarih | Karar |
|---|---|
| 2026-12-16 | DWG tek yükleme hareketiyle odalara ayrılmalı. Mahal adları ve kapı/pencere konumları doğru gelmeli; sonuç M08/M12'de doğrudan kullanılmalı. Kullanıcı yalnız minör düzeltme yapar. |
| 2026-12-16 | `.e4bina` formatı değişmez. Her oda bir `BinaOda`, kapı/pencereler `BinaAciklik`. M08 bölme üretimi değişmez. |
| 2026-12-16 | DWG'ler anonim; her mimarın çizim yapısı farklı. Ofis profili yaklaşımı geçersiz. IFC yok. KVKK engeli yok. |
| 2026-12-16 | API yolu, zorlaşan dosyalarla sürekli test imkânı vermeli. |
| 2026-12-16 | **B yolu seçildi:** yerel ODA dönüşümü + yerel özet + Claude API. ODA File Converter kullanıcı bilgisayarına kuruldu (27.11). |
| 2026-12-16 | Programın ilk kurulumunda ODA File Converter kurulumu sunulacak. Programın ihtiyaç duyduğu dış programlar bir menüde listelenecek ve gerektiğinde oradan kurulabilecek. Kurulum dosyaları programa gömülmeyecek; resmi bağlantıdan indirilecek. |

## 2. Ölçümler

**Bugünkü hat (Yeşilova DWG):** 1 kat, **0 oda, 0 açıklık**. Dosyada ise şunlar hazır:
108 net mahal poligonu, 190 adlı mahal bloğu (ad/alan/no), 313 doğrama etiketi (K1 100×220 vb.),
96 kot bloğu ve kat başlıkları. 108 poligonun 102'sinin alanı yazılı alanla %5 içinde tutuyor.

Kök nedenler:
- Başlıkta birim mm yazıyor, gerçekte cm.
- Blok attribute'ları ve net alan katmanları okunmuyor.
- Pafta/kat ayırma başarısız.

**ODA ile yerel dönüşüm (bu bilgisayar, ODA 27.11):**
- DWG → DXF: **5,5 sn**. DXF boyutu 46,6 MB.
- netDxf okuma: **2,6 sn**.
- İçerik AutoCAD çıktısıyla aynı: 33 katman, 5.200 blok tanımı, 58.910 nesne, 2.469 insert,
  628 attribute'lu insert.
- Programın arama sırası ODA'yı AutoCAD'den önce buluyor (`MimariCadDosyasi.MotorBul`).

## 3. Hedef akış (kullanıcının gözünden)

1. M50 → **"Mimari Proje Yükle…"** → DWG seç. Tek buton.
2. İlerleme: "Dönüştürülüyor → çizim özeti → yapay zekâ yorumu → odalar ve açıklıklar →
   kontrol". Yaklaşık hedef: 1 dakikanın altında. Gerçek süre Faz 2'de ölçülecek.
3. Katlar, adlı odalar ve açıklıklar ekranda açılır. Yanında **kontrol listesi**: adı bulunamayan
   mahal, düşük güvenli oda, duvara oturmayan açıklık. Tıklanan öğe çizimde vurgulanır.
4. Küçük düzeltmeler mevcut M50 araçlarıyla yapılır → **Kaydet** (`.e4bina.json`, aynı format).
5. M08 / M12 bugünkü "Bina Geometrisi Yükle" akışıyla kullanır.

## 4. B yolu mimarisi

```
Kullanıcı bilgisayarı (EYE4PRO, C#)                              Claude API
────────────────────────────────────────────────────────         ───────────────────────
1 DWG → DXF            ODA File Converter (≈5 sn)
2 Çizim özeti          netDxf + mevcut Core servisleri (ücretsiz)
3 Yorum isteği         özet JSON ─────────────────────────────────► Çağrı 1: YORUM
                       ◄──────────────── yorum JSON (şemalı)         (yapılandırılmış çıktı)
4 Model kurulumu       yorumu uygula → BinaGeometri (ücretsiz)
5 Kontrol isteği       kat görüntüsü + şüpheli öğeler ────────────► Çağrı 2: KONTROL
                       ◄──────────────── düzeltme listesi            (görüntü + şemalı çıktı)
6 Güvenlik ağı         düzeltmeleri uygula, doğrula, M08 kuru çalıştırma
7 M50 ekranı           sonuç + kontrol listesi
```

İlke: **Claude kararı verir, geometriyi C# motoru üretir.** Claude koordinat üretmez; "hangi katman
duvar", "hangi poligon oda", "bu ad hangi odaya ait", "bu blok kapı mı" gibi kararlar verir. Böylece:
- **Az token:** 46 MB çizim yerine özet gider.
- **Tekrarlanabilirlik:** geometri her seferinde aynı motorla üretilir.
- **Format uyumu:** çıktı mevcut servislerle kurulduğu için `.e4bina` ve M08/M12 uyumu korunur.

### 4.1 Adım 2 — Çizim özeti (`CizimOzeti`, yerel, ücretsiz)
Sabit boyutlu, örneklenmiş bir JSON. Tüm geometri gönderilmez.

- **Birim kanıtı:** başlıktaki birim; mm/cm/m adayları için puanlar. Kanıtlar: kapalı poligon alanı ↔
  attribute'ta yazılı alan, DIMENSION ölçümü ↔ geometrik uzunluk, kapı genişliği dağılımı.
- **Paftalar:** pafta çerçeveleri ve kat alanı poligonları (bbox), içlerindeki başlık metinleri,
  nesne yoğunluğu.
- **Katmanlar:** ad, nesne tipi sayıları, kapalı poligon sayısı ve alan dağılımı, paralel çizgi
  aralığı histogramı (duvar kalınlığı ipucu), metin örnekleri.
- **Bloklar:** ad, adet, katman, boyut (bbox), içinde yay olup olmadığı, attribute etiketleri ve
  örnek değerleri (ör. `AAMAHAL: MAHAL=TEMİZLİK ODASI | 4.42 m² | 106`).
- **Aday listeleri** (kimlikli, kısaltılmış):
  - oda adayı kapalı poligonlar (alan, merkez),
  - etiket adayları (metin/attribute, konum),
  - açıklık adayları (yay, kapı/pencere benzeri insert, doğrama etiketi).

  Claude bu kimliklerle karar bildirir.
- **Boyut sınırı:** büyük katmanlarda örnekleme; hedef özet boyutu Faz 1'de ölçülüp sabitlenir.

### 4.2 Adım 3 — Çağrı 1: YORUM (yapılandırılmış çıktı)
Claude'un döndürdüğü JSON, motorun bildiği **strateji sözlüğü** ile sınırlıdır (şemayla doğrulanır):

| Karar | Seçenekler (motorun desteklediği) |
|---|---|
| Birim | mm / cm / m (+ gerekçe) |
| Paftalar | hangi pafta hangi kat; kat adı, sıra, taban kotu; elenen paftalar (kesit, görünüş, çatı, vaziyet) |
| Oda kaynağı | kapalı poligon katmanı X · tarama (hatch) katmanı X · duvar katmanlarından boşluk tarama (katmanlar Y) · bunların sıralı birleşimi |
| Ad kaynağı | blok attribute'u (blok, etiket, sıra) · metin katmanı · aday kimliği → oda eşlemesi |
| Kapı/pencere kaynağı | insert deseni (blok adı/katman → tip) · yay katmanları · doğrama etiketi (blok, KOD/EN/BOY etiketleri) · duvar boşluğu |
| Kotlar | kot bloğu attribute'u · metin deseni · kesit kanıtı |
| Yoksay | katmanlar/bloklar (tefriş, ölçü, tarama, görünüş…) |
| Notlar | belirsizlikler, düşük güvenli kararlar |

Sözlükte olmayan bir yorum gerekirse Claude bunu "desteklenmeyen kalıp" notu olarak bildirir.
Bu notlar sözlüğü büyütmenin girdisi olur (bkz. §6).

### 4.3 Adım 4 — Model kurulumu (yerel, ücretsiz)
Mevcut Core servisleri yeniden kullanılır: boşluk tarama, `AciklikTespitServisi`, `OdaBolmeServisi`,
`MimariKatYukseklikServisi`, `MimariProjeMetinServisi`. Yeni okuyucular eklenir:
- **Attribute'lu blok okuyucu:** mahal adı/no/alan, doğrama kodu/ölçü, kot.
- **Kapalı poligon / tarama sınırından oda okuyucu.**
- **Insert tabanlı açıklık okuyucu:** konum, dönüş, ölçek, bbox → genişlik ve duvar üzerindeki yer.
- **Doğrama etiketi eşleyici:** en yakın açıklığa tekil eşleşme; aynı kodun katlara göre farklı
  ölçüsü desteklenir.

### 4.4 Adım 5 — Çağrı 2: KONTROL (görüntü)
- Her kat için: kaynak plan görüntüsü ve üretilen odaların/açıklıkların bindirildiği görüntü
  (programın mevcut çizim kodundan PNG), ayrıca şüpheli öğeler listesi.
- Claude yalnız **güvenli düzeltme** önerir: oda adı değiştir, "oda değil" işaretle, açıklık tipini
  değiştir, açıklığı sil, eksik açıklık adayını etkinleştir. Geometri çizmez.
- Öneriler güvenlik ağından geçerek uygulanır. Uygulanmayanlar kontrol listesine düşer.

### 4.5 Adım 6 — Güvenlik ağı (M08/M12 uyumu)
Mevcut koddan çıkarılan sözleşme (`OdaTespitServisi`, `BinaGeometriMekanAdapteri`):
- Odalar **net iç poligon** olmalı. Komşu kenarlar paralel (yön uyumu ≥0,985), aralarındaki duvar
  boşluğu **≤0,80 m**, örtüşme ≥%10 olmalı. Bölme bu kurallarla üretilir.
- Açıklık uçları bir duvar yüzüne **≤0,20 m** olmalı.

Kontroller:
1. Poligon geçerliliği (kapalı, kendini kesmeyen, alan > 0); yazılı alanla büyük fark işaretlenir.
2. Açıklıkları en yakın oda kenarına yapıştırma.
3. **M08 kuru çalıştırma:** hedef, eşleşmeyen açıklık sayısının 0 olması.
4. Birim akıl kontrolü: oda alanı 1–5.000 m², kapı genişliği 0,6–3 m.

Mahal no, güven ve karar kaynağı `BinaKat.IceriAktarimNotlari`'na yazılır; `.e4bina` şeması değişmez.

### 4.6 Claude API kullanımı
- **SDK ve model:** resmi C# SDK (NuGet `Anthropic`), model `claude-opus-5-5`. Model ve çaba
  (effort) ayarı Faz 2 ölçümüyle seçilir; daha ucuz modele geçiş kullanıcının kararıdır.
- **Yapılandırılmış çıktı:** iki çağrıda da JSON şeması (`output_config.format`).
- **Önbellek:** sabit sistem talimatı + uzmanlık metni (Türk mimari çizim alışkanlıkları, strateji
  sözlüğü) prompt caching ile önbelleğe alınır; tekrar eden çağrılarda bu kısım ucuzlar.
- **Ret durumları:** reddedilen istek (`refusal`) kontrol edilir ve sunucu tarafı yedek model
  (`fallbacks`) açılır.
- **Kimlik:** Anthropic Console hesabının API anahtarı program ayarlarında Windows DPAPI ile
  şifreli saklanır; depoya ve proje dosyasına yazılmaz. Geliştirmede `ant auth login` kullanılabilir.
- **İnternet/anahtar yoksa:** yalnız yerel adımlar çalışır (özet + yerel sezgiler). Sonuç kontrol
  listesinde "yapay zekâ yorumu yapılmadı" notuyla açılır.

## 5. Dış program yönetimi ("Gerekli Programlar")

### 5.1 Katalog
`DisProgramKatalogu` (Core'da, M50 ve Metraj ortak kullanır). Her kayıtta şunlar bulunur:
- ad, kullanım amacı, gereklilik (gerekli/isteğe bağlı) ve kullanan modüller,
- algılama yöntemi (bilinen klasörler, PATH, kullanıcının elle seçtiği yol), en düşük sürüm,
- resmi indirme sayfası, doğrudan indirme bağlantısı,
- beklenen imza yayıncısı, kurulum biçimi.

| Program | Gereklilik | Kullanan | Algılama | Kurulum |
|---|---|---|---|---|
| ODA File Converter | DWG için gerekli | M50 Mimari Proje Yükle, Metraj | `Program Files\ODA\ODAFileConverter *`, PATH, ayardaki yol | MSI, yönetici izni (UAC) ile |
| AutoCAD (Core Console) | İsteğe bağlı alternatif | M50 | `Program Files\Autodesk\*\accoreconsole.exe` | Yalnız algılanır; programdan kurulmaz (ücretli lisans) |
| Anthropic API erişimi | Yapay zekâ yorumu için gerekli | M50 | Ayardaki anahtar + bağlantı testi | Program değil; sihirbazda hesap bağlama adımı |

### 5.2 "Gerekli Programlar" penceresi (Ayarlar menüsü)
- Her program için durum: kurulu / sürüm / yol / eksik.
- Düğmeler: **İndir ve Kur**, **Yolu Elle Seç**, **İndirme Sayfasını Aç**, **Yeniden Tara**.
- Seçilen yol ayarlara yazılır. `EYE4PRO_CAD_CONVERTER` ortam değişkeni ve Metraj'ın
  `OdaConverterPath` ayarı bu ortak ayara bağlanır.

### 5.3 İlk çalıştırma sihirbazı
Program bugün zip olarak dağıtılıyor; ayrı bir kurulum programı yok. Bu yüzden "ilk kurulum",
ilk çalıştırmada açılan sihirbaz olarak yapılır. Sihirbazın adımları:
1. Hoş geldiniz.
2. Gerekli programlar: eksik ODA için İndir ve Kur.
3. Yapay zekâ hesabını bağla: API anahtarı + bağlantı testi; atlanabilir.
4. Bitti.

Sihirbaz daha sonra Ayarlar menüsünden yeniden açılabilir. İleride bir kurulum programı yapılırsa
aynı katalog oradan da kullanılır.

### 5.4 İndirme ve kurulum güvenliği
- Kurulum dosyası programa gömülmez; yalnız **katalogdaki resmi `https` bağlantıdan** indirilir.
  İzinli alan adları listelenir (ODA için `opendesign.com`).
- İndirilen dosyanın **Authenticode imzası doğrulanır**; yayıncı `OPEN DESIGN ALLIANCE` olmalı.
  Bu bilgisayardaki 27.11 MSI'si geçerli imzalı. Sabit sürüm için SHA-256 ayrıca kontrol edilir.
  İmza geçersizse kurulum yapılmaz.
- Kurulum yalnız kullanıcı **İndir ve Kur**'a bastığında başlar. Windows yönetici izni penceresi
  (UAC) görünür. Lisans koşulları kurulum programında kullanıcıya gösterilir. MSI kendi tam
  arayüzüyle çalıştırılır (`msiexec /i … /norestart`); pasif mod lisans ekranını atladığı için
  Faz 0'da kullanılmadı.
- SHA-256 hesaplanır ve sonuçta raporlanır, fakat sabitlenmez: resmi Windows bağlantısı sürüm
  numarası taşımadığı için her ODA sürümünde değişir. Güven, imza + yayıncı adı kontrolüne dayanır.
- Dosya `%LOCALAPPDATA%\EYE4PRO\indirilenler` altına iner, kurulumdan sonra silinir.
- Doğrudan bağlantı değişir veya indirme başarısız olursa: **İndirme Sayfasını Aç** + **Kurulum
  Dosyasını Seç** (bugün kullanıcının yaptığı gibi elle indirilen dosya; aynı imza kontrolü).
- **Bağlantı güncelliği:** katalog programla gelir. Sürüm/bağlantı değişikliği için çevrimiçi katalog
  isteniyorsa genel erişimli bir adres gerekir (depo özel olduğu için oradan sunulamaz). Açık karar §8.
- **macOS:** ODA'nın macOS paketi ayrı bir katalog kaydı olarak sonra eklenir (algılama yolu
  `MimariCadDosyasi`'nda zaten var).

## 6. Kalite döngüsü (sürekli test)

- Her yüklemede saklananlar: çizim özeti, iki çağrının girdi/çıktısı, üretilen model, kullanıcının
  düzeltip kaydettiği `.e4bina`. Kaynak DWG yalnız izinle saklanır.
- **Fark = hata ölçüsü:** silinen/eklenen oda, değişen ad, taşınan/eklenen/silinen açıklık. Her
  kullanıcı düzeltmesi bir test örneğine dönüşür.
- **Test koşucusu:** kayıtlı özetler üzerinde yalnız çağrılar yeniden çalıştırılır (DWG gerekmez).
  Talimat/strateji değişikliği yayınlanmadan önce bu sette ölçülür; kötüleştiren değişiklik
  yayınlanmaz. Her test koşusu gerçek ücret doğurur; kullanıcı onayıyla yapılır.
- "Desteklenmeyen kalıp" notları strateji sözlüğüne eklenecek yeni okuyucuların listesidir.
- Ölçütler: adlı mahal oranı, mahal alanı hatası, açıklık bulma/yanlış alarm oranı, M08 eşleşmeyen
  açıklık sayısı, süre ve dosya başı maliyet.

## 7. Fazlar

| Faz | İş | Bitti sayılır | API harcaması |
|---|---|---|---|
| **0. Dış program yönetimi** ✅ | Katalog, algılama, Gerekli Programlar penceresi, ilk çalıştırma sihirbazı, indirme + imza doğrulama + kurulum; Metraj ortak ayar | ODA eksik bir bilgisayarda programdan indirilip kuruluyor; imzasız/yanlış dosya reddediliyor | Yok |
| **1. Çizim özeti** ✅ | `CizimOzeti` üretici + `ImportPreview` CLI komutu; Yeşilova, Beylerbeyi, berecik özetleri | Özet boyutu ölçülü ve sabit; Yeşilova özetinde mahal blokları, net alan katmanı, doğrama etiketleri ve birim kanıtı görünüyor | Yok |
| **2. Fizibilite (YORUM çağrısı)** ✅ | Şema + talimat taslağı; Yeşilova özetiyle tek çağrı; yorumun elle doğrulanması | Doğru birim, kat paftaları, oda/ad/açıklık kaynakları; **token, süre ve maliyet ölçülmüş** | Birkaç çağrı, kullanıcı onayıyla |
| **3. Strateji motoru** ✅ | Yorumu uygulayan C# motoru + yeni okuyucular; Yeşilova uçtan uca | ≥108 adlı mahal (**116**); kapı/pencere sayıları doğrama etiketleriyle tutarlı (**kısmen**: 153/313 etiket eşleşti, §13); M08 kuru çalıştırmada eşleşmeyen açıklık (**0**) | Faz 2 yorumu yeniden kullanıldı; harcama yok |
| **4. KONTROL çağrısı + güvenlik ağı** ✅ | Kat görüntüleri, düzeltme şeması, güvenli uygulama, M08 kuru çalıştırma | Kontrol çağrısı Yeşilova'da en az bir gerçek hatayı yakalıyor (**✓** K1 WC odası "104 MERDİVEN" adlıydı, düzeltildi); bozuk öneriler reddediliyor (**✓**, elle 12 öneride 8 ret; gerçek çağrıda 2 zararlı silme reddedildi) | ChatGPT tek çağrı **$0,074** |
| **5. M50 arayüzü** ✅ | Tek buton, ilerleme/iptal, kontrol listesi, API anahtarı ayarı, çevrimdışı mod | Kullanıcı tek hamlede yükleyip düzeltip kaydediyor (**✓** Yeşilova uygulamada önbellekle uçtan uca açıldı; kontrol listesi tıklanınca çizimde gösteriliyor; kaydetme mevcut M50 akışı) | Önbellekle ücretsiz; kullanımda yükleme başına onaylı |
| **6. Kalite döngüsü** ✅ | Arşiv, fark ölçümü, test koşucusu, talimat sürümleme | Her değişiklik test setinde ölçülüyor (**✓** kuru koşu ücretsiz; çağrılı koşu onaylı; kötüleşmede çıkış kodu 5) | Kuru koşu ücretsiz; çağrılı koşu test başına, onayla |
| **7. Zor dosyalar** ◐ | Yeni DWG'lerle strateji sözlüğünü genişletme | Ölçütler dosya çeşitliliğiyle iyileşiyor (**ilk tur:** berecik ve Beylerbeyi eklendi; metin katmanı mahal okuyucusu, çerçeve ve duvar gövdesi süzgeci; §18) | ChatGPT iki YORUM çağrısı **$0,206** |

- Faz 0 ile Faz 1 birbirinden bağımsızdır; paralel yürüyebilir.
- Mevcut yerel içe aktarma hattı silinmez; yeni motorun yerel adımları onun servislerini kullanır.
- A yolu (bulutta tam ajan) şimdilik kapsam dışı. Yalnız strateji sözlüğünün çözemediği dosya
  oranı yüksek çıkarsa yeniden değerlendirilir.

## 8. Açık kararlar ve riskler

| Konu | Durum |
|---|---|
| ODA doğrudan indirme bağlantısı | Faz 0'da doğrulandı (2026-12-16): `https://www.opendesign.com/guestfiles/get?filename=ODAFileConverter_QT6_vc16_amd64dll.msi`; sürümsüz, her zaman güncel sürümü verir. Bağlantı değişirse "İndirme Sayfası + Kurulum Dosyasını Seç" yedeği var. |
| ODA lisansı | Ücretsiz kullanım; programa gömülmüyor, resmi bağlantıdan indiriliyor. Kurulumda lisans koşulları kullanıcıya gösteriliyor. |
| Çevrimiçi katalog | Bağlantı/sürüm güncellemesi için genel erişimli bir adres gerekirse karar verilecek (ör. ürün web sitesi). Başlangıçta katalog programla gelir. |
| Maliyet | Dosya başı tutar Faz 2'de ölçülecek. Her deneme gerçek ücrettir; kullanıcı onayıyla yapılır. |
| Tutarlılık | Geometri yerel motorda üretildiği için aynı yorum aynı sonucu verir. Yorumun kendisi değişebilir; test seti bunu ölçer. |
| Anahtar ve dağıtım | Başlangıçta kullanıcının kendi anahtarı. Program başkalarına dağıtılacaksa anahtarın nerede duracağı (kullanıcı başına anahtar mı, aracı sunucu mu) ayrıca karar gerektirir. |
| Bağlantı | Bu oturumda `api.anthropic.com` için bir ad çözümleme hatası görüldü; Faz 2'nin ilk adımı bağlantı kontrolüdür. |
| Depo hijyeni | `Eye4Pro Kullanıcı/` klasörü (DWG, PDF, GLB, ODA MSI ≈ 74 MB) git'te izlenmiyor; `.gitignore`'a eklenmeli. |

## 9. Faz 2 için gerekenler

- Anthropic Console hesabı (claude.ai hesabından ayrı) ve kimlik: `ant auth login` veya
  `ANTHROPIC_API_KEY`.
- Deneme harcaması için kullanıcı onayı. Önce tek Yeşilova çağrısı yapılır, maliyeti raporlanır.

## 10. Faz 1 sonucu — çizim özeti (2026-12-16)

**Komut:**
```
dotnet run --project src/Kst.Acoustics.ImportPreview -- --cizim-ozeti <dwg|dxf> [--cikti ozet.json]
```

| Dosya | Dönüşüm + özet | Özet boyutu | Birim | Kat kanıtı |
|---|---|---|---|---|
| Yeşilova | 4 + 6 sn | 135 KB ≈ 43 bin token | mm bildirilmiş → **cm** (106 alan, 135 etiketli kapı, 218 yay, yazı yüksekliği) | Plan başlığı yok; çerçeve kotları katı gösteriyor (848.00/−5.00, 853.50/+0.50, +6.00, 862.00) |
| Beylerbeyi mimari | 15 + 4 sn | 127 KB ≈ 41 bin token | birimsiz → **cm** | "ZEMİN KAT PLANI 1/50", "1. KAT PLANI 1/50" kümelere düşüyor |
| berecik | 1 + 1 sn | 13 KB ≈ 4 bin token | mm bildirilmiş → **cm** (13/13 kapı etiketi yayla eşleşti) | "ZEMİN KAT PLANI" tek plan |

Token sayıları kaba tahmindir (karakter/3,2); Faz 2'de API token sayacıyla kesinleşecek.

**Faz 2'ye taşınan öğrenimler:**
- **Birim:** Yerel kanıt üç dosyada da doğru birimi seçti. Yorum çağrısı birimi yeniden bulmak zorunda değil; yalnız güveni düşük olduğunda (ikinci aday yakınsa) birim seçimine karışmalı.
- **Kat ayırma:** Paftaların kat kimliği bazen yalnız kotlardan anlaşılıyor (Yeşilova). Yorum talimatı "başlık yoksa çerçeve kotlarından ve mahal numaralarından kat çıkar" kuralını içermeli.
- **Oda kaynağı:** Yeşilova'da `00-Net Piyes Alani` 109/109 etiketli; doğrudan "kapalı poligon katmanı" stratejisi uygun. Beylerbeyi'de net alan poligonu yok, fakat `TARAMA2` taraması 131/296 etiketli; "tarama katmanı" stratejisi adayı. berecik'te etiketli poligon zayıf (7/121); "duvar katmanlarından boşluk tarama" stratejisine gidecek.
- **Kapı/pencere:** Yeşilova'da DIMPK etiketleri (313) ve kapı blokları ayrı listelerde; eşleme kararı motorda (Faz 3) yapılacak.

## 11. Faz 0 sonucu — dış program yönetimi (2026-12-16)

**Kullanıcının göreceği:**
- **Ana Sayfa → Gerekli Programlar:** Uygulamada bir Ayarlar menüsü olmadığı için düğme ana sayfanın üst köşesinde. Her program için durum (kurulu/sürüm/yol/eksik) ve şu düğmeler var:
  - **İndir ve Kur** (ya da kuruluysa **Güncelle**),
  - **Kurulum Dosyasını Seç…**,
  - **Yolu Elle Seç…**,
  - **İndirme Sayfası**,
  - **Yeniden Tara**.
- **İlk çalıştırma:** Ana sayfa ilk açıldığında gerekli bir program eksikse aynı pencere sihirbaz metniyle bir kez açılır. Hiçbir şey eksik değilse sessizce "tamamlandı" işaretlenir.
- **M50:** DWG seçildiğinde dönüştürücü yoksa "Gerekli Programlar" penceresi doğrudan açılır.
- **Metraj:** Kendi ayarındaki yol boşsa ortak ayarda seçilen yolu, o da yoksa Program Files altındaki ODA'yı kullanır. ODA kuruluysa Metraj artık ayar penceresi açmıyor.

**Güvenlik zinciri:**
1. İndirme yalnız katalogdaki https adresinden yapılır. Yönlendirme sonrasındaki son adres de `opendesign.com` veya bir alt alan adı olmalıdır.
2. Dosya en fazla 500 MB olabilir. Yarım indirme `.indiriliyor` olarak tutulur ve hata olursa silinir.
3. Dosyanın MSI biçiminde olduğu kontrol edilir.
4. WinVerifyTrust ile imza doğrulanır ve yayıncı ortak adı `OPEN DESIGN ALLIANCE` olmalıdır.
5. Windows Installer tam arayüzle açılır; kullanıcı lisans ekranını ve UAC'yi kendisi onaylar.
6. Kurulumdan sonra program yeniden taranır. İndirilen MSI silinir; kullanıcının seçtiği MSI silinmez.

**Kalan işler ve sınırlar:**
- İmza iptal (revocation) kontrolü çevrimdışı çalışabilmek için kapalı; yalnız önbellekteki bilgi kullanılır.
- Sihirbazın "yapay zekâ hesabını bağla" adımı Faz 2'ye kaldı.
- macOS kurulumu yok; macOS'ta yalnız algılama yapılır.
- Pencere gerçek uygulamada ekran görüntüsüyle denenmedi; davranış, derleme ve regresyon testleriyle doğrulandı.

## 12. Faz 2 sonucu — YORUM fizibilitesi (2026-12-16)

**Komut:**
```
--yorum <dwg|dxf|ozet.json> [--say | --gonder [--effort medium] [--maks-cikis N] | --yorum-dosyasi x.json]
```
- `--say`: ücretsiz token sayımı.
- `--gonder`: ücretli çağrı.
- `--yorum-dosyasi`: kayıtlı bir yorumu ücretsiz olarak yeniden denetler.

**Ölçüm — Yeşilova, tek çağrı** (`claude-opus-5-5`, effort high, sunucu taraflı fallback açık; çağrıyı kullanıcı onayladı):

| Ölçü | Değer |
|---|---|
| Giriş | **96.421 token**. Faz 1'deki kaba tahminin (≈43 bin; karakter/3,2) iki katından fazla. Gerçek oran ≈1,5 karakter/token; Türkçe karakterler ve koordinat sayıları yoğun. |
| Çıkış | 13.880 token (düşünme dahil) |
| Süre | 136 sn; ilk metin 99 sn'de geldi. "1 dakikanın altı" hedefi tutmadı. |
| Tutar | **$0,663** (liste fiyatı: giriş $0,386 + çıkış $0,278) |
| Durma | `end_turn`; geçerli JSON, şemaya uygun |
| Yerel denetim | 0 hata (uydurma katman, blok veya attribute adı yok), 1 uyarı |

**Elle doğrulama** (elle yazılan karşılaştırma cevabı `outputs/cizim-ozeti/yesilova.beklenen-yorum.json`):
- **Birim:** cm. Doğru. Gerekçesine yerel kanıta ek olarak bir pencere bloğunun genişliğini (EN 430 = 4,3 m) de katmış.
- **Spor kompleksi katları:** Bodrum C6 (−5.00), zemin C7 (+0.50), 1. kat C11 (+6.00). Elle cevapla birebir aynı.
- **İkinci yapı (kütüphane):** Elle cevapta yoktu, Claude buldu. Kütüphanenin ±0.00 kotu 861.50; katları C12 bodrum (−3.50), C14 zemin (+0.50), C18 1. kat (+4.50) ve düşük güvenle C8 alt bodrum (−7.50). Dosya adı (havuz_kutuphane) da bunu doğruluyor.
- **Kat dışı paftalar:** Çatı, 4 kesit ve ön görünüş doğru türleriyle ayrıldı. İç içe çerçevelerden yalnız biri listelendi.
- **Oda kaynağı:** `00-Net Piyes Alani`. Doğru. Mekan Tarama'daki bozuk taramaları da fark etti.
- **Ad kaynağı:** `AAMAHAL` bloğu; MAHAL (ad), MAHAL#2 (alan), MAHNO (no). Doğru. Tekrarlı attribute için kurduğumuz `#2` kuralını kullandı.
- **Açıklık:** 6 kapı ve 2 pencere bloğu seçti; elle cevaptaki 2 bloktan daha kapsamlı. Doğrama etiketi DIMPK katmanındaki KOD/EN/BOY'dan okunacak. Tefriş ve kolon blokları yoksayılanlara yazıldı.
- **Kotlar:** `AAM-M_KOT PLAN` bloğunun KOT attribute'u. Doğru.

**Şemanın yetersiz kaldığı yerler** (Claude bunları kendisi `desteklenmeyen_kalip` ve `dusuk_guven` notlarıyla bildirdi; Faz 3'te şema sürüm 2'ye girecek):
1. **Bir pafta, iki yapı:** C14 hem kütüphane zemin katını hem spor kompleksinin üst seviyesini taşıyor. Şema bir paftaya tek kat yazdırdığı için C14 iki kez listelendi (denetim uyarısı). Pafta kaydına bölge (çerçeve içi alt küme ya da sınır kutusu) eklenmeli. Denetim, aynı paftanın farklı yapılar için tekrarını uyarı saymamalı.
2. **Birden çok mahal bloğu:** Kütüphane mahalleri `AAM-MAHAL`, spor kompleksininkiler `AAMAHAL` bloğunda. `AdKaynagi.Blok` liste olmalı.
3. **Birden çok doğrama etiketi bloğu:** 4 ayrı blok aynı KOD | BOY | EN düzeninde. `DogramaEtiketi` de liste olmalı.
4. **Kütüphane bodrumlarında net alan poligonu yok:** Oda kaynağı kat (ya da yapı) bazında seçilebilmeli. Örneğin spor kompleksi için poligon katmanı, kütüphane bodrumu için duvar boşluğu.

**Maliyet ve süre için Faz 3 seçenekleri** (karar kullanıcının; ölçüm gerektirir):
- **Özeti küçültmek.** En büyük kalem 1500 satırlık etiket listesi ve oda aday satırları. Koordinat ondalıklarını kısaltmak ve tekrarlı "ad" metinlerini atmak girişi belirgin düşürür. Hedef ≤50 bin token, yani ≈$0,20 giriş.
- **Effort.** Kullanıcı kararıyla (2026-12-16) varsayılan `medium` yapıldı; Opus 5.5'in kendi varsayılanı da budur. Yukarıdaki Yeşilova ölçümü `high` ile yapılmıştı; `medium` ölçümü henüz yapılmadı. Süre ve çıkış token'ının düşmesi bekleniyor. Kalite yine elle cevapla karşılaştırılarak değerlendirilmeli.
- **Önbellek.** Talimat ve şema yalnız ≈4 bin token; özet her dosyada değiştiği için önbellek kazancı küçük. Aynı dosyada KONTROL çağrısı (§4.4) özeti yeniden kullanırsa orada fark eder.

## 13. Faz 3 sonucu — strateji motoru (2026-12-16)

Motor `CizimYorumuMotoru`, YORUM kararlarını çizime uygular ve her yapı için bir `BinaGeometri` kurar. Yeni API çağrısı yapılmadı; Faz 2 yorumu sürüm 2 şemaya elle çevrilerek kullanıldı (`outputs/cizim-ozeti/yesilova_havuz_kutuphane29122025.yorum-v2.json`, yerel denetim 0 hata, 0 uyarı).

**Şema sürüm 2** (§12'deki dört eksik kapatıldı):
- Pafta kaydına `Bolge` [minX, minY, maxX, maxY] eklendi. Bir paftada iki yapı ayrı bölgelerle verilir. Her öğe, onu içeren **en küçük** kat bölgesine atanır; iç içe çerçeveler de bu kuralla ayrılır.
- `AdKaynagi.Bloklar` ve `Aciklik.DogramaEtiketleri` liste oldu.
- `OdaKaynagi.DuvarKatmanlari` her zaman doldurulur: poligonu olmayan katta oda duvar boşluğundan üretilir.
- Sürüm 1 yorumlar okunurken otomatik yükseltilir.

**Motorun kuralları (özet):**
- Oda: seçilen katmandaki kapalı poligonlar (0,8–5000 m², tekrarlar ve başka odanın içinde kalanlar atılır). Katta poligon yoksa duvar boşluğu taraması.
- Poligonu çizilmemiş mahal (merdiven, asansör, teknik oda): duvar boşluğu hücresinin alanı yazılı alanın %50–160'ı ise oda olarak eklenir; mevcut odayla örtüşen hücre alınmaz.
- Ad: mahal bloğundan "No Ad". Bir odaya birden çok etiket düşerse yazılı alanı poligona en yakın olan ad olur; diğerleri `KaynakMahalAdlari`'na yazılır. Yazılı alan poligondan %10'dan (en az 1 m²) fazla farklıysa not düşülür.
- Kapı genişliği **bloktaki 90° kanat yayından** okunur: tek kanatta menteşe → kanat ucu, çift kanatta iki menteşe arası. Sınır kutusu yay ve kasayı da içerdiği için kapıları %20–50 geniş ölçüyordu (EN 100 → 1,88 m). Yaysız bloklarda kutu ekseni kullanılır.
- Açıklık en yakın paralel oda kenarına yapıştırılır (≤0,6 m) ve komşu oda yüzüne yansıtılır.
- Doğrama etiketi (KOD/EN/BOY) ≤3 m içindeki, genişliği uyan açıklığa eşlenir; BOY yüksekliğe, KOD kaynağa yazılır.
- Kat yüksekliği ardışık kot farkından; kat sırası üstten alta (M50 kuralı).

**Yeşilova uçtan uca** (`--uret`, dönüştürme 5,5 sn + motor 8,1 sn):

| Yapı | Kat | Oda | Adlı | Kapı | Pencere | Doğrama etiketi | M08 eşleşmeyen açıklık |
|---|---|---|---|---|---|---|---|
| Kütüphane | 4 (C18, C14, C12, C8) | 29 | 16 | 30 | 2 | 25/62 | 0 / 42 |
| Spor Kompleksi | 4 (C14 bölge, C11, C7, C6) | 100 | 100 | 125 | 24 | 128/251 | 0 / 249 |

- **Adlı mahal 116** (hedef ≥108). Spor kompleksinin bütün odaları adlı; Bodrum'da 4 mahal duvar boşluğundan tamamlandı.
- **M08 kuru çalıştırma:** 129 mekan, 2624 bölme; 291 açıklığın hepsi bir bölmeye atandı.
- **Doğrama etiketi 153/313 (%49).** Hedefin kısmen tutturulduğu yer burası. Eşleşmeyenlerin başlıcaları:
  - oda içindeki WC kabin kapıları (LK, EN 85): serbest yay olarak çizilmiş, duvar kenarına oturmadıkları için modele alınmıyorlar (bilinçli);
  - kütüphane bodrumları: oda duvar boşluğundan üretildiği için kenarlar gerçek duvarla örtüşmüyor;
  - poligonu olmayan alanlar (havuz, teras, 2. kat).
- **Hâlâ odaya düşmeyen 28 mahal etiketi:** asansör ve merdiven kuyuları, havuz, teras, sığınak. Bunlar için kapalı duvar hücresi de oluşmuyor; Faz 4 KONTROL çağrısının ya da elle düzeltmenin konusu.
- Kütüphane bodrumları (C12, C8) zayıf: duvar boşluğu taraması 3 ve 14 oda verdi, adlar büyük ölçüde düşmüyor.

**M08 tarafında küçük düzeltme:** M08 ortak bölmeyi 0,80 m'ye kadar kalın duvarlarda duvar eksenine taşıyor (yüzden 0,40 m). Açıklık ise 0,20 m içinde aranıyordu; kalın iç duvardaki WC pencereleri bu yüzden eşleşmiyordu (14 açıklık). Eşleşme bulunamazsa yalnız komşulu bölmelerde 0,45 m'ye kadar ikinci arama yapılıyor. Bölme üretimi değişmedi.

**Faz 4'e devreden işler:**
- Kuyu (asansör/merdiven) ve açık alan mahalleri için oda önerisi.
- Duvar boşluğu katlarında ad ve açıklık oturtma kalitesi.
- Tip çelişkisi (P/W kodlu kapı) ve büyük alan farkları KONTROL çağrısına aday listesi olarak verilebilir.

## 14. İkinci sağlayıcı: ChatGPT (2026-12-16)

**Kullanıcı kararı (2026-12-16):** YORUM çağrısı ChatGPT (OpenAI API) ile de yapılabilmeli. Dosya yüklenip özet çıkarıldıktan sonra program hangi sağlayıcıyla devam edileceğini sorar. Şimdilik bu soru yalnız ImportPreview komut satırı aracında; uygulama ekranı Faz 5'te.

- Aynı talimat ve aynı şema iki sağlayıcıya da gider. Şema OpenAI katı JSON şeması kurallarına da uyuyor (kökte nesne, her nesnede `additionalProperties: false`, bütün alanlar zorunlu, desteklenmeyen kısıt yok). Dönen yorum aynı yerel denetimden ve aynı motordan geçer; iki sağlayıcının sonucu doğrudan karşılaştırılabilir.
- **Kullanıcı kararı (2026-12-16):** ChatGPT tarafında `gpt-6.2-sol`, effort `medium`, standart hız ($2 / $10 milyon token). `--model` ile değiştirilebilir.
- Kuru çalıştırmada iki sağlayıcının tahmini tutarı yan yana yazılır. ChatGPT için ücretsiz token sayımı yok.

**Yeşilova ölçümü (tek çağrı, kullanıcı onaylı, 2026-12-16):** `gpt-6.2-sol`, medium, standart hız. Aynı özet; yorum doğrudan sürüm 2 şemayla geldi. Claude yorumu ise sürüm 1 idi ve elle sürüm 2'ye çevrilip bölgeleri elle eklenmişti; karşılaştırma bu yüzden birebir değil.

| | Claude Opus 5.5 (Faz 2, high) | ChatGPT gpt-6.2-sol (medium) |
|---|---|---|
| Giriş / çıkış | 96.421 / 13.880 token | 72.607 / 4.393 token (düşünme 1.034) |
| Süre | 136 sn | 62 sn (ilk metin 25 sn) |
| Tutar | $0,663 | **$0,189** |
| Yerel denetim | 0 hata, 1 uyarı (v1) | 0 hata, 0 uyarı |
| Kat planı | 8 (Kütüphane 4, Spor 4) | 6 (Kütüphane 3, Spor 3) |
| Oda / adlı mahal | 129 / 116 | 124 / **124** |
| Kapı / pencere | 155 / 26 | 159 / 28 |
| Doğrama etiketi | 153 / 313 | 160 / 310 |
| M08 eşleşmeyen açıklık | 0 / 291 | 0 / 301 |

- **ChatGPT'nin iyi yaptığı:** Birim, iki yapı ayrımı, kot eşlemesi, mahal ve doğrama blokları doğru. Bölgeleri kendisi verdi. Duvar katmanlarını daha geniş seçti (duvar, düşey bölme, taşıyıcı, sıva, görünüş); bu sayede asansör ve merdiven gibi poligonsuz 20 mahal duvar boşluğundan tamamlandı.
- **Eksikleri:**
  - Kütüphane alt bodrumu (C8) bilerek açılmadı. Claude'da bu kat 14 odadan yalnız 1'i adlı çıkmıştı.
  - Spor kompleksinin C14'teki üst seviyesi (2. Kat, 2 oda) yok.
  - Kütüphane bodrumu için C12 yerine C11'i bölgeyle verdi. Sonuç aynı alana düşüyor, ancak oraya düşen 100 serisi servis etiketleri (106 BAY WC, 108 ASANSÖR) bodruma ad olarak geldi.
- **Sonuç:** Bu dosyada ChatGPT (sol, medium) yaklaşık 3,5 kat ucuz ve 2 kat hızlı; adlı mahal sayısı daha yüksek, ama iki kat paftasını kaçırdı. Faz 4 KONTROL çağrısı ve test seti iki sağlayıcıyı aynı ölçütlerle karşılaştırmalı.

## 15. Faz 4 sonucu — KONTROL çağrısı ve güvenlik ağı (2026-12-16)

Tamamlandı. Kullanıcı onaylı tek ChatGPT çağrısıyla bitiş ölçütü karşılandı (aşağıda "Ücretli çağrı").

**Akış (`--kontrol`):** YORUM motoru modeli kurar → her kat için PNG ve metin listesi → model yalnız güvenli düzeltme önerir → güvenlik ağı süzer ve uygular → M08 kuru çalıştırma → düzeltilmiş `.e4bina` + rapor.

- **Kat görüntüsü (§4.4):** Tek görüntüde kaynak çizim (gri) ve üretilen model üst üste. Oda dolguları ve R kodları, kapılar turuncu, pencereler mavi (A kodları), adaylar mor kesikli (D kodları), mahal etiketleri kırmızı artı ve metin. Uzun kenar 1.568 px. Kaynak plan ile bindirmeyi ayrı görüntü yapmak yerine birleştirdim; token yarıya iniyor ve model iki görüntüyü eşleştirmek zorunda kalmıyor.
- **Metin listesi:** Odalar (ad, alan, yazılı alan, içine düşen etiketler), odaya düşmeyen etiketler (en yakın odayla), açıklıklar (tip, genişlik, doğrama kodu, komşu odalar), adaylar. Koordinatlar katın yerel çerçevesinde.
- **Aday:** Duvara oturtulamayan kapı/pencere bloğu 1,5 m'ye kadar gevşek toleransla en yakın paralel oda kenarına yansıtılır. Model "aday_ekle" demedikçe modele girmez.
- **Düzeltme şeması:** `oda_adi`, `oda_degil`, `aciklik_tipi`, `aciklik_iptal`, `aday_ekle` + kontrol listesi + özet. Her iki sağlayıcının katı JSON kurallarına uyuyor (test).
- **Güvenlik ağı (§4.5):**
  - Düşük güven, bilinmeyen kat/hedef/işlem ve aynı hedefe ikinci öneri reddedilir.
  - Yeni oda adı o katın mahal etiketlerinden biri olmalı ve etiket odanın içinde ya da 1,5 m yakınında olmalı. Ad modelin yazdığından değil, çizimdeki etiketten alınır.
  - İçinde mahal etiketi olan oda "oda değil" yapılamaz; yalnız etiketsiz poligon kaldırılır (ilk sürümde alanı uymayan etiketli oda silinebiliyordu, ücretli çağrı bunun zararlı olduğunu gösterdi). Kaldırılan odanın kenarında kalıp başka odaya değmeyen açıklıklar iptal edilir.
  - Doğrama koduyla (K… kapı, P…/W… pencere) çelişen tip değişikliği ve kodlu açıklığın iptali reddedilir. Tip değişikliği ve iptal komşu yüz yansımasına da uygulanır.
  - Aday genişliği kapıda 0,6–3 m, pencerede 0,3–8 m olmalı. Eklenen aday M08'de bir duvara eşleşmezse geri alınır.
  - Uygulanan ve reddedilen her öneri ile kontrol listesi maddeleri `BinaKat.IceriAktarimNotlari`'na yazılır. `.e4bina` şeması değişmedi.
- **Yeşilova (Claude v2 yorumu, ücretsiz kuru çalıştırma):** 8 kat, 129 oda, 181 açıklık, 1 aday, 28 odaya düşmeyen etiket. Tahmini giriş ≈27 bin token (metin ≈14 bin + 8 görüntü ≈14 bin). Tahmini tutar: Claude ≈$0,11 giriş + en fazla $0,32 çıkış; ChatGPT ≈$0,05 + en fazla $0,16.
- **Elle hazırlanmış 12 öneri (Yeşilova):** 4 uygulandı, 8 reddedildi (uydurma ad, uzak etiket, alanı uyan odayı silme, K3 kodlu kapıyı pencere yapma, K1 kodlu kapıyı silme, düşük güven, olmayan kat, bilinmeyen işlem). M08 eşleşmeyen açıklık iki yapıda da 0 → 0.
- **Paketten görülen gerçek hata adayları (KONTROL'ün yakalaması beklenenler):**
  - Kütüphane bodrumu (K3) tek oda "B01 KÜTÜPHANE" 915 m², yazılı 1.280 m²; içine B11 MERDİVEN, 106/107 WC, 108 ASANSÖR etiketleri düşüyor.
  - Kütüphane alt bodrumu (K4) 14 odadan 13'ü adsız ("Oda n"); B11 MERDİVEN 165 m² (yazılı 17,9).
  - Spor zemin (K7) "Z53 HAVUZ ÇEVRESİ-KORİDOR" 1.517 m² (yazılı 927); içine iki havuz etiketi düşüyor.
  - Kütüphane 1. kat (K1) R5 "104 MERDİVEN" içine 106 BAY WC etiketi düşüyor.
  - Bunların çoğu geometri sorunu; KONTROL bunları ancak kontrol listesine yazabilir. Ad düzeltmesi ve sahte oda kaldırma ise uygulanabilir.


**Ücretli çağrı (kullanıcı onaylı, tek):** ChatGPT `gpt-6.2-sol`, effort medium, standart hız; girdi Claude v2 yorumuyla kurulan model.
- 24.398 giriş + 2.482 çıkış token (353 düşünme), 43 sn (ilk metin 13 sn), **$0,074**. Katı şema kabul edildi; cevap ilk denemede okunabildi.
- 3 öneri, 20 kontrol listesi maddesi.
- **Gerçek hata yakalandı ve düzeltildi:** Kütüphane 1. kat R5 "104 MERDİVEN" adını taşıyordu; görüntüde WC bloğu olduğu ve merdiven etiketinin sağdaki ayrı merdivende olduğu açık. Ad çizimdeki "106 BAY WC & LVB." etiketinden yazıldı.
- **İki zararlı öneri:** Kütüphane bodrumu R1 (915 m²) ve alt bodrum R3 (165 m²) için "oda değil". Teşhis doğru (poligonlar birden çok hacmi birleştiriyor), ama silmek kütüphane alanını M08'den düşürürdü. İlk sürüm alanları uymadığı için bunları uyguladı. Kural sıkılaştırıldı (etiketli oda silinmez), talimat düzeltildi (yanlış sınır kontrol listesine). Kayıtlı cevap yeniden uygulandığında: 1 uygulandı, 2 reddedildi, kontrol listesi 22 madde. M08 eşleşmeyen açıklık iki yapıda da 0 → 0.
- **Kontrol listesinin kalitesi:** Paket listesinden çıkardığım hata adaylarının hepsini buldu (birleşik bodrum, adsız alt bodrum, havuz çevresi alan farkı = iki havuz alanı, WC etiketlerinin fuayeye düşmesi). Ayrıca modellenmemiş sığınak, merdiven/asansör kuyuları, LK kodlu 0,60 m pencere ve kesilmiş Z05 kütüphanesi gibi listede doğrudan yazmayan noktaları görüntüden yakaladı. D1 adayını kanıt yetersiz diye eklemedi.
- **Sonuç:** KONTROL ucuz ve hızlı (YORUM çağrısının yaklaşık 2/5'i). Asıl değeri otomatik düzeltmeden çok kontrol listesinde; Yeşilova'daki ana sorunlar geometri (oda sınırı) ve KONTROL bunları yalnız işaret edebiliyor. Faz 5'te kontrol listesi M50 arayüzünde katın üstünde gösterilmeli.

## 16. Faz 5 sonucu — M50 arayüzü (2026-12-16)

Uygulamada akıllı içe aktarma artık M50'nin ana yükleme düğmesi. Yeşilova uygulamada uçtan uca denendi; ücretli çağrı yapılmadı (yorum ve kontrol önbellekten geldi).

**Akış (§3 ile aynı):**
1. M50 → **Mimari Proje Yükle…** → DWG/DXF seç. Kaydedilmemiş değişiklik varsa önce sorulur.
2. **Hazırlık (ücretsiz):** ODA dönüşümü, çizim özeti, önbellek denetimi. Yeşilova'da 10–12 sn.
3. **Onay ekranı:**
   - Sağlayıcı (Claude / ChatGPT). Anahtarı olmayan seçilemez; ayardaki varsayılan önceden seçili gelir.
   - "Kayıtlı yorumu (ve kontrol cevabını) kullan" ve "KONTROL çağrısı yap" kutuları.
   - En fazla tutar canlı hesaplanır. Önbellekte olan çağrı tutara katılmaz; ikisi de kayıtlıysa "Bu yükleme ücretsiz" yazar.
   - Onay olmadan çağrı yapılmaz. **Başlat** düğmesi kullanıcının ücretli çağrı onayıdır.
4. **Çalıştırma:** altı adımlı ilerleme listesi (✓ / ◐ / – atlandı / ✗) ve İptal. İptal ya da hata mevcut binayı değiştirmez. Hata ekranından "Seçeneklere Dön" veya "Katman Seçerek Yükle" seçilebilir.
5. **Sonuç ekranı:**
   - Yapı başına kat, oda (adlı), kapı ve pencere sayısı.
   - Çağrı kayıtları (token, süre, tutar ya da "önbellekten, ücretsiz"), kontrol özeti, M08 notları.
   - Birden çok yapı varsa hangisinin açılacağı seçilir. Diğeri aynı dosya yeniden yüklenerek ücretsiz açılır.
6. **M50'de:**
   - Seçilen yapı kaydedilmemiş yeni bina olarak açılır.
   - Kanvasın altında **KONTROL LİSTESİ** paneli açılır:
     - Varsayılan olarak seçili katın maddelerini gösterir; "Tüm katlar" kutusuyla hepsini gösterir.
     - Sıra: kontrol maddeleri, yerel uyarılar, uygulanmayan öneriler, uygulanan düzeltmeler.
   - Maddeye tıklanınca:
     - O kata geçilir.
     - Odaya bağlı madde odayı, açıklığa bağlı madde açıklığı seçer.
     - Konumlu madde (odaya düşmeyen etiket, duvara oturmayan aday) macenta bir hedefle işaretlenir.
     - Görünüm maddeye yakınlaşıp onu ortalar.
   - Panel gizlenebilir; "İçe Aktarma Raporu" düğmesi yeniden açar. Maddeler ayrıca kat notlarına (`IceriAktarimNotlari`) yazılır, yani `.e4bina` ile saklanır (format değişmedi).

**Yapay Zekâ Ayarları** (Dosya menüsü ve onay ekranındaki "Ayarlar…"):
- Varsayılan sağlayıcı ("Her yüklemede sor" / Claude / ChatGPT), effort ve kontrol çağrısı varsayılanı.
- Sağlayıcı başına anahtar durumu:
  - ortam değişkeninden geliyorsa maskeli olarak gösterilir ve önceliklidir;
  - yoksa programda şifreli kayıtlı anahtar maskeli gösterilir;
  - ikisi de yoksa "Anahtar yok" yazar.
- Anahtar yapıştırılıp kaydedilir ya da kaydı silinir.
- Ayar dosyası `%LOCALAPPDATA%\EYE4PRO\yapay-zeka.json`. Anahtar Windows DPAPI (CurrentUser + sabit entropi) ile şifreli Base64 saklanır; depoya ve `.e4bina`'ya yazılmaz.

**Önbellek:**
- Klasör `%LOCALAPPDATA%\EYE4PRO\akilli-ice-aktarma`. Anahtar DWG içeriğinin SHA-256'sı, yani dosya adı değişse de bulunur.
- Kontrol cevabı yorumun özetine bağlıdır; yorum değişirse eski kontrol kullanılmaz.
- Önbellekteki yorum hazırlıkta yeniden doğrulanır; çizime uymayan yorum silinir.
- `ImportPreview --kontrol … --onbellege-yaz` kayıtlı yorum ve kontrol cevabını önbelleğe koyar. Yeşilova böyle tohumlandı.

**Çevrimdışı mod:** anahtar ve önbellek yoksa Başlat kapalıdır; kullanıcı "Katman Seçerek Yükle" ile yapay zekâsız eski hatta geçer. Bu hat ayrıca M50'de ayrı bir düğme olarak durur. İnternet kesilirse çağrı hatası anlaşılır biçimde gösterilir; aynı ekrandan eski hatta geçilebilir.

§4.6'dan sapma: plandaki "yalnız yerel adımlar + 'yapay zekâ yorumu yapılmadı' notu" yerine mevcut yerel hat kullanılıyor. Yorumsuz strateji motoru yok; yorum olmadan katman seçimi zaten kullanıcıdan alınıyor.

**Mimari:**
- `Kst.Acoustics.Core/Bina/Services/AkilliIceAktarma/`: arayüzden bağımsız hat.
  - `AkilliIceAktarmaServisi`: `HazirlaAsync` ve `CalistirAsync`, ilerleme ve iptal.
  - `IYapayZekaSaglayicisi`.
  - `YorumOnbellegi`.
  - Yerel uyarılar: odaya düşmeyen mahal etiketi, etiketsiz oda, birden çok etiketli oda, yazılı alandan %15'ten fazla sapma, duvara oturmayan aday.
- Yeni `Kst.Acoustics.YapayZeka` projesi: Anthropic ve OpenAI SDK'ları, sağlayıcı uygulamaları ve DPAPI ayarları. Core SDK'lardan bağımsız kalır. ImportPreview komut satırı aracı aynı sağlayıcıları kullanır.

**Uygulamada deneme (Yeşilova, önbellekle, ücretsiz):**
- Hazırlık 11,8 sn.
- 2 yapı: Kütüphane (4 kat, 29 oda, 16 adlı, 30 kapı, 2 pencere) ve Spor Kompleksi (4 kat, 100 oda, 100 adlı, 125 kapı, 24 pencere).
- Kontrol: 1 düzeltme uygulandı, 82 madde bakılmayı bekliyor (iki yapı). Kütüphane açıldığında listede 39 madde vardı.
- Doğrulanan davranışlar:
  - konumlu uyarıda hedef işareti ve yakınlaşma;
  - odaya bağlı maddede oda seçimi;
  - "Tüm katlar"dan başka kattaki maddeye geçiş;
  - Ayarlar penceresi;
  - "Katman Seçerek Yükle" ile eski hatta geçiş.
- Denemede bulunup düzeltilenler:
  - tahmini tutar önbellekteki kontrolü saymıyordu ($0,44 gösteriyordu);
  - önbellekteki kontrol adımı boş görünüyordu;
  - "Tüm katlar" açıkken başlıktaki kat sayısı güncellenmiyordu.

**Testler:** `BinaYorum.Regression` 72/72 (14 yeni). Sahte sağlayıcıyla, API'ye çıkmadan:
- iki çağrının sırası ve görüntü sayısı;
- kontrol düzeltmesinin modele uygulanması;
- kontrol listesinin üç türü;
- kat notları;
- önbellekten ikinci yüklemede çağrı ve ücret olmaması;
- tahmini tutar;
- sağlayıcı reddi;
- çizime uymayan yorumun reddi ve önbelleğe yazılmaması;
- iptal;
- DPAPI anahtar kaydı, geri okuma, maskeleme ve silme.

**Açık kalanlar:**
- Uygulamada ücretli bir çağrıyla (önbelleksiz) uçtan uca deneme yapılmadı. İlk gerçek kullanımda kullanıcı onayıyla yapılacak.
- M50'de kaydetme mevcut akışla yapılıyor; akıllı içe aktarılmış bir binanın kaydedilip yeniden açılması uygulamada ayrıca denenmedi.
- Kontrol listesindeki maddeler kullanıcı düzelttikçe kendiliğinden kapanmıyor. "Bakıldı" işareti Faz 6'da eklendi (§17).

## 17. Faz 6 sonucu — kalite döngüsü (2026-12-17)

Her yükleme artık arşive yazılıyor. Kullanıcının M50'de kaydettiği düzeltme de arşive ekleniyor ve üretilen modelle farkı ölçülüyor. Arşiv kayıtları test setidir: strateji motoru, güvenlik ağı ya da talimat değişikliği bu sette ölçülüyor ve kötüleşme çıkış koduyla bildiriliyor. Ücretli çağrı yapılmadı.

**Arşiv** (`%LOCALAPPDATA%\EYE4PRO\akilli-ice-aktarma\arsiv\<tarih>-<çizim özeti>\`):
- `kayit.json`: kaynak adı ve yolu, çizimin SHA-256'sı, talimat sürümleri, yorumun kaynağı, effort, çağrı kayıtları, ölçütler, yapı listesi.
- `ozet.json`, `yorum.json`, `kontrol.json`.
- Yapı başına `uretilen-N.e4bina`: kontrol düzeltmeleri uygulanmış, kullanıcıya açılan model.
- Kullanıcı M50'de kaydettikçe `duzeltilmis-N.e4bina` ve `fark-N.txt`. Kayıt her kaydetmede güncellenir; son hal geçerlidir. `kayit.json`'a fark toplamı ve "bakıldı" işaretli madde sayısı yazılır.
- Kaynak DWG/DXF arşive kopyalanmaz (§6: yalnız izinle). Test koşucusu çizimi kayıtlı yolundan okur. Çizim değişmişse SHA-256 tutmaz ve kayıt atlanır.
- Yapay Zekâ Ayarları'nda "Yüklemeleri kalite arşivine yaz" kutusu (varsayılan açık). Arşive yazılamaması içe aktarmayı durdurmaz.

**Talimat sürümleme:** `TalimatSurumu.Yorum` / `.Kontrol` = şema sürümü + talimat ve şema metninin SHA-256 özetinin ilk 8 hanesi (bugün `yorum-v2-26116a65`, `kontrol-v1-15bf3b4a`). Metin değişince sürüm kendiliğinden değişir. Arşiv kaydı ve önbellek kaynak satırı sürümü taşır.

**Ölçütler** (`AkilliOlcum`, kontrol sonrası model, yapı başına):
- oda ve adlı oda (adı kattaki bir mahal etiketiyle aynı);
- düşmeyen mahal etiketi;
- alan hatası: yazılı alanı olan odalarda bağıl sapmanın medyanı ve %15'i aşan oda sayısı;
- kapı ve pencere (komşu yüz yansımaları sayılmaz);
- eşleşen doğrama etiketi;
- M08 kuru çalıştırmada eşleşmeyen açıklık;
- yükleme düzeyinde kontrol maddesi, yerel uyarı, uygulanan/reddedilen öneri, ödenen tutar ve süre.

**Fark** (`BinaFarki`, plan §6 "fark = hata ölçüsü"):
- Silinen/eklenen kat, silinen/eklenen oda, adı değişen oda, sınırı değişen oda (alan %1 ya da 0,05 m² üstü, merkez 5 cm üstü), silinen/eklenen/taşınan (5 cm ya da genişlik 5 cm üstü)/tipi değişen açıklık.
- İptal edilen açıklık silinmiş sayılır; yansımalar sayılmaz.
- Eşleştirme önce kimlikle, sonra geometriyle yapılır: oda merkezleri karşılıklı olarak birbirinin poligonunda, yoksa ≤0,5 m ve alan oranı 0,8–1,25; açıklık orta noktası ≤0,4 m ve paralel. Böylece yeniden üretilen (kimlikleri yeni) model de kullanıcının düzeltmesiyle karşılaştırılabiliyor.

**Test koşucusu** (`AkilliTestKosucusu`, komut satırı `ImportPreview --test-seti`):
```
--test-seti [--arsiv klasör]                    kayıtları listeler
--test-seti --ekle <dwg|dxf>                    önbellekteki yorum/kontrolle ücretsiz yükleyip arşive ekler
--test-seti --kos [--kayit ad]                  kuru (ücretsiz) koşu
            [--gonder --saglayici claude|chatgpt [--kontrol-cagir] [--effort medium]]   ÜCRETLİ
            [--referans-guncelle]
```
- **Kuru koşu (ücretsiz):** kayıtlı yorum ve kontrol cevabı bugünkü motor ve güvenlik ağıyla yeniden uygulanır. Strateji motoru ve güvenlik ağı değişiklikleri böyle ölçülür. Referans `referans.json`; yoksa arşivlendiği andaki ölçütler.
- **Çağrılı koşu (ücretli):** YORUM bugünkü talimatla yeniden çağrılır; KONTROL yalnız `--kontrol-cagir` ile (eski kontrol cevabı eski yorumun oda kodlarına bağlı olduğu için yeni yoruma uygulanmaz). Referans, aynı kontrol ayarıyla kayıtlı yorumdan yapılan kuru koşudur; fark yalnız talimattan ya da modelden gelir. Toplam en fazla tutar gösterilir, "evet" yazılmadan çağrı yapılmaz, etkileşimsiz çalıştırmada reddedilir.
- **Kötüleşme:** yapı kaybı; daha az kat, adlı oda ya da eşleşen doğrama etiketi; daha çok düşmeyen etiket, M08 eşleşmeyen açıklık ya da alanı sapan oda; alan hatası medyanında 1 puandan fazla artış; düzeltilmiş modele farkın artması. Oda, kapı ve pencere sayısı değişimi tarafsız raporlanır (doğrusu düzeltilmiş modele farktan anlaşılır).
- Çıkış kodu 5: en az bir kayıtta kötüleşme var; değişiklik yayınlanmamalı (§6). `--referans-guncelle` yalnız kötüleşmeyen kayıtların referansını yeniler. Her koşunun raporu `arsiv\test-kosulari\` altına yazılır.

**M50 kontrol listesi — "Bakıldı":**
- Uygulanmış düzeltme dışındaki her maddenin başında bir kutu var. İşaretlenen madde soluklaşır, listenin sonuna iner ve başlıktaki "bekliyor" sayısından düşer.
- İşaret kat notunda `[bakıldı] ` önekiyle saklanır; `.e4bina` formatı değişmedi. İşaret binayı kaydedilmemiş yapar.

**Yeşilova (ücretsiz, önbellekteki yorum ve kontrolle):**
- `--test-seti --ekle` kaydı oluşturdu (19 sn).
  - Kütüphane: 4 kat, 29 oda (16 adlı), düşmeyen etiket 7/31, 30 kapı, 2 pencere, doğrama 25/62, M08 eşleşmeyen 0/42.
  - Spor Kompleksi: 4 kat, 100 oda (100 adlı), düşmeyen etiket 21/134, 125 kapı, 24 pencere, doğrama 128/251, M08 eşleşmeyen 0/249.
  - Alan hatası medyanı iki yapıda da ≈%0. Net alan poligonları yazılı alanla birebir; sapan oda 5/16 ve 2/100.
- `--kos`: ölçütler değişmedi, çıkış kodu 0. İlk koşu ölçümdeki bir hatayı da gösterdi: kapı sayısı yansımaları da sayıyordu (40 ve 214); düzeltildi.

**Testler:** `BinaYorum.Regression` 84/84 (12 yeni). Sahte sağlayıcıyla, API'ye çıkmadan:
- arşivin içeriği ve bellekteki modelin yolunun ve revizyonunun değişmemesi;
- talimat sürümü;
- ölçütler;
- aynı modelin farkının 0 olması;
- düzeltmenin (ad, silinen oda, iptal ve taşınan açıklık) doğru sayılması;
- kuru koşuda yeni kimlikli modelin düzeltmeye farkının geometrik eşleşmeyle aynı çıkması;
- referansın yazılıp okunması;
- kötüleşme ve iyileşme ayrımı;
- çağrılı koşuda yalnız YORUM çağrısı;
- "Bakıldı" notu.

**Açık kalanlar:**
- Kayıtlı `.e4bina` yeniden açıldığında kontrol listesi paneli kat notlarından yeniden kurulmuyor. Notlar "İçe Aktarma Raporu"nda okunabilir.
- Çağrılı test koşusu gerçek bir sağlayıcıyla denenmedi; ilk talimat değişikliğinde kullanıcı onayıyla yapılacak.
- Test seti şimdilik tek çizim (Yeşilova). Faz 7'de yeni DWG'ler eklenecek.
- Uygulamada "Bakıldı" kutusu, arşive yazma ve kaydedince fark ölçümü elle denenmedi (dosya seçme penceresi arka plan denetimine kapalı). Hat ve arşiv işlevleri regresyonda sınandı; arayüz yalnız derlendi.

## 18. Faz 7 ilk turu — zor dosyalar (2026-12-17)

İki yeni çizim test setine girdi. İkisinde de mahal adları blok attribute'u yerine düz yazı. Bu, motorun bilmediği bir kalıptı; strateji sözlüğüne eklendi.

**Ücretli çağrılar (kullanıcı onaylı):** ChatGPT `gpt-6.2-sol`, medium, standart hız; iki YORUM çağrısı, toplam **$0,206**. İki yorum da yerel denetimden 0 hata, 0 uyarı ile geçti. KONTROL çağrısı yapılmadı.

| Çizim | Giriş / çıkış token | Süre | Tutar | Yorumun ana kararları |
|---|---|---|---|---|
| berecik (tek kat kafe) | 8.745 / 1.510 | 25 sn | $0,033 | cm; oda: duvar boşluğu (`0` katmanı, düşük güven); ad: `metin_katmani` |
| Beylerbeyi sosyal merkez | 64.776 / 4.367 | 67 sn | $0,173 | cm; zemin (F3) ve 1. kat (F4, bölgeli); oda: `ME` poligonları + `DUVAR`/`sıva` duvar boşluğu; ad: `metin_katmani` (`YAZI`) |

**Motorun ilk hali iki çizimde de zayıftı:**
- Etiketle adlanan oda 0 idi. `metin_katmani` için mahal listesi kurulmuyordu. Odalar en yakın yazıyla adlanıyordu: berecik'te "K3 90/220", "DVR 01", "ÇATI İZ DÜŞÜMÜ"; Beylerbeyi'de "KZ11", "K116" gibi kod ve notlar.
- berecik'te pafta çerçevesi 1.266 m²'lik bir oda oldu ve binanın 20 odası "çerçevenin içinde kalan" diye silindi.
- Beylerbeyi 1. katta iki duvar çizgisi arasındaki ince hücreler oda sayıldı.

**Strateji sözlüğüne eklenenler** (`CizimYorumuMotoru`; yalnız yorumun seçtiği stratejide çalışır, blok attribute'lu çizimler etkilenmez):
1. **Metin katmanı mahal okuyucusu.**
   - Yorumun metin katmanlarındaki yazılardan ad gibi görünenler seçilir: en az üç harf ya da yalnız harf (WC). Kod (KZ09-a, DVR 01, K3), ölçü, alan, "/" içeren ve pafta yazıları (PLANI, ÖLÇEK, PROJE, ÇİZEN…) elenir.
   - Mahal adı yazı yüksekliği "temiz ad" sayısı × yükseklik ile seçilir. Temiz ad: büyük harf, rakamsız, parantezsiz, en çok dört sözcük. Notlar ve tefriş yazıları çoğunlukla başka yükseklikte ve rakamlı ya da uzundur. Ham metin kaydına yazı yüksekliği eklendi; özet çıktısı değişmedi.
   - Alt alta yazılmış satırlar birleşir ("ARŞİV" / "ODASI").
   - Yakındaki "ALAN: 107,57 m2" yazısı yazılı alan olur. Böylece blok attribute'lu çizimlerdeki akışın tamamı metin çizimlerinde de çalışır: poligonu olmayan mahalin duvar boşluğundan tamamlanması, kontrol paketi etiketleri, ölçütler.
   - Metinden mahal okunabildiyse etiketsiz odaya "en yakın yazı" adı verilmez; oda "Oda n" kalır ve kontrol listesine düşer.
   - Oda sınırları poligondan geldiyse odaların 2 m dışındaki yazılar etiket sayılmaz (mahal listesi tablosu, aynı paftadaki başka çizim). Duvar boşluğu katında süzülmez; orada dışarıda kalan etiket büyük olasılıkla gerçek bir eksik odadır.
2. **Çerçeve ve antet hücreleri** (duvar boşluğu): içinde mahal etiketli en az iki hücre olan hücre kap sayılır ve atılır; kabın sınırına en az iki köşesiyle oturan hücreler de (antet bölmeleri) atılır. Oda içindeki tefriş hücrelerinde etiket olmadığı için gerçek oda kap sayılmaz.
3. **Duvar gövdesi süzgeci** (duvar boşluğu): ortalama kalınlığı (2 × alan / çevre) 0,3 m altındaki hücre oda değildir.

**Sonuç (aynı yorumlarla, ücretsiz):**

| | berecik önce → sonra | Beylerbeyi önce → sonra |
|---|---|---|
| Oda | 6 → 21 | 12 → 10 (2 duvar gövdesi ayıklandı) |
| Mahal etiketi | 0 → 15 | 0 → 44 |
| Etiketle adlanan oda | 0 → 7 | 0 → 10 |
| Kod ve notla adlanan oda | 10 → 0 | 7 → 0 |
| Odaya düşmeyen etiket | 0 → 0 | 0 → 22 |
| Kapı | 0 → 3 | 15 → 15 |
| M08 eşleşmeyen açıklık | 0 | 0 |

Yeşilova test setinde değişmedi (kuru koşu, kötüleşme yok).

**Test seti:** Uygulamanın arşivinde (`%LOCALAPPDATA%\EYE4PRO\akilli-ice-aktarma\arsiv`) artık üç kayıt var: Yeşilova, berecik ve Beylerbeyi. `--test-seti --kos --referans-guncelle` ile referanslar bugünkü motorla yazıldı. `--test-seti --ekle` artık `--yorum-dosyasi` (ve `--duzeltme-dosyasi`) ile önbellek olmadan da kayıt ekleyebiliyor.

**Testler:** `BinaYorum.Regression` 90/90 (6 yeni): metin adı ve iki satırlı ad, yazılı alan, metin mahalinin duvar boşluğundan tamamlanması, not/kod/tablo yazılarının elenmesi, odaların dışındaki yazının sayılmaması, çerçeve ve antet hücrelerinin ayıklanması.

**Kalan zayıflıklar (Faz 7 sonraki turları):**
- **Kapı boşluğu kapatma** (§19'da yapıldı). Duvar boşluğu taraması kapısı açık ya da açık planlı odaları kapalı hücre yapamıyor. Beylerbeyi 1. katta okuma salonu (yazılı 321 m²), giriş holü, bekleme ve WC'ler bu yüzden yok (15 düşmeyen etiket). berecik'te WC'ler ve kafe/mutfak/hol tek hücrede. Tarama M50'nin eski yerel hattıyla ortak (`OdalariBosluklardanYenidenTara`); değişiklik eski hattı da etkileyeceği için ayrı ele alınmalı ve test setiyle birlikte eski hattın regresyonlarında da ölçülmeli. Etiket konumlarından tohumlu, boşluk kapatan bir tarama en umut verici yol.
- **Beylerbeyi zemin:** `ME` poligonları dükkânların bir kısmını kapsıyor; "HOL" poligonu 298 m² (yazılı 63) ve birden çok hacmi birleştiriyor. F3 kümesinde ikinci bir çizim (KZ kodlu, x ≈ 303.700 ve sonrası) duruyor ve yorum F3'e bölge vermedi. Bu bir YORUM eksikliği; KONTROL bunu işaretleyebilir ya da talimat "aynı kümede iki çizim varsa bölge ver" kuralıyla güçlendirilebilir (talimat değişikliği ücretli test koşusuyla ölçülmeli).
- **Açıklık:** berecik'te kapı blokları (KP8, KAPI-3, K3-) sınır kutuları bozuk olduğu için oturmuyor; yalnız yaylardan 3 kapı çıkıyor. Pencere iki çizimde de 0. Doğrama metinleri (P1, K3 90/220) henüz eşlenmiyor.
- KONTROL çağrısı yeni çizimlerde yapılmadı.

## 19. Faz 7 ikinci turu — kapı boşluğu kapatma (2026-12-17)

Ücretli çağrı yapılmadı. Bütün ölçümler test setinde kuru koşuyla yapıldı (Yeşilova, berecik, Beylerbeyi).

**Teşhis:** Ortak tarama (`BosluktanOdaTespitServisi`) duvarları R kadar şişirip çekirdek odaları bulur, sonra odaları duvara kadar geri büyütür; genişliği 2R'den dar boşluklar kapanır. Eski hat yaydan kapı bulunca R'yi 0,20 m'ye indiriyor. Bu yüzden yaysız geçitler ve 0,9–1,2 m'lik kapılar açık kalıyor, odalar birleşiyor ya da hiç kapanmıyordu. Ayrıca cephe ve iç bölmelerdeki cam/doğrama çizgileri duvar katmanında olmadığı için büyük salonlar açık kalıyordu.

**Akıllı hatta yapılanlar** (`CizimYorumuMotoru.DuvarBoslugundanOdalar`; eski yerel hat `OdalariBosluklardanYenidenTara` değişmedi):
1. **Açıklık katmanları da sınır:** yorumun açıklık yay katmanları (Beylerbeyi'de `CAM`, `KAPI`) duvar katmanlarına eklenir. Beylerbeyi 1. katta tek başına bu değişiklik oda sayısını 7'den 14'e çıkardı ve alanlar yazılı alanların %90–105'ine oturdu (YEMEKHANE 63,85 / 63; HOL 36,0 / 37,7; MESCİT 24,7 / 27).
2. **Etiket tohumlu iki ölçekli tarama:** aynı servis ince (R = 0,20 m, eski hatla aynı) ve kaba (R = 0,60 m, 1,2 m'ye kadar boşluk kapanır) ölçekte çağrılır. Yaylardan bulunan kapılar iki ölçekte de sanal duvardır. Seçim her mahal etiketi için ayrı yapılır:
   - ince hücrede başka etiket yoksa ince hücre kalır;
   - yazılı alan biliniyorsa ve tek etiketli kaba hücre yazılı alana daha yakınsa kaba hücre seçilir;
   - ince hücre birden çok mahali birleştiriyorsa ya da etiket hiçbir ince hücreye düşmüyorsa, yalnız bu etiketi taşıyan kaba hücre seçilir ve birleşik ince hücre atılır.
   Tek bir büyük eşik (yalnız 0,60 m) denendi ve reddedildi: 1,2 m'den dar alanları (WC kabini, dar koridor) yok ediyordu (berecik 21 → 13 oda).
3. **Ölçüt karşılaştırması adil hale geldi** (Faz 6 aracında). Önceki karşılaştırma "alanı sapan oda sayısı"na bakıyordu. Yeni oda bulununca, var olan odalar hiç değişmese bile bu sayı artıyordu. Artık:
   - Oda başına sapma saklanır (`AkilliBinaOlcutu.OdaAlanSapmalari`, anahtar "kat|etiket").
   - Alan doğruluğu yalnız iki koşuda da ölçülen odalarda karşılaştırılır.
   - %15'i aşan ve 5 puandan fazla artan sapma "bozulan oda" sayılır. Ölçülü bir odanın kaybolması da kötüleşmedir.
   - Yeni bulunan odalar tarafsız raporlanır.
   - Rapor oda adlarını yazar.
   - Referanslar, bu turdan önceki motorla yeni ölçütle yeniden yazıldı (eski motor referansı birebir üretti).

**Sonuç (bu turdan önceki referansa göre):**

| | Önce | Sonra |
|---|---|---|
| Beylerbeyi: oda / adlı / düşmeyen etiket | 10 / 10 / 22 | 23 / 23 / 5 |
| berecik: oda / adlı | 21 / 7 | 21 / 10 |
| Yeşilova Kütüphane: oda / adlı / düşmeyen | 29 / 16 / 7 | 53 / 28 / 2 |
| Yeşilova Spor: adlı / düşmeyen | 100 / 21 | 110 / 11 |
| Eşleşen doğrama etiketi (Kütüphane / Spor) | 25 / 128 | 30 / 129 |
| M08 eşleşmeyen açıklık | 0 | 0 |

Kütüphane Bodrum (C12) 3 odadan 20 odaya çıktı (9 adlı). Faz 3'ten beri zayıf nokta olarak not edilen kat buydu.

**Test setinin bildirdiği kötüleşmeler** (`--test-seti --kos` çıkış kodu 5, oda adlarıyla):
- **Kütüphane Bodrum B01 KÜTÜPHANE** (yazılı 1.280 m²): sapma %29 → %45; ikinci B01 etiketinin odası %57 → %93. Cam bölmeler artık sınır olduğu için büyük salon parçalara ayrıldı. Yazılı alan bütün kütüphaneyi kapsıyor; camla ayrılmış hacimlerin ayrı oda olması akustikte doğru olabilir. KONTROL çağrısı da önceki 915 m²'lik poligonu "birden çok hacmi birleştiriyor" diye işaretlemişti. Tartışmalı.
- **Spor Bodrum B20 ACİL ÇIKIŞ MERDİVENİ:** %6 → %25. Tamamlamada açıklık katmanındaki çizgiler hücreyi bölüyor. Gerçek ama küçük bir kötüleşme.
- **Kütüphane 1. kat 106 BAY WC ve Beylerbeyi 1. kat TEM. OD.** artık ölçülmüyor. 106 BAY WC adını arşivdeki KONTROL düzeltmesi veriyordu ("R5 → 106 BAY WC"). Kontrol cevabı oda kodlarına bağlı ve oda listesi değişince kodlar kayıyor. Bu, kuru koşunun bir sınırı: motor oda listesini değiştirdiğinde arşivdeki kontrol cevabı eski kodlara uygulanır. Güvenlik ağı yanlış ada izin vermiyor, ama düzeltme kaybolabiliyor. TEM. OD. etiketi başka bir etiketle aynı hücreye düştü.
- Düzelen: **Kütüphane Alt Bodrum B11 MERDİVEN** %823 → %39. 165 m²'lik birleşik hücre ayrıldı.
- Yeni bulunan 35 alanı ölçülü odanın 17'si yazılı alandan %15'ten fazla sapıyor (çoğu merdiven: yazılı 17,9, poligon 10–11 m²). Bunlar önceden hiç yoktu; yerel uyarı olarak kontrol listesine düşüyorlar.

Plan §6 gereği kötüleşme bildiren değişiklik kullanıcıya soruldu. **Kullanıcı kararı (2026-12-17): kabul edildi.** Referanslar `--test-seti --kos --referans-guncelle --referans-zorla` ile yeni motordan yazıldı; ardından kuru koşu üç kayıtta da "değişmedi" verdi. `--referans-zorla` yeni bir seçenek: kötüleşme olsa da referansı yeniler ve kaydın kaynağına "kullanıcı kabulüyle" yazar; yalnız kullanıcı kötüleşmeyi inceleyip kabul ettiğinde kullanılır.

**Testler:** `BinaYorum.Regression` 95/95 (5 yeni):
- açıklık katmanı verilmezse cephe açık kalır;
- verilince yaysız 1 m geçit kapanır ve iki oda ayrılır;
- 0,9 m genişliğindeki WC kabini kaybolmaz (taramanın en küçük odası 2 m²; daha küçük kabinler eskisi gibi düşer);
- yeni oda tarafsız sayılır;
- ortak odanın alanının bozulması kötüleşme, düzelmesi iyileşme sayılır.

**Açık kalanlar:**
- B20 tipi bölünme. Seçenek: açıklık katmanı çizgilerini yalnız duvar boşluğu stratejili katlarda sınır saymak; ölçüldü, Spor'daki +8 oda kazancını da götürür.
- Kuru koşuda arşivdeki kontrol cevabının oda kodları. Seçenek: arşive paket metnini de yazmak ve paket değiştiyse kontrolü uygulamamak.
- 2 m²'den küçük kabinler.
- berecik'te kapı blokları ve iki çizimde de pencere.

## 20. Faz 7 üçüncü turu — kontrol kodu eşleme ve açıklıklar (2026-12-17)

Ücretli çağrı yapılmadı. Faz 7'nin ilk iki turu `1b659f6` ile commit edildi.

### Kontrol kodu eşleme

KONTROL cevabı kat ve öğe kodlarına (K1, R5, A3, D1) bağlı. Motor oda listesini değiştirince kodlar kayıyordu. Bu iki yerde sorun yaratıyordu:
- **Test koşucusu:** §19'daki "106 BAY WC kayboldu" uyarısı buradan geliyordu.
- **Uygulama:** Önbellekteki kontrol cevabı yalnız yorumun özetine bağlıydı. Motor güncellendikten sonra aynı DWG yeniden yüklenince eski cevap kaymış kodlarla uygulanıyordu. Güvenlik ağı yanlış adı reddediyordu, ama düzeltme kayboluyordu.

Çözüm (`KontrolKodEsleme`):
- Kontrol cevabıyla birlikte üretildiği paket metni de saklanır:
  - önbellekte `….kontrol-paketi.txt`;
  - arşivde `kontrol-paketi.txt`; ayrıca o yüklemenin paketi `paket.txt`;
  - `--kontrol --onbellege-yaz` da paketi yazar.
- Uygulanırken bugünkü paket farklıysa kodlar içerikle eşlenir:
  - kat başlığıyla (oda yöntemi hariç);
  - oda ad ve alanıyla;
  - açıklık tip, genişlik, doğrama kodu ve komşu oda adlarıyla;
  - aday satırıyla.
- Eşlenemeyen hedefe giden öneri düşer. Kontrol listesi maddesi, katı eşlenirse hedefsiz kalır. Sonuç kat notlarına yazılır ("21 öneri/madde taşındı, 2 düştü").
- Paketi bilinmeyen eski kayıtlarda kodlar eskisi gibi uygulanır ve bu not edilir.
- Yeşilova'nın Faz 4 ücretli cevabının paketi `outputs/cizim-ozeti/…-kontrol/paket.txt`'ten arşiv kaydına ve uygulama önbelleğine konuldu.
- Sonuç: R5 → "106 BAY WC" düzeltmesi yine doğru odaya gidiyor. Yeşilova referansı bununla yenilendi; §19'daki eşlemesiz referans kayık kodla yazılmıştı.

### Açıklıklar

1. **Blok sınır kutusundaki yay hatası.**
   - Teşhis: netDxf `Arc/Circle.PolygonalVertexes` noktaları yay merkezine göre veriyor. Blok özeti (`BlokOzelliginiHesapla`) merkezi eklemiyordu.
   - Etki: Yay merkezi blok orijininde olan normal kapı bloklarında görünmüyordu. Geometrisi orijinden uzakta tanımlı bloklarda (berecik KP8, KAPI-3, K3-) sınır kutusu 300.000 birime taşıyordu; bloklar kata yerleşmiyordu.
   - Düzeltme: Blok özetinde merkez eklendi. Kata aitlik artık ekleme noktasıyla değil, bloğun geometrisinin dünyadaki merkeziyle belirleniyor.
   - Yorum geçerliliği ve özet regresyonu etkilenmedi.
2. **Cam katmanından pencere.**
   - İki yeni çizimde pencere bloğu yok; camlar adı cam/pencere/window/glas/doğrama olan katmanda düz çizgi.
   - Çizgiler 4 m'lik parçalar halinde en yakın paralel oda kenarına (≤0,4 m) yapıştırılır.
   - Aynı doğrudaki parçalar birleşir ve kapıların kapladığı kısım çıkarılır. 0,4 m'den uzun aralık pencere olur (`Kaynak = "cam"`).
   - Duvarın karşı yüzüne oturan ikinci aday atılır.
3. **Düz yazı doğrama etiketi.** Yorum `Kaynak: metin` dediğinde motor artık yazıları okuyor:
   - Ölçülü yazı ("K3 90/220"): genişlik uyumuyla eşlenir; boy, yükseklik olur.
   - Ölçüsüz kod ("P1", "K101"): yalnız yakınlıkla eşlenir (≤1,5 m).
   - Yalnız K, P ve W önekleri okunur. D bilerek yok: berecik'te "D-1" duvar dekoru kodu.
   - Cam pencereleri doğrama eşlemesinden önce kurulur ki onlar da kod alsın.

**Ana toplayıcıdaki aynı hata düzeltilmedi.** Ana çizim toplayıcısı da yay, daire, elips ve tarama sınırındaki yaylarda merkezi eklemiyor. Eski M50 yükleyicisi (`DxfKatPlaniParser`) de aynı çağrıyı kullanıyor. Düzeltme denendi ve geri alındı, çünkü özeti değiştiriyor:
- Yeşilova ve Beylerbeyi'nin kayıtlı yorumları geçersiz sayılıyor ("F10 kimliği özette yok", "bölge paftanın dışında"). Uygulamada önbellek silinir ve yeniden ücretli çağrı gerekir.
- berecik'te adlı oda 10'dan 8'e düşüyor.

Bu hata ayrı ve planlı bir iş olmalı: özet sürümü artırılmalı, eski yorumlar yeni özete taşınmalı (pafta ve küme kimlikleri) ve eski M50 yükleyicisi kendi regresyonlarıyla ayrıca ele alınmalı.

**Sonuç (test seti, kuru):**

| | Önce | Sonra |
|---|---|---|
| Beylerbeyi kapı / pencere / doğrama | 26 / 0 / 0 (82 etiket) | 42 / 43 / 48 |
| berecik kapı / pencere / doğrama | 4 / 0 / 0 (18 etiket) | 12 / 2 / 10 |
| Yeşilova | — | değişmedi |
| M08 eşleşmeyen açıklık | 0 | 0 (Beylerbeyi 91, berecik 18 açıklığın hepsi bir duvara eşlendi) |

Kötüleşme yok; referanslar `--referans-guncelle` ile yazıldı.

**Testler:** `BinaYorum.Regression` 101/101 (6 yeni):
- kontrol kodu eşleme: kaymış kodlar, düşen oda, olmayan kat, aynı paket;
- uzak orijinli kapı bloğu;
- cam katmanından 3 m pencere;
- "K1 90/210" kapıya kod ve yükseklik, "P1" pencereye kod.

**Açık kalanlar:**
- Ana toplayıcı ve eski M50 yükleyicisindeki yay merkezi hatası (yukarıda).
- Beylerbeyi zemindeki ikinci çizim ve 298 m²'lik birleşik "HOL".
- Yeni çizimlerde KONTROL çağrısı.
- 2 m²'den küçük kabinler.

## 21. Kısımlar tek binada (kullanıcı kararı, 2026-12-17)

**Kullanıcı kararı:** Proje tek parça açılmalı. Çizimde kotu farklı kısımlar varsa (Yeşilova: Kütüphane ve Spor/Havuz bloğu) bunlar aynı binanın içinde, kendi kotlarıyla tanımlanmalı. Önceki davranışta motor yorumun "Bina" alanına göre her kısmı ayrı M50 binası yapıyordu. Kullanıcının kendi ücretli yüklemesinde (YORUM $0,190 + KONTROL $0,075) M50 hangi yapının açılacağını sordu.

**Yeni davranış** (`CizimYorumuMotoru.KisimlariBirlestir`):
- Motor her zaman tek `MotorBinasi` döndürür. Birden çok kısım varsa binanın adı boş kalır; M50 dosya adını kullanır.
- Kat yüksekliği önce her kısmın kendi ardışık kotlarından hesaplanır.
- Aynı kat sırasındaki farklı kısımların katları tek M50 katında birleşir:
  - Odalarının toplam alanı en büyük kısım katın kotunu, yüksekliğini ve adını verir.
  - Diğer kısmın odaları kot farklıysa kendi taban kotunu (`TabanKotuOverrideM`), kot ya da yükseklik farklıysa kendi kat yüksekliğini (`YukseklikOverrideM`) taşır. Bu alanlar M50'de odada düzenlenebilen, 3D görünümün ve M08'in zaten kullandığı alanlar; `.e4bina` biçimi değişmedi.
- Diğer kısmın öğeleri ana katın çerçevesine taşınır: odalar, açıklıklar, arka plan çizgileri, kontrol adayları ve etiketler. Katlar arası hizalamadaki pafta çerçevesi kuralı (`OriginOffset`) kullanılır. Birleşen katın sol alt köşesi yine sıfıra getirilir.
- Yalnız bir kısımda bulunan sıra ayrı kat olur; bir kısmın aynı sıradaki ikinci katı da ayrı kalır.
- Birleşme kat notuna yazılır ("Bu kat birden çok kısımdan birleşti: … kot … h …").

**Yeşilova** (kullanıcının yüklemesinin yorumu; ücretsiz yeniden kurulum):

| M50 katı | Kat kotu / h | Diğer kısmın odaları |
|---|---|---|
| 1. Kat | +6,00 / 5,50 (Spor) | 10 Kütüphane odası: +4,50, h 4,00 |
| Zemin Kat | +0,50 / 5,50 (Spor) | 7 Kütüphane odası: aynı kot, h 4,00 |
| Bodrum Kat | −5,00 / 5,50 (Spor) | 20 Kütüphane odası: −3,50, h 4,00 |
| 2. Bodrum Kat | −7,50 / 4,00 | yalnız Kütüphane |

- Kat görüntülerinde iki kısım farklı paftalardan gelse de bitişik ve hizalı duruyor (zemin: C7 + C14, bodrum: C6 + C12).
- M08 kuru çalıştırma: 163 mekân, 305 açıklığın hepsi bir duvara eşlendi.
- Eski Yeşilova kaydında iki kısmın toplamı tek binayla birebir aynı (164 oda, 138 adlı, 159 kapı, 27 pencere, doğrama 159/313, M08 eşleşmeyen 0).

**Araçlar:**
- **Karşılaştırma:** Önceki koşuda birden çok yapı varken yeni koşuda tek yapı varsa, `AkilliOlcum.Karsilastir` önceki yapıların toplamını karşılaştırır ve "yapılar birleşti" satırı yazar. Kat adları değiştiği için oda başı alan karşılaştırmasına bu durumda girilmez. Referanslar tek bina yapısıyla yenilendi (4 kayıt; kullanıcının bu yüklemesi de arşivde).
- **Kontrol kodu eşleme:** Kat başlıkları değişince (yapı adı başlıktan düşüyor) katlar arası yedek kullanılır. Hedef anahtarı bütün yeni pakette tek yerdeyse oraya gider; kat düzeyindeki madde, eski katın öğelerinin çoğunun gittiği yeni kata taşınır. Kullanıcının kaydında 25 öğenin 25'i, eski kayıtta 23 öğenin 15'i taşındı.

**Testler:** `BinaYorum.Regression` 105/105 (4 yeni):
- iki kısım tek binada ve tek katta;
- ana kısım katın kotunda, diğeri +1,50'yi oda başı taşıyor;
- göreli konum korunuyor ve kat köşesi sıfırda;
- birleşme notu.

**Açık kalan:** Kat sırası yoruma bağlı. Yorum iki kısmın katlarını yanlış sıraya koyarsa birleşme de yanlış olur; KONTROL ve kullanıcı bunu kat notundan görebilir. Uygulamadaki yayın (`publish/`) henüz bu değişikliği içermiyor.

## 22. Üçüncü sağlayıcı: Gemini (2026-12-17)

**Kullanıcı kararı (2026-12-17):** YORUM ve KONTROL çağrıları Gemini ile de yapılabilmeli. Model `gemini-4-carbon`, düşünme düzeyi medium. Anahtar `GEMINI_API_KEY` (Windows kullanıcı ortamı; kullanıcı kurdu). Yeni AI Studio anahtarları "auth key" biçiminde (`AQ.` ile başlıyor).

**Kaynak** (aistudio.google.com belgeleri, 2026-12-17):
- `gemini-4-carbon`: kararlı, en yetenekli model.
  - Bağlam 1.048.576 token, çıkış varsayılan 65.536.
  - Görüntü girişi var.
  - Yapılandırılmış çıktı (JSON Schema) var.
  - Düşünme düzeyleri low / medium / high (varsayılan medium); düşünme tamamen kapatılamaz.
- Fiyat (standart katman): $4 / $20 milyon token; düşünme token'ları çıkış fiyatından ücretlendirilir. Ücretsiz katmanı yok.
- Ücretli katmanda içerik "ürünleri geliştirmek için kullanılmaz"; ücretsiz katmanda kullanılabilir.
- 12 Ocak 2027'den itibaren Gemini 4 önbellek yazımları giriş fiyatının 1,25 katı. Biz bağlam önbelleği kullanmıyoruz.

**Uygulama:**
- `Kst.Acoustics.YapayZeka`'ya `Google.GenAI` 2.6.0 paketi eklendi.
- `GeminiSaglayicisi`:
  - `Models.GenerateContentStreamAsync` (akış), `SystemInstruction`, `ResponseMimeType = application/json` + `ResponseJsonSchema` (aynı katı şema; `additionalProperties`, `required`, `enum` destekleniyor).
  - `ThinkingConfig.ThinkingLevel`: medium, low ya da high. Carbon'un desteklemediği xhigh ve max, high'a iner.
  - Her görüntü `InlineData` (image/png) olarak, önünde başlığıyla gider.
  - Düşünme parçaları (`Thought`) metne katılmaz.
  - Çıkış = `CandidatesTokenCount + ThoughtsTokenCount`; tutar bunun üzerinden hesaplanır.
  - `FinishReason.Stop` tamam sayılır. `PromptFeedback.BlockReason` ya da Safety, ProhibitedContent, Blocklist, Spii, Recitation bitişi ret sayılır.
  - İstek zaman aşımı 15 dk.
  - İstek gövdesi `IstekKur` ile ayrı kurulur; ağa çıkmadan test ediliyor.
- `YapayZekaSaglayicilari.Tum` = Claude, ChatGPT, Gemini. Uygulamadaki sağlayıcı seçimi ve Yapay Zekâ Ayarları penceresi listeyi döngüyle kurduğu için Gemini kendiliğinden görünür; anahtar programda şifreli de kaydedilebilir.
- Komut satırı:
  - `--saglayici claude|chatgpt|gemini`.
  - Anahtar zorunluluğu Claude dışındaki bütün sağlayıcılara uygulanır.
  - Kuru çalıştırma üç sağlayıcının tahminini yazar.
  - Gemini için ücretsiz token sayımı (`countTokens`) henüz eklenmedi.

**Doğrulama (ücretsiz):**
- Yerel denemede bitiş nedeninin değer türü olduğu ve `Equals`'ın çalıştığı, düşünme parçası ayrımı ve kullanım okuma doğrulandı. İstek JSON'unda `responseJsonSchema` ve `thinkingLevel: MEDIUM` var.
- `BinaYorum.Regression` 109/109 (4 yeni):
  - katalog kaydı;
  - ayar gövdesi;
  - görüntü/başlık/mesaj sırası;
  - xhigh → high.
- Gerçek Gemini çağrısı henüz yapılmadı. İlk çağrı kullanıcı onayıyla yapılacak; şemanın Gemini tarafından kabulü ve gerçek token sayıları o zaman ölçülecek.

## 23. Sağlayıcı başına model ve effort seçimi (2026-12-17)

**Kullanıcı isteği:** Her yapay zekâ sağlayıcısının modeli ve effort'u ekrandan seçilebilmeli.

**Model kataloğu** (`YapayZekaSaglayicilari`, `ModelTanimi`: fiyat, desteklenen effort düzeyleri, varsayılan effort, not):

| Sağlayıcı | Model | $ giriş / çıkış (milyon token) | Effort düzeyleri (varsayılan) |
|---|---|---|---|
| Claude | claude-opus-5-5 (varsayılan) | 4 / 20 | low…max (medium) |
| | claude-sonnet-5-5 | 2 / 10 | low…max (high) |
| | claude-haiku-5-5 | 0,10 / 0,50 (100 bin token üstünde 0,50 / 2,50) | low…max (medium) |
| | claude-fable-5-2 | 8 / 40 | low…max (high) |
| ChatGPT | gpt-6.3-astra | 8 / 40 | low…max (medium) |
| | gpt-6.2-sol (varsayılan) | 2 / 10 | low…max (medium) |
| | gpt-6.1-terra | 1 / 5 | low…max (medium) |
| | gpt-6-luna | 0,10 / 0,50 | low…max (medium) |
| Gemini | gemini-4-carbon (varsayılan) | 4 / 20 | low, medium, high (medium) |
| | gemini-4-neon | 3 / 15 | low…xhigh (high) |
| | gemini-4-hydrogen | 1,50 / 7,50 | low…xhigh (high) |
| | gemini-3.8-flash | 0,75 / 3,75 (1 Ocak 2027'den itibaren 1,50 / 7,50) | low, medium, high (medium) |
| | gemini-3.5-flash-lite | 0,30 / 2,50 | minimal…high (minimal) |

Kaynaklar:
- Claude: Claude API belgesi.
- ChatGPT: developers.openai.com modeller ve fiyat sayfası (2026-12-17). 272 bin giriş token'ının üstünde uzun bağlam fiyatı uygulanır; bizim isteklerimiz altında kalır.
- Gemini: aistudio.google.com modeller, düşünme ve fiyat sayfaları (2026-12-17).

OpenAI sayfaları model başına JSON şeması desteğini ve varsayılan effort'u yazmıyor; varsayılan medium kabul edildi.

**Davranış:**
- **Ayar:** `YapayZekaAyarlari.Tercihler` (sağlayıcı → model, effort).
  - `ModelSec`: tercih katalogda yoksa varsayılan model.
  - `EffortSec`: tercih modelin listesinde yoksa önce eski tek "Effort" ayarı (destekleniyorsa), sonra modelin varsayılanı.
  - Eski ayar dosyaları okunmaya devam eder.
- **Yapay Zekâ Ayarları penceresi:** Genel effort satırı kaldırıldı. Her sağlayıcı kartında model listesi (fiyatıyla) ve effort seçicisi var. Effort listesi seçilen modelin desteklediği düzeylerle yeniden kurulur; önceki effort destekleniyorsa korunur, desteklenmiyorsa modelin varsayılanı seçilir.
- **Onay ekranı:** Seçili sağlayıcının altında aynı model ve effort seçicileri var; tahmini en fazla tutar seçilen modelin fiyatıyla canlı hesaplanır. Başlat'a basılınca seçim o sağlayıcının yeni varsayılanı olarak kaydedilir.
- **Tutar:** Sağlayıcı nesnesinin fiyatı seçilen modelden gelir. Katalogda olmayan model (komut satırında `--model`) sağlayıcının varsayılan fiyatıyla tahmin edilir.
- **Claude:** Sunucu tarafı yedek model (`fallbacks`) yalnız destekleyen modellerde gönderilir; Haiku 5.5'te gönderilmez.
- **Gemini:** Düşünme düzeyi modele göre minimal…xhigh. Desteklenmeyen düzey (Carbon'da xhigh) high'a iner.
- **Komut satırı:** Ekrandaki seçim varsayılandır; `--model` ve `--effort` öncelikli. Kuru çalıştırma her sağlayıcının seçili modelini ve fiyatını yazar.

**Doğrulama:**
- `BinaYorum.Regression` 116/116 (7 yeni):
  - katalog tutarlılığı;
  - varsayılan, tercih ve eski ayar önceliği;
  - desteklenmeyen effort'un varsayılana inmesi;
  - dosyaya yazma ve geri okuma;
  - model fiyatıyla tutar;
  - Gemini düşünme düzeyi eşlemesi.
- Başsız (headless) Avalonia ile ekran görüntüsü:
  - Ayarlar penceresinde üç kart, model listeleri ve effort seçicileri görünüyor; Flash-Lite seçilince minimal, Neon seçilince xhigh listeye geliyor.
  - Onay ekranında (berecik, ücretsiz hazırlık) Gemini seçilince Gemini modelleri geliyor; Flash seçilince tahmini en fazla tutar $1,14'ten $0,21'e iniyor.
- Denemede bulunup düzeltilenler:
  - Radyo düğmesi değişiminde yeni sağlayıcının olayı eskisinin seçimi kalkmadan geldiği için model satırı eski sağlayıcıyla kuruluyordu; seçili sağlayıcı artık olaydan izleniyor.
  - Uzun fiyat notu effort seçicisini pencere dışına itiyordu; satır sarmalı düzene (`WrapPanel`) geçti ve model kutusuna üst genişlik verildi.
- Gerçek çağrı yapılmadı. Yeni modellerin (özellikle OpenAI astra/terra/luna, Gemini Neon/Hydrogen/Flash) katı JSON şemasını kabul edip etmediği ilk kullanımda görülecek.
