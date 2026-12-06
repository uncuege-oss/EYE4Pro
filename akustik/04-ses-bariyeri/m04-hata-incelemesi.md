# M04 Ses Bariyeri ve Çevresel Gürültü — hesap ve kullanım incelemesi

**4 Aralık 2026 · EYE4PRO Acoustics · Windows Release çalışma kopyası**

## Düzeltme ve kabul sonuçları

Bu bölüm uygulanan değişiklikleri gösterir. Aşağıdaki ilk inceleme, 45 bulgunun yeniden üretim koşullarını ve düzeltme öncesi ölçümlerini korur.

### Hesap motoru

| Bulgular | Uygulanan düzeltme ve kontrol |
|---|---|
| M01, M02, M05, M06, M20 | Yalnız desteklenen bantlar toplam Lw’ye normalize edilir. Boş spektrum sekiz eş enerjili banda dağılır. Geçersiz kaynak uyarı üretir. Hesaplanmayan alıcının eski bantları temizlenir. 1 m’deki 100 dB tek bant örneği yalnız 1 kHz’de **88,995 dB** verdi. |
| M03, M04, M21, M22 | Sıfır debi ve sıfır uzunluk ses katkısı üretmez. Trafikte hafif/ağır taşıtlar bant bazında enerji üzerinden birleşir. Çizgi hücrelerinde geometrik yayılım analitik olarak bütünleştirilir. 2,000 ve 2,001 m kontrolünde fark **0,02 dB’nin altında** kaldı. |
| M07, M14–M16 | Atmosfer kaybı standart basınçta ISO 9613-1 bant merkezi formülüyle hesaplanır. 20 °C, %10 nem, 4 kHz ve 500 m için **54,915 dB** bulundu. Cephe Y konumu, sonlu cephede ayna noktası ve zemin etkisi alıcıya giden yol üzerinden değerlendirilir. |
| M08–M13, M17–M19 | Sonlu kenara en kısa yol, alt açıklık, eksik TL için uyarılı Rw tahmini ve teğet geçiş uygulandı. ISO yaklaşımında tek ve birden çok kenarın üst sınırları 20 ve 25 dB. Bariyer sırası, iki perde arasındaki kaynak ve soğurucu yüz simetrisi sınandı. 125 Hz seri perde örneği **8,73 dB**, tek perde **8,00 dB** verdi. |
| M23 | Excel malzemelerinde sonlu değer ve fiziksel aralık denetimi uygulanır. Hatalı hücre tanımlanır. Açıkça yazılmış sıfır ile eksik bant ayrı korunur. |

Trafik profilleri mühendislik önizlemesidir. Seri bariyerlerde üst yol görünür kenarlar üzerinden çözülür. Yan ve alt kaçaklar etkili tek perdeyle temsil edilir. Zemin, soğurucu yüzler ve yansımalar sınırlı modeller kullanır. Sayısal doğrulama analitik ve sentetik örneklerle yapıldı. [Kaynak emisyonu ve yayılım](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.Sources.cs) · [Kırınım ve yansımalar](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierPropagation.cs)

### Program ve dosya akışları

| Bulgular | Uygulanan düzeltme ve kontrol |
|---|---|
| U01, U02, U15, U16 | Kaynak ve bariyer kartları ekleme/silmeyi izler. Çizgi uçları düzenlenebilir. Alıcı etkinliği ve seçim koordinata göre eşlenir. En yüksek bariyerli seviye, en düşük iyileştirme ve iki ortalama türü ayrı gösterilir. |
| U03–U06, U12, U14 | Açılış etkin projeyi değiştirmeden dosyayı doğrular. Eski tek bariyerli dosya dönüştürülür. Atanan malzemeler projeye gömülür. Kaydet ve Farklı kaydet atomik yazım, yedek ve uzantı kontrolü kullanır. Kaydedilmemiş girdiler için yeni/aç/geri/kapat işlemlerinde seçim sunulur. |
| U07–U09, U13, U21 | Malzeme düzenlemesi, kalıcı kütüphane ve proje kapsamı birlikte ele alındı. Excel başlıkla eşler, sorunlu satırları bildirir ve geçerli satırları alır. Genel malzeme seçicisi yeni bariyerin varsayılanıdır. Seçili bariyere uygulama ve genel değerle bant doldurma ayrı komutlardır. |
| U10, U11, U20 | PDF sayfalara bölünür. Türkçe karakterler, atanan malzemeler, çevre ayarları, kaynak emisyonları, alıcılar ve uyarılar rapora girer. Dosya durumu ana pencerede gösterilir. |
| U17–U19, U22 | Sahne seçilen alıcının hesap sırasında bulunan kırınım yolunu gösterir. Lejant, cephe ve alıcı işaretleri aynı ölçeği kullanır. Hesap arka planda yürür ve eski istek iptal edilir. Dar pencerede sonuç sekmeleri alt sıraya taşınır. |

### Hız ve kullanım

- Planda nokta, çizgi, yol ve bariyer yerleştirme, uçtan sürükleme, çoğaltma, geri al/yinele ve sahneyi sığdırma eklendi. Harita bariyerli, bariyersiz veya iyileştirme değerini gösterir. 2, 5 ve 10 dB iyileştirme eşikleri işaretlenebilir.
- Beş hazır senaryo ve bariyer alternatiflerini oturum içinde karşılaştırma eklendi. Bir alternatifi uygulamak mevcut binayı ve kaynak düzenini korur. Dosya çubuğu son projelere, PDF’ye ve alıcı/oktav CSV’sine erişim sağlar.
- Hızlı önizleme seçilen ızgaradan en fazla 8 × 6 fiziksel alıcı örnekler. Segment ve spektrumlar hesap başına, yol geometrisi segment–alıcı çifti başına hazırlanır. Sınırlı önbellek aynı geometride TL veya spektrum düzenlenince yolları yeniden kullanır.
- **Aynı sabit çözünürlükte** 240 alıcı, 500 m yol, 250 segment ve iki bariyerde hesap başına bellek tahsisi **277,3 MiB’den yaklaşık 0,43 MiB’ye** düştü. Bu, toplam tahsistir. 6.000 yollu örnekte önbellek açık/kapalı sonuçları bütün alıcılarda aynıydı. Duvar saati ölçümleri işlemci yüküne duyarlıydı.

**Tam hesabın yakınsaması.** Çizgiler için 2, 1 ve gerektiğinde 0,5 m adımlar karşılaştırılır. Tüm etkin alıcıların bariyerli ve bariyersiz oktavlarında, A ağırlıklı seviyelerinde ve iyileştirmelerinde en büyük değişimin 0,2 dB’yi aşmaması aranır. Ek çalışma 1,5 milyon segment–alıcı çiftiyle sınırlıdır. Sınıra ulaşılırsa en ince tamamlanan sonuç korunur ve uyarı eklenir. Noktasal kaynaklar tek geçişte hesaplanır. Denetim örneğinde sabit 2 m geçişin ortanca süresi **212 ms** idi. Tam hesap **652 ms** sürdü ve 1 m adımda yakınsadı. İki çözüm arasındaki en büyük fark **0,031 dB** idi. [Yakınsama hesabı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.Refinement.cs)

