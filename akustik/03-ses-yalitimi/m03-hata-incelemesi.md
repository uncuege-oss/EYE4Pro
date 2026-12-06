# M03 Ses Yalıtımı ve Duvar Paneli — hesap ve kullanım incelemesi

**4 Aralık 2026 · EYE4PRO Acoustics · Windows Debug derlemesi 1.05**

## Uygulanan düzeltmeler · 4 Aralık 2026

Aşağıdaki tablo güncel uygulamayı özetler. Devamındaki sayısal örnekler ve kaynak satırları ilk incelemeyi belgeler.

| Bulgular | Uygulanan değişiklik |
|---|---|
| M01–M05, M14–M15, M18–M19 | Ortak girdi doğrulaması, bitişik iç boşlukların birleştirilmesi, kısmi dolgunun gerçek kalınlığı, dikme aralığına göre paralel iletim ve pasiflik denetimi. Çok yapraklı model her iç kaviteyi ayrı hava yayı olarak kullanıyor. Kritik frekanslar katman sırasıyla gösteriliyor. Saf TMM ve hibrit yöntem, mekanik iletim kapsamını açıklıyor. |
| M06–M08, M16–M17 | Birleşik homojen katmanlar tek parça olarak çözülüyor. Bitişik elastik katılarda tam bağlı arayüz varsayımı kullanılıyor. Tam TMM hesabı bant içi enerji ortalaması ve açısal yakınsama denetimi yapıyor. Yüksek kayıplı yığınlar saçılma zinciriyle çözülüyor. JCA uzunlukları bağımsız belirleniyor ve kullanılan değerler raporlanıyor. |
| M09–M13 | Kompozitte zorunlu bileşen bandı eksikse birleşik bant üretilmiyor. Sonlu ISO bantları 0,1 dB’ye indiriliyor. Rw arama sınırı veriden türetiliyor. STC ve OITC ayrı bant kapsamlarıyla hesaplanıyor. A ağırlıklı OITC hesabı Riverbank örneklerinde **24** ve **29** verdi. [E1332-22 atıflı ikinci ölçüm](https://www.clarkdietrich.com/sites/default/files/media/documents/TL24-317.pdf#page=13) |
| U01–U06, U09 | `.e4p03` kaydı sistemi, alternatifleri ve kompozit tasarımı yedekli saklıyor. Kayıtlı duvar JSON’u açılabiliyor. Kapatma ve yeni proje kaydedilmemiş değişikliği soruyor. Rapor adı ve gövdesi dosya seçicisi açılmadan aynı sonuçtan hazırlanıyor. Favoriler seçili katmanı değiştirmiyor. Yerleşik fiziksel veriler kullanıcı kopyasında düzenleniyor. |
| U07–U08, U10–U15 | Excel ve CSV aktarımı JCA alanlarını koruyor ve sorunlu satırları bildiriyor. Tek katman türü seçimi ve mm giriş kutusu çelişkili girdi yollarını kaldırıyor. Grafik tüm görünen eğrilerle ölçekleniyor. Rapor girdileri ve kompozit ayrıntıları taşıyor. Dosya hataları ekranda gösteriliyor. Alternatiflere ad ve yöntem bilgisiyle erişiliyor. |
| U16 ve kullanım önerileri | İptal edilebilir arka plan önizlemesi, hazır duvar ve açıklık örnekleri, son projeler, malzeme arama, katman çoğaltma ve sıralama, geri alma/yineleme, genişletilebilir grafik ve ölçülmüş bantlarla kompozit alan hesabı eklendi. Alan değişikliklerinde bileşen eğrileri yeniden kullanılıyor. |

**Hız ölçümü.** Aynı Release derlemesinde 4–12–4 cam önizlemesi ortalama **0,91 ms**, yakınsama denetimli tam hesap **320,12 ms** sürdü. Sekiz bileşenli, her birinde 12 katman bulunan sentetik hibrit kompozitte tüm eğrileri tekrar çözmek **2.169,75 ms** sürdü. Hesaplanmış eğrileri alanla yeniden ağırlıklandıran 100 çağrının ortalaması **0,059 ms** oldu. 500 Hz birleşik sonuç farkı **0 dB**. Ölçümler çekirdek hesap süresini kapsıyor.

**Doğrulama.** Release derlemesinde **203 xUnit testi, 800 konsol senaryosu ve 17 ekransız Avalonia kontrolü** geçti. 700 ve 1.100 birim genişlikte grafik, malzeme seçimi, 0,5 ve 710 mm girişleri, önizleme ve tam hesap doğrulandı. Dosya komutlarında geçici dosya seçicisiyle kayıt, geri açma, eski duvar JSON’u, rapor ve bozuk Excel iş akışları sınandı. Kaydedilmemiş bir projeyi kapatırken iptal ve kaydetmeden çık seçenekleri çalıştı. Arayüz koşusunda veri bağlama uyarısı görülmedi.

**Model sınırları.** Tam TMM hesabı izotrop, tam bağlı elastik katı varsayımını kullanır. Frekansa bağlı viskoelastik malzemeler ve saha bağlantıları için ölçüm verisi gerekir. Mekanik köprü katsayılarının saha ölçümleriyle kalibrasyonu ayrı bir çalışmadır. Dinamik rijitlik malzeme değişiminde korunur ve raporda açıklayıcı veri olarak görünür.

## İlk incelemenin bulguları

Aynı 100 mm hava boşluğunu iki satırda tanımlamak ampirik Rw’yi 10 dB düşürdü. Kompozit hesapta bir elemanın bantları eksik olduğunda, toplam yalıtımın olduğundan yüksek görünmesi mümkün. Programda pencere kapanınca düzenlenebilir tasarım kayboluyor. Karşılaştırma, kompozit ve rapor komutları da son düzenlemeden önceki hesabı alabiliyor.

İnceleme hesap motorunu, M03 penceresini, malzeme aktarımını ve metin raporunu kapsıyor. **107/107 xUnit testi ve 800/800 konsol senaryosu geçti.** Konsol paketinde 16 M03 hesap senaryosu, ayrıca CSV ve ortak dosya yedekleme kontrolleri vardı. Ek deneylerde gerçek Avalonia denetimleri ekransız çalıştırıldı ve dosya seçicisine geçici yollar verildi. Sayısal karşılaştırmalar sentetik girdilere ve belirtilen yayımlanmış ölçüme dayanıyor. Yerel Windows dosya seçicisi, kurulu dağıtım paketi ve genel laboratuvar kalibrasyonu bu koşunun dışında kaldı. [M03 regresyonları](../../src/Kst.Acoustics.Tests/Program.cs#L165) · [Dosya regresyonları](../../src/Kst.Acoustics.Tests/ModuleAuditRegressionTests.cs#L22)

**35 bulgu.** Matematiksel hesaplarda 19, program davranışında 16 bulgu var. Bunların 18’i P1, 16’sı P2 ve biri P3. P1 güvenilir sonucu, tasarım kararını veya düzenlenebilir veriyi etkiler. P2 belirli bir model ya da iş akışını etkiler. P3 sunum ve gezinme kusurudur. *Deney* çalıştırılan örneği, *kod incelemesi* etkiyi gösteren kaynak yolunu, *model sınırı* yöntemin varsayımını belirtir.

## 1. Matematiksel hesaplar

| Aşama | M03’ün uyguladığı yöntem | Doğrulama |
|---|---|---|
| Ampirik iletim kaybı | Yüzey kütlesi ρt, kütle kanunu, kritik frekans çukuru, çift cidarda kütle–hava–kütle rezonansı ve paralel mekanik iletim | Boşluk bölme, sıra ters çevirme, dikme aralığı, pasiflik, üç yaprak |
| Transfer matrisi (TMM) | Hava ve JCA eşdeğer akışkan matrisleri, elastik katı matrisi ve 0–78° aralığında ağırlıklı iletim katsayısı | Katman bölme, 19–1.441 açı örneği, bant içi tarama, yüksek kayıplı yığın |
| Hibrit | 300 Hz’e kadar TMM, 700 Hz’den itibaren ampirik sonuç, arada dB cinsinden yumuşak geçiş | Bağlantı ayarının bantlara etkisi ve iki yöntemin girdi sorunları |
| Tek sayı ve kompozit | ISO 717-1 referans eğrisi, C ve Ctr, tahmini STC ve OITC, alan ağırlıklı iletim enerjisi | 32 dB sınırı, yayımlanmış STC/OITC örneği, eksik bantlar ve geçersiz bileşenler |

Ana deneyde 12,5 mm alçı levha (800 kg/m³, E = 2,5 GPa, ν = 0,30, η = 0,02) kullanıldı. Yün 40 kg/m³, akış özdirenci 10.000 Pa·s/m², porozite 0,95 ve tortuozite 1,10 alındı. Cam özellikleri 2.500 kg/m³, E = 72 GPa, ν = 0,22 ve η = 0,002. Beton özellikleri 2.400 kg/m³, E = 30 GPa, ν = 0,30 ve η = 0,015. Bağlantı ayrıca belirtilmedikçe kapalıydı.

### M01 · Yalnızca hava boşluğu girilince hesap kesiliyor

**P1 · Deney.** Tek 50 mm hava boşluğu ampirik ve hibrit hesapta `InvalidOperationException` üretti. Kod uyarıyı oluşturduktan sonra sıfır masif yaprağı üç ve üzeri yaprak dalına gönderiyor ve boş listenin ilk elemanını okumaya çalışıyor. Saf TMM aynı girdiye uyarısız Rw = 0 ve 90/100 güven puanı verdi. Boş model, açık hava ve tek başına gözenekli malzeme için yöntemler ortak girdi doğrulaması ve açık sonuç durumu kullanmalı. [Yaprak grupları](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L76) · [Çok yapraklı dal](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L140)

### M02 · Boşluğun satır sayısı ve dış hava iç kaviteyi değiştiriyor

**P1 · Deney.** Alçı–100 mm hava–alçı sisteminde ampirik f₀ = **84,85 Hz**, Rw = **55 dB**. Aynı hava iki bitişik 50 mm satırına bölününce **120 Hz ve 45 dB** çıktı. Aynı 100 mm iç boşluk korunup duvarın önüne 20 mm serbest hava eklendiğinde **189,74 Hz ve 40 dB** elde edildi. TMM eğrisi üç örnekte aynı kaldı, fakat raporlanan f₀ yine değişti. İki yöntem de rezonans hesabında ilk boşluk satırını alıyor. Her yaprak çifti için aradaki bitişik kaviteyi toplayıp dış hava katmanlarını ayrı tutun. [Ampirik çift cidar](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L123) · [TMM rezonans bilgisi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L200)

### M03 · Kısmi dolgunun yönü ampirik yalıtımı değiştiriyor

**P1 · Deney.** İki eş alçı levha arasına 50 mm hava ve 50 mm yün girildi. Hava önceyken ampirik Rw **45 dB**, yün önceyken **49 dB** oldu. 125 Hz değerleri **15,02 ve 19,99 dB**. TMM iki sırada da 125 Hz’de **18,27 dB** ve Rw = **44 dB** verdi. Eş dış ortamlar ve simetrik levhalarla, sistemin tamamı ters çevrildiğinde iletilen güç korunmalı. Ampirik yol ilk satırın türüne göre dolguyu yok sayıyor veya tek satırla temsil ediyor. Toplam ve dolgulu derinliği ayrı kullanın. [Boşluk seçimi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L128) · [Dolgu katkısı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L409)

### M04 · Dikme sayısı arttıkça köprüleme cezası azalıyor

**P1 · Deney ve denklem.** Alçı–70 mm yün–alçı ve doğrudan bağlantı için 200, 600 ve 1.200 mm dikme aralığında ampirik Rw **43, 39 ve 37 dB** çıktı. 1 kHz’de **46,79, 42,02 ve 39,01 dB** elde edildi. 10 log₁₀(0,6/aralık) terimi dar aralıkta köprü yolunun kaybını artırıyor. Kullanılan paralel yol yaklaşımında birim alandaki eş bağlantı sayısı arttığında, o yoldan iletilen enerji artmalı. İşareti enerji denkliğiyle sınayın ve gerçek karkaslar için frekans modelini ölçümle kalibre edin. [Köprü hesabı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L423) · [NRC karkas duvar incelemesi, s. 37](https://nrc-publications.canada.ca/fra/voir/td/?id=57dbff41-7b93-4621-bd17-ae2c6ab6c7e0#page=39)

### M05 · Bağlantı ayarının geçerli olduğu bantlar belirtilmiyor

**P2 · Deney ve model sınırı.** M04 örneğinde saf TMM üç aralığın tamamında Rw **46 dB** ve 125 Hz’de **21,04 dB** verdi. TMM mekanik yolu atlıyor. Uyarı ise etkinin sınırlı yansıtıldığını ve sonradan ampirik eklendiğini söylüyor. Hibritte 125 Hz sabit kalıyor, çünkü bu bant bütünüyle TMM’den geliyor. Yönteme göre bağlantının nasıl ele alındığını ve hibritte etkin frekans aralığını gösterin. [TMM uyarısı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L209) · [Hibrit birleştirme](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L230)

### M06 · Bütünleşik masif katmanı ikiye bölmek eğriyi değiştiriyor

**P1 · Deney ve model sınırı.** Homojen 200 mm beton tek satır ve boşluksuz iki 100 mm satırıyla temsil edildiğinde TMM’de 500 Hz **42,83’ten 55,71 dB’ye**, 1 kHz **71,84’ten 48,75 dB’ye** değişti. Tek 8 mm cam ve aynı camın iki 4 mm satırı TMM’de Rw **30 ve 35 dB** verdi. Elastik model her tabakayı iki yüzünde kayma gerilmesi sıfır olan akışkan arayüzüne indirger. Bu varsayım tam bağlı iki katı arasında genel olarak geçerli değildir. Ampirik model de bitişik katmanlar için kritik frekans çukurunu farklı kuruyor. Tek homojen parçanın eşdeğer satırlarını birleştirin. Yapıştırılmış farklı malzemelerde arayüz koşulu ve bunu taşıyan model gerekli. [TMM katı arayüzü](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L231) · [Ampirik yaprak hesabı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L385) · [M03 model sınırları](codex3.md)

### M07 · Sabit 19 açı dar iletim tepelerini kaçırıyor

**P1 · Deney.** Aynı TMM çekirdeği ve 0–78° sınırında 19, 181, 721 ve 1.441 trapez örneği kullandım. Çift yüz sıvalı 20 cm beton örneğinin 2 kHz değeri **80,42, 64,84, 66,76 ve 66,35 dB** oldu. Kütüphanedeki 4–12–4 camın 5 kHz değerleri **56,76, 28,98, 30,65 ve 30,75 dB**. Beton örneğinde 19 ve 181 örnekli hesaplar arasında Rw **55’ten 50 dB’ye** değişti. Kıyas açı integralinin sayısal hassasiyetini ölçüyor. Açı çözünürlüğünü rezonansa göre artıran yakınsama denetimi ekleyin. [Açısal integral](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L24) · [Örnek duvarlar](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibrary.cs#L71)

### M08 · Bant merkezi tek başına üçte bir oktavı temsil ediyor

**P1 · Deney.** 8–100–8 mm çift camda aynı 181 açıyı kullanarak 3.150 Hz merkezinde **51,22 dB** hesapladım. Sınırları 2^(±1/6) ile alıp bant içinde doğrusal frekansta eş aralıklı 41 noktada iletilen gücü ortalayınca **35,77 dB** çıktı. Yalnız frekans örneklemesinden gelen fark **15,45 dB**. Dar çukurlarda bant içi enerji ortalaması ve yakınsama denetimi kullanın. Hızlı merkez frekansı hesabı korunacaksa çıktıda belirtin. [Bant başına frekans](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L32) · [Dijckmans ve Vermeir, §2.8](https://past.isma-isaac.be/downloads/isma2014/papers/isma2014_0393.pdf#page=7)

### M09 · Kompozitte eksik bant veya geçersiz alan yüksek yalıtım üretiyor

**P1 · Deney.** 200 mm beton tek başına Rw **64 dB** ve 500 Hz’de **60,60 dB** verdi. 1 m² betonun yanına 9 m²’lik katmansız eleman eklendiğinde **74 ve 70,60 dB** çıktı. Yalnız katmansız eleman ve ayrı olarak 10 m² betona eklenen −1 m² zayıf eleman, ikisi de **120 dB bant değeri ve Rw 99 dB** üretti. Katmansız elemanın alanı paydaya giriyor, iletimi sıfır kabul ediliyor. Negatif alan iletilen enerjiyi iptal edebiliyor. Geçersiz alanı reddedin ve bandı ancak gerekli bileşenlerin tamamı hesaplanabildiğinde derecelendirin. [Kompozit hesap](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L25)

### M10 · Geçersiz bantlar ve arama tavanı Rw’yi 99’da birleştiriyor

**P1 · Deney.** Tüm bantları NaN olan sözlükte Rw **99 dB** çıktı ve hiçbir bant eksik işaretlenmedi. NaN ile yapılan karşılaştırma olumsuz sapmayı hesap dışı bırakıyor. Ayrı bir deneyde ISO referans eğrisinin 60 dB üstündeki sonlu veri **114 dB** vermesi gerekirken, arama **99 dB’de** durdu. Sonlu bantları doğrulayın, geçersiz sonuç durumunu ayrı iletin ve arama aralığını veriden türetin. [ISO derecelendirme döngüsü](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L43) · [ISO 717-1:2020, §4.4](https://cdn.standards.iteh.ai/samples/77435/1609f1821aa54f128753faa0423d239a/ISO-717-1-2020.pdf#page=10)

### M11 · Rw eşik hesabı rapordaki ondalık hassasiyeti kullanmıyor

**P2 · Deney.** ISO referans eğrisinin her bandından 0,04 dB düşürdüm. Bir ondalığa indirildiğinde eğri referansla aynı. +2 dB kaydırmada olumsuz sapma toplamı **32,0 dB** ve Rw **54 dB**. Program tam hassasiyette **32,64 dB** topladığı için Rw **53 dB** veriyor. ISO değerlendirmesi öncesi bantları §4.4’te belirtilen hassasiyete indirin. [Bantların okunması](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L43) · [ISO 717-1:2020, §4.4 ve dipnot 1](https://cdn.standards.iteh.ai/samples/77435/1609f1821aa54f128753faa0423d239a/ISO-717-1-2020.pdf#page=10)

### M12 · OITC trafik spektrumu bas bantları fazla ağırlıklandırıyor

**P1 · Deney ve yayımlanmış ölçüm.** Riverbank RAL-TL20-233 raporundaki 80–4.000 Hz bantlarını M03 derecelendirme fonksiyonuna verdim. Laboratuvar **OITC 24**, M03 **15** verdi. Aynı örnekte ikisi de **STC 30** verdi. Referans spektrumunu A ağırlıklı enerjiyle uygulayan bağımsız hesap **23,87**, yuvarlanınca **24** üretti. M03 ağırlık dizisi 80 Hz’yi 500 Hz’den 10 dB yukarıda alıyor. Yayımlanan E1332 örneğinde A ağırlığı uygulandığında 500 Hz, 80 Hz’den 9,3 dB yukarıda. Geçerli ASTM sürümünün tablo ve örnekleriyle doğrulanan spektrumu kullanın. [M03 OITC dizisi](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L152) · [Riverbank raporu, Ek D](https://www.wiltonct.gov/sites/g/files/vyhlif10026/f/uploads/acoustical_report_recd_04-01-22.pdf#page=8) · [ASTM E1332-22, §4](https://store.astm.org/standards/e1332)

### M13 · Hesaplanabilir STC, ISO bandı eksikken gizleniyor

**P2 · Deney.** 125–4.000 Hz arasındaki 16 bandın tamamına **40 dB** verdim. STC için veri tam. 100 Hz ISO bandı eksik olduğu için ortak dönüş STC’yi boş bırakıyor. 100 Hz eklenince STC 40 görünüyor. Rw, STC ve OITC kendi bant doğrulamalarını yapmalı. 0 dB ile “hesaplanamadı” ayrı sonuçlar olarak taşınmalı. [Erken dönüş](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L51) · [STC bantları](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L124) · [ASTM E413-22](https://store.astm.org/e0413-22.html)

### M14 · Üç yaprakta orta levhanın konumu ve ikinci rezonans kayboluyor

**P2 · Deney ve model sınırı.** Üç eş alçı levhada 25+125 mm ve 75+75 mm boşluklar ampirikte aynı 21 bandı, **Rw 55 dB** ve tek bir **69,28 Hz** rezonans verdi. Hesap ilk ve son yaprağı, toplam boşluğu ve sabit 6 dB cezayı kullanıyor. TMM sırasıyla **Rw 31 ve 28 dB** hesapladı ve rezonans tanısı vermedi. Üç kütle ve iki hava yayı için iki ayrı rezonans araştırılmalı. Basitleştirilmiş sonuçta orta levhanın konumu ve iki boşluğun ayrı etkisinin atlandığını gösterin. [Çok yapraklı model](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L140) · [NRC üç yaprak deneyleri, Denklem 1](https://nrc-publications.canada.ca/eng/view/accepted/?id=768bf32f-8313-435f-ab85-8680efba61b2#page=5)

### M15 · Çok hafif çift cidarda iletim toplamı pasiflik sınırını aşıyor

**P2 · Deney ve denklem.** İki 1 mm alçı levha, 50 mm hava boşluğu ve 600 mm doğrudan bağlantıyla 50 Hz’de **−6,27 dB** yalıtım elde edildi. Paralel yolda R = −10 log₁₀(τ₁ + τ₂). Bu durumda toplam τ > 1 ve aynı iki hava ortamı arasındaki pasif sistem için enerji dengesi bozuluyor. Bu ince levha kombinasyonu bir geçerlilik sınırı deneyidir. Bağımsız yol yaklaşımının girdi aralığını tanımlayın ve fizik dışı sonucu işaretleyin. [Köprü yollarının toplamı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L373)

### M16 · Akış özdirenci eksikse girilmiş termal uzunluk atılıyor

**P2 · Deney.** 70 mm yünlü çift cidarda akış özdirenci ve viskoz uzunluk girilmedi. Termal uzunluğun **20’den 2.000 µm’ye** çıkması eğride **0 dB** fark yaptı. Akış özdirenci 1.000 Pa·s/m² girilince aynı değişiklik en çok **9,30 dB** fark oluşturdu. Viskoz uzunluğun yedek değeri üretilirken girilmiş termal uzunluk da üzerine yazılıyor. Varsayımları bağımsız uygulayın ve tahmin edilen değerleri raporlayın. [JCA uzunlukları](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L175) · [Champoux ve Allard, 1991](https://doi.org/10.1063/1.349482)

### M17 · Yüksek kayıplı TMM yığınında taşma geçerli dereceye dönüşüyor

**P2 · Deney.** Akış özdirenci 100.000 Pa·s/m² olan 2 m’lik aynı dolgu bölümünü sırasıyla 1, 4 ve 16 kez zincirledim. Sonlu olmayan bant sayısı **0, 1 ve 14**, Rw her üçünde **99 dB** oldu. Kalınlıklar sayısal sınır deneyi içindir. Karmaşık sinüs, kosinüs ve zincir çarpımı ölçeklenmiyor. Saçılma matrisi veya ölçeklenmiş aktarım kullanın ve çözülemeyen bandı derecelendirme öncesi işaretleyin. [Zincir çarpımı](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L78) · [Poröz katman matrisi](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L214)

### M18 · Fiziksel özellikleri eksik katman yüksek güven puanı alıyor

**P1 · Deney.** Yoğunluğu ve elastik modülü tanımlanmamış 50 mm masif katman ampirikte Rw **0 dB**, güven **100/100** ve uyarı yok sonucu verdi. TMM onu hava gibi çözdü, güven **90/100** kaldı. Ampirik puan oluşturulurken kaynak metni tam olarak `Estimated` olan malzeme ceza alıyor. Yoğunluk, sonluluk, geometri, yöntem kapsamı ve tahmini parametreler puandan önce doğrulanmalı. Puanın anlamı ve hesap geçerliliği ayrı gösterilmeli. [Ampirik güven puanı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L169) · [TMM’nin havaya dönüşü](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L123)

### M19 · Levha kritik frekansları sonuçtan kayboluyor

**P2 · Deney.** TMM’de aynı cam malzemesinin 4 ve 6 mm katmanları yaklaşık **2.948 ve 1.965 Hz** kritik frekanslarına sahip. Sonuç sözlüğünde yalnız 1.965 Hz kaldı, çünkü anahtar malzeme adı. Ampirik çift cidarda levha kritik frekansları eğriye etki ettiği halde tanı listesi boş. İşaretleri katman sırasıyla saklayın ve grafik, tanı listesi ve raporu ortak veriden üretin. [Ampirik çift cidar](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L123) · [TMM kritik frekans anahtarı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L189)

### Sağlama örnekleri

- **Ampirik kütle kanunu.** 8 mm camda yüzey kütlesi 20 kg/m². 500 Hz’de 20 log₁₀(20 × 500) − 47 = **33,00 dB**. Program aynı değeri verdi. [Kütle kanunu](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L318)
- **ISO referans eğrisi.** Tam referans spektrumunda 2 dB kaydırma toplam **32 dB** olumsuz sapma yapar. Program **Rw 54 dB, C −2 dB, Ctr −6 dB** verdi. [Derecelendirme](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L19) · [ISO 717-1:2020](https://www.iso.org/standard/77435.html)
- **Geçerli kompozit.** 10 m² beton ve 1 m² 8 mm alçı bileşeninde 500 Hz alan ağırlıklı enerji hesabı **33,509 dB** verdi. Program da **33,509 dB** üretti. [Alan ağırlıklı hesap](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L33)


## 2. Program davranışı ve dosya işlemleri

### U01 · Pencere kapanınca düzenlenebilir sistem ve alternatifler kayboluyor

**P1 · Deney.** Kalınlığı değiştirdim, bir karşılaştırma ve kompozit eleman ekledim, pencereyi kapatıp yeniden açtım. Program 12,5 mm başlangıç katmanını getirdi, her iki liste boştu. Araç çubuğunda duvarı kaydetme ve açma komutları yok. Çekirdekte yedekli duvar dosyası yazan servis var. Aktif tasarım, karşılaştırmalar ve kompozit alanlar tek düzenlenebilir proje olarak kaydedilmeli. Geri ve pencere kapatma işlemlerinde kaydedilmemiş değişiklik için seçim sunulmalı. [Araç çubuğu](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L15) · [Geri işlemi](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml.cs#L30) · [Yedekli duvar dosyası servisi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationStorageService.cs#L32)

### U02 · Karşılaştırma kompozit ve rapor eski tasarımı alabiliyor

**P1 · Deney.** Yerleşik Beton (Normal) katmanını 25 mm’den 200 mm’ye çıkardım. Hemen ardından üç komutu çalıştırdım. Karşılaştırma, kompozit ve metin raporu **25 mm ve Rw 41 dB** aldı. Güncel hesap **200 mm ve Rw 62 dB** verdi. Katman değişikliği 150 ms gecikmeyle hesaplanıyor. Komutlar bekleyen düzenlemeyi hesaba katmadan eski sonucu okuyor. Komut başladığında güncel tasarım ve sonuç birlikte alınmalı. [Gecikmeli hesap](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L202) · [Karşılaştırma ve kompozit](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L271) · [Metin raporu komutu](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L353)

### U03 · Dosya seçicisi açıldıktan sonra rapor başka bir hesap anına geçebiliyor

**P2 · Deney.** Deneme seçicisini açık tutarken görünüm modeli üzerinden sistem adını ve kalınlığı değiştirip yeniden hesapladım. Önerilen dosya adı önceki sistem adını, dosya içeriği yeni adı ve 300 mm’lik sonucu aldı. Raporun önerilen adı seçici açılmadan önce, gövdesi seçici kapandıktan sonra okunuyor. Tek bir sonuç anlık görüntüsünden ikisini de üretin. [Rapor kaydetme sırası](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L353)

### U04 · Favori filtresi aktif katmanın malzemesini siliyor

**P1 · Deney.** Yerleşik ve favori olmayan Beton (Normal) seçiliyken “Sadece Favorileri Göster”i açtım. Gerçek açılır listede ve katman modelinde malzeme boşaldı. Hesap çalıştırıldığında sistemde **0 katman** kaldı ve uyarı gösterildi. Filtreyi kapatmak seçimi geri getirmedi. Filtreleme seçenek listesini değiştirmeli, mevcut tasarımın malzeme kimliğini korumalı. Liste yenilenirken de aynı seçim korunmalı. [Filtre koleksiyonu](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L143) · [Malzeme seçimi](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L108) · [Hesap girdisinin alınması](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L208)

### U05 · Düzenlenebilir yerleşik veriler kayda dahil edilmiyor

**P1 · Kod incelemesi.** Kütüphane tablosu yerleşik satırlarda yoğunluk, elastik modül ve favori işaretinin değiştirilmesine izin veriyor. Kaydetme yalnız kullanıcı malzemelerini yazıyor. Bu nedenle değişiklikler oturumda etkili görünüp yeniden açılışta kaybolabiliyor. Ayrıca kütüphanenin pencere başlığındaki kapatma düğmesi, içerideki “Kapat” komutunun kaydetme yolunu çağırmıyor. Yerleşik fiziksel verileri salt okunur gösterin, “Kullanıcı malzemesi olarak kopyala” sunun ve favorileri ayrı saklayın. Tüm kapatma yollarını aynı düzenleme akışına bağlayın. [Kütüphane tablosu](../../src/Kst.Acoustics.App/Views/SoundInsulationLibraryWindow.axaml#L16) · [Kaydetme filtresi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L174) · [Kapat komutu](../../src/Kst.Acoustics.App/Views/SoundInsulationLibraryWindow.axaml.cs#L14)

### U06 · Malzeme düzenlemesi eski sonucun girdisini değiştiriyor

**P1 · Deney ve kod incelemesi.** Açık kütüphanenin kullandığı malzeme nesnesinde beton yoğunluğunu 2.200’den 1.100 kg/m³’e indirdim. Aktif sonuçtaki 300 mm katmanın kütlesi **330 kg/m²** olarak değişti, önceki kompozit elemanın kütlesi de **27,5 kg/m²** oldu. 500 Hz eğrisi ise **63,37 dB** kaldı. Açıkça hesaplatınca **57,35 dB** verdi. Tasarım ve önceki sonuç, değiştirilebilir aynı malzeme nesnesini paylaşıyor. Kompozit alan düzenlenince bileşen eğrileri bu değişmiş malzemeyle yeniden hesaplanıyor, satırdaki bileşen Rw değeri eski kalıyor. Hesaplanmış ve karşılaştırmaya alınmış girdileri değişmez değerler olarak saklayın. Kütüphane düzenlemesinin aktif tasarıma uygulanmasını ayrıca denetleyin. [Katmanın modele aktarılması](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L397) · [Kompozit yeniden hesaplama](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L283)

### U07 · Excel aktarımı reddedilen satırları ve çakışan kimlikleri gizliyor

**P2 · Deney ve kod incelemesi.** Bir çalışma kitabına elastik modülü boş olan yün ve yoğunluk hücresinde metin bulunan ikinci satır ekledim. İçe aktarma **0 malzeme** döndürdü. Satır hataları yakalanıp atılıyor, porozite gibi başka alanlarda varsayılan değer sessizce kullanılıyor. UI mevcut kimliği taşıyan satırı da atlıyor ve işlem özeti vermiyor. Malzeme türüne göre zorunlu alanları denetleyin ve aktarılan, düzeltilmesi gereken ve kimliği çakışan satırları numarasıyla gösterin. [Excel satır ayrıştırma](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L121) · [Çakışan kimlikler](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L311)

### U08 · Malzeme aktarımı hesap parametrelerini düşürüyor

**P1 · Deney ve kod incelemesi.** 105 µm viskoz ve 360 µm termal uzunluklu yün Excel gidiş dönüşünde iki alanı da **0** olarak aldı. CSV gidiş dönüşünde bu uzunluklara ek olarak porozite **0,85’ten 0,99’a**, tortuozite **1,8’den 1,0’a** döndü. Kaynak ve güven bilgisi de varsayılan oldu. CSV çekirdek servisi için ekran komutu bulunmuyor. Ters yönde Excel’de taşınan dinamik rijitlik, 1’den 1.000 MN/m³’e çıkarıldığında aynı çift cidarın TMM eğrisinde **0 dB** fark yaptı. Hesap motorunda bu alanı tüketen yol yok. Değişim biçimlerinde modelin kullandığı verileri koruyun. Dinamik rijitliği model destekleyene kadar açıklayıcı veri olarak gösterin. [Excel alanları](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L64) · [CSV alanları](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationStorageService.cs#L45) · [Malzeme modeli](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationMaterial.cs#L23)

### U09 · Kütüphane kaydında yedekleme ve görünür hata durumu yok

**P1 · Kod incelemesi.** Duvar dosyası güvenli yazma servisini kullanıyor. Kullanıcı kütüphanesi ise mevcut JSON dosyasına doğrudan yazıyor. Yazma hatası konsola gidiyor, açılışta JSON okunamazsa yalnız yerleşik liste yükleniyor. Kesinti veya bozuk dosya durumunda kullanıcı malzemeleri ekranda kaybolmuş görünebilir. Kütüphaneyi yedekli ve atomik yazın, kurtarılan sürümü ve yazma hatasını kullanıcıya bildirin. [Kütüphane okuma ve yazma](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L16) · [Yedekli duvar kaydı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationStorageService.cs#L32)

### U10 · Katman türü iki bağımsız kutuyla çelişkili hale gelebiliyor

**P2 · Kod incelemesi.** “Hava boşluğu” kapalıyken “Gözenekli dolgu” açık bırakılabiliyor. Ampirik model yaprak ayrımında hava bayrağını kullanıyor, TMM ise dolgu bayrağı ile aynı katmanı JCA akışkanı olarak çözüyor. Kesit görünümü de hava bayrağına göre katman türünü seçiyor. Tek bir “Katman türü” seçimiyle masif levha, hava ve gözenekli katmanı ayırın. Kütüphane malzemelerini türe göre süzün. [Katman denetimleri](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L131) · [Ampirik yaprak ayrımı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L88) · [TMM katman seçimi](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L104)

### U11 · Kalınlık kutusu ve sürgü farklı değerler gösteriyor

**P2 · Deney.** Sayı kutusu **0,1–2.000 mm**, sürgü **1–600 mm** kabul ediyor. Sayı kutusunda 710 mm seçilince model ve kutu **710 mm**, sürgü **600 mm** gösterdi. Kutuya 0,5 mm verilince model **1 mm** oldu. İki denetim aynı alana yazıyor, fakat aynı sınırları uygulamıyor. Aynı geçerli aralığı kullanın veya sürgü kısıtını model girdisinden ayırın. [Kalınlık denetimleri](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L121)

### U12 · Dar pencerede grafik yok oluyor ve ikinci eğri kırpılıyor

**P2 · Deney ve kod incelemesi.** Gerçek Avalonia düzeninde pencere 700 birime daraltıldığında grafik **20 birim** genişlikte kaldı. Çizim 100’ün altında duruyor. Sabit 320 birimlik yan paneller orta alanı tüketiyor. Grafik üst sınırı da yalnız ana eğriden türetiliyor. Üst üste gösterilen TMM eğrisi sınırı aşınca noktalar çizim alanının üstüne sıkıştırılıyor. Mevcut 5 kHz örneklerinde 100 dB’yi aşan TMM değerleri, ampirik ana eğrinin 85 dB tavanıyla birlikte bu durumu oluşturabiliyor. Dar görünümde panel düzenini değiştirin ve eksen aralığını tüm gösterilen sonlu serilerden hesaplayın. [Sabit sütunlar](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L60) · [Grafik çizim sınırları](../../src/Kst.Acoustics.App/Controls/SoundInsulationPlotControl.cs#L46) · [TMM eğrisi](../../src/Kst.Acoustics.App/Controls/SoundInsulationPlotControl.cs#L95)

### U13 · Metin raporuyla hesap ve kompozit tasarım yeniden kurulamaz

**P2 · Kod incelemesi.** Metin raporu katman adı, kalınlık, kaynak, tek sayı ve bant eğrisini taşıyor. Yöntem, dikme aralığı, bağlantı türü, yoğunluk, elastik modül, JCA girdileri ve kompozit alanlar yazılmıyor. Ekrandaki başlık kompozit Rw, C ve Ctr’yi anıyor, altındaki alan yalnız Rw’ye bağlı. Raporda kullanılan katman girdilerini, hesap yöntemini, yöntem sınırlarını ve kompozit bileşenleri gösterin. Kompozit kartta üç göstergeyi de bağlayın. [Metin raporu](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationReportService.cs#L9) · [Kompozit sonuç kartı](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L289)

### U14 · Bozuk Excel ve kilitli rapor dosyası kullanıcı mesajı vermiyor

**P2 · Deney.** Dosya seçicisine XLSX adı taşıyan bozuk dosya verildiğinde içe aktarma görevi `FileFormatException` ile sonuçlandı. Başka bir işlem tarafından kilitli TXT dosyasına kayıtta `IOException` oluştu. Komutlarda hatayı kullanıcıya okunur biçimde aktaran bir yol yok. İşlem başarısızlığını ekranda gösterin, hatanın dosya mı satır mı kaynaklı olduğunu belirtin ve tekrar denemeye izin verin. [Excel içe aktarma](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L311) · [Rapor yazma](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L353)

### U15 · Alternatiflerin ayırt edilmesi ve düzeltilmesi zor

**P3 · Kod incelemesi.** Karşılaştırma kartları sistem adını, Rw’yi, kalınlığı ve kütleyi gösteriyor. M03 ekranında sistem adı girişi, satırı silme veya hesap yöntemini gösterme alanı yok. Varsayılan adla farklı yöntemlerden alınan satırlar aynı adla birikebiliyor. Ayrıca mühendislik ana ekranından girildiğinde “Geri” düğmesi doğrudan genel modül ekranını açıyor. Alternatiflere düzenlenebilir ad ve yöntem göstergesi verin, kaldırma işlemi ekleyin ve geri dönüşü giriş ekranına bağlayın. [Karşılaştırma kartları](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L267) · [M03 giriş noktası](../../src/Kst.Acoustics.App/Views/EngineeringHomeWindow.axaml.cs#L82) · [Geri işlemi](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml.cs#L30)

### U16 · Kompozit alan değişikliği tüm duvarları arayüz iş parçacığında yeniden çözüyor

**P2 · Deney ve kod incelemesi.** Sekiz bileşenin her birinde 12 elastik katman olan sentetik hibrit sistemde bir kompozit çekirdek çağrısının Debug ortancası, beşer ölçümlük altı seride **233–491 ms** aralığındaydı. Bu değerler çekirdek çağrısı içindir. Alan değişince arayüz her bileşenin eğrisini yeniden hesaplıyor. Hibrit grafiğe ayrıca saf TMM eklenince TMM aynı tasarım için tekrar çalışıyor. Değişmeyen bileşenlerin eğrilerini yeniden kullanın. Ağır hesabı iptal edilebilir arka plan işine taşıyın. [Kompozit alan değişikliği](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L283) · [Bileşen eğrilerinin çözülmesi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L31) · [İkinci TMM çağrısı](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L222)

## 3. Daha hızlı ve kolay kullanım için tavsiyeler

1. **Şablondan başlatın.** Boş proje yanında tek beton, çift alçı + yün, çift cam ve duvar + kapı/pencere şablonları sunun. Var olan örnek sistemleri doğrudan editöre bağlayın. Malzeme, kalınlık, boşluk ve bağlantı aynı ekrandan düzenlenebilsin. [Mevcut örnek sistemler](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibrary.cs#L71)
2. **Katman düzenlemeyi klavyeyle hızlandırın.** Malzemeleri ad, kategori ve kaynakla aratın. Katmanı çoğaltma, sürükleyerek sıralama, geri alma ve mm cinsinden doğrudan giriş ekleyin. Kütüphane seçimiyle havanın, dolgunun ve masif levhanın geçerli alanları otomatik açılsın.
3. **Hızlı önizlemeyi tam hesapla birlikte sunun.** Düzenleme sırasında kesit ve kütleyi hemen güncelleyin. Hafif hesap “Önizleme”, bant içi ve açısal yakınsama denetimli sonuç “Tam hesap” olarak görünsün. Eski iş değişiklikte iptal edilsin ve yalnız güncel tasarımın hesabı ekrana yazılsın.
4. **Kompozitte alan hesabını eğriden ayırın.** Duvar, kapı, pencere ve ölçülmüş bant eğrisi tek listeden eklenebilsin. “Brüt duvar” girildiğinde açıklık alanları bir kez düşülsün ve toplam alan denetlensin. Alan düzenlenirken önceden hesaplanmış eğrileri kullanın. Her bileşenin iletilen enerjideki payını gösterin.
5. **Alternatifleri aynı grafikte karşılaştırın.** Adlandırılmış iki tasarımı seçip Rw, Ctr, toplam kalınlık, kg/m² ve en zayıf bant farklarını yan yana gösterin. Grafikte imleçle frekans ve dB okunabilsin. Dar ekranda sonuç grafiği tek tıkla genişlesin.
6. **Proje kaydıyla raporu birbirine bağlayın.** Yeni, Aç, Kaydet ve Son Projeler komutlarını aynı araç çubuğunda toplayın. Rapor, seçili proje sürümünün tamamlanmış hesabından üretilebilsin. Kaydın başarılı olduğu ve hangi dosya yolunun kullanıldığı görünür olsun.
7. **İyileştirmeyi aynı örneklerle ölçün.** Bir katman değişikliği, yalnız kompozit alan düzenlemesi ve TMM eğrisinin üst üste gösterimi için ayrı süre tutun. İlk hedef alan değişikliğinde yeni TMM çözümü çağrısı yapılmaması ve hesap sürerken pencerenin kullanılabilmesi. Matematik için M02, M04, M07–M12 ve M18 örneklerini regresyona ekleyin. Program için U01, U02, U04, U06 ve U08’i ilk kabul senaryoları yapın.
