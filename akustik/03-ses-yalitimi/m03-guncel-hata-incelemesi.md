# M03 · Ses yalıtımı ve duvar paneli

**Hesap, program ve kullanım incelemesi · 4 Aralık 2026**

**Aynı cam sisteminde hesap yöntemi seçimi Rw’yi 21 ile 39 dB arasında değiştiriyor.** Ayrıca fiziksel anlamı farklı ölçüm verilerini veya sütunları yer değiştirmiş bir malzeme dosyasını kabul eden program, makul görünen ama yanlış bir sonuç verebiliyor. İlk düzeltme sırası veri girişinin doğrulanması, cam ve çok katmanlı sistemlerin fiziksel hesabı, ardından projeler arası veri karışmasının önlenmesi olmalı.

**12 hesap ve model bulgusu, 13 program bulgusu ve 8 kullanım önerisi** aşağıda sırasıyla yer alıyor. Yüksek öncelik tasarım sonucunu, veri bütünlüğünü veya sistem seçimini etkiliyor. Orta öncelik belirli girdilerde ya da iş akışlarında sorun çıkarıyor. Düşük öncelik sınır durumlarını ve ekran geri bildirimini kapsıyor. Aşağıdaki bulgular, aksi yazılmadıkça çalışma klasöründeki güncel kaynakla yeniden üretildi. Dağıtılan **EYE4PRO 1.06** ayrıca incelendi. Önceki rapordaki 35 bulgunun düzeltme kayıtları aynı dosyada duruyor. Bu raporda tekrarlanabilen açık sorunlar ve sürümler arasında doğrulanan farklar yer alıyor. [Önceki M03 incelemesi](m03-hata-incelemesi.md)

## 1. Matematiksel hesaplar

Modül 50–5.000 Hz arasında 21 adet üçte bir oktav bant değeri üretir. Ampirik yöntem yüzey kütlesi, levhanın kritik frekansı, hava boşluklarının rezonansı ve mekanik bağlantı için ayrı bağıntılar kullanır. Transfer matrisi yöntemi (TMM) katılar, hava ve gözenekli katmanlardan geçen dalgayı frekans ve geliş açısına göre çözer. Hibrit yöntem alt frekanslarda TMM, üst frekanslarda ampirik sonuç kullanır. Rw ile C ve Ctr düzeltmeleri, STC ve OITC farklı bant koşullarına göre hesaplanır. [Hesap motoru](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs) · [TMM](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs) · [Derecelendirme](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs)

### H01 · Cam için yöntem seçimi tasarım kararını değiştirebiliyor — yüksek, model doğrulaması

