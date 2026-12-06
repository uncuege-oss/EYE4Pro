# M01 Hacim Akustiği — hesap ve kullanım incelemesi

**3 Aralık 2026 · EYE4PRO masaüstü uygulaması**

## Uygulama ve doğrulama · Sürüm 1.04

**25 hesap bulgusu ve 16 program bulgusu için düzeltmeler uygulandı.** Bu bölüm yeni sürümdeki davranışı özetler. Devamındaki numaralı maddeler ilk denetimin girdilerini, eski sonuçlarını ve o zamanki kaynak satırlarını korur.

| Alan | Uygulanan değişiklik ve doğrulanan örnek |
|---|---|
| Hesap ve rapor | Sabine, Eyring, ışın hesabı ve güven denetimi etkin yüzey malzemesini kullanır. Yetersiz düşüşte T30, eksik konuşma bantlarında STI ve eksik orta frekanslarda uygunluk verilmez. Hacim değişince eski sonuçtan “UYGUN” üretilemez. [Hesap ve rapor testleri](../../src/Kst.Acoustics.Tests/M01AcousticCorrectionsTests.cs) |
| Işın, harita ve ses | 8 kHz hava yutuculuğu örneği 0,10529 dB/m verir. Aynı noktadaki alıcı ve harita hücresi üç yansıma ayarında aynı C80’i verdi. Fiziksel yolu bulunmayan ayna örneğinde isabet 0/2.000 oldu. PCM32 örneği +0,5 olarak çözüldü. [Ses ve ışın testleri](../../src/Kst.Acoustics.Tests/M01TransportRegressionTests.cs) |
| Geometri ve proje | Panel temizleme, CAD katman adı çakışsa bile özgün yüzeyi korur. İç panel eklenince L salon 33 m³ kaldı ve dış kaynak simülasyonu engelledi. İçbükey zeminde yakalama, panel taşıma ve geri alma, dikey DXF aktarımı, Türkçe ölçek ve işlem sırasında proje değiştirme sınandı. [Geometri ve kullanım testleri](../../src/Kst.Acoustics.Tests/M01GeometryAuditFixTests.cs) |
| Modelden rapora | Birimsiz DXF açarken seçilen birime göre metre cinsinden boyutlar görülür. Model kontrolünde sorunlu yüzey veya nokta seçilebilir. Yüzeye doğrudan malzeme atanabilir. Hızlı önizleme ile tam hesap ayrı tutulur. Seçili koltukta bant kapsamı ve harita hücresinde değerler görülebilir. Son projeler, sürükle–bırak ve Windows dosya açma yolları M01’e bağlandı. |

**Son test koşusu.** 107/107 otomatik test geçti. Bunların 52’si doğrudan M01’e aittir. Ayrı konsol koşusu 800/800 geçti. Gerçek uygulama ekranlarıyla yapılan 17 arayüz kontrolünde ana ekran, yedi sekme, model kontrolü, önizleme, harita ve rapor düğmelerinin davranışı sınandı. Bu koşuda veri bağlama uyarısı görülmedi.

**Windows dağıtımı.** Kurulu EXE ve dağıtım ZIP’indeki EXE’nin SHA-256 özeti eşleşti. Altı yüzeyli, bir kaynaklı ve bir alıcılı bir `.e4p01` dosyası hem EXE’ye dosya yolu verilerek hem Windows dosya ilişkilendirmesi üzerinden açıldı. Her iki yolda da yayımlanmış sürüm M01 proje penceresini açtı.

**Hız ölçümü.** 10.000 yüzeyli aynı malzeme değiştirme örneği Debug derlemesinde 250,0 ms’den 4,55 ms’ye indi. Yayımlama derlemesinde ortanca 5,28 ms, yüzde 95 dilimi 6,49 ms oldu. 71 × 71 hücreli, 500 ışınlı ve 16 yansımalı ayrı bir çekirdek deneyinde harita süresi 399,4 ms’den 58,8 ms’ye indi. Bu değerler aynı makinedeki sentetik örneklere aittir. Saha ölçümüyle kalibrasyon yapılmadı.

## Kapsam ve doğrulama

İnceleme M01’in DXF ve salon modeli girişinden başlayıp alan, hacim, panel ve malzeme atamasına, kaynak ve alıcı yerleşimine, ışın ve görüntü kaynak hesabına, akustik göstergelere, haritaya, seslendirmeye ve rapora uzanıyor. Program incelemesi ayrıca proje değişimi, kayıt, dışa aktarma, arka plan işlemleri ve Türkçe sayı girişini kapsıyor. Diğer modüller yalnızca M01’e doğrudan veri sağlayan bağlantıları ölçüsünde ele alındı.

Güncel çalışma kopyası geçici klasöre derlendi. Otomatik testlerde **72/72**, ayrı konsol test koşusunda **800/800** geçti. Bunlar uygulama genelindeki iki koşunun sonuçlarıdır. İlk koşuda M01’in doğrulama, kurtarma ve simülasyon ekranı için 17 test vardı. Aşağıdaki özel senaryolar mevcut testlerin dışında da hata üretilebildiğini gösterdi. Geometri ve akustik karşılaştırmalarında beklenen sonucu elle hesaplanabilen modeller kullanıldı. Saha ölçümüyle kalibrasyon ve dağıtılmış EXE üzerinde uçtan uca görsel deneme yapılmadı.

**Kanıt** etiketinde *deney* güncel kodun örnek veriyle çalıştırıldığını, *kod ve denklem* ilgili hesap veya olay zincirinin incelendiğini gösterir. *P1* özgün veriyi, tasarım kararını veya yaygın bir hesap sonucunu etkiler. *P2* belirli bir dosya, model veya kullanım yolunda yanlış sonuç ya da yeniden iş üretir. *P3* işlem geri bildirimini veya kullanım kolaylığını etkiler.

Bu incelemede **25 matematiksel bulgu** ve **16 program davranışı bulgusu** kaydedildi. Toplam 41 bulgunun 20’i P1 önceliğinde.

## 1. Matematiksel hesaplarda bulunan hatalar