### Son doğrulama

| Kontrol | Sonuç |
|---|---|
| Çözümün Release derlemesi | 0 hata ve 0 uyarı |
| Otomatik testler | M04’e özgü **67/67** test geçti. Bu testleri de içeren ana paket **270/270**, metraj paketi **38/38** geçti. |
| Konsol regresyonları | Akustik **800/800**, Core **121/121** geçti. |
| Ekransız Avalonia | Ana pencere ve plan için **31/31**, dosya ve kütüphane akışları için **18/18** kontrol geçti. 640 × 480 pencerede sahne ve sonuçlar erişilebilirdi. Ana pencerede bağlama uyarısı görülmedi. |
| Hesap iptali | 1.200 alıcılı işin son Debug arayüz denemesinde iptali **28 ms** sürdü. Eski sonuç ekrana yayımlanmadı. Sonraki önizlemenin 48 alıcısı, 63 alıcılı tam hesapla aynı kimlik ve koordinatları taşıdı. |
| Dosya çıktısı | 30 bariyer, 40 alıcı ve 12 uyarı içeren Türkçe PDF **6 A4 sayfa** oluştu. Metinler ve alıcılar PDF’den okunarak doğrulandı. CSV’de **320 alıcı–oktav satırı** vardı. |

Arayüz kontrollerinde gerçek Avalonia pencereleri ve geçici dosya yolları kullanıldı. Saha ölçümüyle kalibrasyon ve kurulu dağıtım paketinin sınanması bu çalışmanın dışında kaldı. [Kaynak hesap testleri](../../src/Kst.Acoustics.Tests/M04SourceCalculationTests.cs) · [Kırınım ve önbellek testleri](../../src/Kst.Acoustics.Tests/M04PropagationTests.cs) · [Yakınsama testleri](../../src/Kst.Acoustics.Tests/M04LineConvergenceTests.cs) · [Dosya ve malzeme testleri](../../src/Kst.Acoustics.Tests/M04MaterialStorageTests.cs) · [İş akışı testleri](../../src/Kst.Acoustics.Tests/M04WorkflowTests.cs)

## İlk inceleme ve düzeltme öncesi ölçümler

M04’te kaynak bandı eksik olduğunda toplam ses gücü sekiz kata çıkabiliyor. Eğik gelişte kırınım hesabı en kısa kenar yolunu bulamıyor ve bant TL’si eksik olan bariyer olduğundan iyi görünebiliyor. Program tarafında ise ekrandaki çizgi koordinatları hesapta kullanılan geometriyle ayrışıyor. Bozuk proje dosyası açılırken etkin tasarım değişebiliyor ve uzun PDF raporları alıcıları sayfa dışında bırakıyor.

