# CODEX 50 — Bina Geometrisi (Ortak Modül)

> **Durum:** Tamamlandı — Faz 1-5 bitti, M12/M08 köprüleri kurulu (2026-06-13). §9 Çoklu Kat Tek
> DXF (2026-07-17) tamamlandı. Aktif/üretimde.
> **Bağlı codex'ler:** [codex8](../../akustik/08-bina-gurultu/codex8.md), [codex12](../../elektrik/12-basit-proje-ciz/codex12.md)
> **Çekirdek:** `src/Kst.Acoustics.Core/Bina/` · **UI:** `src/Kst.Acoustics.App/Bina/`

---

## 1. Amaç

Bina geometrisi işlemlerinin (DXF okuma, oda blokları, açıklıklar, kat yönetimi, oda adlandırma)
**tek merkezi** olmak. Bugüne kadar M08 ve M12 bu işlevleri kendi içlerinde, kısmen kopya kodla
ve çift yönlü Core bağımlılığıyla taşıyordu. M50 ile:

- Her ana başlığın (akustik / elektrik / mekanik / mimari / inşaat) modül girişinde en üstte
  **"Bina Geometrisi Oluştur"** girişi bulunur → M50 penceresi açılır.
- Kullanıcı binayı M50'de hazırlar ve **`.e4bina.json`** dosyası olarak kaydeder.
- Herhangi bir modülde çalışacak kişi işe **"Bina Geometrisi Yükle"** ile başlar.
- **Geometri değişikliği yalnız M50'de yapılır.** Diğer modüllerden oda poligonu, kat,
  açıklık ve oda adı düzenleme komutları kaldırılır; yalnız "M50'de Düzenle" kısayolu kalır.

## 2. Kapsam

### M50'de yapılan işlemler (geometrinin tamamı)
| İşlem | Kaynağı (taşınacağı yer) |
|---|---|
| DXF kat planı içe aktarma (ölçek/birim tespiti, fallback zinciri) | M08 `DxfKatPlaniParser` |
| Flood-fill (boşluk tarama) oda tespiti | `Electric/Ortak/BosluktanOdaTespitServisi` |
| Segment sadeleştirme (5 cm altı eleme, 200k tavan) | M12 `DxfSegmentYardimci` |
| Açıklık tespiti (kapı yayı arc + duvar boşluğu) + manuel düzeltme | M12 `AciklikTespitServisi` + `AciklikYardimci` |
| Açıklık tanımı: kapı/pencere tipi + **genişlik/yükseklik/eşik boyutları** | M08 `BolmeAcikligi` boyut modeli |
| Kat ekle / sil / yukarı-aşağı taşı / yeniden numaralandır | M12 ViewModel |
| Oda çizimi (poligon), vertex/edge düzenleme, oda silme | M12 `OdaCizim` + M08 kopyası (tekleşir) |
| Oda adlandırma (DXF TEXT eşleme + manuel) | her ikisi |
| Kat hizalama (`OriginOffset`) | her ikisi |
| **Döşeme/tavan patlatma (düşey mekan birleşimi)** | M08 `DuseyMekanBirlesimi` + servisi |
| Undo snapshot (lazy Snap deseni) | M12 |
| 2D/3D önizleme (temel prizma + DXF arka plan) | M12 `BasitProjeCizGeometriServisi` |

### M50'de YAPILMAYAN işlemler (modüllerde kalır)
- Malzeme / yapı elemanı ataması (M08: duvar/açıklık `YapiElemani`; M12: armatür vb.)
- Bölme (duvar çifti) üretimi ve komşuluk tespiti — M08 geometriden türetir (`KomsuluklariTespitEt`)
- Akustik sınıflandırma, elektrik elemanları, devreler, kablolama, mahal listesi
- Her türlü hesap ve rapor

## 3. Mimari Kararlar

### 3.1 Veri modeli (`Core/Bina/Models`)
```
BinaGeometri            ← kök: SemaSurum, GeometriRevizyon, Katlar[], DuseyBirlesimler[]
├── BinaKat             ← Id, Ad, KatNo, KatYuksekligiM, OriginOffset, DxfFilePath,
│                         DxfGoster/BloklariGoster (INPC), Odalar[], Acikliklar[],
│                         DxfSegmentler (sadeleşmiş), DxfArclar
├── BinaOda             ← Id, Ad (INPC), Poligon, AlanM2, Merkez,
│                         YukseklikOverrideM? (null = kat yüksekliği)
├── BinaAciklik         ← Id, Bas/Bit segmenti, Tip (Kapı/Pencere),
│                         GenislikM (segmentten), YukseklikM, EsikYuksekligiM,
│                         IptalEdildi, ManuelEklendi, Kaynak
└── DuseyBirlesim       ← M08 DuseyMekanBirlesimi'nden taşınır: üyeler (KatNo+OdaId,
                          TavanAcik/DosemeAcik), geri-alma derin kopyaları
```