### M01 · Malzeme değişikliği Sabine ve Eyring tablosuna yansımıyor

**P1 · Deney.** 100 m³ hacim ve her biri 50 m² iki beton yüzey kullanıldı. Bir yüzeye 500 Hz’de yutuculuğu 0,57 olan kalın halı atandı. Diğerinde değer 0,02 kaldı. Eşdeğer yutuculuk alanı 29,5 m² olunca Sabine 0,546 s, Eyring 0,461 s vermeli. Tablo yeniden hesaplatıldığında bile **8,05 s ve 7,97 s** gösterdi. Işın hesabı yüzeye özel atamayı okuyor, tablo kategori malzemesini kullanıyor. Aynı tablodan türetilen Schroeder frekansı da etkileniyor. Her hesap için önce yüzeyin etkin malzemesi belirlenmeli. [ProjectWindowViewModel.cs, 267](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.cs#L267) · [RayTracingService.cs, 1541](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L1541) · [ProjectWindowViewModel.SurfaceMaterials.cs, 223](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L223)

### M02 · Yetersiz enerji düşüşünden T30 üretiliyor

**P1 · Deney.** 0 ve 21 ms’de eşit enerjili iki gelişin gözlenen sonlu düşüşü 3,01 dB. Buna rağmen T30 üzerinden **0,00101 s** çınlama süresi hesaplandı. İkinci geliş 20 ms’ye alınınca değer kayboldu. Boş son zaman dilimine verilen −300 dB değeri, gerçekte gözlenmeyen −5 ve −35 dB geçişleri oluşturuyor. T30, T20 ve EDT için her birinin gerektirdiği düşüş aralığı ve yeterli örnek sayısı ayrı doğrulanmalı. Yetersiz veri, rapora süre olarak taşınmamalı. [AcousticParameterCalculator.cs, 92](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L92) · [AcousticParameterCalculator.cs, 194](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L194)

### M03 · Eksik konuşma bantlarıyla STI en yüksek değere çıkıyor

**P1 · Deney.** Yalnızca 125 Hz bandında bir doğrudan geliş girildi. Yedi konuşma bandının altısı boşken **STI = 1,00** çıktı. Hesap boş bantları atlayıp kalan ağırlıkları yeniden ölçekliyor. Kullanıcı bu sayıyı tüm konuşma spektrumuna ait sanabilir. Geçerli bant sayısı belirtilmeli, eksik kapsamda toplam STI yayımlanmamalı. Ekogramdan üretilen değerin bir tahmin olduğu sonuçta görünmeli. [AcousticParameterCalculator.cs, 321](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L321) · [AcousticParameterCalculator.cs, 365](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L365)

### M04 · LF ve LFC doğrudan enerjiyi paydadan çıkarıyor

**P1 · Deney.** Önden 9 birim doğrudan enerji ve 20 ms sonra tam yandan 1 birim enerji verildi. Erken yanal enerji oranı **1 / 10 = 0,10** olmalı. LF ve LFC ikisi de **1,00** çıktı. Kod hem payı hem paydayı 5–80 ms ile sınırlıyor. Pay için 5–80 ms, toplam enerji için 0–80 ms ayrı toplanmalı. [AcousticParameterCalculator.cs, 139](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L139) · [Yanal enerji oranının integral tanımı, Embrechts, s. 5](https://orbi.uliege.be/bitstream/2268/193820/1/Embrechts%20CFA2016_published.pdf#page=5)

### M05 · Hava yutuculuğunda nem yüz kat küçük kullanılıyor

**P1 · Deney ve bağımsız denklem.** 20 °C, %50 bağıl nem ve standart basınçta 8 kHz için motor **0,01358 dB/m**, referans denklem **0,10529 dB/m** verdi. 100 m’lik toplam ses yolunda fark yaklaşık **9,17 dB**. Uygulama nemi 100’e bölüyor, gevşeme frekansı denklemleri su buharı derişimini yüzde olarak bekliyor. Bantlar sıcaklık ve nem tablosuna karşı test edilmeli. [RayTracingService.cs, 26](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L26) · [ECMA-108, Ek A, A.1–A.2](https://www.ecma-international.org/wp-content/uploads/ECMA-108_5th_edition_december_2010.pdf#page=21)

### M06 · Yansıtıcının arkasındaki duvar geçerli yansımayı siliyor

**P1 · Deney.** Kaynak x=1 m, alıcı x=2 m, yansıtıcı x=0 düzlemindeyken birinci yansıma yolu 3 m, geliş zamanı yaklaşık 8,75 ms. Yansıtıcının arkasına x=−0,5 m’de bir duvar eklenince tek yansıma kayboldu. Ek duvar sesin fiziksel yolunda bulunmuyor. Sanal kaynaktan yapılan en yakın yüzey araması arka duvarı seçiyor. Önce aday yansıtıcıdaki kesişim bulunmalı, engel denetimi gerçek yolun iki parçasında yapılmalı. Aynı deneyde düz kenara doğrusal bir ara köşe eklemek de ilk üç köşeden çıkarılan normali bozup yansımayı sildi. [RayTracingService.cs, 592](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L592) · [RayTracingService.cs, 619](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L619)

### M07 · Açık modelde doğrudan ses, alıcının arkasındaki duvara bağlı

**P1 · Deney.** Kaynak x=1 m, alıcı x=2 m, alıcı yarıçapı 0,2 m. Sabit rastgelelik ayarıyla 20.000 ışın yalnızca doğrudan segment için çalıştırıldı. Arkada sadece x=0 duvarı varken **0 geliş**, alıcı ilerisinde x=10 duvarı da varken **200 geliş** bulundu. Kod bir sonraki duvar bulunamayınca aradaki alıcıyı sınamadan duruyor. Açık DXF modelinde doğrudan ses ve netlik ölçütleri etkilenebilir. Deneydeki sıfır yansıma ayarı ilk segmenti ayırmak için çekirdekte kullanıldı. Arayüzden başlatılan hesapta da aynı ilk segment işleniyor. [RayTracingService.cs, 796](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L796) · [RayTracingService.cs, 812](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L812)

### M08 · Nokta alıcı ve harita aynı yansımayı farklı ağırlıklandırıyor

**P1 · Deney ve kod.** 12 × 8 × 4 m kutuda kaynak (1, 1, 1), alıcı ve tek harita hücresi (4, 3, 1) m. 10.000 ışın, 1 m yarıçap, sabit tohum 123 ve birinci mertebe görüntü kaynakla 1 kHz C80 noktada **−1,635 dB**, hücrede **+0,260 dB** çıktı. Görüntü kaynak kapalıyken sırasıyla −1,644 ve −1,917 dB ölçüldü. Haritanın rastgele ışın sayısı azaltılırken ayna yansıması tam ışın sayısıyla ağırlıklandırılıyor. Örneğin 5.000 seçilince harita 1.000 ışın izliyor ve ayna bileşeni beş kat ağırlık alıyor. Ayrıca harita yalnız birinci mertebeyi eklerken ikinci mertebe seçildiğinde rastgele izleyici saf ikinci yansımayı da atlıyor. İki yola aynı fiilî ışın sayısı ve mertebe verilmeli. Tek deneydeki C80 farkı rastgele örneklemeden de pay içerir. [RayTracingService.cs, 346](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L346) · [RayTracingService.cs, 359](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L359) · [RayTracingService.cs, 739](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L739) · [RayTracingService.cs, 804](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L804)

### M09 · Saçılan enerji ayna bileşeninden düşülmüyor

**P1 · Kod ve denklem.** Yutuculuk α=0,20, saçılma payı s=0,50 için gelen enerjinin 0,80’i yansır ve ayna yönündeki pay 0,80 × 0,50 = **0,40** olur. Görüntü kaynak bu yola **0,80** verirken rastgele izleyici ayrıca saçılmış yolları işler. Tam saçılmada bile ayna katkısı kalır. Aynasal ve saçılmış paylar her yansımada aynı enerji bütçesinden ayrılmalı. Verilen oran tek yansıma içindir. [RayTracingService.cs, 743](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L743) · [RayTracingService.cs, 853](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L853)

### M10 · Geç yankıya geçerken kat edilen yolun hava kaybı taşınmıyor

**P2 · Kod ve denklem.** Kaydedilen tekil gelişler toplam yol için hava zayıflamasını alıyor. İstatistiksel kuyruğu başlatan enerji ise yalnız önceki yüzey çarpanlarını taşıyor. Sonraki söndürme duvar yutuculuğundan bulunan Eyring süresine bağlı. Motorun mevcut 8 kHz katsayısıyla bile 100 m yolun enerji çarpanı yaklaşık 0,73. Bu kayıp kuyruk başlangıcında hesaba girmiyor. Geçiş öncesi ve sonrası enerji aynı bütçeyle izlenmeli. Toplam RT üzerindeki büyüklük oda ve geçiş ayarına bağlıdır. [RayTracingService.cs, 75](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L75) · [RayTracingService.cs, 838](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L838) · [RayTracingService.cs, 897](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L897)

### M11 · Yakınsama testi koltuklarda ters yönlü hataları gizliyor

**P1 · Deney.** Ardışık iki çözümde A ve B alıcılarının çınlama süreleri sırasıyla (1, 2) s ve (2, 1) s yapıldı. Her koltukta **1 s fark** varken ortalama 1,5 s kaldı ve yakınsama denetimi “stabil” döndü. Diğer göstergeler sabit tutuldu. Her kaynak–alıcı çifti için fark ve veri kapsamı ölçülmeli. Özet en büyük sapmayı ve hangi koltukta olduğunu göstermeli. [ProjectWindowViewModel.Simulation.cs, 746](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L746) · [ProjectWindowViewModel.Simulation.cs, 815](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L815)

### M12 · Dikey DXF çokgeni yatay yüzeye dönüşüyor

**P1 · Deney.** 4 × 3 m düşey bir kapalı LWPOLYLINE, DXF’te yerel düzlemi tanımlayan (0, 1, 0) ekstrüzyon vektörüyle verildi. Aktarılan yüzeyin Z açıklığı **3 m yerine 0 m** çıktı. Yerel köşe koordinatları çizim koordinatlarına dönüştürülmüyor. Dönüşüm alan, hacim ve ışın hesabından önce yapılmalı. Aynı duvarı 3DFACE ve LWPOLYLINE biçiminde aktarmak eşdeğer sonuç vermeli. [DxfSurfaceParser.cs, 749](../../src/Kst.Acoustics.Core/Importing/DxfSurfaceParser.cs#L749) · [Autodesk LWPOLYLINE DXF tanımı](https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-DXF/files/GUID-748FC305-F3F2-4F74-825A-61F04D757A50.htm)

### M13 · Kapalı iç engel hava hacmine ekleniyor

**P1 · Deney.** 10 × 10 × 10 m odaya 2 × 2 × 2 m kapalı katı engel kondu. Net hava hacmi **992 m³** olmalı. Uygulama **1.008 m³** buldu ve sonucu kapalı ağ hacmi kabul etti. Ayrı kapalı bileşenlerin mutlak hacimleri birbirine ekleniyor. Dış kabuk ile iç katı, içerme ilişkisi ve nesne rolüyle ayırt edilmeli. Yan yana iki bağımsız mekân da ayrı bir kontrol örneği olarak korunmalı. [RoomVolumeCalculator.cs, 45](../../src/Kst.Acoustics.Core/Projects/RoomVolumeCalculator.cs#L45)

### M14 · Aynı panelin alanı CAD koordinatına göre değişiyor

**P2 · Deney.** 10 cm kenarlı kare orijinde 0,0100 m². Kare (4.000.000, 4.000.000) m ötelenince **0,01171875 m²** hesaplandı, hata yaklaşık %17,2. Bu hata metraj ve eşdeğer yutuculuk hesabına taşınabilir. Alan bir yerel başlangıç noktasına göre alınan kenar farklarıyla hesaplanmalı. Konum değişse de alan sabit kalmalı. [SurfaceTransformService.cs, 72](../../src/Kst.Acoustics.Core/Geometry/SurfaceTransformService.cs#L72) · [ProjectWindowViewModel.cs, 267](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.cs#L267)

### M15 · Kapalı L biçimli salonda sızdırmazlık testi dışarıdan başlıyor

**P2 · Deney.** 6 × 6 m dış ölçülü, kolları 1 m genişliğinde ve 3 m yüksekliğinde L biçimli kapalı modelin hacmi 33 m³. Kaynak seçilmediğinde varsayılan merkez (3, 3, 1,5) salonun boş çentiğinde kaldı. Test sıfır yansımada kaçak bildirdi. Başlangıç noktası içeride doğrulanmalı. Işın denemesi ile kenarların kapalı olup olmadığı ayrı sonuçlar olarak gösterilmeli. [LeakTestService.cs, 85](../../src/Kst.Acoustics.Core/Validation/LeakTestService.cs#L85) · [RoomVolumeCalculator.cs, 34](../../src/Kst.Acoustics.Core/Projects/RoomVolumeCalculator.cs#L34)

### M16 · İç panel eklemek oda hacmini ve dışarıdaki kaynak denetimini bozuyor

**P1 · Deney.** Aynı 33 m³ L salonda (5, 5, 1) m’deki dış kaynak başlangıçta simülasyonu engelledi. Tavan paneli üretildikten sonra kabuk testi iç yüzeyi de hesaba kattı, hacim **108 m³** sınır kutusu tahminine döndü ve aynı dış kaynakla simülasyon etkinleşti. İç paneller ışınları yansıtabilir. Kabuk kapanışını, hava hacmini ve oda içi denetimini belirleyen yüzeylerin rolü ayrıca saklanmalı. [ProjectWindowViewModel.cs, 353](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.cs#L353) · [ProjectWindowViewModel.Simulation.cs, 900](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L900) · [ProjectWindowViewModel.Panels.cs, 584](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L584)

### M17 · Tavan paneli, köşe sırası yüzünden zemine yerleşiyor

**P1 · Deney.** 10 m yüksekliğindeki kutuda tavanın normali aşağı, zeminin normali yukarı bakarken otomatik hedef zemin oldu. 0,5 m sarkmalı panel **z=9,5 m yerine z=0,5 m** konumlandı. Yüzeyi sırf normalin işaretine göre seçmek yerine yataylık, diğer yüzeylere göre kot ve odanın iç tarafı birlikte kullanılmalı. [PanelHedefDetector.cs, 63](../../src/Kst.Acoustics.Core/Geometry/PanelHedefDetector.cs#L63)

### M18 · Dikdörtgen olmayan tavanda panel alanı tavanı aşıyor

**P2 · Deney.** Köşeleri (0, 0), (4, 0), (0, 4) m olan 8 m² üçgen tavan elle hedef seçildi. 2 m şeritlerle toplam **11,92 m²** panel üretildi ve üç panel köşesi sınır dışında kaldı. Yerleşim hedefin çevreleyen dikdörtgeninden üretiliyor. Şeritler hedef poligonuyla kesiştirilmeli ve kenar boşluğu gerçek sınırdan ölçülmeli. [PanelYerlesimServisi.cs, 195](../../src/Kst.Acoustics.Core/Geometry/PanelYerlesimServisi.cs#L195)

### M19 · Ayna analizinde fiziksel olarak olanaksız yansımalar sayılıyor

**P1 · Deney.** x=0 düzlemindeki 10 cm ayna y=0 çevresinde, kaynak (1, 0, 0) m, alıcı yüzey x=1 ve y≈10 m çevresinde. Gerçek aynasal yansıma noktası y≈5 m’de, aynanın dışında. Buna rağmen **2.000 ışından 1.339’u** alıcıya isabet etti. Yansımadan sonra kod %65 olasılıkla alıcıdan bir nokta seçip ışını ona yönlendiriyor. Ayna analizinde yansıma yasası ve yüzey içi kontrolü zorunlu olmalı. Bu bulgu ayna sekmesindeki görsel analize aittir. [LightTracingService.cs, 178](../../src/Kst.Acoustics.Core/Simulation/LightTracingService.cs#L178) · [ProjectWindow.axaml, 926](../../src/Kst.Acoustics.App/Views/ProjectWindow.axaml#L926)

### M20 · Hoparlör eğimindeki 0,01° değişiklik yönlülük tablosunu 90° döndürüyor

**P2 · Deney.** Asimetrik hoparlörde azimut ve eksen etrafı dönüş 0°, ışın yönü +Y. Eğim 71,80°’den 71,81°’ye geçince aynı ışın için tablodaki (θ, φ) **(90°, 0°)’den (90°, 90°)’ye** sıçradı. Yerel eksen oluşturulurken başvuru ekseni eşikte değişiyor. Hoparlörün yerel eksenleri açılardan sürekli bir dönüşle oluşturulmalı. Etki yönler arasında duyarlılığı farklı olan hoparlörlerde işitilebilir. [RayTracingService.cs, 527](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L527)

### M21 · Örnekleme sınırının üstündeki oktav geniş bant ses üretiyor

**P2 · Deney.** 8 kHz örneklemeli ses dosyasında en yüksek temsil edilebilir frekans 4 kHz. Buna rağmen 8 kHz oktav filtresi giriş darbesini olduğu gibi geçirdi. Temsil edilemeyen banda ayrılan enerji çıkışa başka frekanslarda eklenebilir. İlgili bant atlanmalı veya ses uygun örnekleme hızına dönüştürülmeli. [OctaveBandFilter.cs, 26](../../src/Kst.Acoustics.Core/Simulation/OctaveBandFilter.cs#L26) · [AuralizationService.cs, 15](../../src/Kst.Acoustics.Core/Simulation/AuralizationService.cs#L15)

### M22 · Sahne desteğinde veri eksikliği ölçülmüş değer görünüyor

**P2 · Deney ve kod.** Yalnızca doğrudan geliş varken STearly ve STlate göstergeleri **−99 dB** döndürdü. Arayüz bu özel sayıyı gerçek sonuç gibi yazıyor. Ayrıca tam 100 ms’deki bir geliş her iki zaman penceresine dâhil olabiliyor. Tanımsız ve ölçüm alt sınırındaki değerler ayrı gösterilmeli, ortak sınırın hangi pencereye ait olduğu tek biçimde tanımlanmalı. [AcousticParameterCalculator.cs, 75](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L75) · [AcousticParameterCalculator.cs, 175](../../src/Kst.Acoustics.Core/Simulation/AcousticParameterCalculator.cs#L175)

### M23 · Salon aktarımında net hava hacmi sıfırlanınca brüt hacim geri geliyor

**P2 · Deney.** Eski tip M51 salon modelinde 10 × 10 × 3 m hacmin tümünü dolduran sahne girildi. Hava hacmi sıfır olduğundan kullanıcıya model geometrisi bildirilmeliydi. Hesap taban alanı × salon yüksekliği değerine geri dönerek **300 m³** verdi ve M01 aktarımı bu değeri kabul etti. Katı hacimler biliniyorken fiziksel olarak geçersiz net sonuç, ayrı bir doğrulama hatası olmalı. [SalonHacimServisi.cs, 81](../../src/Kst.Acoustics.Core/Salon/Services/SalonHacimServisi.cs#L81) · [SalonImporter.cs, 33](../../src/Kst.Acoustics.Core/Salon/Services/SalonImporter.cs#L33)

### M24 · Delikli yüzey üçgenleştirilince alan büyüyor

**P2 · Çekirdek deneyi.** 10 × 10 m dış sınır ve ortada 4 × 4 m boşluk için üçgen alanları **84 m² yerine 140 m²** toplandı. Bu, delikli yüzeyin ışın motorundaki iç gösterimine doğrudan verilen örnektir. Normal proje ekranı sonlu olmayan köşe ayırıcılarını reddedebildiği için bu gösterimin her DXF yolundan ulaşılabildiği doğrulanmadı. Delikli poligon üçgenleştirmesinde alan korunumu ve boşluğa düşen ışın kontrolü eklenmeli. [RayTracingService.cs, 1290](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L1290) · [RayTracingService.cs, 1378](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L1378) · [ProjectWindowViewModel.Simulation.cs, 894](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L894)

### M25 · Boş sonuçta bas ve tiz oranları sıfır gösteriliyor

**P2 · Deney.** Hiç ses gelişi olmayan bir kaynak–alıcı çifti açıldığında ekranda aynı anda **“BR: 0,00 | TR: 0,00”** ve **“0 geliş — RT60 hesaplanamadı”** çıktı. Bas ve tiz oranlarının paydasındaki orta frekans RT değerleri bilinmiyor. Sıfır burada fiziksel bir orandır ve veri yokluğunu temsil edemez. Gerekli bantlardan biri eksikse oranlar tanımsız olarak taşınıp “—” gösterilmeli. [AcousticParameters.cs, 63](../../src/Kst.Acoustics.Core/Simulation/AcousticParameters.cs#L63) · [ProjectWindowViewModel.Results.cs, 490](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Results.cs#L490)

### Sağlama örnekleri

- **Erken ve geç enerji ayrımı.** 0, 40 ve 100 ms’de sırasıyla 4, 2 ve 1 birim enerji verildi. 500 Hz’de program ve elle hesap uzlaştı. Merkez zaman Ts = (4 × 0 + 2 × 40 + 1 × 100) / 7 = **25,7143 ms**, C50 = C80 = 10 log₁₀(6 / 1) = **7,7815 dB**, D50 = 6 / 7 = **%85,7143**. Böylece M04’teki hata, erken/geç enerji hesabının tümüne genellenmeden LF/LFC’ye kadar daraltıldı.
- **Proje kaydı.** Depoda gerçek kullanıcıya ait bir `.e4p01` örneği bulunmadığından 10 m kenarlı sentetik kutu kullanıldı. Normal proje kayıt hizmetiyle gerçekleştirilen kaydet–aç–kaydet–aç zincirinde **6 yüzey, 1 kaynak, 1 alıcı ve 1.000 m³ hacim** korundu. Yüzey kimlikleri ve köşeleri, iki noktanın bilgileri, kategori malzemesi ve tekil yüzeyin özel malzemesi aynı kaldı. Her iki açılış da ana dosyadan gerçekleşti.
- **İncelemenin sınırı.** IACC mono alıcıda tanımsız bırakılıyor. Birim dönüşümü G ses gücü göstergesinin referans yarıçapında mevcut. Bu iki özellik ve yukarıdaki kontroller, her geometri ve bantta saha doğruluğunun kanıtı sayılmamalı. Özellikle harita, STI ve geç yankı için düzeltmelerden sonra bağımsız referans oda ve ölçülmüş darbe yanıtı ile karşılaştırma gerekli.

## 2. Program davranışı ve dosya işlemlerinde bulunan hatalar

### U01 · Panel temizleme, DXF’ten gelen özgün yüzeyi siliyor

**P1 · Deney.** Üretilmiş paneli ve panel ayarı olmayan iki yüzeyli projede, DXF kökenli bir yüzeyin kategorisi TAVAN-PANEL yapıldı. “Panelleri temizle” sonrasında kayda gidecek yüzey sayısı **2’den 1’e** indi, özgün yüzeyin kimliği kayboldu. Temizleme üç sabit katman adını kullanıyor. Üretim ve temizleme işlemleri yalnız M01’in ürettiği panel kimliklerine uygulanmalı. Aynı adlı CAD katmanı olan projenin aç–temizle–kaydet testi buna karşı koruma sağlar. [ProjectWindowViewModel.Panels.cs, 526](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L526) · [ProjectWindowViewModel.Panels.cs, 571](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L571) · [ProjectWindowViewModel.FileOps.cs, 182](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.FileOps.cs#L182)

### U02 · Eski simülasyon güncel proje için “UYGUN” sonucu veriyor

**P1 · Deney.** Hesaptan sonra oda hacmi 100 m³’ten 125 m³’e değiştirildi. Aynı rapor hem **“ESKİ — girdiler değişti”** hem de **“DURUM: UYGUN”** yazdı. Hedef yeni hacimden geliyor, sonuç eski hesapta kalıyor. Uygunluk yalnız aynı girdilerle elde edilmiş sonuç ve hedef arasında değerlendirilmeli. Eski rapor açılacaksa kendi hesap tarihindeki hacim ve ayarlarla gösterilmeli. [ProjectWindowViewModel.Reporting.cs, 30](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L30) · [ProjectWindowViewModel.Reporting.cs, 40](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L40) · [ProjectWindowViewModel.Reporting.cs, 135](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L135)

### U03 · 500 Hz tek başına iki bantlı uygunluk kararı verdiriyor

**P1 · Deney.** 500 Hz’de RT=1,00 s bırakılıp 1 kHz verisi kaldırıldığında rapor **“ORTALAMA RT60 (500-1k Hz): 1,00 s”** ve **“UYGUN”** yazdı. Aynı veride çekirdeğin orta frekans sonucu tanımsızdı. Kaynak–alıcı çifti bazında iki bandın birlikte geçerli olduğu doğrulanmalı. Eksik koltuklar ve bantlar raporda görünmeli, uygunluk için gereken kapsam açıkça tanımlanmalı. [ProjectWindowViewModel.Reporting.cs, 105](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L105) · [ProjectWindowViewModel.Reporting.cs, 118](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L118) · [AcousticParameters.cs, 51](../../src/Kst.Acoustics.Core/Simulation/AcousticParameters.cs#L51)

### U04 · Proje değiştirildiğinde önceki sızdırmazlık sonucu yeni projeye yazılıyor

**P1 · Deney.** Kapalı küp A’da testi başlatıp bitmesini beklemeden L biçimli B projesine geçildi. B ekranında A’ya ait **“12 ışın … sızdırmaz”** özeti ve **263 yol noktası** göründü. B tek başına aynı sonucu vermiyordu. Her çalışma proje kimliği ve geometri sürümüyle ilişkilendirilmeli. Eski işlem tamamlanırsa sonucu yeni ekrana uygulanmamalı. [MainWindowViewModel.Tools.cs, 35](../../src/Kst.Acoustics.App/ViewModels/MainWindowViewModel.Tools.cs#L35)

### U05 · Yüzeye yakalama kapalı salonun dışına kaynak koyuyor

**P2 · Deney.** 6 × 6 m dış ölçülü, kolları 1 m olan L zemin seçilip kaynak yüzeye yakalandı. Üretilen nokta **(2,3333, 2,3333, 0,1) m** oldu ve oda içi denetimi dışarıda olduğunu doğruladı. Köşelerin aritmetik ortalaması içbükey çokgenin dışında kalabiliyor. Seçilen yüzey üzerinde içeride olduğu doğrulanmış bir nokta kullanılmalı. İki normal yönü de başarısız olduğunda yerleştirme durmalı. [MainWindowViewModel.Points.cs, 243](../../src/Kst.Acoustics.App/ViewModels/MainWindowViewModel.Points.cs#L243) · [MainWindowViewModel.Points.cs, 260](../../src/Kst.Acoustics.App/ViewModels/MainWindowViewModel.Points.cs#L260)

### U06 · Panel geometrisi ve malzeme listesi farklı yüzeyler gösteriyor

**P2 · Deney ve kod.** Özgün yüzeyin silindiği örnekte yüzey kimliği modelden kalktıktan sonra malzeme tablosundaki satırı hâlâ duruyordu. Aynı güncelleme yolunda yeni üretilen paneller için de yüzey listesi yeniden kurulmuyor. Geometri ve atama tablosu aynı güncellemede yenilenmeli. Tablodaki her kimlik modeldeki tam bir yüzeye karşılık gelmeli. [ProjectWindowViewModel.Panels.cs, 588](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L588) · [ProjectWindowViewModel.SurfaceMaterials.cs, 141](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L141) · [ProjectWindowViewModel.SurfaceMaterials.cs, 154](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L154)

### U07 · Taşınan panelin konumu sonraki düzenlemede geri alınıyor

**P2 · Deney.** Üretilmiş panel +0,30 m taşındıktan sonra açısı düzenlendi. Panelin merkez X koordinatı sırasıyla **3,00 → 3,30 → 3,00 m** oldu. Taşıma çalışan yüzeyi değiştiriyor. Açı düzenlemesi paneli önceki yapılandırmadan yeniden üretiyor. Öteleme panelin kalıcı tanımına uygulanmalı ve kaydet–aç sonrasında da aynı konum korunmalı. [ProjectWindowViewModel.Transform.cs, 201](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Transform.cs#L201) · [ProjectWindowViewModel.Panels.cs, 584](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L584)

### U08 · Yeni panel kategorisinde malzeme değiştirmek sonucu eskimiş işaretlemeyebiliyor

**P2 · Kod ve olay zinciri.** İlk açılışta oluşturulan kategorinin malzeme değişikliği projeyi kaydedilmemiş ve simülasyonu eski işaretliyor. Panel üretiminden sonra eklenen kategori aynı işlemde yalnız malzeme durum yazısını yeniliyor. Proje kaydedildikten ve yeniden hesaplandıktan sonra bu kategoriyi düzenlemek kullanıcıya yeni kayıt veya hesap gerektiğini bildirmeyebilir. Kategori oluşturmanın iki yolu da aynı değişiklik işlemini çalıştırmalı. [ProjectWindowViewModel.cs, 63](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.cs#L63) · [ProjectWindowViewModel.Panels.cs, 776](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Panels.cs#L776) · [ProjectWindowViewModel.SurfaceMaterials.cs, 294](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L294)

### U09 · Bulunamayan malzeme kimliğinde ekran ve simülasyon ayrışıyor

**P1 · Deney ve kod.** Projenin yüzeye özel malzeme kimliği kütüphanede yokken kategori malzemesi cam seçildi. Ekran cam gösterdi ve özel atamayı yok saydı, kayıt eksik kimliği korudu. Işın motoru aynı kimliği çözemeyince varsayılan çıplak betonu kullanıyor. Eksik atama yüzey adıyla bildirilmeli. Kullanıcının gördüğü ve her hesabın aldığı etkin malzeme aynı olmalı. [ProjectWindowViewModel.SurfaceMaterials.cs, 261](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L261) · [RayTracingService.cs, 1541](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L1541)

### U10 · Güven puanı geçerli yüzey bazlı atamaları hesaba katmıyor

**P2 · Kod ve denklem.** Bütün yüzeylere tek tek özel malzeme verilse bile kategori varsayılanda bırakılırsa denetim kategori atama oranını %0 sayabiliyor. Varsayılanların sonucu baskıladığı uyarısı ve **18 puanlık kesinti** oluşabiliyor. Etkin malzemesi çözümlenmiş yüzey sayısı ve alanı ölçülmeli. Bilerek kullanılan beton ile çözülemeyen atama ayırt edilmeli. [SimulationReliabilityReport.cs, 94](../../src/Kst.Acoustics.Core/Simulation/SimulationReliabilityReport.cs#L94) · [ProjectWindowViewModel.Simulation.cs, 779](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L779)

### U11 · Dışa aktarılan DXF çizim birimini kaybediyor

**P2 · Deney.** Metre cinsinden 2 m’lik yüzey dışa aktarılıp geri okundu. Okuyucu **birim algılanmadı** bildirdi ve kullanıcı seçimi öncesinde varsayılan birimi mm olarak taşıdı. Kendi programıyla dosya alışverişi yapan kullanıcı tekrar birim seçiyor. Yanlış seçim uzunluğu 1.000 kat değiştirebilir. DXF başlığına projenin $INSUNITS değeri yazılmalı ve m, cm, mm için gidiş–dönüş sınanmalı. [DxfExportService.cs, 11](../../src/Kst.Acoustics.Core/Exporting/DxfExportService.cs#L11)

### U12 · Türkçe ondalık virgülü ölçek kutusunda reddediliyor

**P2 · Deney.** Türkçe bölge ayarında **1,5** reddedildi, **1.5** aynı projede kabul edildi. Kullanıcı arayüzünde ondalık ayracı Türkçe sayı biçimiyle uyumlu okunmalı. Ölçek girdisinde binlik gruplama belirsizliğine izin verilmemeli. [MainWindowViewModel.Tools.cs, 99](../../src/Kst.Acoustics.App/ViewModels/MainWindowViewModel.Tools.cs#L99)

### U13 · Sonuç oluşmadan rapor dışa aktarılabiliyor

**P3 · Komut deneyi ve kod.** Simülasyon çalıştırılmamış projede dışa aktarma komutu etkin. İçeriği **“Simülasyon sonuçları üretildikten sonra rapor oluşturulur.”** olan alan doğrudan dosyaya yazılıyor ve işlem başarılı olarak bildiriliyor. Komutun etkinliği ve metni ekran modeliyle doğrulandı, işletim sisteminin kayıt penceresi otomatik kullanılmadı. Geçerli rapor üretildiğinde dışa aktarma etkinleşmeli. [ProjectWindowViewModel.Reporting.cs, 17](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L17) · [ProjectWindowViewModel.Reporting.cs, 173](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Reporting.cs#L173)

### U14 · Geçersiz hoparlör dosyası geçerli bir model olarak içe aktarılıyor

**P2 · Deney.** Yalnız “not a speaker file” satırını içeren dosya **Unknown Unknown** adı ve sekiz bantta her yönde 0 dB fark ile kabul edildi. Bir banttaki eksik veri de o bandı yönsüz modele dönüştürebiliyor. Özel hoparlör kullanacağını düşünen kullanıcı farkında olmadan her yöne eşit yayan kaynakla hesap yapıyor. Dosya yapısı ve bant boyutları doğrulanmalı, eksik bantlar açıkça belirtilmeli. [ClfParser.cs, 111](../../src/Kst.Acoustics.Core/Importing/ClfParser.cs#L111) · [LoudspeakerLibraryWindowViewModel.cs, 42](../../src/Kst.Acoustics.App/ViewModels/LoudspeakerLibraryWindowViewModel.cs#L42)

### U15 · Geçerli 32 bit PCM WAV dosyası sessizlik olarak okunuyor

**P2 · Deney.** Her biri +0,5 genlikte 16 örnek taşıyan 32 bit tamsayı PCM WAV verildi. Okuyucu tüm örnekleri **0** döndürdü. Seslendirme böyle bir kaynakla sessiz sonuç üretebilir. Tamsayı PCM32 için doğru dönüşüm kullanılmalı. Desteklenmeyen kodlama varsa dosya başında kullanıcıya gösterilmeli. [AuralizationService.cs, 244](../../src/Kst.Acoustics.Core/Simulation/AuralizationService.cs#L244)

### U16 · Ayna hesabı hatada çalışıyor durumunda kalabiliyor

**P3 · Kod ve olay zinciri.** Arayüz hesap başlamadan meşgul işaretini açıyor. Arka plan hesabında hata olursa bu işareti kapatan satıra ulaşılamıyor. Uzun ayna hesaplarında kullanıcı iptali de bulunmuyor. Tamamlanma, hata ve iptalde aynı kapanış işlemi çalışmalı. Geometri işlem başında sabitlenmeli ve hata metni kullanıcıya gösterilmeli. [ProjectWindowViewModel.LightTracing.cs, 96](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.LightTracing.cs#L96) · [ProjectWindowViewModel.LightTracing.cs, 115](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.LightTracing.cs#L115)

## 3. Daha hızlı ve kolay kullanım için tavsiyeler

| Öncelik | Değişiklik | Kullanıcıya etkisi ve doğrulama |
|---|---|---|
| 1 | **Malzeme değiştirmeyi hızlandırın.** Yüzeyleri kimlik ve kategoriye göre indeksleyin. Tek kategori değiştiğinde yalnız o kategorideki, özel malzemesi olmayan satırları birlikte güncelleyin. | Aynı makinede tek kategorili üçgen modelde 1.000 yüzey **4,2 ms**, 5.000 yüzey **84,7 ms**, 10.000 yüzey **250,0 ms** sürdü. Bunlar Debug derlemesinde, ekran çizimi hariç, bir ısınma turundan sonra üç değişikliğin ortancasıdır. İlk kabul hedefi 10.000 yüzeyde yayımlama derlemesinde değişikliklerin %95’inin 100 ms altında tamamlanması olabilir. |
| 2 | **Haritada yalnız ışına yakın hücreleri sınayın.** Yatay haritanın yüksekliği ve alıcı yarıçapı ile kesişen ışın parçalarını seçin, ardından yakın hücreleri tarayın. Hücrenin içeride olup olmadığını denetlerken mevcut üçgen uzamsal indeksini kullanın. | Bugün her ışın parçası tüm etkin hücreleri dolaşıyor. Örneğin 1.000 harita ışını × 20 parça × 10.000 hücre, bir kaynak için yaklaşık **200 milyon** aday denetimi anlamına gelir. Bu bir işlem sayısı örneğidir. Aynı tohum ve geometride çıktıyı koruyarak süreyi, bellek tüketimini ve değişen hücre sayısını karşılaştırın. |
| 3 | **İki çözüm seçeneğini aynı ekranda sunun.** “Hızlı önizleme” seyrek harita ve düşük ışın sayısı kullansın. “Rapor hesabı” seçilen tam çözünürlükte çalışsın. Harita aşaması hücre veya kaynak bazında ilerleme ve iptal sunsun. | Kullanıcı paneli 30 cm oynatınca tasarım etkisini hızla görür. Önizleme, rapor ve geçmiş sonuçlar görünür biçimde etiketlenirse düşük çözünürlükle teslim riski de azalır. Rapor hesabına geçerken önceki ayarlar ve seçili koltuk korunmalı. |
| 4 | **Geometriyi yalnız geometri değişince yeniden hazırlayın.** Kabuk kapanışı, üçgenler ve uzamsal indeks için ayrı bir geometri sürümü tutun. Malzeme ve çevre ayarlarını bağımsız güncelleyin. | Sıcaklık veya ışın sayısı düzenlendikçe yeniden yapılan tam kabuk taraması önlenir. Büyük projede sıcaklık değiştirildiğinde geometri hazırlama sayısı ve arayüzün yanıt süresi ölçülebilir. Bu hızlandırma, iç panel ile oda kabuğu ayrımı yapıldıktan sonra uygulanmalı. |
| 5 | **DXF açıldığında tek sayfalık model kontrolü gösterin.** Çizim birimi, metreye çevrilmiş dış ölçüler, net hava hacmi, hacmin nasıl bulunduğu, açık kenarlar ve dışarıda kalan noktalar bir arada görünsün. Sorun satırına tıklamak ilgili yüzeyi veya noktayı 2B/3B görünümde seçsin. | “Kaynak dışarıda” uyarısından problemli kaynağa tek tıkla gidilir. Birimsiz dosyada kullanıcı 12 m’lik salonu 12 mm olarak kabul etmeden önce boyutu görür. Sınır kutusu tahminiyle hesaplanan hacim, açık bir onay ve düzeltme alanıyla gösterilebilir. |
| 6 | **Panel ve malzemeyi modelden düzenleyin.** Her seçili yüzeyde ad, alan, etkin malzeme, bu malzemenin geldiği yer ve yüzeyin kökeni görünsün. Panel silme, taşıma ve açı değişimi için önizleme ve tek adımlı geri al sunun. | Kullanıcı CAD’den gelen yüzeyle uygulamanın ürettiği paneli ayırt eder. Çoklu seçimden aynı malzemeyi atayıp etkisini Sabine tablosunda ve modelde birlikte görür. Testte özgün yüzey sayısı ve taşınan panelin konumu korunmalı. |
| 7 | **Sonuç ekranında kararın dayanağını gösterin.** Seçili koltukta son hesap zamanı, eksik bantlar, RT’nin dayandığı T30/T20/EDT, gözlenen düşüş ve kararı engelleyen neden görünmeli. Harita hücresi tıklanınca o koordinattaki ayrıntılar açılmalı. | Kullanıcı sayısal değerin hangi veriyle üretildiğini raporu açmadan anlar. Geçersiz veya eski sonuçta yalnız “yeniden hesapla” ya da “eksik bantları incele” eylemi öne çıkar. Uygunluk yazısı kullanılan kapsama ve güncel girdilere bağlı olur. |
| 8 | **Sık kullanılan dosya ve iş akışını kısaltın.** M01 proje dosyası için `.e4p01` çift tıklama ve sürükle–bırak girişlerini, son projeler listesini ve birimle kaydedilen DXF dışa aktarımını aynı açma yoluna bağlayın. Normal çalışma sırası “Model → Malzemeler ve noktalar → Hesap → Rapor” olarak izlenebilsin. | Kaydedilmiş bir salon tek hareketle açılır. Yeniden açma son seçili alıcıya ve görünüme döner. Gelişmiş hesap ayarları ve mevcut sekmeler deneyimli kullanıcı için doğrudan erişilebilir kalır. |

Hız ölçümünün ilgili döngüleri [yüzey malzemesi güncellemesi](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.SurfaceMaterials.cs#L294), [ışın–alıcı denetimi](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L808), [harita iç mekân testi](../../src/Kst.Acoustics.Core/Simulation/RayTracingService.cs#L421) ve [simülasyon ön kontrolünde](../../src/Kst.Acoustics.App/ViewModels/ProjectWindowViewModel.Simulation.cs#L870) görülebilir.

**Önerilen uygulama sırası.** İlk sürümde özgün yüzey kaybını ve hatalı uygunluk kararlarını kapatın. İkinci adımda yüzey malzemesi, oda kabuğu, RT/STI ve nokta–harita tutarlılığını yukarıdaki sayısal örneklerle sabitleyin. Ardından aynı örnekleri koruyarak malzeme ve harita işlemlerini hızlandırın. Son kullanıcı için en hızlı kazanım, hatalı yüzeye veya koltuğa tek tıkla giden model kontrol ekranıdır.