**Doğrulama.** Release derlemesinde **203/203 xUnit testi ve 800/800 konsol senaryosu** geçti. Yeni deneylerde doğrudan M04 hesap motoru, gerçek Avalonia kontrolleri, dosya komutları ve modülün ürettiği PDF kullanıldı. Arayüz ekransız çalıştırıldı ve dosya seçicisine geçici dosyalar verildi. Sayısal örnekler analitik veya sentetik. Ölçümle saha kalibrasyonu ve kurulu paket denemesi bu incelemenin kapsamı dışındaydı. [Mevcut M04 testleri](../../src/Kst.Acoustics.Tests/Program.cs#L29) · [Modül denetimi](../../modul-denetimi-2026-11-05.md)

**45 bulgu.** Hesaplarda 23, program davranışında 22 bulgu var. Bunların 24’ü P1, 20’si P2 ve biri P3. P1 tasarım kararını, hesap girdisini veya kaydedilmiş veriyi etkiler. P2 belirli bir senaryoda yanıltıcı sonuç ya da yeniden iş üretir. P3 sunum veya gezinmeyi etkiler. *Deney* çalıştırılan örneği, *kod incelemesi* kaynakta izlenen davranışı, *model sınırı* kullanılan yöntemin kapsamını belirtir.

## 1. Matematiksel hesaplar

| Aşama | Mevcut hesap | İncelemedeki karşılaştırma |
|---|---|---|
| Kaynak gücü | Noktasal veya çizgisel spektrumu hedef Lw’ye ölçekleme, trafik için debi, hız ve taşıt oranından profil | Tek ve eksik bant, güç korunumu, sıfır debi ve çizgi uzunluğu |
| Dış ortam | Nokta için 20 log₁₀(d) + 11, bant başına hava kaybı, basitleştirilmiş zemin ve cephe düzeltmesi | İki kat uzaklık, ISO 9613-1 katsayısı, sonlu cephede ayna noktası |
| Bariyer | Üst ve yan kenarlar, Fresnel sayısı, malzeme iletimi ve en yüksek kaybı veren bariyer | En kısa kenar yolu, alt açıklık, eksik TL, bariyer sırası ve ardışık bariyer |
| Sonuç | Kaynakları ve bantları güç üzerinden toplama, A ağırlığı ve bariyerli/bariyersiz fark | Sonlu değer doğrulaması, sinyal yokluğu ve grid sonucu |

Aksi belirtilmedikçe çekirdek deneylerinde yansımalar kapalı, zemin katsayısı 0, sıcaklık 20 °C ve bağıl nem %50’ydi. Yalıtım farkı (IL) aynı alıcıdaki bariyersiz ve bariyerli seviyelerin farkıdır.

### M01 · Eksik kaynak bantları toplam ses gücünü aşırıyor

**P1 · Deney.** 100 dB toplam ses güçlü nokta kaynak, 1 m uzakta eş yükseklikteki alıcı ve spektrumda yalnız 1 kHz = 100 dB. 1 kHz sonucu **88,995 dB** çıktı. Eksik yedi bandın her birine de 100 dB kaynak gücü uygulandı. A ağırlıksız alıcı toplamı **98,015 dB**, beklenen tek bant sonucu **88,995 dB**. Boş sözlük de aynı sonucu verdi. Normalize edilen spektrum ile eksik bant politikası birlikte kullanılmalı. Açıkça seçilen bir varsayılan spektrum ya da tek bant modeli toplam gücü korumalı. [Spektrum normalizasyonu](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L269) · [Eksik bant yedeği](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L289)

### M02 · Hesaplanmayan frekans normalizasyonda gücü tüketiyor

**P2 · Deney.** Toplam Lw = 100 dB olan sekiz eş enerji bandına 999 Hz’de 100 dB’lik tek anahtar ekledim. Asıl sekiz bant değişmediği halde 1 m alıcının A ağırlıksız toplamı **88,984’ten 85,974 dB’ye** indi. 999 Hz normalizasyona giriyor, yayılımda hiç okunmuyor. Frekans anahtarlarını önce doğrulayın. Ölçüm spektrumu yeniden örneklenecekse enerji eşleme kuralını belgeleyin. [Bant döngüsü](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L59) · [Normalizasyon](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L269)

### M03 · Sıfır debili ve sıfır uzunluklu yol ses yayıyor

**P1 · Deney.** 40 m yol, 70 km/sa, %10 ağır taşıt, CNOSSOS-EU benzeri profil ve merkezden 10 m alıcı ile **0 ve 1 taşıt/sa aynı 45,665 dB(A)** verdi. Sıfır debi uyarı alıyor, ancak hesap 1 taşıt/sa kullanıyor. 1.200 taşıt/sa ile iki yol ucu çakıştırılınca motor **53,025 dB(A)** hesapladı, çünkü en az bir segment ve 0,1 m etkin uzunluk kullanıyor. 20.000 ve 24.000 taşıt/sa da aynı sonucu verdi. Sıfır debiyi sıfır katkı olarak ele alın. Geçersiz geometriyi ve profil aralığı dışındaki girdileri açıkça işaretleyin. [Çizgi gücü ve segmentler](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L162) · [Trafik sınırları](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L198)

### M04 · İki metrelik segment eşiği yaklaşık 7 dB sıçrama yaratıyor

**P1 · Deney ve analitik kıyas.** 100 dB toplam Lw, sekiz eş bant ve alıcı, çizgi orta noktasından 0,25 m uzakta. Çizgi uzunluğu **2,000 m’den 2,001 m’ye** çıkınca 1 kHz **92,009’dan 85,014 dB’ye** düştü. Yayılımın düzgün çizgi üzerinde sürekli 1/r² integrali, bu kısa mesafede hava terimi ihmal edilerek sırasıyla **87,215 ve 87,213 dB** veriyor. Aynı koşulda 4,000→4,001 m değişimi bu kez **+7,82 dB** yaptı. Orta nokta örneklemesini alıcı ve bariyere yakın bölümlerde inceltin ve alt bölünmeler arasında yakınsama arayın. [İki metre ve orta nokta kuralı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L162) · [Kurze ve Anderson, çizgisel kaynak](https://doi.org/10.1016/0003-682X%2871%2990024-7)

### M05 · Etkin kaynak yokken sonuç −113 dB(A) görünüyor

**P1 · Deney.** Tek kaynak kapatıldığında uyarı doğru çıkıyor. Yine de sekiz bant **−120 dB**, toplam **−113,013 dB(A)** ve iyileştirme **0 dB** olarak oluşturuluyor. `1e-12` enerji tabanı logaritmayı korurken tabloya fiziksel sonuç olarak taşınıyor. Katkısız alıcının durumunu açıkça gösterin, bu kayıtları özet ve rapor sayılarından çıkarın. [Bant enerji tabanı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L104) · [Etkin kaynak uyarısı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L465)

### M06 · Tek geçersiz bant bütün sonucu NaN yapıyor

**P1 · Deney.** Yalnız 500 Hz kaynak bandı NaN yapıldığında sekiz sonuç bandı, toplam ve iyileştirme NaN oldu. Kaynak şekli sonlu iken toplam Lw = 4.000 dB olan sayısal sınır deneyi sonsuz seviyeler ve NaN iyileştirme üretti. İki durumda da ilgili kaynak hatası bildirilmedi. Kaynak, malzeme ve ortam değerlerini hesaptan önce sonluluk ve fizik aralığı açısından denetleyin. Güç toplamında logaritmik ölçekleme kullanın. [Üstel enerji toplamı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L79) · [Spektrum normalizasyonu](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L269)

### M07 · Hava kaybının nem ve sıcaklık tepkisi bantlara göre sapıyor

**P1 · Deney ve denklem.** 500 m noktadan noktaya yayılım, 20 °C, %10 nem ve 101,325 kPa referans basınçta 4 kHz hava terimi M04’te **21,00 dB**, ISO 9613-1 bant merkezindeki analitik değer **54,92 dB**. %50 nemde 8 kHz karşılıkları **40,00 ve 52,65 dB**. −10 °C ve %50 nemde 8 kHz’de M04 **52,00 dB**, analitik hesap **29,39 dB** veriyor. M04 tüm bantları aynı sıcaklık ve nem katsayısıyla ölçekliyor. Ortak atmosfer hesabını bağımsız standart örnekleriyle doğrulayıp kullanın. [M04 hava modeli](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L300) · [M01’deki analitik uygulama](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L16) · [ISO 9613-1:1993](https://www.iso.org/standard/17426.html)

### M08 · Üst ve yan kenarda en kısa kırınım yolu seçilmiyor

**P1 · Deney ve geometri.** S = (−20, −21, 1), R = (70, −0,05, 1), Y = −20, H = 8 m, L = 300 m ve merkez X = 0. Üst yol için program X = **−15,704 m**, kenar boyunca analitik en kısa yol X = **+2,556 m**. Yol farkı **4,141 yerine 1,912 m**. Programın 63 Hz IL değeri **14,660 dB**, yalnız üst yol düzeltilip aynı enerji toplamı kullanıldığında **11,620 dB**. Ayrı bir yan kenar deneyinde S = (−15, −26, 1), R = (−15, −0,05, 40), Y = −25, H = 60, L = 150, merkez X = 54 ve sol kenar X = −21 alındı. Program z = **2,503 m**, en kısa yol z = **8,473 m**. Yalnız sol kenarın düzeltilmesi 63 Hz’de **14,987 yerine 13,675 dB** veriyor. Sonlu kenar üzerinde kaynak–kenar–alıcı yolunu minimize edin. [Kenar yolları](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L354)

### M09 · Bariyer altındaki açıklık enerji yoluna girmiyor

**P1 · Deney ve model kıyası.** S = (0, −20, 1), R = (0, 0, 1), bariyer Y = −10, uzunluk 150 m, üst kot 5 m. Alt kot 0 m ve **0,99 m** iken 1 kHz IL iki durumda da **22,416 dB**. İkinci durumda görüş çizgisi açıklığın yalnız 1 cm üstünden geçiyor. Mevcut Kurze–Anderson ve enerji toplama yaklaşımına alt kenarı ekleyen karşılaştırma **4,923 dB** verdi. İkinci değer ek yolun model sonucuna etkisini ölçüyor. Yükseltilmiş bariyerde alt geçişi modelleyin veya bu geometrinin mevcut hesap dışında olduğunu açıkça gösterin. [Engelleme ve üç kenar](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L340) · [FHWA bariyer açıklıkları](https://www.fhwa.dot.gov/ENVIRONMENT/noise/noise_barriers/design_construction/design/design03.cfm)

### M10 · TL bandı eksikse bariyer iyimser sonuç veriyor

**P1 · Deney.** M09’daki zemine oturan bariyere Rw = 10 dB, boş TL sözlüğü verdim. 1 kHz IL **22,416 dB** çıktı. Kullanılan malzemenin gösteriminde aynı 10 dB yedek değer mevcut. TL bantlarına 10 dB açıkça girildiğinde IL **9,758 dB** oldu. Aynı eksik malzeme JSON gidiş dönüşünde görüntüleme özelliklerinin yazma yordamı sekiz bandı doldurdu ve hesap tekrar **9,758 dB** verdi. Rw’den TL bandı tahminini belirtin. Kayıt ve hesap aynı eksik veri politikasını kullanmalı. [Malzeme iletim yolu](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L375) · [JSON’a açık bant özellikleri](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierMaterial.cs#L23)

### M11 · ISO seçeneğinde tek ince kenar 25 dB’ye çıkıyor

**P1 · Deney ve standart karşılaştırması.** ISO 9613-2 seçeneğinde S = (0, −20, 1), R = (0, 0, 1), bariyer Y = −10, H = 7 m ve L = 240 m ile 8 kHz IL **25 dB**. ISO 9613-2:2024 §7.4.4, tek ince kenar için üst kırınım terimini **20 dB**, çok kenarlı yol için **25 dB** ile sınırlar. M04, birleşik değere yöntemden bağımsız 25 dB üst sınır uyguluyor ve ISO yardımcısı meteoroloji terimini sabit alıyor. Ayrı tek/çok kenar kurallarını uygulayın ve ISO etiketinin temsil ettiği kapsamı arayüzde belirtin. [Kırınım yordamı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierDiffraction.cs#L33) · [Motorun ortak tavanı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L375) · [ISO 9613-2:2024 §7.4.4](https://gat04-live-1517c8a4486c41609369c68f30c8-aa81074.divio-media.org/filer_public/99/e7/99e73316-d797-4ed4-bc7f-60d0114e8c9f/cd843_british_standard_iso_9613-2_2024_acoustics__attenuation_of_sound_during_propagation_outdoors_part_2_engineering_method_for_the_prediction_of_sound_pressure_levels_outdoors_bsi.pdf#page=28)

### M12 · Bariyerlerin liste sırası fiziksel sonucu değiştiriyor

**P1 · Deney.** S = (0, −30, 1), R = (0, 0, 1), Y = −10 ve −20 m’de 10 m yüksek, 160 m uzun iki bariyer. Tüm bantlarda TL = 70 dB, α = 1. Yakın bariyerin yalnız kaynak, uzaktakinin yalnız alıcı yüzü soğurucu. Yansıma kapalıyken iki bariyer de 1 kHz’de **25,000 dB**. Cephe ve bariyer yansıma katsayısı = 1, derece 2 iken listeyi ters çevirmek 1 kHz IL’yi **24,576’dan 23,744 dB’ye** indiriyor. Eşit kırınımda ilk bariyer kazanıyor ve yansıma katsayısı o bariyerin yüzüne göre uygulanıyor. Yansıma yolunu geometriye göre seçin ve sıralama değişmezliğini test edin. [Birincil bariyer seçimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L114) · [Yansıma katsayısı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L401)

### M13 · Bariyerler arasındaki kaynak için yanlış engel uyarısı çıkıyor

**P2 · Deney.** Y = −20 ve −10 m’de bariyerler, kaynak Y = −15, alıcı Y = 0, tüm yükseklikler kaynak ve alıcı için 1 m, bariyerler 10 m yüksek ve 100 m uzun. Motor “tüm bariyerlerin alıcı tarafında” diyerek kırınımın hesap dışında olduğunu bildirirken **24,880 dB(A)** fark hesapladı. Uyarı en küçük bariyer Y’siyle kaynak başlangıcını karşılaştırıyor. Etkin kaynak parçası, engel ve alıcı sıralamasını birlikte değerlendirin. [Proje uyarısı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L475)

### M14 · Bina Y konumu alıcı ve bariyer koordinatlarına taşınmıyor

**P2 · Deney.** Bina merkez X = 8, cephe Y = −12 ve 1×1 grid ile çizim cephesi −12 m’de. Motor alıcıyı **−0,05 m**’ye, 5 m mesafeli bariyeri **−5 m**’ye koyuyor. Bina konumu dikkate alınsaydı referanslar **−12,05** ve **−17 m** olurdu. Varsayılan bina Y = 0 olduğundan bu hata özellikle dosyadan girilen konumda ortaya çıkıyor. Yerel cephe koordinatlarını tek yerde dünya koordinatına dönüştürün. [Alıcı üretimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L47) · [Bariyer Y’si](../../src/Kst.Acoustics.Core/NoiseBarrier/BarrierModel.cs#L17) · [Çizilen cephe](../../src/Kst.Acoustics.App/Controls/NoiseBarrierPreviewControl.cs#L137)

### M15 · Geometrik yolu olmayan cephe yansıması seviyeyi artırıyor

**P2 · Deney ve model sınırı.** 20 m genişliğinde cephe, R = (10, −0,05, 1,5), bariyersiz durum ve cephe katsayısı 1. S = (0, −10, 1,5) için ayna yolunun kesişim X’i **9,950 m**, S = (200, −10, 1,5) için **10,945 m** ile cephenin dışında. İki durumda da yansımayı açmak 1 kHz’e **+3,010 dB** ekledi. Bu davranış sabit cephe düzeltmesine karşılık geliyor. Denetimi “sabit cephe düzeltmesi” olarak adlandırın veya sonlu yüzey ve geçerli ayna yolu kullanın. [Yansıma faktörü](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L401) · [ISO 9613-2:2024 §7.5.2](https://gat04-live-1517c8a4486c41609369c68f30c8-aa81074.divio-media.org/filer_public/99/e7/99e73316-d797-4ed4-bc7f-60d0114e8c9f/cd843_british_standard_iso_9613-2_2024_acoustics__attenuation_of_sound_during_propagation_outdoors_part_2_engineering_method_for_the_prediction_of_sound_pressure_levels_outdoors_bsi.pdf#page=29)

### M16 · Zemin katsayısı bariyer katkısını hiç değiştirmiyor

**P2 · Deney ve model sınırı.** S = (0, −100, 1), R = (0, 0, 1), bariyer Y = −10, H = 4 ve L = 100 m. Zemin katsayısı 0→1 değiştiğinde 63 Hz ve 8 kHz’de iki senaryo da **2,25 dB** düştü. A ağırlıklı fark **17,631 dB** kaldı. Zemin terimi doğrudan ve bariyerli yola aynı uygulanıyor. Yükselmiş kırınım yolu ile doğrudan yolun zemin etkileşimini ayrı değerlendirin ve basit modelin sınırını ekranda gösterin. [Yayılım ve engelli yol](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L84) · [Zemin yaklaşımı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L319) · [FHWA bariyer ve zemin etkisi](https://www.fhwa.dot.gov/ENVIRONMENT/noise/noise_barriers/design_construction/design/design03.cfm)

### M17 · Görüş çizgisine teğet bariyerde 1 mm fark 5 dB üretiyor

**P2 · Deney.** S = (0, −20, 1), R = (0, 0, 1), Y = −10, L = 240 m. Kurze–Anderson yönteminde bariyer yükseklikleri **0,999, 1,000 ve 1,001 m** için 1 kHz IL **0, 0 ve 4,999 dB**. Görüşe tam teğette kenar engellenmiş sayılıyor, sıfır yol farkı yardımcısında 0 dB’ye dönüyor ve 1 mm üstünde gölge bölgesi formülü devreye giriyor. Gölge sınırında işaretli Fresnel geçişi uygulayın ve teğet durumunu sınayın. [Görüş sınıflaması](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L340) · [Kurze–Anderson yordamı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierDiffraction.cs#L23) · [Kurze ve Anderson, geçiş bölgesi](https://doi.org/10.1016/0003-682X%2871%2990024-7)

### M18 · Ardışık bariyerler tek bariyerin yoluna indirgeniyor

**P2 · Deney ve model sınırı.** S = (0, −30, 1), R = (0, 0, 1). Y = −20 ve −10 m’de aynı H = 3 m ve L = 150 m bariyerlerden biri veya ikisi kullanıldığında 125 Hz’de Kurze–Anderson **8,003 dB**, ISO etiketli yol **7,086 dB** verdi. Tek üst kenar yolu farkı **0,298 m**, iki üst kenarı dolaşan kırık yolun farkı **0,396 m**. Motor her frekansta en yüksek tek bariyer zayıflatmasını kullandığı için iki kenarlı yol devreye girmiyor. Seri duvarlar için bu yaklaşımı görünür biçimde etiketleyin ve ayrı çok kenarlı yol doğrulaması ekleyin. [Birincil bariyer seçimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L114) · [Mevcut kapsam](codex4.md)

### M19 · Simetrik geometride soğurucu yüz ters çevrilince kazanç değişiyor

**P2 · Deney ve model sınırı.** S = (0, −20, 1), R = (0, 0, 1), bariyer Y = −10, H = 4, L = 100 m, tüm bantlarda TL = 70 dB ve α = 1. Yansıma kapalıyken yalnız kaynak yüzü soğurucu ise 500 Hz IL **19,490 dB**, yalnız alıcı yüzü ise **18,115 dB**. Eş uzaklıklarda yansıtılan pasif bir düzen için ayna eşdeğerliği beklenir. Mevcut katsayılar 1,00 ve 0,45 olan ampirik iki ayrı bonus. Ölçümle desteklenmiş bir arayüz yaklaşımı ya da yol bazlı yansıma etkisiyle sınayın. [Soğurucu yüz bonusu](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L390)

### M20 · Hesaplanmayan alıcı eski bantlarını taşıyor

**P2 · Deney.** Etkin alıcıyla hesap yapıldıktan sonra alıcıyı kapatıp kaynak Lw’sini 20 dB yükselttim. Yeniden hesapta devre dışı alıcının eski **86,932 dB(A)** sonucu ve 8 bandı modelde kaldı. Özet etkin alıcıları süzüyor. Çekirdek model ve kayıtta eski sonuç hâlâ mevcut. Hesaplanmayan alıcıların sonuç durumunu ve sonuç revizyonunu ayırın. [Etkin alıcı döngüsü](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L67)

### M21 · Trafik profili kullanılmayan manuel bantları eksik veri sayıyor

**P2 · Deney.** 1.200 taşıt/sa yolun manuel Lw sözlüğünü boşalttım. Hesap **76,456 dB(A)** olarak aynı kaldı. Uyarı sekiz bandın eksik olduğunu ve genel Lw’ye başvurulacağını söyledi. Trafik motoru bu sözlüğü kullanmadan profil üretiyor. Uyarıları kaynak tipine göre çıkarın ve rapora kullanılan trafik parametrelerini yazın. [Trafik spektrumunun seçimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L138) · [Manuel bant uyarısı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L500)

### M22 · Trafik profilleri kaynak türleri arasında bant biçimini değiştirmiyor

**P2 · Kod incelemesi ve model sınırı.** Bir profil içinde hız, debi ve ağır taşıt oranı bütün bantlara aynı düzey farkını ekliyor. Örneğin CNOSSOS-EU benzeri profilde 63 Hz, 1 kHz’nin daima **12 dB** altında. Resmî yöntemde taşıt sınıfı ve bant için yuvarlanma, itki ve hat yoğunluğu ayrı terimlerdir. Mevcut önizlemeleri açık etiketleyin. Bantlı tasarım kararı için ölçülmüş yol spektrumu veya doğrulanmış taşıt modeli sağlayın. [Profil denklemi ve sabit bant biçimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L198) · [AB ortak değerlendirme yöntemi, Ek §2.2](https://eur-lex.europa.eu/eli/dir/2015/996/oj/eng)

### M23 · Excel’den gelen NaN malzeme bandı bariyeri sessizce devre dışı bırakıyor

**P1 · Deney.** Şablonun 1 kHz TL veya α hücresine metin olarak `NaN` yazıldığında içe aktarıcı NaN değerini kabul etti. M09’daki zemine oturan bariyerde, TL = 50 dB ve α = 0 başlangıcıyla 1 kHz’de **22,408 dB** IL elde edildi. Yalnız TL veya yalnız α değerini NaN yapmak bu bandı **0 dB IL** sonucuna indirdi. Diğer bantlar ve uyarı listesi bu geçersiz bandı göstermedi. α örneği iki yüz de kapalıyken de oluşuyor. İçe aktarma ve çekirdek aynı sonluluk kuralını uygulamalı ve geçersiz bileşen sonuçta görünmeli. [Excel bant okuma](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L178) · [NaN karşılaştırmasının elediği bariyer](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L124) · [TL ve α hesabı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L381)

### Sağlama örnekleri

- **Noktasal yayılım.** Eş yüksekte 1 m ve 2 m alıcılarla, hava yutulumundan gelen küçük fark da dahil, 1 kHz **79,964 → 73,939 dB**. İki kat mesafe için geometrik fark **6,021 dB**. [Nokta yayılımı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L84) · [ISO 9613-2:2024 §7.1](https://www.standards.iteh.ai/catalog/standards/iso/5556c1c3-f997-45d8-9bec-b47adf643c34/iso-9613-2-2024)
- **Trafik debisi.** Aynı geometri ve profilde 1.200→2.400 taşıt/sa, **76,456 → 79,467 dB(A)**. Pozitif ve profil sınırı içindeki sabit hızda 10 log₁₀(2) korunuyor. [Trafik denklemi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L198)


## 2. Program davranışı ve dosya işlemleri

### U01 · Kaynak ve bariyer kartları ekleme ve silmeyi izlemiyor

**P1 · Deney.** Gerçek düğmelerle bir kaynak ve bir bariyer ekledim. İki liste de modelde **1’den 2’ye** çıktı. Ekranda ilk kaynak ve ilk bariyer kartı kaldı. Bu kartların silme düğmeleriyle modelde yalnız yeni elemanlar kaldı. Görünen kartlar yine silinen ilk elemanları gösterdi. Kaynak ve bariyer listeleri düz koleksiyonlar. Düzenleyiciyi koleksiyon değişikliklerini bildiren modele bağlayın. [Proje koleksiyonları](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierProject.cs#L11) · [Bariyer kartları](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L122) · [Kaynak kartları](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L195)

### U02 · Çizgiye dönüşüm ekrandaki uçları hesap geometrisinden ayırıyor

**P1 · Deney.** Varsayılan kaynağı Nokta’dan Çizgi’ye çevirdim. Görünür uçlar **(0, −20) → (0, 0)** kaldı. Model **(−25, −20) → (25, −20)** oldu. Dört uç alanını ekrandan **(0, −35) → (2, −10)** yapmaya çalışınca modelin ilk X’i **−25 m** kaldı. Görünürde X zaten 0 olduğundan düzenleme olayı tetiklenmedi. Hesap sırasında geometri otomatik değişiyor ve koordinat bildirimi gelmiyor. Önerilen çizgiyi ayrı bir komut yapın ve geçerli uçları hesap sırasında koruyun. [Koordinat girişleri](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L220) · [Otomatik geometri değişikliği](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L521)

### U03 · Hatalı proje açılışı etkin projeyi değiştiriyor

**P1 · Deney.** Adı “Invalid file”, bariyer listesi null olan dosya yükleme hatası üretti. Etkin proje adı buna rağmen “Invalid file” oldu. Sonraki hesap bir null argüman hatasıyla kesildi. Proje başvurusu doğrulama ve hesap bitmeden değiştiriliyor. Geçici modeli okuyup sürüm ve alanları doğruladıktan sonra etkin projeyi değiştirin. [Proje yükleme sırası](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L276)

### U04 · Uyumsuz sürüm ve eski tek bariyerli dosyalar başarıyla açılmış görünüyor

**P1 · Deney.** Eski tekil bariyer alanındaki 9 m yükseklik, 111 m uzunluk, 17 m mesafe ve metal, varsayılan **4 m, 30 m, 5 m ve beton** ile değişti. Program başarı bildirdi. Sürüm alanı 999 olan dosya da uyarısız açıldı. Eski formatı açıkça dönüştürün veya etkin projeyi değiştirmeden reddedin. Yeni formatta sürüm doğrulaması ekleyin. [Varsayılan bariyer](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierProject.cs#L11) · [JSON okuma](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L297)

### U05 · Bir projenin malzemesi sonraki projenin sonucunu değiştiriyor

**P1 · Deney.** A projesi yerleşik beton kimliğini Rw = 1 dB’lik gömülü malzemeyle getirdi. Ardından aynı kimliği kullanan, gömülü kataloğu boş B projesi açıldı ve ortalama IL **0,0 dB** çıktı. B’yi temiz oturumda açınca Rw = 52 dB yerleşik betonla **2,6 dB** çıktı. Her açılışta malzeme çözümünü önceki projeden bağımsız kurun. Aynı kimlikteki gömülü ve yerel kayıtları sürüm ve kaynak bilgisiyle ayırın. [Gömülü kütüphane değişimi](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L303)

### U06 · Kaydedilmemiş değişiklikle pencere anında kapanıyor

**P1 · Deney.** Bir bariyer ölçüsü değiştirildikten sonra gerçek pencere kapatma işlemi çalıştı. Kaydetme, kaydetmeden ayrılma veya iptal seçimi çıkmadı. Geri düğmesi de pencereyi kapatıyor. Dosya açmadan, geri dönmeden ve pencereyi kapatmadan önce ortak değişiklik kontrolü kullanın. [Pencere yaşam döngüsü](../../src/Kst.Acoustics.App/Views/NoiseBarrierWindow.axaml.cs#L8) · [Geri işlemi](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml.cs#L15)

### U07 · Malzeme düzenlemesi sonucu ve kütüphane kaydını güncellemiyor

**P1 · Deney.** Yerleşik betonda gerçek DataGrid hücresinde 500 Hz TL **52’den 0 dB’ye** indirildi. Hücre ve satır onaylandı. Kütüphane kapandıktan sonra seçili alıcıda 500 Hz bariyerli seviye **46,371 dB** kaldı. Elle hesaplatınca **60,126 dB** oldu. Yeni oturumda malzeme tekrar 52 dB idi. Yerleşik satır düzenlenebiliyor, fakat pencere değişikliği kaydedip hesabı yenilemiyor. Kullanıcı kopyası, açık kaydet/uygula adımı ve sonuç revizyonu ekleyin. [Düzenlenebilir tablo](../../src/Kst.Acoustics.App/Views/NoiseBarrierLibraryWindow.axaml#L39) · [Kütüphane penceresi](../../src/Kst.Acoustics.App/Views/NoiseBarrierLibraryWindow.axaml.cs#L8) · [Malzeme seçim bildirimi](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L454)

### U08 · Excel’de bir sütun silmek fiziksel alanları başka banda taşıyor

**P1 · Deney.** Uygulamanın şablonunda son sütunu başlığıyla kaldırdım. Sütun sayısı azaldığı için eski düzen varsayıldı. **120 mm kalınlık, TL63 = 120 dB** olarak okundu. **44 dB TL1k** değeri α63’e kaydı. Kalınlık ve yüzey kütlesi korunmadı. Sütunları başlık veya sürümle eşleyin. Zorunlu başlık eksikse açıklayıcı hata verin. [Sütun sayısına göre şema seçimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L153)

### U09 · Boş Excel hücresi açıkça 0 dB TL olarak kaydediliyor

**P1 · Deney.** Rw = 35 dB ve NRC = 0,6 olan satırda TL63 boş, α63 metin olarak verildi. İçe aktarma ikisini de **0** olarak sözlüğe ekledi. Anahtar mevcut olduğu için eksik bant uyarısı çıkmadı. TL63 sıfır yalıtım olarak kullanıldı. Boş, açıkça sıfır ve ayrıştırılamayan değerleri ayırın. Yedek yaklaşımı satır ve bant numarasıyla bildirin. [Excel bantları ve yedek değer](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L178) · [Sayı okuma](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L237)

### U10 · Uzun PDF’de alıcılar ve uyarılar sayfa dışında kalıyor

**P1 · Deney ve PDF görünümü.** 30 bariyer ve 40 alıcıyla çıktı **tek A4 sayfası** oluşturdu. PDF akışındaki 74 metin satırından **24’ü sayfa altında**. İlk dört alıcı görünür kaldı, bariyerlerin uzun satırları sağdan kırpıldı. Akışa 40 alıcının yalnız **18’i**, 10 uyarının **8’i** yazıldı. 8 uyarının tamamı görünür sayfanın dışındaydı. Sayfalama, satır kaydırma ve tam sonuç tablosu ekleyin. [Alıcı ve uyarı sınırı](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L592) · [Tek sayfa çizimi](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L607)

### U11 · PDF başlığı atanmamış malzemeyi gösteriyor ve hesap girdilerini taşımıyor

**P1 · Deney ve kod incelemesi.** 30 bariyerin tamamı betonken başlık, genel seçici Akrilik olduğu için **Akrilik** yazdı. Kaynak türü ve trafik değerleri, grid ayarları, kırınım yöntemi ve oktav sonuçları raporda yok. “Çığ Şöleni – örnek” adı **“cig soleni   ornek”** olarak çizildi. PDF’yi hesapla aynı girdilerden üretin. Bariyer bazında malzeme, kaynak spektrumu, yöntem, ilgili ortam ayarları ve oktav tablosu ekleyin. Türkçe glifleri destekleyen yazıtipi kullanın. [PDF içeriği](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L563) · [Karakter dönüşümü](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L656)

### U12 · Proje ve kütüphane yazımı önceki dosyayı korumuyor

**P1 · Deney ve kod incelemesi.** Proje ve kullanıcı kütüphanesi mevcut hedefe doğrudan yazılıyor. Kilitli hedefe proje kaydı başarısız oldu. Canlı projenin gömülü malzeme listesi yazımı beklemeden **4 kayda** çıktı. Başarılı kayıtta atanmış ve atanmamış kütüphane satırları beraber gömülüyor. Kaydı etkin projeyi değiştirmeyen bir kopyadan üretin. Kullanılan özel malzemeleri ve açıkça istenen ekleri dahil edin. Atomik ve yedekli kayıt kullanın. [Proje yazımı](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L235) · [Kütüphane yazımı](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L61)


### U13 · Bir hatalı Excel satırı geçerli satırı da engelliyor

**P2 · Deney.** Geçerli D2 satırı ve Rw hücresinde metin bulunan D3 satırı birlikte aktarılınca işlem geçerli kaydı da döndürmedi. Ayrı dosyada Rw = −80, NRC = 2, TL500 = −30, α500 = 1,75 ve kalınlık = −100 değerleri yerleşik betonun kimliği altında kabul edildi. Satır bazında ayrıştırma ve fiziksel doğrulama yapın. Başarı, red, kimlik çakışması ve satır numarasını gösterin. [Satır ve Rw/NRC okuma](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs#L158) · [İçe aktarma birleştirmesi](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L363)

### U14 · Dosya uzantısı çıktının gerçek biçimini yansıtmıyor

**P2 · Deney.** Proje kaydında ve PDF dışa aktarımında dosya adını DWG uzantısıyla bitirdim. Program başarı bildirdi. Dosyalardan biri JSON, diğeri PDF-1.4 başlıklıydı. Yazımdan önce uzantıyı seçilen biçimle eşleştirin ve başarı mesajında gerçek yolu gösterin. [Kayıt uzantısı](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L241) · [PDF uzantısı](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L333)

### U15 · Grid yeniden üretildiğinde alıcının seçimi ve etkinliği korunmuyor

**P2 · Deney.** 10×4 gridde seçili R4, X = **−3,33 m**, Z = **2,40 m** idi. 2×2 gridde R4 seçili kaldı, fakat X = **10 m**, Z = **8 m** oldu. Ayrı bir kayıt deneyinde devre dışı alıcı yeniden açılışta etkin oldu. Motor gridin tamamını siliyor, alıcı numarasını baştan veriyor ve görünüm modeli önceki numaraya bağlanıyor. Fiziksel konum ve grid değişikliklerinde alıcı eşleme politikasını belirleyin. Dosyaya kaydedilen etkinlik durumunu koruyun veya değişiklikte seçimi temizleyin. [Grid üretimi](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L18) · [Seçili alıcının yenilenmesi](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L147)

### U16 · Kritik alıcı etiketi en yüksek bariyerli seviyeyi gizliyor

**P2 · Deney.** İki alıcının önce/sonra değerleri **50→48 ve 80→70 dB(A)** verildi. “Kritik Alıcı” **48 dB(A)** kalan R1’i seçti, çünkü iyileştirmesi 2 dB ile en düşük. En yüksek bariyerli seviye R2’de **70 dB(A)**. Aynı ekranda “Ortalama İyileştirme” **10 dB** oldu. Bu, iki enerji ortalamasının farkı. Alıcı IL değerlerinin aritmetik ortalaması **6 dB**. “En yüksek bariyerli seviye”, “En düşük iyileştirme” ve “Enerji ortalamaları farkı”nı ayrı adlandırın. Grid ve özette kat numarasını aynı gösterin. [Özet formülleri ve seçim](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L460) · [Kat sütunu](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L449)

### U17 · Sahne doğrudan görüş açıkken kırınım çiziyor

**P2 · Kod incelemesi ve geometri.** S = (0, −20, 0,5), R = (0, −0,05, 6), Y = −5 bariyer yüksekliği 0,5 m. Doğrudan yol Y = −5’te yaklaşık **4,64 m** kotundan geçer. Önizleme yine de ilk etkin bariyerin üst kenarını mavi kırınım yolu olarak çiziyor. Kullanıcının seçimi yerine en yüksek IL’li sekiz alıcı kullanılıyor. Çizimi hesapta geçerli olan yol ve seçili alıcıyla bağlayın veya şematik niteliğini çizimin yanında belirtin. [Sahne yol çizimi](../../src/Kst.Acoustics.App/Controls/NoiseBarrierPreviewControl.cs#L189)

### U18 · Cephe renk ölçeği lejantla uyuşmuyor

**P2 · Kod incelemesi.** Lejant **30, 55 ve 80+ dB(A)** gösteriyor. Cephe hücreleri **35–80** aralığını ve **57,5 dB(A)** sarı orta noktayı kullanıyor. Alıcı noktalarında ise 30–80 arasında farklı bir renk geçişi var. Ortak skala ve renk paleti kullanın. Bariyerli, bariyersiz ve fark haritalarının birim ve ölçeğini ayrı gösterin. [Lejant](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L285) · [Cephe hücresi rengi](../../src/Kst.Acoustics.App/Controls/NoiseBarrierPreviewControl.cs#L321)

### U19 · Hesap arayüzü bloke ediyor ve küçük düzenlemeler iş kuyruğu oluşturuyor

**P2 · Deney.** Varsayılan pencere ilk açılışta **25 hesap revizyonu** oluşturdu. Bir düzenleme grubundaki yedi yükseklik değişikliği beş tam hesap başlattı. 40×30 alıcı, üç adet 200 m çizgisel kaynak ve bir bariyerle tek eşzamanlı arayüz hesabı iki Release denemesinde **1,79–1,82 s** sürdü. Değer olayları arayüz kuyruğuna tam hesap gönderiyor. Değişiklikleri birleştirin, aynı ayardaki tekrarı atlayın ve ağır çalışmayı iptalli arka plan hesabına alın. [Olay işleyicileri](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml.cs#L43) · [Eşzamanlı hesap](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L147)

### U20 · Proje ve PDF işlemlerinin durumu ana ekranda görünmüyor

**P2 · Kod incelemesi.** Yükleme, kaydetme ve PDF komutları başarı veya hata metnini malzeme durum alanına yazıyor. Bu alan yalnız kütüphane penceresinde bağlı. Kütüphane yazma hatasının üzerine aktarım veya malzeme ekleme başarısı yazılabiliyor. Ana ekranda bağımsız dosya durumu gösterin ve başarısız kayıtta başarı bildirimi üretmeyin. [Proje işlem durumu](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L263) · [PDF işlem durumu](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L351) · [Kütüphane durum alanı](../../src/Kst.Acoustics.App/Views/NoiseBarrierLibraryWindow.axaml#L175)

### U21 · Genel malzeme seçimi mevcut bariyerin ataması gibi görünüyor

**P2 · Deney ve kod incelemesi.** Genel “MALZEME” seçicisinde beton yerine soğurucu metal seçilince seçici metali gösterdi, mevcut bariyerin kimliği beton olarak kaldı. Seçim yalnız malzemesiz veya yeni bariyerleri etkiliyor. Hızlı ekleme formunda genel Rw/NRC değiştirilse de başlangıçtaki açık TL30 ve α0,05 değerleri hesap girdisi olarak kalıyor. Genel seçiciyi yeni bariyer varsayılanı olarak adlandırın ve seçili bariyere uygulamayı ayrı komut verin. “Tüm bantları genel değerden doldur” işlemini açık sunun. [Genel seçim](../../src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml#L317) · [Atama davranışı](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L151) · [Manuel malzeme bantları](../../src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs#L190)

### U22 · Küçük pencerede asgari boyut ekranı aşıyor

**P3 · Deney.** M04 penceresi 1.100×720 birime ayarlanmak istendiğinde **1.200×800** boyutuna zorlandı. Daha dar istekler de aynı alt sınıra çıktı. Küçük ekranda sahne ve sonuç tablolarını sekmelerle erişilebilir tutun ve asgari pencere boyutunu buna göre azaltın. [Pencere boyutları](../../src/Kst.Acoustics.App/Views/NoiseBarrierWindow.axaml#L6)

## 3. Daha hızlı ve kolay kullanım için tavsiyeler

1. **Kaynak ve bariyerleri plan üzerinden yerleştirin.** Nokta, yol ve bariyer araçlarında konum veya uç değerleri aynı anda görünsün. Çizgiyi tıklayarak yerleştirme, uç tutamacı, çoğaltma ve geri alma ekleyin. Cephenin yerel koordinatı, kaynağın yönü ve bariyer mesafesini sahnede işaretleyin.
2. **Hızlı önizlemeyi tam hesaptan ayırın.** Düzenlemeleri bir işte toplayın, eski işi yeni düzenlemede iptal edin ve yalnız güncel sonucu gösterin. Önizleme seyrek grid veya hızlı profil, tam hesap seçilen grid ve yakınsama kullansın. Raporu girdiyle aynı revizyondaki tamamlanmış sonuca bağlayın.
3. **Spektrum ve yolu bir kez hazırlayın.** Her çalıştırmada kaynak segmentleri ve bant güçlerini bir kez oluşturun. Mesafe, görüş, kenar ve ayna yolunu banttan bağımsız hesaplayın. Yalnız spektrum veya TL değişirse geometri önbelleğini koruyun. Release çekirdek ölçümünde **240 alıcı, 500 m trafik çizgisi, 250 segment ve iki etkin bariyer 238–254 ms ve yaklaşık 277 MiB toplam tahsis** üretti. Aynı senaryoda bant sonuçlarını karşılaştırın ve arayüz tepkisini ayrıca ölçün. [İç döngü](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L69) · [Segment kopyaları](../../src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs#L177)
4. **Sahne ve tabloları tek alıcı seçimine bağlayın.** Bariyerli, bariyersiz ve IL haritaları arasında geçiş ekleyin. 2, 5 veya 10 dB eşikleri ve en yüksek bariyerli seviye hızlıca bulunabilsin. Oktav grafiği ve doğrulanmış hesap yolu aynı seçimi izlesin.
5. **Hazır yol ve bariyer senaryoları verin.** Tek nokta, çift yönlü yol, hassas cephe, seri bariyer ve açıklıklı bariyer örnekleriyle başlayın. Bina ve kaynak düzenini koruyup yalnız bariyer yüksekliği, konumu veya malzemesini değiştiren alternatifleri karşılaştırın. Gelişmiş ayarlarda hava, zemin, cephe ofseti ve yansıma değerleri görünür olsun.
6. **Kayıt ve paylaşım komutlarını bir araya getirin.** Yeni, Aç, Kaydet, Farklı Kaydet ve Son Projeler aynı çubukta olsun. Kaydedilmemiş değişiklik, son hesap ve dosya konumu görünür kalsın. PDF özetine ek olarak tüm alıcı ve oktav değerlerini tablo biçiminde dışa aktarın. Yerleşik malzeme, kullanıcı kopyası ve projeye gömülü malzeme kütüphanede ayırt edilsin.
7. **Düzeltmeleri ölçülebilir örneklerle sınayın.** İlk hesap koşusuna tek bantta 100 dB güç korunumu, 2,000/2,001 m çizgi, 500 m hava kaybı, alt açıklık ve sıra değişmezliğini alın. Programda ekle/sil, çizgi ucu düzenleme, hatalı proje açma, Excel şema uyuşmazlığı, farklı proje sıraları ve 40 alıcılı PDF’yi kabul örneği yapın. Ardından 1.200 alıcılı senaryoda hesap iptalini ve dar pencere kullanımını ölçün.