### 3.2 `.e4bina` dosya formatı
- JSON, uzantı `.e4bina.json`. `SemaSurum` migrasyon deseni baştan dahil (M12'de kanıtlandı).
- `GeometriRevizyon`: her kayıtta artan damga. Modül projesi yüklediği revizyonu saklar;
  açılışta fark varsa "bina geometrisi güncellenmiş" uyarısı.

### 3.3 Modüllerin tüketimi: kopya + referans birlikte
Modül proje dosyası hem `.e4bina` **yolunu** hem içeriğin **gömülü kopyasını** tutar.
Dosya taşınsa/silinse bile modül projesi açılır; revizyon farkı varsa kullanıcıya
"dosyadan güncelle?" sorulur.

### 3.4 Salt-okunurluk
- Modüllere geometri **read-only arayüz** üzerinden verilir (`IBinaKat`, `IBinaOda`,
  `IBinaAciklik`) — derleme düzeyinde koruma.
- M08/M12 ViewModel'lerindeki `UpdateVertex/DeleteVertex/UpdateEdge/InsertVertexAfter`,
  `OdaEkle*`, `KatEkle/KatSil/KatYukari/KatAsagi`, oda adı düzenleme, açıklık tespit/düzeltme
  komutları M50'ye taşınır, modüllerden silinir.

### 3.5 Id kararlılığı + mutabakat
1. M50'de düzenleme (poligon, ad, kat taşıma) **Id'leri asla değiştirmez**.
2. Yeniden DXF taraması / flood-fill: yeni poligonlar eski odalarla **merkez-örtüşme**
   üzerinden eşleştirilip Id devralır; eşleşmeyenler silinmiş sayılır.
3. Modül güncellenmiş `.e4bina` yüklerken **mutabakat raporu** gösterir
   ("2 oda silinmiş → bağlı 14 eleman askıda; 3 yeni oda eklendi"). Askıdaki domain
   verisinin kaderine kullanıcı karar verir. Mutabakat servisi `Core/Bina`'da ortaktır;
   modüller domain verilerini `IGeometriBagimliVeri` arayüzüyle bildirir.

### 3.6 Açıklıklar (kesinleşen karar, 2026-06-12)
- Kapı/pencere **tanımı ve boyutları** (genişlik/yükseklik/eşik) yalnız M50'de girilir.
- **M08**: açıklığa yalnız malzeme (`YapiElemani`) ataması yapar — `AciklikId → YapiElemani`
  eşlemesi M08 projesinde tutulur.
- **M12**: açıklığa hiçbir müdahale edemez; açıklıkları yalnız no-go bölgesi ve kapı-yanı
  yerleşim referansı olarak okur.

### 3.7 Döşeme/tavan patlatma (kesinleşen karar, 2026-06-12)
- M08'deki düşey mekan birleşimi (patlatma + geri alma + `TavanAcik/DosemeAcik` bayrakları)
  **M50'ye taşınır**, geometrinin parçasıdır; iki modül de ortak kullanır.
- M08 tüketimi mevcut davranışı korur (hacim birleştirme, açık döşeme/tavan yüzey eleme).
- **M12 davranışı (kesinleşen karar, 2026-06-13 — 5.2):**
  1. M12 birleşim kayıtlarını bağlı geometrinin gömülü kopyasından okur
     (`Proje.BinaGeometriKopya.DuseyBirlesimleri`) — kendi patlatma verisi tutmaz.
  2. **Tavan montajlı otomatik yerleşim** (armatür, tavan dedektörü vb.): tavanı açık
     (`TavanAcik=true`) odalarda atlanır + uyarı üretilir — fiziksel tavan yok, eleman
     üst odanın tavanından servis eder. Elle yerleştirme engellenmez (asma kiriş vb.
     istisnalar için).
  3. **Duvar montajlı yerleşim** (priz/anahtar/duvar armatürü): etkilenmez — duvarlar
     yıkıcı olmayan birleşimde korunur.
  4. **Mahal listesi ve devreler**: odalar ayrı mahal/devre birimi olarak kalır
     (Id'ler bağımsız); hacim birleşimi elektrik hesaplarını değiştirmez.
  5. M12'de patlatma kilidi yok (2.7 kararıyla tutarlı: kilit yerine oda-silme kancası).

## 4. Geçiş Planı (Fazlar)

| Faz | İş | Not |
|---|---|---|
| 1 | Core taşıma: `BosluktanOdaTespitServisi`, `DxfSegmentYardimci`, `AciklikTespitServisi`, `AciklikYardimci`, `DxfKatPlaniParser` → `Core/Bina`; ortak modeller + `DxfKatYukleyici` tek yükleme hattı | Eski konumlarda delegasyon bırakılır; davranış değişmez |
| 2 | M50 modülü: bağımsız pencere + `.e4bina` kaydet/aç; editör kodu ağırlıkla M12'den taşınır (en olgun gerçekleme); patlatma M08'den taşınır | Undo M12 lazy-Snap deseni |
| 3 | M12 geçişi: "Bina Geometrisi Yükle" akışı; geometri düzenleme sökülür; eski `.e4p12` açılışta gömülü geometriyi otomatik `.e4bina`'ya dışa aktarır (`SemaSurum` migrasyonu) | Veri kaybı yok |
| 4 | M08 geçişi: `BpcKatToM08Kat` silinir → `BinaKat → Mekan/Bolme` türetme adapteri; çapraz bağımlılık tamamen kalkar | `KomsuluklariTespitEt` geometri-yükleme olayına bağlanır |
| 5 | Yeni modüller (M13/M15/M21+) doğrudan "geometri yükle" API'si ile başlar | Kendi editörünü yazmak yasak |

## 5. Riskler / Dikkat Noktaları
- **Dosya uyumluluğu:** mevcut `.e4p12` ve M08 proje JSON'ları kırılmamalı — Faz 3/4
  migrasyonları zorunlu.
- **NormalizeOrigin farkı:** M08 kat başına normalize eder, M12 CAD ortak çerçevesini korur.
  `DxfKatYukleyici`'de seçenek olarak kalır; M50 varsayılanı M12 davranışı (ortak çerçeve)
  olmalı, çünkü çok katlı hizalama esas senaryo.
- **Performans:** oda/açıklık tespiti TAM segment setinde koşar, saklama/render sadeleşmiş
  sette (M12'deki ayrım korunur — 20-40 MB DXF / ~1M segment gerçeği).
- **Patlatma kilidi:** M08'de patlatma `ProjeKilitli`'yi tetikliyor; bu kilit mantığının
  M50'deki karşılığı (geometri kilidi mi, modül kilidi mi) Faz 2'de netleşecek.

## 6. İş Programı (İnce Fazlı)

> Her adım tek başına tamamlanabilir ve bitiminde **derleme yeşil + mevcut davranış değişmemiş**
> olmalıdır. Oturum limitinde herhangi bir adım sınırında beklenebilir. Bir adıma başlarken
> "Durum" sütunu güncellenir.

### Faz 1 — Core Taşıma (davranış değişikliği yok)
| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 1.1 | `Core/Bina/Models` oluştur: `BinaGeometri`, `BinaKat`, `BinaOda`, `BinaAciklik`, `DuseyBirlesim` + read-only arayüzler (`IBinaKat` vb.). Yalnız YENİ dosyalar — hiçbir mevcut kod değişmez | Modeller derlenir, birim testleri (alan/merkez/serileştirme) geçer | ✅ Tamamlandı |
| 1.2 | `BosluktanOdaTespitServisi` + `DxfSegmentYardimci`'yı `Electric/Ortak` → `Core/Bina/Services`'a taşı; eski konumda delegasyon bırak | M12 mevcut testleri/davranışı aynen geçer | ✅ Tamamlandı |
| 1.3 | `AciklikTespitServisi` + `AciklikYardimci`'yı `Core/Bina/Services`'a taşı; `BpcAciklik` yerine `BinaAciklik` ile çalışır hale getir; eski konumda dönüştürücü delegasyon | M12 açıklık tespiti aynı sonuçları verir | ✅ Tamamlandı |
| 1.4 | `DxfKatPlaniParser`'ı `Core/Bina/Services`'a taşı; `Electric.*` using'leri kalkar; çıktısı `BinaKat` olur; eski `Parse` imzası delegasyonla korunur | M08 + M12 kat yükleme davranışı değişmez | ✅ Tamamlandı |
| 1.5 | `DxfKatYukleyici` tek yükleme hattı: parser + flood-fill + açıklık tespiti + sadeleştirme, `Ayarlar { NormalizeOrigin, SegmentSadelestir, AciklikTespit }` | Aynı DXF'lerde M12 `KatYukle` ile birebir aynı sonuç (karşılaştırma testi) | ✅ Tamamlandı |

### Faz 2 — M50 Modülü
| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 2.1 | `.e4bina.json` formatı: serileştirme, `SemaSurum`, `GeometriRevizyon`, kaydet/aç servisi | Kaydet→aç round-trip testi geçer | ✅ Tamamlandı |
| 2.2 | M50 pencere iskeleti (`App/Bina`): boş pencere, kat listesi paneli, durum çubuğu + ana başlık girişlerine "Bina Geometrisi Oluştur" butonu | Pencere tüm başlıklardan açılır | ✅ Tamamlandı |
| 2.3 | DXF kat yükleme + 2D viewport: DXF arka plan çizgileri + oda blokları + oda seçimi (render kodu M12'den uyarlanır) | Örnek DXF'ler yüklenip görüntülenir | ✅ Tamamlandı |
| 2.4 | Kat yönetimi UI: ekle/sil/yukarı-aşağı/yeniden numaralandır, kat yüksekliği, `OriginOffset` hizalama, DxfGoster/BloklariGoster | M12'deki kat yöneticisi işlevleriyle eşdeğer | ✅ Tamamlandı |
| 2.5 | Oda düzenleme: oda çizim modu, vertex/edge sürükleme, köşe ekle/sil, oda silme, oda adlandırma (DXF TEXT + manuel) | M12 `OdaCizim` işlevleriyle eşdeğer | ✅ Tamamlandı |
| 2.6 | Açıklık yönetimi: otomatik tespit (filtre parametreli), manuel ekle/iptal, kapı/pencere tipi + **genişlik/yükseklik/eşik girişi** | Açıklıklar tespit edilir, boyutlar girilip kaydedilir | ✅ Tamamlandı |
| 2.7 | Döşeme/tavan patlatma: `DuseyBirlesim` M08'den taşınır — patlat/geri al UI + Id kararlılığı; kilit mantığı kararı burada verilir | M08'deki patlatma senaryoları M50'de çalışır | ✅ Tamamlandı |
| 2.8 | Undo snapshot (M12 lazy-Snap deseni) + 3D önizleme + tam kaydet/aç entegrasyonu | M50 uçtan uca: DXF→düzenle→patlat→kaydet→aç | ✅ Tamamlandı |

### Faz 3 — M12 Geçişi
| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 3.1 | M12'ye "Bina Geometrisi Yükle": `.e4bina` seç, yol + gömülü kopya proje dosyasına yazılır, revizyon damgası saklanır | Geometri yüklenir, elemanlar `OdaId` ile bağlanabilir | ✅ Tamamlandı |
| 3.2 | `.e4p12` migrasyonu: eski proje açılışında gömülü geometri otomatik `.e4bina`'ya dışa aktarılır (`SemaSurum` artar) | Eski projeler veri kaybı olmadan açılır | ✅ Tamamlandı |
| 3.3 | M12'den geometri düzenleme sökümü: vertex/oda/kat/açıklık komutları kaldırılır, "M50'de Düzenle" kısayolu eklenir; açıklığa müdahale tamamen kapanır | M12'de geometriyi değiştiren hiçbir yol kalmaz | ✅ Tamamlandı |
| 3.4 | Mutabakat raporu: `IGeometriBagimliVeri` arayüzü + M12 uygulaması (elemanlar/devreler/mahal); güncellenmiş `.e4bina` yüklemede askıda-veri diyaloğu | Oda silinmiş senaryoda rapor doğru çıkar | ✅ Tamamlandı |
| 3.5 | M12 regresyon: mevcut örnek projelerle yerleşim/kablolama/mahal listesi doğrulaması | Sonuçlar geçişten önceyle aynı | ✅ Tamamlandı |

### Faz 4 — M08 Geçişi
| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 4.1 | `BinaKat → Mekan/Bolme` adapteri: geometri yüklendiğinde/güncellendiğinde `KomsuluklariTespitEt` koşar; `Mekan` akustik alanlara inceltilir | Bölme üretimi eski sonuçlarla birebir | ✅ Tamamlandı |
| 4.2 | Açıklık malzeme ataması: `BolmeAcikligi` boyutları M50'den okunur; M08 yalnız `AciklikId → YapiElemani` eşlemesi tutar | Boyutlar M08'de salt-okunur görünür, malzeme atanır | ✅ Tamamlandı |
| 4.3 | M08 proje migrasyonu + "Bina Geometrisi Yükle" akışı (yol + kopya + revizyon) | Eski M08 projeleri kayıpsız açılır | ✅ Tamamlandı |
| 4.4 | M08'den geometri düzenleme sökümü; `BpcKatToM08Kat` silinir; patlatma M50 modeline bağlanır; çapraz bağımlılık sıfır | `BuildingAcoustics ↔ Electric` arasında using kalmaz | ✅ Tamamlandı |
| 4.5 | M08 golden test regresyonu: DnT,w / L'nT,w / cephe hesapları geçiş öncesiyle aynı | Tüm golden testler geçer | ✅ Tamamlandı |

### Faz 5 — Kapanış
| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 5.1 | Faz 1'de bırakılan delegasyon katmanlarının temizliği (artık çağıran kalmadıysa) | Ölü kod yok, derleme yeşil | ✅ Tamamlandı |
| 5.2 | M12 patlatma davranışı tanımı (§3.7 açık konu) — karar + uygulama | Karar günlüğüne işlenir | ✅ Tamamlandı |
| 5.3 | Belge güncellemeleri: codex8/codex12 ilgili bölümler M50'ye yönlendirilir, kullanım kılavuzu | Belgeler tutarlı | ✅ Tamamlandı |

## 7. Kullanım Kılavuzu (özet)

### M50'de geometri hazırlama
1. Herhangi bir ana başlık girişinden **⬡ Bina Geometrisi** ile M50'yi aç.
2. **DXF Kat Planı Yükle** ile katları sırayla ekle (odalar + açıklıklar otomatik taranır)
   veya boş kat ekleyip **✏ Oda Çiz** ile elle çiz. Seçilen DXF'te yan yana birden fazla
   plan tespit edilirse (§9) **Çoklu Kat Dağıtımı** diyaloğu açılır: her plan kümesi için
   önerilen ad/sıra/yükseklik düzenlenip dahil/hariç işaretlenir; onaylanınca katlar tek
   seferde ▲ üst → ▼ alt sırasıyla listeye eklenir.
3. Düzenleme: köşe sürükle · kenara çift tık = köşe ekle · köşeye sağ tık = köşe sil ·
   araç çubuğundan oda adı/silme · AÇIKLIK çubuğundan tara / + Kapı / + Pencere /
   tip-boyut-eşik düzenleme · ⬆⬇ Tavan/Döşeme Patlat · ↶↷ undo (Cmd/Ctrl+Z).
4. **🧊 3D Önizleme** ile kontrol et, **Kaydet** ile `.e4bina.json` üret
   (her kayıt `GeometriRevizyon`'u artırır).

### Modüllerde kullanma (M12 / M08)
- Araç çubuğundaki **"Bina Geo." / "Bina Geometrisi Yükle"** ile `.e4bina` seç:
  yol + revizyon damgası + gömülü kopya projeye yazılır; kat/oda Id'leri korunur,
  modül verileri (eleman/devre/mahal, malzeme atamaları) dokunulmaz.
- Yüklemeden önce **mutabakat raporu**: yeni geometride karşılığı olmayan oda bağları
  listelenir; "Yine de Yükle" veya "Vazgeç".
- Proje açılışında bağlı `.e4bina` daha yeni revizyondaysa durum çubuğunda uyarı çıkar;
  **"M50'de Düzenle"** kısayolu geometriyi M50'de açar (modül penceresi kapanmaz).
- Eski projeler (`.e4p12`/`.e4p08`): ilk açılışta gömülü geometri otomatik `.e4bina`'ya
  dışa aktarılır ve bağlanır; kalıcılaşması için projeyi kaydetmek yeterli.

## 8. Karar Günlüğü
| Tarih | Karar |
|---|---|
| 2026-06-12 | M50 ortak modül kararı; kod 50, ortak-moduller bandı açıldı |
| 2026-06-12 | Kopya + referans birlikte (modül projesi yol + gömülü kopya tutar) |
| 2026-06-12 | `BinaOda.YukseklikOverrideM` nullable — oda bazlı yükseklik desteklenir |
| 2026-06-12 | Açıklık tanımı + boyutları yalnız M50; M08 yalnız malzeme atar; M12 müdahale edemez |
| 2026-06-12 | Döşeme/tavan patlatma M50'ye taşınır; M12 patlatma davranışı SONRA tanımlanacak |
| 2026-06-13 | §3.7 kapandı: M12'de tavanı açık odada tavan montajlı otomatik yerleşim atlanır; duvar montaj + mahal/devre birimleri değişmez; kayıt kaynağı gömülü M50 kopyası (5.2) |
| 2026-06-16 | 2D viewport'a **referans (hayalet) kat** katmanı eklendi: sol panelde combo'dan ikinci kat seçilir, turuncu kesikli hayalet olarak aktif katın altına çizilir (DXF + oda hatları, iki katın OriginOffset farkı uygulanır). Aktif katın ofsetini ayarlayarak kat kayması gözle hizalanır. `BinaGeometriCanvas.ReferansKat` + VM `EtkinReferansKat`; etkileşim yok, salt görsel altlık |
| 2026-06-16 | `DxfKatPlaniParser` zayıf oda taraması durumunda (çok az oda / çok küçük toplam alan) `$INSUNITS` doğru görünse bile 10x/100x alternatif ölçekleri dener; annotasyon katmanları (`YAZI`, `DIM`, vb.) bu alternatif ölçek değerlendirmesinde duvar segmenti sayılmaz. Yeşilova `Bodrum.dxf` gibi başlığı mm olup koordinatı cm davranan dosyalarda M50 oda blokları üretir ve kullanıcıya ölçek düzeltme uyarısı gösterir. |
| 2026-07-04 | **Güvenilirlik düzeltmeleri (kod incelemesi sonrası) — SemaSurum 1→2.** (Hata 1) Düşey birleşim üyeleri artık kararlı `BinaKat.Id`'ye (`BinaBirlesimUyesi.KatId`) bağlı; kat sıralama/silme ile `KatNo` değişse bile `BinaDuseyBirlesimServisi` doğru katı bulur. `KatNolariYenile` yeniden numaralandırmada üye `KatNo` + `Üst/AltKatNo`'yu tazeler (M08 köprüsü `KatNo` okur). Eski `.e4bina` dosyaları yüklemede `KatIdleriTamamla` ile backfill edilir. (Hata 2) `VM.KatSil` silinen katın odalarına bağlı birleşimleri `OdaSilindi` ile kaldırır (askıda birleşim / hayalet açık tavan-döşeme kapandı). (Hata 3) Otomatik tespit edilen açıklıklar tip varsayılan yüksekliğini alır (`BinaAciklik.VarsayilanYukseklik`: kapı 2.1 / pencere 1.5 m) — daha önce 0 kalıyordu; yeniden tarama artık kullanıcının girdiği yükseklik/eşiği de korur. 540 test geçer (5 yeni M50 testi). |
| 2026-07-04 | **Orta öncelikli iyileştirmeler (kod incelemesi devamı).** (§4.2 uyumu) M50'ye **IsDirty** eklendi: başlıkta `*`, temizken kapanışta soru sorulmaz; tüm mutasyon yolları (undo snapshot, kat komutları, ofset, DXF yükleme, oda/açıklık/kat özellik düzenlemeleri) kirletir, Yeni/Aç/Kaydet temizler. **Atomik kaydet**: `BinaGeometriServisi.Kaydet` `.tmp`'ye yazıp üzerine taşır (yarıda kalan yazım `.e4bina`'yı bozmaz). **DXF oda tespiti tutarlılığı**: birincil geçiş de annotation-hariç segment setini kullanır (alternatif-ölçek geçişleriyle aynı; `detectionSegments` artık kullanılıyor). **Canvas layout önbelleği**: `BuildLayout` sonucu yapısal imza (köşe/segment/açıklık sayıları + ofsetler) ile önbelleğe alındı — büyük planlarda her fare hareketinde tam tarama önlendi + köşe sürüklerken görünüm sabit. 541 test geçer (+1 IsDirty testi). |
| 2026-07-17 | **Güvenilirlik paketi 2 (tam kod incelemesi — 13 bulgu düzeltildi).** (H1) Seçili kata DXF yeniden yükleme artık §3.5'e uygun: yeni `OdaEslestirmeServisi` merkez-örtüşme ile eski oda Id'lerini devreder, eşleşmeyen odaların düşey birleşimleri temizlenir; açıklıklar `Bul(mevcut)` ile yenilenir (manuel/iptal + kullanıcı boyutları korunur). (H2) Yeni/Aç artık IsDirty'de kaydet-kaydetme-iptal sorar. (O1) Kat listesine "▲ Üst / ▼ Alt (Taban)" etiketleri — liste sırası = bina yüksekliği konvansiyonu görünür kılındı. (O2) M12→M50 köprüsü açıklıklara tip varsayılan yüksekliği atar; M08 fallback'i M50 varsayılanıyla hizalandı (pencere 1.2→1.5). (O3) `AciklikTara` kayıtlı dosyada ham segmentleri DXF'ten yeniden okur (tam-set ilkesi). (O4) `Kaydet` revizyonu yalnız başarılı yazım sonrası kalıcılaştırır. (D1) Başarısız patlatma/geri-al boş undo adımı + sahte IsDirty üretmez. (D2) Undo/redo silinmiş kata ait adımı yutmaz, atlar. (D3) İki ayrı aktif birleşim patlatmayla buluşursa tek birleşimde toplanır. (D4) `AyniBirlesimdeAcik` TavanAcik/DosemeAcik bayraklarını da denetler. (D5) Mimari adapter `YeniOlustur` kullanır (güncel SemaSurum damgası). (D6) `EstimateScaleFromTexts` MTEXT'i de okur. (D7) Kat Id formatı tekleşti. **Not (düzeltme):** bu paket "50 M50 testi" ile doğrulandı denmişti ama
o komut (`dotnet test`) yalnız `ZayifAkimTekHatTests`'teki 50 xUnit `[Fact]`'ini çalıştırıyor —
proje asıl test bataryası `dotnet run --project Kst.Acoustics.Tests` ile çalışan özel dizi
tabanlı koşucudur (Program.cs). Bu paket dahil tüm mevcut testler o koşucuda da doğrulandı
(bkz. bir sonraki satır — 597 test). |
| 2026-07-17 | **Çoklu kat tek DXF tamamlandı (§9, Faz 9.1-9.5).** Yan yana çizilmiş kat planlarını
kümeleyip katlara dağıtan özellik uçtan uca çalışır: `KatKumelemeServisi` (grid+BFS kümeleme),
`KatEtiketServisi` (ad/sıra tahmini), `DxfKatYukleyici.CokluKatTespitEt/CokluKatUret`,
`CokluKatDagitimWindow` UI, `DxfYukle_OnClick` entegrasyonu. Gerçek test koşucusu
`dotnet run --project Kst.Acoustics.Tests`: **597 test geçer** (12 yeni §9 testi dahil);
Core.Tests (`dotnet run --project Kst.Acoustics.Core.Tests`): **121 test geçer**. |

## 9. Çoklu Kat Tek DXF (Yan Yana Planlar) — Tamamlandı (2026-07-17)

> **Amaç:** Tüm kat planları TEK DXF'te model space'te yan yana çizilmişse (yaygın CAD
> pratiği), M50 bunları otomatik ayırıp katlara dağıtır. Bugünkü akış kat başına ayrı
> DXF istiyor; bu özellik tek dosyadan N kat üretir.
>
> **Kod:** `Core/Bina/Services/KatKumelemeServisi.cs`, `KatEtiketServisi.cs`,
> `DxfKatYukleyici.CokluKatTespitEt/CokluKatUret` · `App/Bina/Views/CokluKatDagitimWindow`
> · Testler: `Kst.Acoustics.Tests/CokluKatTests.cs` (12 test). 597 test geçer.

### 9.1 Akış (hedef davranış)

1. Kullanıcı **DXF Kat Planı Yükle** ile dosyayı seçer (ayrı buton yok — otomatik tespit).
2. Parser tam ham segment/metin/arc setini çıkarır (mevcut `ExtractRaw*` hattı, tek geçiş).
3. `KatKumelemeServisi` segmentleri mekânsal olarak kümeler; **≥ 2 plan kümesi** bulunursa
   "N kat planı tespit edildi — katlara dağıtılsın mı?" diyaloğu açılır. Tek küme → mevcut
   tek-kat akışı aynen devam eder (geriye dönük davranış değişmez).
4. Diyalogda her küme bir satır: **tahmini kat adı** (etiketten), **sıra**, **kat yüksekliği**,
   **dahil/hariç** işareti (antet/lejant/görünüş kümeleri hariç önerilir). Kullanıcı düzenler,
   onaylar.
5. Her dahil küme kendi yerel çerçevesine normalize edilir (bbox-min), mevcut oda tespiti +
   açıklık tespiti + sadeleştirme hattından geçer ve `BinaKat` olarak listeye eklenir —
   **M50 konvansiyonuyla: en üst kat listede en üstte, taban en altta** (§7 / "▲ Üst" etiketi).
6. Kaba hizalama otomatik (bbox merkez eşleme); ince ayar mevcut `OriginOffset` +
   hayalet referans kat akışıyla yapılır.

### 9.2 Teknik tasarım (gerçekleşen)

- **Kümeleme (`KatKumelemeServisi`):** 1 m hücreli doluluk ızgarası → `KumeBoslukEsigiM`
  (varsayılan 5 m) kadar dilate → 8-komşuluk bağlı bileşen (BFS). ≤1 bileşen bulunursa
  tek-küme fallback döner (çağıran normal akışa düşer). 1M segmentte O(n) — performans
  riski yok.
- **Plan-değil filtresi (`PlanFiltrele`):** küme bbox alanı `MinPlanAlaniM2` (varsayılan
  20 m²) altındaysa "plan değil" (antet, lejant, görünüş) sayılır; dağıtım diyaloğunda
  listelenir ama **dahil** kutusu varsayılan işaretsiz gelir (kullanıcı isterse işaretler).
- **Ad/sıra tahmini (`KatEtiketServisi.TahminEt`):** öncelik sırasıyla tip-kat aralığı
  (`N-M. KATLAR`) → asma kat → çatı → numaralı bodrum → düz bodrum → zemin → `N. KAT`.
  Sıra: bodrum negatif, zemin 0, asma 0.5, normal kat pozitif tam sayı, çatı 9999. Eşleşme
  yoksa `EtiketBulundu=false` + küme X-konumu geçici sıra değeri — kullanıcı diyalogda düzeltir.
- **Ölçek tek geçiş:** `CokluKatTespitEt`, `DxfKatPlaniParser.Parse(path, normalizeOrigin:false)`'ı
  TÜM dosya için bir kez çağırır (kanıtlanmış alternatif-ölçek/zayıf-tespit mantığı aynen
  kullanılır); dönen `HamSegmentler/HamMetinler/DxfArclar` dünya koordinatında kümelenir.
  **Bilinen ödün:** dosya tek-planlıysa (`kumeler.Count<=1`) bu ilk `Parse` çağrısı boşa gider,
  çağıran normal `Yukle()` ile dosyayı ikinci kez açar — büyük tek-plan DXF'lerde küçük bir
  ekstra gecikme (arka planda `Task.Run`, UI bloklanmaz). v2'de tek geçişe indirilebilir.
- **Kat üretimi (`CokluKatUret`):** her onaylı küme kendi `BinaKat`'ına dönüşür — mevcut,
  test edilmiş yapı taşları yeniden kullanılır: `DxfKatPlaniParser.OdalariBosluklardanYenidenTara`
  (flood-fill oda tespiti) → `AciklikTespitServisi.Bul` + `AciklikYardimci` (açıklık) →
  `DxfKatPlaniParser.NormalizeOrigin` (kümenin kendi bbox-min'ine, tek-kat akışıyla AYNI
  yöntem) → `DxfSegmentYardimci.Sadelestir` (görüntü segmentleri). Kat üretimi sırasında
  DXF'in polyline/line/text-etiket fallback zincirleri (yalnız tek-kat `Parse` yolunda)
  ÇALIŞMAZ — v1'de per-küme tespit yalnız flood-fill kullanır; bilinçli kapsam daraltması
  (bkz. §9.4).
- **Id kararlılığı:** yeni katlar yeni Id alır (ilk yükleme, `DxfYukle_OnClick`). Var olan
  bir kata küme atama (v2, "yeniden dağıt") `OdaEslestirmeServisi` merkez-örtüşme devrini
  kullanabilir (§3.5) — henüz uygulanmadı.

### 9.3 İş Programı

| Adım | İş | Bitti Sayılır | Durum |
|------|----|---------------|-------|
| 9.1 | `KatKumelemeServisi`: grid + union-find kümeleme, eşik parametreleri, plan-değil filtresi | Sentetik segment setlerinde (2-4 yan yana plan + antet) doğru küme sayısı; testler | ✅ Tamamlandı |
| 9.2 | `KatEtiketServisi`: ad regex'leri + sıra türetimi (bodrum→taban, çatı→üst) | Etiketli/etiketsiz senaryolarda doğru ad ve M50 liste sırası; testler | ✅ Tamamlandı |
| 9.3 | `DxfKatYukleyici.CokluKatTespitEt` (tek geçiş ölçek + kümeleme + tahmin) + `CokluKatUret` (küme→BinaKat, bbox-min normalize) | Sentetik iki-planlı DXF'te doğru oda/alan/segment üretimi (karşılaştırma testi) | ✅ Tamamlandı |
| 9.4 | UI dağıtım diyaloğu (`CokluKatDagitimWindow`): küme listesi (ad/sıra/yükseklik/dahil-hariç), onay → `DxfYukle_OnClick`'te katların sıraya göre eklenmesi, IsDirty | Örnek çoklu-plan DXF'i uçtan uca katlara dağıtılır | ✅ Tamamlandı |
| 9.5 | Kaba hizalama: bbox-min normalize (bbox-merkez yerine — tek-kat akışıyla tutarlı, paylaşılan grid orijinli gerçek planlarda daha isabetli); belgeler + §7 güncellemesi | Katlar makul hizada açılır; belgeler tutarlı | ✅ Tamamlandı |

### 9.4 Riskler / açık konular (kapsam dışı bırakılanlar — v2)
- **Bitişik planlar** (küçük boşluk): eşik parametrik (`KumeBoslukEsigiM`); yanlış birleşirse
  kullanıcı dosyayı ayırır — diyalogda "kümeyi böl/birleştir" arayüzü yok.
- **Tip kat** ("3-8. KATLAR TİP"): tek kat olarak gelir (adında "(Tip)" işaretiyle); aynı
  planı N kata çoğaltma (kopyalama + Id üretimi) yapılmıyor.
- **Per-küme oda tespiti yalnız flood-fill:** tek-kat `Parse`'ın polyline/line/text-etiket
  fallback zincirleri (duvarlar kapalı poligon değilse) küme bazında ÇALIŞMAZ; flood-fill 0
  oda bulursa o kat boş odayla gelir, kullanıcı M50'de elle çizer.
- **Tek-plan dosyada çift `Parse`:** performans notu — bkz. §9.2 "Ölçek tek geçiş".
- **Hizalama:** bbox-min normalize simetrik olmayan / farklı köşe referanslı planlarda
  kayabilir; kesin hizalama kullanıcıda (mevcut hayalet referans kat + `OriginOffset` akışı,
  §2.8/§7 — yeni kod eklenmedi, olduğu gibi kullanılıyor).
- **Etiket çeşitliliği:** regex seti gerçek dosyalarla genişletilecek; tahmin her zaman
  diyalogda düzeltilebilir olduğundan yanlış tahmin veri bozmaz.

## 5 Kasım 2026 — sıralı modül denetimi

Gelecek şemalar reddediliyor; sabit .tmp yerine benzersiz geçici dosya ve .bak yedeği kullanılıyor (A14, A16).

Ayrıntılı hata listesi ve doğrulama: depo kökündeki `modul-denetimi-2026-11-05.md`.

## 10. DWG/DXF otomatik mimari içe aktarma — 2026-11-05

**Durum: otomatik akış eklendi; yalnız küçük düzeltme gerektiren genel mimari rekonstrüksiyon hedefi henüz tamamlanmadı.**

- M50 sol panelinde `Mimari Proje Yükle…`: DWG/DXF seçimi, kat ayırma, oda/etiket/açıklık çıkarma, kalıcı içe aktarma raporu. Mevcut bina listesine yeni katlar eklenir.
- `MimariCadDosyasi`: ODA File Converter veya kurulu AutoCAD Core Console ile izole çalışma kopyası; kaynak DWG değiştirilmez. Geçici çıktı okuma bitene kadar yaşar, sonunda temizlenir. Motor için `EYE4PRO_CAD_CONVERTER` kullanılabilir. CAD motoru yoksa açık hata verir.
- Ham pafta önce bölünür; bütün belge tek oda taramasına verilmez. Birimsiz çizimde yeterli kapı yayı kanıtı varsa ölçek önerilir ve kontrol notu kaydedilir.
- Temas eden pafta çerçeveleri ayrılır. Ölçekli ana plan başlıkları antet tekrarlarına tercih edilir; kesit, görünüş, vaziyet ve tavan paftaları elenir.
- Oda adları semantik olarak sıralanır; malzeme notları, kapı kodları ve ölçüler mahal adı olmaz. İç içe blok metinleri ve blok attribute değerleri okunur.
- Açık kat yüksekliği yazıları ve doğrulanabilir ardışık kat kot farkları kullanılır. `h=` oda net yüksekliğidir. Çelişkili/eksik yükseklikte 3 m **geçici** değer raporlanır; kesin ölçü sayılmaz.
- Yakındaki kapı/pencere ölçüleri geometrik genişlikle doğrulanır. Çift kanat ve iki duvar yüzündeki aynı açıklık eşleştirmesi desteklenir; belirsiz yerleşim uydurulmaz.
- 3D duvarlar kapı/pencere dikdörtgenlerini keser; denizlik ve açıklık yüksekliği uygulanır. `TabanKotuM` düzenlenebilir. Açık sıfır denizlik ile eski 0=varsayılan davranışı ayrılır.
- Şema 3: mutlak kat kotu, açık sıfır eşik ve rapor notları. Eski dosyalar göç eder; eski uygulamanın yeni alanları sessiz kaybetmemesi için yeni sürüm damgası kullanılır.

### Doğrulama ve mevcut sınırlar

Kullanıcının Beylerbeyi mimari DWG dosyası kurulu AutoCAD 2027 ile uçtan uca açıldı. Son otomatik analiz:

- Zemin kat ve 1. kat: 32 + 29 **oda adayı**, 34 + 25 açıklık; bunlar doğrulanmış mahal adetleri değildir.
- Çatı altı/teras: 31 geometrik alan adayı; kapalı mahal kanıtı bulunmadığı için oda blokları gizlendi, kaynak çizim korundu.
- Zemin/1. kat/çatı için sırasıyla 4/5/2 açıklık kaydına yazılı ölçü eşleşti. Kalanlar varsayılan ölçü/kontrol notu taşır.
- Zemin ve 1. katın kot yazıları kademeli döşeme/merdiven kotlarıyla karışıyor; güvenilir kat yüksekliği çözülemedi. Kesit geometrisinden katlar arası ilişki çıkarımı, aks tabanlı hizalama, eksik açıklıkların blok/duvar semantiğiyle çıkarımı ve oda sınırlarının iyileştirilmesi sonraki geliştirme gereksinimleridir.
- Tam çatı kabuğu/BIM rekonstrüksiyonu yapılmıyor. Çatı taraması otomatik olarak oda hacmi sayılmıyor.

Derleme: `dotnet build src/Kst.Acoustics.App --no-restore -p:NuGetAudit=false -p:UsedAvaloniaProducts=` — 0 hata/uyarı.

Regresyon çalıştırıcıları (`dotnet run --project tests/<ad>.Regression -p:NuGetAudit=false -p:UsedAvaloniaProducts=`):
`BinaImport` 9, `Bina3D` 9, `BinaKat` 11, `BinaKalite` 6, `BinaMetin` 56, `BinaExisting` 42; toplam 133 kontrol geçti.

Yerel inceleme çıktıları: `scratch/bina-import/automatic.txt`, `scratch/bina-import/result.e4bina.json`, `scratch/bina-import/dwg-smoke.txt`. Kaynak DWG ve dönüştürülmüş çizim test verisidir; dağıtım paketine/depo kalıcı örneklerine dahil edilmemelidir.

## 11. Katman seçimi → Üret akışı — 2026-11-05

Kullanıcının talebiyle dosya seçimi artık hemen oda/kat üretmez. Ana `Mimari Proje Yükle…` ve seçili kata `DWG/DXF Planı Yükle…` girişleri önce katman önizlemesini açar.

1. DWG gerekiyorsa geçici çalışma kopyasından DXF'e çevrilir; kaynak dosya değiştirilmez.
2. `KatmanliOku` katmanları, çizgileri, yazıları ve yayları belleğe alır. CAD'deki kapalı/donmuş katmanlar başlangıçta kapalıdır.
3. Kullanıcı katman araması, kutular, tümünü aç/kapat veya dosyadaki duruma dönüş ile çizimi sadeleştirir. Yakınlaştırma, kaydırma ve ekrana sığdırma vardır. Oda adları/ölçüler için yazı katmanları gerektiği ekranda belirtilir.
4. **Üret** yalnız seçilmiş verinin anlık kopyasını işler. Önizleme güncellenirken, bütün katmanlar kapalıyken veya kullanılabilir tespit çizgisi yokken kapalıdır. **Vazgeç** mevcut modeli değiştirmez.
5. Kaynak `0` katmanlı blok nesneleri insert katmanını devralır. Ana blok kapalıysa açık alt katmanlar da üretime sızmaz; görünür alt katmanları ayrı kapatmak mümkündür.
6. `KaynakKatmanlari` ve yerel `KayitliTespitSegmentleri` `.e4bina` içinde saklanır. Kayıttan sonra **Tara**, bütün DWG/DXF'i filtresiz yeniden okuyup kapalı katmanları geri getirmez.

Dosyalar: `MimariKatmanliCizim`, `DxfKatPlaniParser.Katmanlar`, `MimariKatmanSecimWindow`, `MimariKatmanOnizlemeCanvas`. Önizleme sade CAD çizgi/metin gösterimidir; tam AutoCAD pafta çizicisi değildir.

Doğrulama: `BinaKatman.Regression` 22/22, `BinaImport.Regression` 9/9, `BinaExisting.Regression` 44/44; toplam 75 kontrol geçti. Uygulama derlemesi 0 hata/0 uyarı. Örnek Beylerbeyi dosyası önizlemede 52 katman olarak açıldı. Küçük ekranda pencere çalışma alanına sığdırılıyor. Katman seçimi §10'da belgelenen mimari anlamlandırma sınırlarını tek başına ortadan kaldırmaz.

## 12. Katman ve yeniden tarama doğruluğu — 2026-11-05

- Tefriş/yazı gibi tespit dışı katmanların yayları önizlemede kalır; kapı tespitine ve oda sınırlarının sanal kapatılmasına aktarılmaz. Böylece görünür dekoratif yaylar kapı kanıtı sayılmaz.
- **Tara**, aynı geometride tekrar bulunan otomatik açıklığın kimliğini, tipini, yüksekliğini, denizliğini ve ölçü kaynağını korur. İki uç için 2 cm tolerans ve iki yönde tekil eşleşme gerekir; belirsiz eşleşmeye bilgi devredilmez. Yeni uçlar ve genişlik güncel geometriden kalır. Silinmiş otomatik kayıtlar geri eklenmez.
- Komşu oda duvarındaki yansıma oluşturulduktan sonra da bu eşleştirme uygulanır. Her iki yüzün ayrı kimliği ve ölçüleri bellek içi taramada ve kayıt/aç sonrasında korunur.
- Seçili kata dosyayı **yeniden yükleme**, eşleştirmeden sonra yeni çizimin ölçü etiketlerini uygular. Kaynaktaki güncel ölçü önceki otomatik açıklığın düzenlenmiş ölçüsünü değiştirebilir; bu işlem yalnız **Tara** ile aynı değildir.
- Noktasız küçük `ı` açıkça normalleştirilir: `sığınak`, `danışma`, `çalışma odası`, `çatı katı` ve `kapı` tanınır; `sıva` mahal adı sayılmaz. Katman araması `siva/sıva`, `olcu/ölçü` farklarını tolere eder; CAD katman kimlikleri değiştirilmez.
- Örnek projede görülen `MDFLAM ALTI DOLAP`, `AKRİLİK KAP.` ve gömme dolap notları mahal adı olmaz. `MDF Deposu`, `Dolap Odası` ve `Seramik Atölyesi` gibi kullanım amacı içeren gerçek mahal adları korunur.

Son doğrulama: `BinaKatman` 25, `BinaMetin` 67, `BinaAciklikYenile` 19, `BinaExisting` 47, `BinaImport` 9, `BinaKat` 11, `BinaKalite` 6, `Bina3D` 9; **193 kontrol geçti**. Uygulama derlemesi 0 hata/0 uyarı. Kayıtlar: `scratch/bina-import/final-*.txt`.

Örnek dosyada 52 katman açıkken tespit girdisindeki yay sayısı 2214'ten 133'e indi. Bu, dekoratif yayların elendiğini gösterir; kalan kapı/pencerelerin tamamının doğrulandığı anlamına gelmez. Oda sınırı ve güvenilir kat yüksekliği için §10'daki açık konular sürer.

12 mimari katmanla üretilen yerel inceleme modeli: `scratch/bina-layer-audit/beylerbeyi-katmanli-inceleme.e4bina.json`. Üç katın katman seçimi, tespit çizgileri, oda/açıklık adetleri ve açıklık kimlikleri kaydet/aç ile doğrulandı. Zemin 21, 1. kat 13, çatı 2 alan adayıdır; bunlar doğrulanmış mahal adetleri değildir. Çatı blokları gizlidir. Tam karşılaştırma `scratch/bina-layer-audit/report.txt` dosyasındadır; bu yerel kullanıcı verisi dağıtıma dahil edilmez.

## 13. Kapı sınırları ve kesitten kat yüksekliği — 2026-11-05

### Çift kanat kapı ve mahal sınırları

Örnek projede açık kapı kanatları da tespit çizgilerine dahildi. Tek yayın ucunu en yakın çizgiye göre seçmek, kapalı geçiş doğrultusu yerine açık kanadı kapı sayabiliyordu. `AciklikTespitServisi` artık karşılıklı menteşe/yarıçapları ve ortak uçları uyuşan iki yayı tekil eşleştirir; bu durumda kapalı uçları kullanır. Kopya/belirsiz yaylar eşleşme oluşturmaz. Eşit olmayan kanat, hafif eksen sapması ve döndürülmüş çift kapı desteklenir. Fiziksel kapı kanıtı olmayan açıklığa duvar eklenmez.

13 mimari katmanla örnek sonuçları:

- 1. kat: 154,5 m² birleşik sınır, yaklaşık 36,5 m² hol + 117,7 m² taziye oturma alanına ayrıldı; oda adayı 13 → 14.
- Zemin: 134,6 m² birleşik sınır, yaklaşık 115,5 m² taziye oturma alanı + 19,0 m² hole ayrıldı; oda adayı 21 → 22.
- Giriş/merdiven/kafeterya gibi açık bağlantılı kullanım alanları rastgele bölünmez. Bir bağlı hacimdeki kaynak adları `BinaOda.KaynakMahalAdlari` içinde kalıcıdır; seçili oda panelinde görünür.

### Kesit kanıtı ve kotlar

`MimariKatYukseklikServisi.Cozumle`, plan kotlarını kesit/görünüşteki tekrarlı kotlarla eşleştirir. Metin konumlarının Y−kot referansı en fazla 12 cm aralıkta kalmalıdır; üst üste CAD kopyaları bağımsız tekrar sayılmaz. Açık plan kotu + düşey koordinat uyumu gerekir. Kesit yoksa veya ölçek/kat/blok ilişkisi belirsizse değer üretilmez. Başka kesitte doğrulanan ara kat, seyrek etiketli kesit üzerinden atlanamaz. İsimli blokların kesit eşleşmesi kurulmadan yükleyicinin kot-farkı yolu da katlar arasında ölçü taşımaz.

Örnekte **zemin ana tabanı 0,00 m, 1. kat ana tabanı 4,00 m, çatı tabanı 8,00 m; iki kat aralığı 4,00 m**. Bunlar net oda yüksekliği değil, ana kat referanslarıdır. C-C kesitindeki +0/+4/+8 etiketlerinin düşey farkı yaklaşık 4,000/3,995 m; B-B ve A-A uygun seviyelerde ek kanıt sağlar. Kanıt metinleri ve koordinatları içe aktarma raporunda saklanır.

Önemli katman ayrıntısı: B-B/C-C kotları **YAZI TEF** katmanındadır. Önceki 12 katmanlı maskeye bu katman eklenmelidir. Katman önizlemesi kot/yükseklik yazısı sayılarını tooltip ile gösterir ve ölçü yazısı taşıyan kapalı katmanları bildirir. Gizli katmanlar üretime gizlice dahil edilmez. Alt kot kanıtı kapalıyken görünür +1 m yerel kot bütün katın tabanı yapılmaz.

### Yerel kot ve model uyumluluğu

Şema **4**: `BinaOda.TabanKotuOverrideM` mutlak oda taban kotudur; null ise kat tabanı geçerlidir. 3D döşeme/duvar/tavan ve açıklık çizgileri bu kotu kullanır. Oda eşleştirme, geri al/ileri al ve kaydet/aç alanı korur. Seçili oda panelinde taban kotu ve yükseklik düzenlenebilir; boş değer kat değerine döner, geçersiz giriş önceki değeri korur.

`YerelKotlariOku` oda içindeki çelişkisiz kotları aday olarak raporlar. Bir `+3.17` yazısı tek başına döşeme kanıtı değildir. Ana tabandan farklı değer, yalnız açık TABAN/DÖŞEME KOTU etiketi **ve** bağımsız net yükseklik bulunduğunda hacme otomatik uygulanır. Örneğin +1/+4,5 gibi kademeler ve +3,17 merdiven olasılığı, üst/net ölçü kesinleşmeden bütün hacme yayılmaz. Çatı tabanı çözüldü; çatı kabuğu/net yüksekliği üretilmedi ve çatı oda blokları gizli kalır.

Yeni yerel çıktı: `scratch/bina-layer-audit/beylerbeyi-kot-ve-oda-duzeltmesi.e4bina.json`. Görsel inceleme: `scratch/bina-evidence/after-1.png`, `after-2.png`; kaynakla karşılaştırma: `before-1.png`, `before-2.png`. Kaynak DWG/DXF değişmedi.

Doğrulama: katman 33, metin 67, açıklık yenileme 19, mevcut bina/VM 47, içe aktarma 9, kat 11, kalite 6, 3D 9, oda sınırı 11, yükseklik 25; **237 regresyon kontrolü**. Ayrıca **10 uçtan uca senaryo**, gerçek Beylerbeyi kaynağı dahil, kayıt/aç ve 3D tutarlılığını doğrular. Testler `tests/Bina*.Regression`; son kayıtlar `scratch/bina-import/oda-kot-*.txt`. Uygulama derlemesi 0 hata/0 uyarı. İzole güncel çalıştırılabilir: `scratch/bina-final-build/bin/Kst.Acoustics.App/debug/Kst.Acoustics.App.exe`.

## 14. DWG okurken kapanma düzeltmesi — 2026-11-24

`berecik.dwg` dönüşümü tamamlandıktan sonra `sta4cad App2` APPID kaydının kendisine bağlı XData'sı, netDxf `Insert.Explode → XData.Clone → ApplicationRegistry.Clone` zincirinde sonsuz özyinelemeye neden oluyordu. Windows hata kodu `0xc00000fd`; bu yığın taşması normal `catch` ile yakalanamaz.

`DxfKatPlaniParser` içindeki dört dosya okuma girişi ortak `GeometriBelgesiniOku` yöntemini kullanır. Bina geometrisi hesabında kullanılmayan APPID düzeyi XData yalnız bellekte temizlenir; nesne XData'sı, çizgi/metin, katmanlar ve kaynak CAD dosyası korunur.

Doğrulama: `BinaKatman.Regression` **49/49** geçti; yeni 16 kontrol kendine referans ve iki APPID arasındaki döngüleri, blok koordinatlarını, oda alanını, dört okuma yolunu ve kaynak dosyanın değişmediğini kapsar. Gerçek DWG dönüşüm/okuma testi 17 katman, 99.343 çizgi parçası ve 111 metinle tamamlandı. Varsayılan katman seçiminde otomatik kat ayırma güvenilir plan bulamadı (0 kat); bu sonuç kapanma düzeltmesinden ayrı bir anlamlandırma sınırıdır. Ekran üzerinden test, bilgisayar kullanımı aracının uygulama erişimine izin vermemesi nedeniyle yapılamadı. Kayıtlar: `scratch/berecik-repro/`.

## 15. Rapordan kaynak çizimi inceleme — 2026-11-24

İçe aktarma raporundaki **Çizimi incele** eskiden yalnız raporu kapatıyordu. Kat üretilemeyince geride boş bina ekranı kalıyordu. Artık bu düğme `MimariCizimIncelemeWindow` içinde seçili katmanların çizgi ve yazılarını gösterir; yakınlaştırma, kaydırma, ekrana sığdırma ve rapora dönüş desteklenir. Raporu kapatmak için ayrı **Kapat** düğmesi vardır.

Son içe aktarmanın çizimi ve raporu oturum belleğinde saklanır. Sıfır kat üretilse veya geçici DXF silinse bile **İçe Aktarma Raporu** yeniden açıldığında aynı kaynak çizim incelenebilir. Yeni bina veya başka bina dosyası açıldığında bu önbellek temizlenir. Kaydedilmiş binalarda ham veri yoksa seçili katın kayıtlı DXF çizgileri kullanılır. İncelenecek veri yoksa düğme devre dışıdır ve nedenini açıklayan metin görünür.

`BinaDrawingReview.Regression`: **24/24 kontrol** geçti. Avalonia Headless + Skia ile düğme olayları, gerçek önizleme penceresi, tekrar açma/kapama, kaynak dosyasız/sıfır odalı görünüm ve kaydedilmiş kat çizgileri doğrulandı. Gerçek `berecik` çizimi 17 katman, 99.343 çizgi parçası ve 111 yazıyla render edildi; görsel `outputs/drawing-review-tests/berecik.png`. Bu değişiklik otomatik kat ayırma kurallarını değiştirmez.

## 16. Windows katman önizlemesi donması — 2026-11-24

`berecik.dwg` içindeki 99.343 ayrık çizginin tek `StreamGeometry` içinde çizilmesi Windows'ta yerel Skia çizimini kilitliyordu. Gerçek Windows regresyonunda `READY` sonrasında arayüz durdu; yığın örneğinde render iş parçacığı `SKCanvas.DrawPath`, UI iş parçacığı `MediaContext.SyncWaitCompositorBatch` içinde bekliyordu. Headless bitmap testi bu yolu kapsamadığından önceki kontrolde görülmedi.

`MimariKatmanOnizlemeCanvas` şimdi çizgileri en fazla 256 parçalık geometri gruplarında tutar ve yalnız görünümle kesişen grupları çizer. Çizgi/metin verisi eksiltilmez; katman seçimi ve rapor önizlemesi aynı kontrolü kullanır.

Doğrulama: `BinaDrawingReview.Regression` **24/24**. Ek `--native <DXF>` modu üretim teması ve gerçek Windows compositor ile katman penceresini açar, 16 zoom olayı, üç tümünü kapat/aç çevrimi, yeniden boyutlandırma ve ekrana sığdırmayı çalıştırır; dispatcher nabzını ölçer. Düzeltme sonrasında test tamamlandı: 50 nabız, en büyük aralık **469 ms**. Donma öncesi yığın ve sonraki sonuçlar `outputs/native-preview-before.stack.txt`, `outputs/native-preview-after.log`; görüntü `outputs/drawing-review-tests/berecik.png`.

## 17. Akıllı içe aktarma Faz 1: çizim özeti — 2026-12-16

Plan: `m50-akilli-ice-aktarma-plani.md` (B yolu: yerel ODA dönüşümü + yerel özet + Claude API). Bu adım API çağrısı yapmaz; yalnız yapay zekâ yorumuna gidecek özeti üretir. Mevcut içe aktarma hattı ve `.e4bina` şeması değişmedi.

- **Kod:**
  - `Core/Bina/Models/CizimOzeti.cs` (model).
  - `Core/Bina/Services/CizimOzetiServisi.cs` ve `.Toplama.cs` (üretici).
  - `DxfKatPlaniParser.GeometriBelgesiniOku` ve `TemizleMetin` artık `internal`; davranışları aynı.
- **Komut:**
  ```
  dotnet run --project src/Kst.Acoustics.ImportPreview -- --cizim-ozeti <dwg|dxf> [--cikti ozet.json] [--girintili]
  ```
- **Özet içeriği:** Koordinatlar ham çizim birimindedir; `M` ile biten değerler önerilen ölçekle metreye çevrilir. Aday satırları JSON'da dizi olarak yazılır ve kimlik taşır: P oda, E etiket, A açıklık, Y yay, C çerçeve, F küme.
  - **Birim kanıtı:** beş aday ölçek (mm, cm, m, inç, ft) için ayrı ayrı sayılır:
    - yazılı alan ↔ alanı içeren kapalı poligon,
    - kapı etiketi genişliği ↔ yakındaki kapı yayı,
    - tefriş dışı 90° yay yarıçapı,
    - medyan yazı yüksekliği (8–80 cm).

    Paralel duvar çizgisi çiftleri yalnız bilgi olarak yazılır; ×10 ölçek hatasını ayırt etmediği için puana girmez.
  - **Çerçeveler:** ≥150 m² dikdörtgen kapalı poligonlar. Her biri için başlık, kot, mahal, ad, doğrama ve açıklık sayıları ile mahal örnekleri verilir. Boş çerçeveler ve aynı içeriği taşıyan dış çerçeve çizgileri elenir.
  - **Kümeler:** `KatKumelemeServisi` ile bulunur; çerçeve kenarları kümelemeden çıkarılır.
  - **Katman özeti:** nesne tipleri, metin örnekleri, en sık bloklar, 90° yay sayısı, paralel çizgi aralığı.
  - **Blok özeti:** boyut, yay ve çizgi sayısı, attribute örnekleri.
  - **Oda katmanları:** aday satırları yalnız etiket taşıyan katmanlar için listelenir; diğer katmanlar sayı ve alan dağılımıyla özetlenir.
  - **Etiket grupları:** attribute'lu bloklar (mahal, doğrama, kot) ve sınıflı metinler. Explode edilen attribute metni ikinci kez sayılmaz; `%%P` ± olarak okunur.
  - **Açıklık adayları:** kapı yayı, ad veya ince blok ölçütüyle seçilir. Aday blokların içindeki yaylar serbest yay listesine girmez.
  - **Sınırlar:** her liste sınırlıdır ve kesilen kısım `Kesintiler`'e yazılır.
- **Ölçümler** (Yeşilova'da ODA 27.11 ile dönüşüm 3,5–4 sn; token sayısı kaba tahmindir, karakter/3,2):

  | Dosya | Özet süresi | Boyut | Birim (bildirilen → önerilen) |
  |---|---|---|---|
  | Yeşilova | 5–7 sn | 135 KB, ≈43 bin token | mm → cm |
  | Beylerbeyi mimari | 3,8 sn | 127 KB, ≈41 bin token | birimsiz → cm |
  | berecik | 1 sn | 13 KB, ≈4 bin token | mm → cm |

  - **Yeşilova birim kanıtı:** 106 alan, 135 etiketli kapı, 218 yay.
  - **berecik:** 13/13 kapı etiketi gerçek yaylarla eşleşti. İlk sürümde 330 sandalye yayı yüzünden ft seçiliyordu; tefriş dışlama ve yazı yüksekliği bunu düzeltti.
- **Yeşilova bulgusu:** kat planı paftalarında "… KAT PLANI" başlık metni yok. Kat kimliği çerçeve kotlarından anlaşılıyor:
  - bodrum: 848.00 / −5.00,
  - zemin: 853.50 / +0.50,
  - 1. kat: +6.00,
  - havuz bloğu zemini: 862.00 / +0.50.

  Beylerbeyi'nde ölçekli plan başlıkları kümelere doğru düşüyor.
- **Doğrulama:** yeni `tests/BinaOzet.Regression` **20/20** geçti. Testte sentetik pafta kullanılır: INSUNITS=mm bildirilir, çizim cm'dir; içinde bitişik pafta çerçeveleri, mahal attribute'ları, kapı bloğu, tefriş yayları ve `%%P` kotu vardır. Kontroller:
  - birim seçimi,
  - oda–etiket bağı,
  - attribute tekrarı olmaması,
  - çerçeve/küme ayrımı,
  - dizi JSON,
  - tekrarlanabilirlik,
  - kesinti notu,
  - kaynak dosyanın değişmemesi.

  Mevcut 12 Bina regresyon projesi de geçti. Çözüm derlemesi 0 hata; tek uyarı önceden var olan xUnit1013.
- **Sınırlar:**
  - Token sayısı kaba tahmindir; gerçek sayı Faz 2'de API token sayacıyla ölçülecek.
  - Çerçeve ve küme sayıları kat kararı değildir, yalnız kanıttır. Kararı YORUM çağrısı verecek.

## 18. Akıllı içe aktarma Faz 0: dış program yönetimi — 2026-12-16

Plan: `m50-akilli-ice-aktarma-plani.md` §5 ve §11. Kurulum dosyaları programa gömülmez; resmi siteden indirilir. `.e4bina` ve içe aktarma akışı değişmedi.

**Kod**

*Core, `Common/DisProgramlar/`:*
- `DisProgramKatalogu`:
  - ODA File Converter: gerekli, MSI, resmi https bağlantısı, yayıncı OPEN DESIGN ALLIANCE.
  - AutoCAD Core Console: isteğe bağlı, yalnız algılanır.
- `DisProgramAlgilayici` şu sırayla arar:
  1. elle seçilen yol,
  2. `EYE4PRO_CAD_CONVERTER` (yalnız exe adı tutarsa),
  3. PATH,
  4. Program Files (klasör adındaki sürüme göre en yeni; metin sırası değil),
  5. Metraj `~/.kst-metraj/config.json`,
  6. macOS uygulama yolu.

  `AlgilamaOrtami`, sahte klasörlerle test edilebilmeyi sağlar.
- `DisProgramAyarlari`: `%LOCALAPPDATA%\EYE4PRO\dis-programlar.json` (elle seçilen yollar, ilk çalıştırma bayrağı). Bozuk dosya boş ayar döner; yazma `GuvenliDosyaYazmaServisi` ile yapılır.
- `KurulumDosyasiDogrulayici`: MSI biçim imzası, SHA-256, WinVerifyTrust (iptal kontrolü kapalı, yalnız önbellek) ve yayıncı CN eşleşmesi.
- `DisProgramKurulumServisi`:
  - İndirmede: https ve izinli alan adı kontrolü (yönlendirme sonrası dahil), 500 MB üst sınırı, ilerleme bildirimi, geçici dosya.
  - Kurulumda: imza doğrulanır, `msiexec /i <msi> /norestart` tam arayüzle çalışır, ardından yeniden tarama yapılır ve indirilen dosya silinir.
  - Çıkış kodları: 0, 3010, 1602 ve 1223 ayrı mesaj verir.
  - Kurulum 0 ile bitse bile program bulunamazsa sonuç başarılı sayılmaz.

*Core, Bina:*
- `MimariCadDosyasi.MotorBul` artık algılayıcıyı kullanıyor. Dönüştürücü yoksa `CadDonusturucuYokException` atılıyor.

*App:*
- `Views/GerekliProgramlarWindow`: hem yönetim penceresi hem ilk çalıştırma sihirbazı.
- `EngineeringHomeWindow`: üst köşede "Gerekli Programlar" düğmesi ve ilk açılış kontrolü.
- `BinaGeometriWindow`: dönüştürücü yoksa pencereyi açar.

*Metraj:*
- `ConfigStore.EtkinOdaYolu`: Metraj ayarı, sonra ortak ayar, sonra Program Files. Proje referansı eklenmedi; ortak ayarı yalnız JSON olarak okur.

**Doğrulama**
- Yeni `tests/DisProgram.Regression` **42/42** geçti. Ağa çıkmaz ve program kurmaz; HTTP ve msiexec sahte nesnelerle taklit edilir. Kapsanan konular:
  - katalog,
  - izinli adres (http, benzer ad ve sonek hileleri reddedilir),
  - algılama önceliği ve sürüm sıralaması,
  - ayar dosyası (gidiş-dönüş ve bozuk dosya),
  - MSI olmayan dosyanın ve imzasız MSI'nin reddi,
  - gerçek ODA 27.11 MSI'sinin imzası ve yayıncısı,
  - yanlış yayıncının reddi,
  - yönlendirme ve boyut sınırları,
  - 404 mesajı,
  - imzasız indirmenin hiç çalıştırılmaması,
  - indirilen dosyanın silinmesi; kullanıcı dosyasının korunması,
  - 1602 iptal mesajı,
  - "kuruldu ama bulunamadı" durumu.
- Yeşilova DWG'si yeni arama koduyla dönüştürüldü: Program Files\ODA\ODAFileConverter 27.11.0, 3,8 sn.
- 13 Bina regresyonunun hepsi ve Metraj testleri (38/38) geçti. Çözüm derlemesi 0 hata; tek uyarı önceden var olan xUnit1013.
- Pencere gerçek uygulamada ekran görüntüsüyle denenmedi.

## 19. Akıllı içe aktarma Faz 2: YORUM fizibilitesi — 2026-12-16

Plan: `m50-akilli-ice-aktarma-plani.md` §4.2 ve §12. Uygulamanın kendisi henüz API çağırmıyor; çağrı yalnız ImportPreview aracından yapılıyor.

**Kod**
- Core:
  - `Bina/Models/CizimYorumu.cs`: yorum kayıtları.
  - `Bina/Services/CizimYorumuSozlesmesi.cs`: talimat, yapılandırılmış çıktı şeması (sürüm 1) ve kullanıcı mesajı. Yorum JSON'unu okur.
  - `Bina/Services/CizimYorumuDogrulayici.cs`: yorumdaki her katman, blok, attribute ve C/F kimliğini özetle karşılaştırır. Birebir yazım şarttır; `MAHAL#2` gibi sıra eki kabul edilir.
    - Hata sayılanlar: uydurulmuş ad, hiç kat planı seçilmemesi, katmanı olmayan strateji, hem kaynak hem yoksayılan olarak seçilen katman veya blok.
    - Uyarı sayılanlar: yerel kanıtla çelişen birim, aynı yapıda tekrarlanan kat sırası, iki kez listelenen pafta.
- ImportPreview:
  - `CizimYorumuKomutu` (`--yorum`), resmi `Anthropic` C# SDK 13.21.0 ile; paket yalnız bu araca eklendi.
  - Çağrı ayarları: `claude-opus-5-5`, beta uç noktası, `server-side-fallback-2026-07-01` ile `Fallbacks = Default`, structured output (`BetaJsonOutputFormat`), akış (streaming), varsayılan effort `medium` (2026-12-16 kullanıcı kararı; Yeşilova ölçümü `high` ile yapıldı).
  - Durma nedenine göre: `refusal` ve `max_tokens` ayrı raporlanır; ham çıktı rapora yazılır.
  - Kimlik `ANTHROPIC_API_KEY`'den gelir.
- Token tahmini oranı ölçüme göre düzeltildi: karakter/3,2 yerine karakter/1,5 (`--cizim-ozeti` ve `--yorum`).
- Düzeltilen hata: `ApiEnum.ToString()` durma nedenini tırnaklı (`"end_turn"`) döndürdüğü için başarılı çağrı "eksik" sayılmıştı. Tırnaklar atılıyor.

**Ölçüm (tek çağrı, kullanıcı onaylı):**

| Ölçü | Değer |
|---|---|
| Giriş | 96.421 token |
| Çıkış | 13.880 token |
| Süre | 136 sn (ilk metin 99 sn) |
| Tutar | $0,663 |

Sonuç yerel denetimden 0 hata, 1 uyarı ile geçti.
- Birim, spor kompleksi katları (C6/C7/C11), oda/ad/kot kaynakları elle cevapla aynı.
- Claude ikinci yapıyı (kütüphane: C12/C14/C18, düşük güvenle C8) ayrıca buldu.
- Şema eksikleri (plan §12):
  - pafta içinde birden çok yapı,
  - birden çok mahal bloğu,
  - birden çok doğrama etiketi bloğu,
  - kat bazında oda kaynağı.

**Doğrulama**
- Yeni `tests/BinaYorum.Regression` **21/21** geçti. Kontroller:
  - şema kuralları (kapalı nesne, tüm alanlar zorunlu, desteklenmeyen kısıt yok),
  - şema ve kayıt alanlarının eşleşmesi,
  - denetim hata ve uyarıları,
  - JSON okuma (null kot, null doğrama etiketi, eksik alanın reddi).
- Çözüm derlemesi 0 hata.

**Çıktılar** (`outputs/cizim-ozeti/`, git dışı):
- `yesilova_havuz_kutuphane29122025.yorum.json`
- `.yorum-rapor.txt`
- `yesilova.beklenen-yorum.json`

## 20. Akıllı içe aktarma Faz 3: strateji motoru — 2026-12-16

Plan: `m50-akilli-ice-aktarma-plani.md` §13. Uygulama arayüzü henüz motoru çağırmıyor; çalıştırma ImportPreview aracından.

**Kod**
- Core:
  - `Bina/Models/CizimYorumu.cs`, `CizimYorumuSozlesmesi.cs`: şema sürüm 2 (pafta `Bolge`, mahal bloğu listesi, doğrama etiketi listesi). Sürüm 1 JSON okunurken yükseltilir.
  - `CizimYorumuDogrulayici.cs`: bölge denetimi (4 değer, min < max, pafta ile kesişme), her mahal/doğrama bloğu ayrı denetlenir, duvar katmanı verilmeyen poligon stratejisi uyarı.
  - `CizimOzetiServisi.Toplama.cs`: ham toplayıcı türleri `internal` oldu; `BlokOzelligi` artık 90° yayları menteşe merkezi, yarıçap ve açılarıyla tutuyor (`BlokYayi`; aynalı yaylar düzeltilir).
  - Yeni `Bina/Services/CizimYorumuMotoru.cs`: bölgeler, oda, mahal adı, poligonsuz mahalin duvar boşluğundan tamamlanması, açıklık (yaydan kapı genişliği, kenara yapıştırma, komşu yüz yansıması), doğrama etiketi, kat yüksekliği, yapı başına `BinaGeometri`. Kat raporu (`MotorKatRaporu`) sayaçları ve tanı satırlarını taşır.
  - `BuildingAcoustics/Geometry/BinaGeometriMekanAdapteri.cs`: açıklık 0,20 m içinde bölme bulamazsa komşulu bölmelerde 0,45 m'ye kadar ikinci arama. Neden: `OdaTespitServisi` ortak bölmeyi 0,80 m'ye kadar kalın duvarda eksene taşıyor.
- ImportPreview: yeni `--uret <dwg|dxf> --yorum-dosyasi x.json [--cikti-klasoru k] [--tani]`.
  - Yorumu özete göre denetler; hata varsa geometri yazmaz (çıkış 4).
  - Kat tablosu, M08 kuru çalıştırma, yapı başına `.e4bina` ve `.uretim-rapor.txt`.
  - `--tani`: oturmayan blok, eşleşmeyen etiket, odaya düşmeyen mahal ve M08'in atayamadığı açıklık satırları.

**Yeşilova** (Faz 2 yorumu, API çağrısı yok): Kütüphane 29 oda / 16 adlı, Spor Kompleksi 100 oda / 100 adlı; toplam 116 adlı mahal. 155 kapı, 26 pencere; doğrama etiketi 153/313. M08 kuru çalıştırmada 291 açıklığın hepsi atandı (önce 12–14 eşleşmiyordu).

**Doğrulama**
- `tests/BinaYorum.Regression` **40/40**. Yeni sentetik DXF senaryosu (cm, iki kat):
  - kat sırası ve kot farkından kat yüksekliği,
  - mahal bloğundan oda adı, poligonsuz mahalin duvar boşluğundan tamamlanması,
  - tek kanat 0,90 m (kutu 1,10 m) ve çift kanat 1,20 m genişliği,
  - doğrama etiketi eşleşmesi (kod, BOY), komşu yüz yansıması,
  - 60 cm iç duvardaki pencerenin M08'de atanması (eski 0,20 m toleransla düştüğü doğrulandı).
- Diğer regresyonlar: Bina3D, BinaAciklikYenile, BinaDrawingReview, BinaExisting, BinaImport, BinaKalite, BinaKat, BinaKatman, BinaMetin, BinaMimariOrnek, BinaOdaSinir, BinaOzet, BinaYukseklik, DisProgram, SalonEditor geçti; Core testleri 121, Metraj testleri 38 geçti.
- `Kst.Acoustics.Tests`: 362/363. Düşen `M08ReportHardeningRegressionTests.IncompleteFacadeIsDataMissingWithoutNumericMargin` son commit'te (344d17c) de düşüyor; bu işten bağımsız.
- Çözüm derlemesi 0 hata.

**Çıktılar** (`outputs/cizim-ozeti/`, git dışı): `yesilova_havuz_kutuphane29122025.yorum-v2.json`, `uretim/*.e4bina`, `uretim/*.uretim-rapor.txt`.

## 21. YORUM çağrısında ikinci sağlayıcı: ChatGPT — 2026-12-16

Plan §14. Kullanıcı kararı: özetten sonra sağlayıcı sorulur; şimdilik yalnız ImportPreview aracında.

- `ImportPreview/CizimYorumuKomutu.cs` iki sağlayıcılı oldu:
  - `--gonder` ve `--say`, özet hazırlandıktan sonra sağlayıcıları anahtar durumlarıyla listeler ve seçim ister. Boş cevap vazgeçer; hiçbir şey gönderilmez.
  - `--saglayici claude|chatgpt` soruyu atlar. Etkileşimsiz çalıştırmada (girdi yönlendirilmiş) bu bayrak zorunludur; yoksa çıkış 64.
  - `--model` modeli değiştirir.
  - Anahtar süreçte yoksa Windows kullanıcı ortamından okunur (`ANTHROPIC_API_KEY`, `OPENAI_API_KEY`); anahtar tanımlandıktan sonra yeniden başlatma gerekmez.
  - ChatGPT çıktısı ayrı dosyalara yazılır (`.yorum-chatgpt.json`, `.yorum-chatgpt-rapor.txt`); Claude yorumunun üzerine yazmaz.
- ChatGPT çağrısı: resmi `OpenAI` NuGet 2.15.0 (yalnız ImportPreview'a eklendi), Responses API (`ResponsesClient`, paket içinde `[Experimental]`; dosyada `OPENAI001` bastırıldı).
  - Model `gpt-6.2-sol`, effort `medium`, standart hız (`ServiceTier = Default`; kullanıcı kararı 2026-12-16). Katı JSON şeması (`ResponseTextFormat.CreateJsonSchemaFormat`, `jsonSchemaIsStrict: true`), effort eşlemesi (xhigh → `ExtraHigh`), akış, `StoredOutputEnabled = false`.
  - Durum `Completed` dışındaysa (`Incomplete`, `Failed`, ret) ham çıktı rapora yazılır, çıkış 3.
- Ücretsiz denemeler: kuru çalıştırma, kayıtlı yorumun denetimi, etkileşimsiz `--gonder` (64), bilinmeyen sağlayıcı, ChatGPT `--say` uyarısı.
- Yeşilova, tek ücretli çağrı (kullanıcı onaylı):
  - 72.607 giriş + 4.393 çıkış token, 62 sn, **$0,189**.
  - Şema OpenAI katı modunda kabul edildi; yerel denetim 0 hata, 0 uyarı.
  - Motorla: 6 kat (C8 ve spor 2. katı eksik), 124 oda, 124 adlı mahal, doğrama etiketi 160/310, M08'de eşleşmeyen açıklık 0.
  - Claude ile karşılaştırma plan §14'te. Çıktılar `outputs/cizim-ozeti/*.yorum-chatgpt*` ve `uretim-chatgpt/` (git dışı).

## 22. Akıllı içe aktarma Faz 4: KONTROL çağrısı ve güvenlik ağı — 2026-12-16

Plan §4.4, §4.5, §15. Ücretli çağrı henüz yapılmadı.

- **Core:**
  - `Bina/Models/CizimKontrolu.cs`: `KontrolAdayi`, `KontrolMahalEtiketi`, `KontrolCevabi`, `KontrolDuzeltmesi`, `KontrolMaddesi`, `KontrolSonucu`.
  - `CizimYorumuMotoru`: `MotorKatRaporu.Adaylar` (duvara oturmayan blok için 1,5 m gevşek `Yapistir`) ve `MahalEtiketleri` (etiket, yazılı alan, konum, oda kimliği). İkisi de `NormalizeOrigin` ile aynı kaydırmayla katın yerel çerçevesine alınır.
  - `CizimKontroluSozlesmesi`: talimat, katı şema, `Oku`.
  - `CizimKontrolPaketi`: R/A/D kodları (yalnız kaynak açıklıklar kod alır; yansımalar kaynağıyla birlikte işlenir) ve metin listesi.
  - `CizimKontrolGorseli`: SkiaSharp 3.119.4 ile PNG. Core'a doğrudan paket başvurusu eklendi; sürüm Avalonia'nın kullandığıyla aynı.
  - `CizimKontrolUygulayici`: kurallar plan §15'te; M08 kuru çalıştırma önce/sonra, eşleşmeyen aday geri alınır.
- **ImportPreview:**
  - `YapayZekaCagrisi.cs`: sağlayıcı seçimi, Claude ve ChatGPT çağrıları, görüntü girdisi tek yerde. Claude: `BetaImageBlockParam` + `BetaBase64ImageSource` (`MediaType.ImagePng`). ChatGPT: `ResponseContentPart.CreateInputImagePart(BinaryData, ResponseImageDetailLevel.High)`. `CizimYorumuKomutu` bu katmana taşındı; davranışı değişmedi.
  - `CizimKontrolKomutu.cs`: `--kontrol <dwg> --yorum-dosyasi x.json [--duzeltme-dosyasi k.json | --gonder [--saglayici] [--model] [--effort] [--maks-cikis]] [--cikti-klasoru]`. Çıktılar `<ad>-kontrol/` klasöründe: `K*-once.png`, `K*-sonra.png`, `paket.txt`, `kontrol-<sağlayıcı>.json`, `rapor.txt`, `*.kontrollu.e4bina`.
- **Test:** `BinaYorum.Regression` 58/58 (18 yeni): şema, aday ve normalize çerçeve, paket kodları ve metni, PNG boyutu, 12 önerilik güvenlik ağı senaryosu (3 uygulama, 9 ret), etiketsiz oda kaldırma ve M08 temizliği, duvara eşleşmeyen adayın geri alınması.
- **Yeşilova ücretsiz:** kuru çalıştırma ve elle hazırlanmış 12 öneri; ayrıntı plan §15. Çıktılar `outputs/cizim-ozeti/yesilova_havuz_kutuphane29122025-kontrol/` (git dışı).
- **Ücretli çağrı (ChatGPT, tek, kullanıcı onaylı):** $0,074; K1 R5 adı düzeltildi (gerçek hata). İki "oda değil" önerisi birleşik ama etiketli bodrum poligonlarını silecekti; `OdaDegil` artık içinde mahal etiketi olan odayı silmiyor ve talimat yanlış sınırı kontrol listesine yönlendiriyor. Kayıtlı cevapla yeniden uygulama: 1 uygulandı, 2 reddedildi. `BinaYorum.Regression` 58/58 (etiketli birleşik oda testi eklendi). Ayrıntı plan §15.

## 23. Akıllı içe aktarma Faz 5: M50 arayüzü — 2026-12-16

Plan §3, §4.6, §16. Ücretli çağrı yapılmadı; Yeşilova önbellekle uygulamada denendi.

- **Core:** `Bina/Services/AkilliIceAktarma/`
  - `YapayZekaSaglayicisi.cs`: `IYapayZekaSaglayicisi`, istek/cevap kayıtları, `YapayZekaFiyat`.
  - `YorumOnbellegi.cs`: `%LOCALAPPDATA%\EYE4PRO\akilli-ice-aktarma`, SHA-256 anahtarlı yorum ve kontrol; yazma `GuvenliDosyaYazmaServisi` ile.
  - `AkilliIceAktarmaServisi.cs`: `HazirlaAsync` (ücretsiz; dönüştürme, özet, önbellek doğrulama, `OnbellekKontrolu`), `CalistirAsync` (YORUM → motor → yerel uyarılar → KONTROL → güvenlik ağı → kat notları), `EnFazlaTutar`, `AkilliKontrolOgesi` (kat, oda, açıklık, konum).
- **Yeni proje `Kst.Acoustics.YapayZeka`** (çözüme eklendi):
  - Anthropic 13.21.0, OpenAI 2.15.0, System.Security.Cryptography.ProtectedData 11.0.1.
  - `YapayZekaAyarlari`: `%LOCALAPPDATA%\EYE4PRO\yapay-zeka.json`; DPAPI ile şifreli anahtar; anahtar sırası süreç ortamı → kullanıcı ortamı → ayar.
  - `Saglayicilar.cs`: `ClaudeSaglayicisi` (fallbacks, akış, görüntü) ve `ChatGptSaglayicisi` (Responses, katı şema, `StoredOutputEnabled=false`, `ServiceTier.Default`).
- **ImportPreview:**
  - `YapayZekaCagrisi.cs` artık bu projenin ince bir uyarlayıcısı; SDK paket başvuruları ImportPreview'dan kaldırıldı.
  - `--kontrol … --onbellege-yaz`: kayıtlı yorum ve kontrol cevabını uygulamanın önbelleğine koyar.
- **App:**
  - `AkilliIceAktarmaWindow.cs`: hazırlık, onay ve tahmini tutar, ilerleme ve iptal, sonuç ve yapı seçimi.
  - `YapayZekaAyarlariWindow.cs`: sağlayıcı, effort, kontrol, anahtar kaydı ve silme.
  - `BinaGeometriWindow.AkilliIceAktarma.cs`: düğme işleyicisi, kontrol listesi paneli, maddeye odaklanma.
  - `BinaGeometriCanvas.Vurgu.cs`: `VurguNoktasi`, `Odakla`.
  - `BinaGeometriWindow.axaml`:
    - "Mimari Proje Yükle…" akıllı içe aktarmayı açar.
    - Eski hat "Katman Seçerek Yükle…" düğmesine taşındı (`ElleYukleAsync`).
    - Dosya menüsüne "Yapay Zekâ Ayarları…" eklendi.
    - Kanvasın altına kontrol listesi paneli eklendi.
- **Test:** `BinaYorum.Regression` 72/72 (14 yeni; sahte sağlayıcı, DPAPI gidiş-dönüş). `BinaDrawingReview` 60/60: Dosya menüsü beklenen listesine "Yapay Zekâ Ayarları…" eklendi. Ayrıntı plan §16.

## 24. Akıllı içe aktarma Faz 6: kalite döngüsü — 2026-12-17

Plan §6, §17. Ücretli çağrı yapılmadı.

- **Core** (`Bina/Services/AkilliIceAktarma/`):
  - `AkilliArsiv.cs`:
    - `TalimatSurumu` (şema sürümü + talimat/şema özeti).
    - Arşiv kaydı ve yazımı: `kayit.json`, özet, yorum, kontrol, `uretilen-N.e4bina`.
    - `DuzeltmeyiKaydet`: `duzeltilmis-N.e4bina`, `fark-N.txt`, kayda fark toplamı ve bakılan madde sayısı.
    - Bellekteki modelin `DosyaYolu`, revizyonu ve adı kopyalama sırasında korunur.
  - `AkilliOlcutler.cs`:
    - `AkilliBinaOlcutu`, `AkilliOlcutler`.
    - `AkilliOlcum.Olc`: M08 kuru çalıştırması dahil.
    - `Karsilastir`: kötüleşme ve iyileşme ayrımı.
    - `Asil`: iptal edilmemiş ve yansıma olmayan açıklık.
  - `BinaFarki.cs`: üretilen ↔ düzeltilmiş model farkı; önce kimlikle, sonra geometriyle eşleşir.
  - `AkilliTestKosucusu.cs`: kuru ve çağrılı koşu, `referans.json`.
  - `AkilliIceAktarmaServisi`:
    - Seçeneklere `KayitliYorum`, `KayitliKontrol` ve `Arsiv` eklendi.
    - Sonuca `Olcutler` ve `ArsivKlasoru` eklendi.
    - `AkilliKontrolOgesi`'ne `Bakildi` ve `NotMetni` eklendi.
    - Önbellek kaynak satırı talimat sürümünü taşır.
- **YapayZeka:** `YapayZekaAyarlari.ArsiveYaz` (varsayılan açık).
- **ImportPreview:** `TestSetiKomutu.cs` (`--test-seti`; listele, `--ekle`, `--kos`, `--gonder`, `--referans-guncelle`; kötüleşmede çıkış kodu 5).
- **App:**
  - `AkilliIceAktarmaWindow`: arşiv seçeneği ve sonuç ekranında arşiv notu.
  - `YapayZekaAyarlariWindow`: arşiv kutusu.
  - `BinaGeometriWindow.AkilliIceAktarma.cs`:
    - Arşiv kaydının izlenmesi.
    - `AkilliDuzeltmeyiArsivle`: `KaydetYola` başarılı olunca çağrılır.
    - Kontrol listesi satırlarında "Bakıldı" kutusu (`KontrolSatiri`, `BakildiIsaretle`).
- **Test:** `BinaYorum.Regression` 84/84 (12 yeni). Ayrıntı plan §17.

## 25. Akıllı içe aktarma Faz 7 ilk turu: metin katmanından mahal — 2026-12-17

Plan §18. Kullanıcı onaylı iki ChatGPT YORUM çağrısı ($0,206): berecik ve Beylerbeyi sosyal merkez.

- **Core:**
  - `CizimOzetiServisi.Toplama.cs`: `HamMetin.Yukseklik` (varsayılan 0; özet çıktısı değişmedi).
  - `CizimYorumuMotoru.cs`:
    - `MetinMahalleri`: yazı sınıfı seçimi, kod/ölçü/alan/pafta yazısı eleme, iki satır birleştirme, yakındaki alan yazısı.
    - `MahalleriOku`: blok yoksa metin katmanlarından okur.
    - `CerceveHucreleriniAt` ve `DuvarGovdeleriniAt`: duvar boşluğu yolunda.
    - Metin mahali varsa "en yakın yazı" yedek adı verilmez.
    - Poligon katında odaların dışındaki metin etiketleri sayılmaz.
- **ImportPreview:** `--test-seti --ekle … --yorum-dosyasi x.json [--duzeltme-dosyasi k.json]`.
- **Test:** `BinaYorum.Regression` 90/90 (6 yeni). Test seti (uygulama arşivi): Yeşilova, berecik, Beylerbeyi; kuru koşu kötüleşme yok, referanslar yazıldı.

## 26. Akıllı içe aktarma Faz 7 ikinci turu: kapı boşluğu kapatma — 2026-12-17

Plan §19. Ücretli çağrı yok.

- **Core:**
  - `CizimYorumuMotoru.DuvarBoslugundanOdalar`: `BosluktanOdaTespitServisi.OdalariBul`'u doğrudan iki ölçekte çağırır (`InceKapatmaM` 0,20, `KabaKapatmaM` 0,60); sanal kapı duvarları `AciklikTespitServisi.Bul`'dan; sınır katmanları = duvar katmanları + açıklık yay katmanları.
  - `EtiketleSec`: etiket tohumlu seçim, yazılı alanla karar.
  - Eski hat (`DxfKatPlaniParser.OdalariBosluklardanYenidenTara`) değişmedi.
  - `AkilliOlcutler`:
    - `AkilliBinaOlcutu.OdaAlanSapmalari` eklendi.
    - `Karsilastir` alan doğruluğunu ortak odalarda karşılaştırır: bozulan, düzelen, kaybolan, yeni; raporda oda adlarıyla.
    - Oda başı sapma yoksa eski karşılaştırma kullanılır.
- **ImportPreview:** `--test-seti --kos --referans-guncelle --referans-zorla` (kullanıcı kabulüyle kötüleşen kaydın referansını da yeniler).
- **Test:** `BinaYorum.Regression` 95/95 (5 yeni). Test seti: 2 kayıtta kötüleşme bildirimi (B01 bölünmesi, B20); kullanıcı kabul etti (2026-12-17), referanslar yeni motordan yazıldı.

## 27. Akıllı içe aktarma Faz 7 üçüncü turu: kontrol kodu eşleme ve açıklıklar — 2026-12-17

Plan §20. Ücretli çağrı yok.

- **Core:**
  - `AkilliIceAktarma/KontrolKodEsleme.cs`: eski ve yeni paket metninden K/R/A/D kod eşlemesi.
  - `AkilliIceAktarmaServisi`:
    - Seçeneklere `KayitliKontrolPaketi`, sonuca `PaketMetni` eklendi.
    - Önbellekten ya da arşivden gelen kontrol cevabı gerekirse eşlenir ve not düşülür.
  - `YorumOnbellegi`: `KontrolYaz(…, paket)`, `KontrolPaketiOku`.
  - `AkilliArsiv`: `kontrol-paketi.txt` ve `paket.txt`.
  - `AkilliTestKosucusu`: kontrol paketini okur.
  - `CizimOzetiServisi.Toplama.BlokOzelliginiHesapla`: yay ve daire noktalarına merkez eklenir.
  - `CizimYorumuMotoru`:
    - Açıklık bloğu kata geometri merkeziyle atanır.
    - `CamPencereleri` eklendi.
    - `DogramaEtiketleriniUygula` düz yazı (`DogramaMetni`: K/P/W) okur; ölçüsüz kod yakınlıkla eşlenir.
- **ImportPreview:**
  - `--kontrol --onbellege-yaz` paketi de yazar.
  - `--test-seti` kontrol eşleme notunu gösterir.
- **Test:** `BinaYorum.Regression` 101/101 (6 yeni). Test seti: kötüleşme yok; Beylerbeyi kapı/pencere/doğrama 26/0/0 → 42/43/48, berecik 4/0/0 → 12/2/10.
- **Bilinen, düzeltilmeyen:** Ana toplayıcı ve `DxfKatPlaniParser`'da da `PolygonalVertexes` merkezsiz kullanılıyor. Düzeltme özeti değiştirip kayıtlı yorumları geçersiz kıldığı için geri alındı (plan §20).

## 28. Akıllı içe aktarma: kısımlar tek binada — 2026-12-17

Plan §21. Kullanıcı kararı: proje tek parça açılır, kotu farklı kısımlar oda başı kot taşır.

- **Core:**
  - `CizimYorumuMotoru`:
    - `KisimlariBirlestir` ve `KatEkle`: aynı kat sırası tek kat. Ana kısım alanı en büyük olandır; diğer kısmın öğeleri `OriginOffset` farkıyla taşınır; oda başı `TabanKotuOverrideM` ve `YukseklikOverrideM`; kat köşesi yeniden sıfıra getirilir; kat notu yazılır.
    - `Uygula` her zaman tek `MotorBinasi` döndürür.
  - `AkilliOlcum.Karsilastir`: çok yapı → tek yapı geçişinde toplam karşılaştırması.
  - `KontrolKodEsleme`: katlar arası yedek eşleme.
- **Test:** `BinaYorum.Regression` 105/105 (4 yeni). Test seti: 4 kayıt, kötüleşme yok, referanslar yenilendi.

## 29. Akıllı içe aktarma: üçüncü sağlayıcı Gemini — 2026-12-17

Plan §22. Kullanıcı kararı: `gemini-4-carbon`, düşünme düzeyi medium, `GEMINI_API_KEY`.

- **YapayZeka:**
  - `Google.GenAI` 2.6.0 paketi.
  - `GeminiSaglayicisi`: akış, katı JSON şeması, düşünme düzeyi, görüntü; `IstekKur` ayrı.
  - Katalogda `Gemini` ($4 / $20).
- **ImportPreview:** `--saglayici gemini`; anahtar denetimi Claude dışındaki bütün sağlayıcılarda.
- **App:** liste döngüyle kurulduğu için kod değişikliği gerekmedi; yalnız ayar penceresinin açıklama yorumu güncellendi.
- **Test:** `BinaYorum.Regression` 109/109 (4 yeni). Gerçek çağrı yapılmadı.

## 30. Akıllı içe aktarma: sağlayıcı başına model ve effort seçimi — 2026-12-17

Plan §23.

- **YapayZeka:**
  - `ModelTanimi` ve `SaglayiciTanimi.Modeller`: 13 model, fiyat ve effort listeleri.
  - `SaglayiciTemeli` fiyatı seçilen modelden alır.
  - Claude `fallbacks` Haiku'da gönderilmez.
  - Gemini `IstekKur(istek, model)`: minimal…xhigh.
  - `YapayZekaAyarlari.Tercihler`, `ModelSec`, `EffortSec`, `TercihAyarla`.
- **App:**
  - `YapayZekaAyarlariWindow.ModelSecicileri` (ortak seçici); kartlarda model ve effort.
  - `AkilliIceAktarmaWindow`: seçili sağlayıcının altında seçiciler, canlı tutar, Başlat'ta tercih kaydı; seçili sağlayıcı olaydan izlenir.
- **ImportPreview:** `YapayZekaCagrisi.ModelSec/EffortSec/Giris/Cikis`; komutlar ekrandaki seçimi varsayılan alır.
- **Test:** `BinaYorum.Regression` 116/116 (7 yeni); başsız Avalonia ekran görüntüleriyle iki pencere denendi.


## 31. Akıllı içe aktarmada kesitten kat doğrulama — 2026-12-17

M50, katları birleştirmeden önce yorumda kesit olarak işaretlenen paftalardaki kot yazılarını ve kat başlıklarını okur. Aynı bloktaki en az iki plan kotu, aynı kot sütununda ve aynı düşey ölçekte bulunmalıdır. En az iki ayrı pafta bütün katlar için aynı sıra farkını doğrularsa kat adları ve sıraları güncellenir. Plan kotları korunur. Aynı paftanın iki tarafındaki tekrarlar tek oy sayılır. Son katın yüksekliği de iki paftanın doğruladığı üst sınırdan alınabilir.

Yeşilova’da kütüphanenin +4,50 m katı 2. Kat, üst sınırı +8,00 m ve kat yüksekliği 3,50 m olarak doğrulandı. Spor bloğunun +6,00 m katı 1. Kat olarak kaldı. Düzeltme kaynak yorumu değiştirmeden her akıllı içe aktarmada uygulanır. Önceden kaydedilen bina dosyaları kendiliğinden değişmez.

## 32. Kat hizası ve eksik mahal sınırları — 2026-12-17

Akıllı içe aktarma aynı blokta iki doğrultuda tekrarlanan duvarları karşılaştırır. En az on farklı duvar çizgisiyle ve belirgin tek bir ötelemeyle doğrulanan kayma kat başlangıcına uygulanır. Eksik mahal sınırları başka kattan veya simetrik kanattan alınırken ad, yazılı alan, hedefteki duvarlar, etiket konumu ve mevcut odalarla kesişim denetlenir.

Merdiven kollarını basamak dizileri ve sahanlık duvarı belirler. Kapalı alan çizilmemiş paftalarda, açık sıva hatları kasa konumu ve doğrultusuyla kapanabiliyorsa dar kabinler korunur. Çift kanatlar karşılıklı yay ve ortak ölçüyle bir kapı sayılır. Aynı odanın içindeki kabin kapıları turuncu, su yüzeyleri mavi gösterilir. M08 bunları ayrı oda duvarı veya hava hacmi olarak kullanmaz.

Yeşilova kontrolünde 155 adlı oda, 127 oda kapısı, 127 iç bölme kapısı, 54 pencere ve 294/310 doğrama eşleşmesi elde edildi. Eski referansın kat adı ve mahal adından oluşturduğu anahtar, kesitle değişen kat adlarını izleyemiyor. Arşivde kayıp görünen 26 kayıt kütüphane paftalarının özgün kotlarıyla ve mahal etiketlerinin tekrar sayısıyla ayrıca kontrol edildi. Referans değiştirilmedi.

## 33. Cam grupları, menfezler ve net zemin alanı — 2026-12-17

M50, bir doğrama etiketinin kapsadığı kapı ve cam panellerin kimliklerini `BinaKat.OzelDogramalar` içinde birlikte saklar. Paralel kasa çizgileriyle doğrulanan cam bölümler sıfır eşikli pencere olarak aktarılır. Mevcut kapılar korunur. Karşı duvarda mahal değiştiğinde panel bölünür. Ölçüsü, iç çizgisi ve duvarı doğrulanan menfezler mor gösterilir ve M08’in kapı veya pencere hesabına katılmaz.

`NetZeminAlaniM2`, ortak hacmin kendi su yüzeylerinin birleşimini oda sınırında kırpar ve zeminden bir kez düşer. Yazılı alanla karşılaştırmada bu değer kullanılır. Akustik hacim için tam poligon korunur. Birden fazla açıklıklı hollerde kasa uçları tek bir yol veriyorsa sıva sınırı izlenir ve ayrı modellenen merdivenler çıkarılır. Tekrarlanan ıslak hacimlerde kapalı net kontur ancak aynı blokta, mahal adı ve alanı uyduğunda, yerel duvar ve örtüşme kontrollerini geçtiğinde taramayı düzeltebilir.

Yeşilova’nın özgün DWG’sinde 310/310 doğrama eşleşti. Dokuz menfez ve yedi cam grubundaki on iki yeni panelle pencere sayısı 66 oldu. Z53 net zemini 927,40 m². Özgün çizimdeki on alan yazısı geometriden %15’in üzerinde ayrılıyor. Ayrı DWG kontrol kopyasında bu on yazı ölçülen alanlarla güncellendi. B01’in üç konumundaki değerler bölge ölçümüdür. Özgün 1.280 m² toplamının kapsamı belirsizdir. İçe aktarma kaynak DWG üzerinde değişiklik yapmaz.

## 34. İç içe mahaller ve havuz çevresi — 2026-12-17

`BinaOda.Poligon` dış sınırı, `IcSinirlar` içindeki boşlukları taşır. Önceki kayıtlarda iç sınır listesi boş başlar. Aynı kotta bir oda diğerini bütünüyle çevreliyorsa yalnız en yakın üst oda iç sınır alır. Kısmi kesişmeler otomatik olarak kesilmez. Nokta seçimi ve çakışma kontrolünde tüm halkalar kullanılır. Döşeme ve tavan, boşluklar çıkarılarak üçgenlere ayrılır. Duvarlar yalnız gerçek dış ve iç kenarlardan üretilir. M08’e geçişte net alan, iç duvarlar ve komşuluk korunur. Ortak duvar eksenine düşen eş açıklıklar her yüzde bir kez sayılır.

Yeşilova bodrumunda ayrı net mahal poligonu bulunmayan sirkülasyon, aynı paftadaki sıva, duvar, komşu mahal ve doğrulanmış kapı eşiklerinden bulunur. Havuzların dış duvarları ile aradaki kapalı bölmeler tek bağlı iç sınırdır. Dış kontur 1.511,85 m², iç sınır 686,65 m², dolaşım 825,20 m². Zemin kattaki Z53 farklı bir durumdur. Su yüzeyleri aynı salonun hava hacminde kalır. Mevcut kayıtlar kendiliğinden yeniden taranmaz.