Yerleşik düz cam malzemesiyle mekanik köprü kapalı tutularak beş sistem üç yöntemde tam hesaplandı. Sonuçlar ağırlıklı ses azaltım indeksi **Rw, dB** cinsindendir. Üreticinin standart ürün tablosunda çift cam için belirtilen boşluk aralığı 6–16 mm’dir. [Pilkington ürün tablosu, s. 4](https://www.kcwwindows.com/site/assets/files/1895/pilkington_optiphon_laminated_glass.pdf#page=4) · [M03 cam malzemesi ve çift cam örneği](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibrary.cs#L49)

| Cam sistemi | Üretici referansı | Ampirik | TMM | Hibrit |
|---|---:|---:|---:|---:|
| 4 mm tek cam | 29 | 30 | 29 | 30 |
| 6 mm tek cam | 31 | 33 | 28 | 32 |
| 8 mm tek cam | 32 | 35 | 28 | 34 |
| 10 mm tek cam | 33 | 36 | 27 | 35 |
| 4 mm cam + 12 mm hava + 4 mm cam | 29 | 39 | 21 | 29 |

Referansta 4 mm’den 10 mm’ye geçişte Rw 4 dB yükselirken tam TMM’de 2 dB düştü. Çift camda ampirik sonuç referansın 10 dB üstünde, TMM 8 dB altında. Hibrit Rw aynı çıktı, ancak C ve Ctr üreticide −1 ve −4 dB, hibritte −2 ve −6 dB. Numune boyutu, kenar mesnetleri ve sızdırmazlık koşulları birebir tanımlanmadığından bu karşılaştırma tek bir formülün hatasını izole etmez. Tam boyut ve montaj bilgili deney raporlarıyla bant bazında doğrulama yapılmalı. O zamana kadar hazır cam sisteminde model tahmini, ürün ölçümü ve yöntem seçimi görünür olmalı.

### H02 · Bitişik iki cam arasında çok küçük bir yoğunluk farkı bir bantta 22 dB sıçrama yaratıyor — yüksek

İki adet bitişik 4 mm camın ikinci parçasında yoğunluk 2.500’den 2.500,0025 kg/m³’e çıkarıldı. 3.150 Hz’de ampirik ve hibrit sonuç **48,99’dan 27,00 dB’ye** düştü. Ampirik Rw 35’ten 34’e, gösterilen kritik frekans ise 1.494,71 Hz’den yaklaşık 2.989,42 Hz’lik iki ayrı değere geçti. Tam TMM’de en büyük bant farkı 0,0001 dB’nin altında kaldı. Kod, malzeme özelliklerinin birebir eşitliğine bakarak farklı levha denklemlerine geçiyor. Tam bağlı levhalar için malzeme farkı sıfıra yaklaşırken aynı çözüme yaklaşan bir hesap kullanılmalı. [Birleştirme koşulu](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L346) · [Levha denklemleri](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L481)

### H03 · Tam ampirik hesap bant içindeki yalıtım düşüşünü kaçırabiliyor — yüksek

Bitişik iki 4,8 mm camda yoğunluklar 2.500 ve 2.525 kg/m³ iken 3.150 Hz sonucu **50,61 dB** çıktı. Aynı ampirik bağıntı 2.818,38–3.548,13 Hz arasında 20.000 noktada değerlendirilip iletilen enerji ortalandığında sonuç **34,12 dB** oldu. İki cam 4,6 mm seçilince fark 18,72 dB’ye çıktı. Nominal merkezde yapılan tek hesap, bant içinde yer alan kritik frekans düşüşünü atlıyor. Hibritin üst frekansları da etkileniyor. Noktasal tanımlanan bağıntılar için tam hesapta bant enerjisi ortalanmalı. Bu deney aynı modelin iki değerlendirmesini karşılaştırır. [Ampirik bant döngüsü](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L402) · [Kritik frekans düzeltmesi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L490)

### H04 · Menfez ölçümünü duvar ölçümü olarak içe almak örnek cephede 10,04 dB fazla yalıtım gösteriyor — yüksek

Ölçüm dosyasında ilk sütunun frekans olduğu anlaşıldığında ikinci başlık denetlenmiyor. Hem küçük elemanın normalize edilmiş düzey farkı **Dn,e (dB)** hem de boyutsuz iletim katsayısı **τ** başlıklı dosyalar 21 bantlık **R (dB)** olarak kabul edildi. Örnekte 9,9 m² duvarda R = 50 dB ve 0,1 m² menfezde Dn,e = 40 dB girildi. Program 49,63 dB gösterdi. ISO 12354-3’ün doğrudan iletim hesabında menfez için 10 m² referans alan kullanıldığında aynı örnek **39,59 dB** verir. İçe aktarmada akustik büyüklük ve birimi doğrulanmalı. Dn,e desteklenecekse küçük eleman hesabı ayrı uygulanmalı. [İçe aktarma](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Templates.cs#L120) · [Kompozit formülü](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L56) · [ISO 12354-3](https://www.iso.org/standard/70244.html)

### H05 · Tek başına derecelendirilmeyen numune kompozitte derece alıyor — yüksek

100 mm taş yünü, 40 kg/m³ yoğunluk, 10.000 Pa·s/m² akış özdirenci ve 0,95 gözeneklilikle TMM’de 21 bant üretti. Masif yaprak bulunmadığı için tekil sonuç Rw, STC ve OITC vermedi. Aynı numune tek bileşen olarak 1 m² ile kompozite alındığında **Rw 12, C −1, Ctr −2, STC 12 ve OITC 10** çıktı. Bantların hepsi aynıydı ve kompozitte hiçbir uyarı görünmedi. Bir bileşenin eğrisiyle birlikte kaynağı, derecelendirme uygunluğu ve uyarıları da taşınmalı. [Tekil hesap kararı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L215) · [Kompozit derecelendirme](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L71)

### H06 · Raporun bant tablosu kendi Rw ve STC değerini yeniden üretmeyebiliyor — orta

100 Hz’de **28,25 dB**, ISO hesabında **28,3**, metin raporunda **28,2 dB** olarak kullanıldı. İlk dört bant bu eşiğe getirildiğinde raporda Rw 50 yazmasına rağmen yazılı bantlardan Rw 49 hesaplandı. Ayrı bir STC örneğinde 500 Hz’de 50,46 dB’nin 50,5 olarak yazılması ve diğer bantların da tek ondalıkla aktarılması, tablodan elde edilen STC’yi **52’den 53’e** çıkardı. ISO için sınıflandırmaya giren ondalıklar raporda aynen gösterilmeli. ASTM hesabını yeniden üretmek için özgün bantlar yeterli hassasiyetle dışarı verilmeli. [Derecelendirme hassasiyeti](../../src/Kst.Acoustics.Core/SoundInsulation/RwRatingCalculator.cs#L120) · [Rapor tablosu](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationReportService.cs#L110)

### H07 · Ampirik 85 dB tavanı raporlanmıyor — orta

100 mm beton + 100 mm hava + 100 mm beton için 1 kHz’de ham bağıntı 135,44 dB verirken program 85,00 dB gösterdi. **14 bant** tam 85 dB’de kaldı, Rw 84 ve güven puanı 100/100 çıktı. Uyarı listesi boştu. Ham değer de bir model çıktısıdır. Tavanın etkilediği bantlar grafikte ve raporda işaretlenmeli, derecenin sınırlandırılmış eğriden hesaplandığı belirtilmeli. [Ampirik tavan](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L409) · [TMM’deki mevcut uyarı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L168)

### H08 · Üç yapraklı ampirik eğri orta levhanın eğilme rijitliğine duyarsız — orta, model kapsamı

Üç adet 12,5 mm, 800 kg/m³ levha arasına 40 ve 60 mm hava konuldu. Yalnız orta levhanın elastik modülü 0,02 / 2,5 / 100 GPa yapıldığında ampirik Rw üçünde de 43, 1 kHz değeri 75,74 dB çıktı. TMM’nin aynı 1 kHz’deki noktasal çözümü 65,34 / 63,67 / 80,54 dB verdi. Ampirik hesap orta yaprağın kütlesini rezonansa katıyor, frekans eğrisine yalnız dış yaprakların eğilme davranışını katıyor. Mevcut genel uyarı, orta panel için hangi malzeme değişikliklerinin değerlendirilebildiğini belirtmeli. [Çok yapraklı denklem](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L454) · [Üç yapraklı duvarlarda NRC deneyleri](https://nrc-publications.canada.ca/eng/view/accepted/?id=768bf32f-8313-435f-ab85-8680efba61b2)

### H09 · 200 mm altındaki pozitif dikme aralıkları aynı sonucu veriyor — orta

12,5 mm alçı levha + 100 mm hafif taş yünü + 12,5 mm alçı levha, doğrudan bağlantıda çalıştırıldı. 50, 100 ve 200 mm aralıkların her birinde 1 kHz sonucu 37,25 dB ve Rw 35 oldu. 600 mm’de 42,02 dB ve Rw 40 çıktı. Kullanıcı daha küçük aralık girebiliyor, denklem bunları 200 mm’ye yükseltiyor. Desteklenen aralık giriş sırasında gösterilmeli, sınır dışı değerin nasıl ele alındığı belirtilmeli. Sıfırla bağlantıyı kapatma işlemi ayrıca açıklanmalı. [Aralık girişi](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L90) · [Köprü hesabı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L509)

### H10 · Tam TMM’de komşu üçte bir oktav bantlarının kenarları birleşmiyor — orta

Yuvarlak merkez etiketleri üzerinden hesaplanan 125 Hz bandı 140,308 Hz’de bitiyor ve 160 Hz bandı 142,544 Hz’de başlıyor. Sonraki iki bant 1,414 Hz örtüşüyor. IEC’nin kesin merkezleri ile 125 ve 160 Hz bantlarının ortak sınırı 141,254 Hz’dir. 8 mm cam + 100 mm hava + 8 mm cam sisteminde yalnız bant sınırlarını değiştirmek, aynı yoğun örneklemede 3.150 Hz sonucunu **35,58’den 35,84 dB’ye** getirdi. İntegrasyon için kesin merkezler, grafik etiketleri için nominal frekanslar kullanılmalı. [TMM bant sınırları](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L72) · [IEC 61260-1](https://webstore.iec.ch/en/publication/5063)

### H11 · Güven yüzdesi fiziksel olarak aynı duvarın kaç satıra bölündüğüne bağlı — orta

Tahmini kaynaklı homojen levha 1 × 100 mm ve 10 × 10 mm olarak girildi. İki sonuç da Rw 52 dB verdi, bant farkı sayısal yuvarlama düzeyinde kaldı. Güven göstergesi **%95’ten %50’ye** düştü. Ayrı bir deneyde literatür malzemesinin kütüphane güveni düşükten yükseğe çevrildiğinde iki sonuç da %100 gösterdi. Aynı kaynağın belirsizliği bir kez değerlendirilmeli. Göstergede hangi verilerin puanı etkilediği yazılmalı ve kalibrasyonu yapılana kadar bu değer veri ve model yeterlilik puanı olarak adlandırılmalı. [Puan hesabı](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L189) · [Sonuç göstergesi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L46)

### H12 · JCA gözenekli malzeme hesabında %1 altındaki değerler eşitleniyor — düşük

50 mm gözenekli katmanda akış özdirenci 18.000 Pa·s/m², tortuozite 1, karakteristik uzunluklar 100 ve 200 µm seçildi. 500 Hz tam TMM sonucu %0,1 / %0,5 / %1 gözeneklilik için her defasında 28,6473 dB, %2 için 22,8437 dB oldu. Çözücü alt sınırı %1 alıyor, giriş daha küçük pozitif değerleri kabul ediyor. Metin raporunda kullanılan değer bulunabiliyor. Sonuç ekranı ve giriş sınırı da aynı bilgiyi vermeli. Bu örnek yaygın mineral yün aralığının dışındadır. [Girdi doğrulaması](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationCalculator.cs#L265) · [JCA hesabı](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L258)

### Doğru sonuç veren kontroller

- ISO’nun yayımlanmış örneğindeki 16 bant **Rw 30, C −2, Ctr −3 dB** verdi. Bağımsız referans eğrisi taraması ve enerji toplamıyla karşılaştırılan **1.000 spektrumun tamamında Rw, C, Ctr ve STC** eşleşti. H04–H06, derecelendirme öncesindeki veri anlamını, uygunluğu ve rapordan yeniden üretilebilirliği etkiliyor. [ISO örneği, Ek C](https://preview.sist.si/sist-preview/23266/cadc855e21a74236a026179df72e109c/SIST-EN-ISO-717-1-1997-A1-2006.pdf#page=10) · [ISO 717-1:2020](https://www.iso.org/standard/77435.html)
- 9 m² ve 50 dB duvar ile 1 m² ve 20 dB açıklık için alanla ağırlıklandırılan enerji toplamı elle **29,9611 dB**, programda **29,96108834 dB** çıktı. Bu örnekte iki bileşenin de R verisi kullanıldığında alan hesabı doğru çalışıyor. Değer doğrudan iletim içindir. Birleşimlerden ve komşu elemanlardan geçen ses ile saha montajı ayrıca değerlendirilir.
- Elastik rijitliği sıfıra indirgenmiş 20 kg/m² tek kütle levhasında TMM’nin açısal ortalaması, beş frekansta bağımsız analitik çözümü **0,00004 dB** içinde karşıladı. Buna karşılık 8 mm gerçek cam için üreticinin ayrı tablosu 1.600 Hz’de 31 dB, 3.150 Hz’de 39 dB verirken genel kütüphane camıyla TMM sırasıyla 20,17 ve 28,57 dB verdi. Basit kütle sınırındaki doğruluk, bitmiş cam ürününe aktarılırken montaj ve sönümün doğrulanması gerekiyor. [Kütle levhası çözümü](../../src/Kst.Acoustics.Core/SoundInsulation/TransferMatrixCalculator.cs#L204) · [Pilkington 8 mm cam ölçümü, s. 2](https://assetmanager-ws.pilkington.com/fileserver.aspx?cd=cd&cmd=get_file&ref=USA100B#page=2)
- Güncel kaynakta iki adet 12,5 mm alçı levha arasındaki 100 mm hava boşluğu, 50 + 50 mm girildiğinde de **84,92 Hz rezonans ve Rw 55** veriyor. Özdeş 4 + 4 mm cam da tek 8 mm camla eşleşti. H02, ikinci malzemenin özelliği çok az değiştiğinde ortaya çıkıyor.

## 2. Programın ayrıntılı incelemesi

**Dağıtılan dosya ile güncel kaynak arasında fark var.** Dağıtılan 1.06 dosyasının içindeki hesap bileşeni birebir doğrulandı. Aynı iki alçı levha arasında tek satır 100 mm hava hem dağıtımda hem kaynakta Rw 55 verirken, 50 + 50 mm girişinde dağıtım **45**, kaynak **55 dB** verdi. Dağıtılan arayüzde güncel M03 proje dosyası sınıfı, projeyi yolundan açma komutu ve tam hesabı bekleyip karşılaştırmaya ekleyen güncel işlem de bulunmuyor. Sürümden önce kabul deneyi, kullanıcının çalıştıracağı son paket üzerinde yapılmalı. [Dağıtılan EYE4PRO](../../publish/EYE4PRO-win-x64/EYE4PRO.exe) · [Önceki düzeltme kaydı](m03-hata-incelemesi.md)

### P01 · CSV ve Excel’de sütun sırası değişince malzeme özellikleri sessizce karışıyor — yüksek

Programdan dışa aktarılan tabloda yalnız yoğunluk ile elastisite modülü sütunları, başlıkları ve değerleri birlikte taşınarak yer değiştirdi. **Her iki dosya türü de sıfır uyarıyla** kabul edildi. 800 kg/m³ ve 2,5 GPa yerine yoğunluk 2,5 milyar kg/m³, elastisite modülü 800 Pa oldu. Aynı 12,5 mm levhanın Rw’si **31’den 85 dB’ye** çıktı. Alanlar başlık ve birim üzerinden eşleştirilmeli. Tanınmayan, yinelenen veya eksik başlıklar içe aktarma önizlemesinde belirtilmeli. [CSV okuma](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationStorageService.cs#L55) · [Excel okuma](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L222) · [Alan eşleştirmesi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationMaterialExchange.cs#L34)

### P02 · Devam eden ölçüm aktarımı başka projeye yazabiliyor — yüksek

A projesinde geçerli 21 bant ve çok sayıda açıklama satırı içeren bir ölçüm dosyası seçildi. Okuma sürerken **Yeni** ile B projesi açıldı. A için seçilen ölçüm B’ye pencere olarak eklendi ve boş açılan B kaydedilmemiş değişiklik taşıdı. İçe aktarma başladığında hedef proje belirlenmeli. Okuma sırasında proje değişirse aktarım iptal edilmeli veya sonuç yalnız başlangıç projesine uygulanmalı. [Ölçüm aktarım komutu](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Templates.cs#L93)

### P03 · Aynı dosyadaki duvar ana tasarımda ve alternatifte farklı yorumlanıyor — yüksek

Eski veya dışarıdan düzenlenmiş bir proje dosyasında aynı orta katman hem “gözenekli dolgu” hem “boşluk değil” olarak işaretlendi. Aynı duvar ana tasarım ve alternatif olarak yüklendi. Ana tasarım katmanı sessizce dönüştürüp **21 bant ve Rw 49** üretti. Alternatif **0 bant** üretti. Proje temiz göründü ve **Farklı kaydet** ilk tutarsız değerleri diske geri yazdı. Yükleme sırasında hatalı duvar ve katman bildirilmeli, kabul edilen onarım ekrana, alternatiflere ve kayda birlikte uygulanmalı. [Proje doğrulaması](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Documents.cs#L304) · [Katman dönüşümü](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L286)

### P04 · Aynı görünen iki malzeme farklı sonuç üretiyor — yüksek

Projede saklanan malzeme ile güncel kütüphane kaydına aynı kimlik ve ad, farklı yoğunluk verildi. Listede iki ayrı **Alçı Levha (Tip A)** göründü. 25 mm’lik katmanda aynı adlı diğer satırı seçmek yoğunluğu 1.600’den 800 kg/m³’e, Rw’yi **42’den 35 dB’ye** düşürdü. 500 Hz’de fark 6,02 dB oldu. Farklı kayıtların yanında “Projede kayıtlı” ve “Güncel kütüphane” etiketleri ve değişen özellikler gösterilmeli. [Seçenek listesi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L323) · [Görünen ad](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L127)

### P05 · İki açık kütüphane kopyasından son kaydedilen, önceki eklemeyi siliyor — yüksek

Aynı başlangıç kataloğu iki kez açıldı. Birinci kopyaya malzeme A, ikinciye B eklendi ve sırayla kaydedildi. Yeniden açılan katalogda başlangıç malzemesi ile B kaldı, **A kayboldu**. Bu deney eşzamanlı dosya yazmayı gerektirmedi. Pencereler tüm katalog kopyasını ayrı ayrı kaydediyor. Son kayıt sürümü denetlenmeli, farklı kimliklere yapılan değişiklikler birleştirilmeli ve aynı kimlikte çakışma varsa iki sürüm kullanıcıya gösterilmeli. [Kütüphane düzenleme](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.FileOps.cs#L47) · [Kataloğu kaydetme](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L82)

### P06 · Şablon değiştirildiğinde rapor eski fiziksel açıklamayı koruyor — orta

Çift cam şablonundaki hava boşluğu **75 mm cam yününe** dönüştürüldü ve tasarımın adı değiştirildi. Metin raporunun açıklaması hâlâ “standart yalıtım camı, hava boşluğu kayıpsız” diyordu. Aynı raporun katman tablosunda gözenekli dolgu 75,0 mm görünüyordu. Şablonun kaynak açıklaması ile güncel tasarım tanımı ayrı saklanmalı. Raporda fiziksel tanım son katmanlardan türetilmeli veya kullanıcı tarafından güncellenebilmeli. [Tasarım tanımı](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L208) · [Rapor açıklaması](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationReportService.cs#L71)

### P07 · Excel dosyasında malzeme sayfası ilk sırada değilse kayıtlar bulunamıyor — orta

Programın verdiği doğru malzeme sayfasının önüne **Notlar** adlı bir kapak sayfası konuldu. Okuyucu **0 malzeme ve 0 uyarı** döndürdü. Başlıklardan uygun sayfalar bulunmalı, birden çok eşleşme varsa kullanıcı sayfayı seçebilmeli. Uygun sayfa bulunamazsa hangi sütunların arandığı gösterilmeli. [Excel sayfası seçimi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L222)

### P08 · Fiziksel olarak geçersiz katalog, sağlam yedek varken uyarısız açılıyor — orta

Yedekte yoğunluk +800 kg/m³ bırakıldı. Geçerli dosya biçimi korunarak ana katalogda yoğunluk −800 yapıldı. Program ana kaydı seçti, uyarı vermedi ve malzemeyi kullanan duvar **0 bant** üretti. Bu deney dışarıdan bozulmuş kaydın kurtarılmasını kapsıyor. Katalog yüklenirken fiziksel doğrulama çalışmalı. Hatalı kaydın kimliği ve kullanılabilecek sağlam yedek kullanıcıya gösterilmeli. [Ana dosya ve yedek seçimi](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L52) · [Katalog doğrulaması](../../src/Kst.Acoustics.Core/SoundInsulation/SoundInsulationLibraryService.cs#L144)

### P09 · Klavye kısayolu odaktaki katman yerine önceki katmanı çoğaltıyor — orta

25 ve 75 mm’lik iki katmanın ikincisi seçildi. Klavyeyle ilk katmanın kalınlık alanına geçilip **Ctrl+D** uygulandığında sonuç **25, 75, 75 mm** oldu. Odaktaki ilk satırın çoğaltılması **25, 25, 75 mm** üretmeliydi. Klavye odağı bir katmana geçince etkin satır da değişmeli ve kullanıcı hangi satır üzerinde işlem yapacağını görebilmeli. [Satır seçimi](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml.cs#L19) · [Kısayol](../../src/Kst.Acoustics.App/Views/SoundInsulationWindow.axaml.cs#L47)

### P10 · Geçersiz sayısal giriş kullanıcı fark etmeden eski değere dönüyor — orta

25 mm katmana **2001** girildiğinde kutu bu sayıyı gösterdi. Başka alana geçilince herhangi bir açıklama vermeden **25,0 mm** geri geldi. Kütüphane düzenleyicisinde de sayıya çevrilemeyen yoğunluk metni, malzeme satırı değiştirilince eski **800 kg/m³** değerine döndü. Form, ilgili alanın yanında kabul edilen aralığı veya sayı biçimini göstermeli. Hesap ve kayıt aşamalarında hangi değerin kullanıldığı açık olmalı. [Kalınlık kontrolü](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L132) · [Kütüphane formu](../../src/Kst.Acoustics.App/Views/SoundInsulationLibraryWindow.axaml)

### P11 · Bazı geçerli projeler açılır açılmaz değiştirilmiş görünüyor — düşük

0,12345678901234566 m kalınlık içeren geçerli proje açıldığında arayüz değeri **0,123456789012346 m** olarak modele geri yazdı. Kullanıcı işlem yapmadan kaydedilmemiş değişiklik işareti ve **Geri al** etkinleşti. Sayısal fark akustik açıdan ihmal edilebilir, ancak belge takibi açısından anlamlıdır. Görüntüleme için yapılan sayı dönüşümü yalnız gerçek kullanıcı düzenlemesinde belgeye işlenmeli. [Kalınlık alanı](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L132) · [Belge değişiklik takibi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Documents.cs#L67)

### P12 · Başarılı önizleme “Hesaplanamadı” olarak gösteriliyor — düşük

Önizlemede geçerli bir eğri çizilmesine rağmen Rw kartı **Hesaplanamadı** dedi. Aynı duvar **Tam hesap** ile geçerli Rw verdi. Durum çubuğu da ekranda “Tam hesap” adlı düğmeye “Hesapla” adıyla atıfta bulundu. Kart ve düğmede aynı ad kullanılmalı. Eğri önizlenirken **Rw için Tam hesap** ifadesi bir sonraki işlemi açıkça belirtir. [Sonuç kartı](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.cs#L110) · [Önizleme durumu](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Calculation.cs#L79)

### P13 · Bozuk proje açılırken sağlam yedek sunulmuyor — orta

Aynı proje iki kez kaydedildi ve geçerli bir yedek oluşturuldu. Ana dosya okunamaz hâle getirildiğinde normal proje açma işlemi **Proje açılamadı** hatası verdi. Yanındaki yedek aynı proje okuyucusuyla ayrı denemede başarıyla okundu. Dosya seçicisinin filtreleri yalnız proje ve eski JSON dosyalarını listeliyor. Ana dosya okunamazsa yanındaki yedek doğrulanıp tarihi ve proje adıyla **Yedekten aç** seçeneği sunulmalı. Kurtarma sırasında asıl dosya korunmalı. [Dosya seçme filtreleri](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Documents.cs#L26) · [Proje açma](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Documents.cs#L191)

### Doğrulama kapsamı ve hız ölçümü

**270/270 otomatik test ve 800/800 konsol senaryosu geçti.** 270 test içinde adı M03 olan **53 test** ayrıca tek başına çalıştırıldı ve hepsi geçti. 700 ve 1.100 piksel genişlikte grafik, favoride seçili malzemenin korunması, 0,5 ve 710 mm girişler, önizlemeden tam hesaba geçiş, son düzenlemenin karşılaştırmaya ve kompozite alınması, eski duvar dosyasının açılması ve kaydedilmemiş projeyi kapatmayı iptal etme doğrulandı. Ana ekrana dönüşte hem vazgeçme hem de projeyi kaydedip dönme yeniden denemede çalıştı. Arayüz denemeleri Türkçe bölge ayarında gerçek M03 denetimleriyle, ekran ve dosya seçicisi test ortamında çalıştırılarak yapıldı. Örnekler geçici dosyalarla çalıştırıldı. Geri dönüş denemelerinden birinde test aracı zaman aşımına uğradığında uygulama ortak hata günlüğü olan crash.log dosyasının üzerine yazdı. Önceki içerik için doğrulanabilir bir yedek bulunamadı. Uygulama kodu, dağıtılan EXE ve sürüm sayacı bu incelemede değiştirilmedi. [M03 iş akışı testleri](../../src/Kst.Acoustics.Tests/M03WorkflowTests.cs) · [Fiziksel hesap testleri](../../src/Kst.Acoustics.Tests/M03WallCalculationTests.cs) · [TMM testleri](../../src/Kst.Acoustics.Tests/M03TransferMatrixTests.cs)

Kompozitte bir alan düzenlemesi 12 katmanlı, eğrisi önceden hesaplanmış bileşenlerle ölçüldü. İki koşuda, 11 tekrarın ortanca süreleri 8 bileşende **0,50–0,53 ms**, 32 bileşende **1,59–1,80 ms**, 80 bileşende **4,19–4,73 ms** oldu. 80 bileşende tek düzenleme geçici olarak yaklaşık **2,4–2,5 MB** bellek ayırdı. Ölçüm alan değişikliğine verilen yanıtı ve belge geçmişini kapsıyor, çizimin ekranda bitme süresini kapsamıyor. Sekiz bileşenli olağan örnekte işlem hızlı. Büyük belgelerde her alan değişikliğinde tüm proje kopyalanıp metne çevrildiği için tasarruf edilecek yer hesaplanmış eğrilerden çok geri alma geçmişi. [Değişiklik takibi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Documents.cs#L52) · [Kompozit güncellemesi](../../src/Kst.Acoustics.App/ViewModels/SoundInsulationViewModel.Calculation.cs#L233)

## 3. Daha hızlı ve kolay kullanım için öneriler

| Sıra | Kullanıcıya sunulacak değişiklik | Başarı ölçütü |
|---|---|---|
| 1 | **Aktarmadan önce veriyi göster.** Malzeme sayfası, başlık eşleşmeleri, birimler, ilk üç örnek satır ve hedef proje bir ekranda görünsün. Ölçümde R, Dn,e veya τ türü dosyadan okunup doğrulansın. | Sütunları taşınmış malzeme doğru aktarılır veya açık gerekçeyle durur. Yanlış ölçüm türü hesap oluşturmaz. |
| 2 | **Sonuç kartında karar için gereken bilgiyi topla.** Önizleme, hesaplanıyor, tam sonuç ve geçersiz giriş durumları ayrışsın. Sınırlandırılmış bantlar ve derece verilememe nedeni karttan görülsün. | Kullanıcı geçerli önizlemeden tek işlemle Rw’ye ulaşır. Etkilenen banda tıklayarak gerekçeyi görür. |
| 3 | **Ana duvar ile açıklıklı cephenin eğrilerini birlikte göster.** Kapı veya pencere eklenince en çok yalıtım kaybedilen bant ve fark grafikte işaretlensin. Brüt alan, net duvar alanı ve açıklık alanları yan yana görünsün. | Kullanıcı pencere alanını değiştirince cephenin hangi frekansta kaç dB değiştiğini aynı ekranda okuyabilir. [Mevcut grafik](../../src/Kst.Acoustics.App/Views/SoundInsulationView.axaml#L151) |
| 4 | **Katman seçimini klavye ve kesitle birleştir.** Odaktaki satırı vurgula, kesitteki ince katmanları numaralandır, numarayı ad ve kalınlık listesine bağla. Projeden gelen malzeme ile katalogdaki yeni özellikleri iki sütunda karşılaştır. | Kullanıcı aktif katmanı görerek taşıyabilir veya çoğaltabilir. Aynı adlı malzemede değişecek yoğunluğu seçimden önce görebilir. [Kesit çizimi](../../src/Kst.Acoustics.App/Controls/SoundInsulationCrossSectionControl.cs#L57) |
| 5 | **Proje dosyasından doğrudan M03’e gir.** Windows’ta .e4p03 dosyasına çift tıklama ilgili projeyi açsın. Hasarlı dosyada kullanılabilir yedek aynı akışta sunulsun. | M01 ve M02’ye benzer şekilde kullanıcı modül ve dosya seçme adımlarını tekrarlamaz. [Uygulama başlangıcı](../../src/Kst.Acoustics.App/App.axaml.cs#L51) |
| 6 | **Hazır sistemin karşılaştırma dayanağını göster.** Cam örneğinde modelin yanında kaynak numune, ölçülmüş Rw ve mevcut bant farkları yer alsın. Tasarım değişince şablonun kökeni ve son tasarım tanımı ayrı görünsün. | Aynı 4–12–4 örneğinin üç yöntemdeki 18 dB açıklığı, rapor alınmadan önce görülür. |
| 7 | **Büyük projelerde tek kullanıcı işlemini tek geçmiş kaydı yap.** Sayı girişi tamamlanınca değişen alanın eski ve yeni değerini sakla. Alan düzenlemesinde mevcut bileşen eğrilerini kullanmaya devam et. | 80 bileşenli tekrar deneyinde bellek tüketimi azalır. Geri al/yinele sonrasında alanlar ve 21 bant birebir geri gelir. |
| 8 | **Raporu dışarıda yeniden hesaplanabilir yap.** Metin özetinin yanında yüksek hassasiyetli bant tablosu, derecelendirmede kullanılan değerler, yöntem, ölçü birimi ve malzeme kaynağı sunulsun. | Raporu alan kişi aynı Rw, C, Ctr, STC ve OITC sonucuna ulaşır ve her eğrinin ölçüm veya model kaynağını izleyebilir. |

Uygulama sırası olarak önce **P01–P05 ile H04–H05**, ardından **H01–H03 ve H06** ele alınmalı. İlk grup hatalı veya başka projeye ait verinin hesap ve kayda girmesini önler. İkinci grup cam hesaplarının ve raporlanan derecelerin doğrulanmasını sağlar. Yeni dağıtım için kabul adımlarına en az bir gerçek proje açma, bozuk projeden kurtarma, sütunları taşınmış tablo, 4–12–4 cam ve tek/parçalı hava boşluğu örnekleri eklenmeli.

