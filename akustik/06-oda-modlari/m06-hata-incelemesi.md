# M06 Oda Modları Hesabı — hesap ve kullanım incelemesi

**4 Aralık 2026 · EYE4PRO Acoustics · Windows, Release**

## Uygulama ve doğrulama

Rapordaki 23 bulgu ve yedi kullanım önerisi M06'ya uygulandı. Aşağıdaki tablolar güncel davranışı özetler. Sonraki bölümlerdeki hata örnekleri ve süreler düzeltme öncesi incelemeye aittir.

### Matematiksel hesaplar

| Bulgu | Uygulanan düzeltme ve kontrol |
|---|---|
| M01, M02, M07, M08 | QRD ve Skyline her panel için hedef diziyi, gereken derinliği, üretilebilen geometriyi ve geçerli bant sınırlarını denetliyor. 250 Hz, N=7, 40 mm sınırında QRD'nin 6 kuyusu, Skyline'ın 48 hücresi kırpılıyor. Gerekli derinlikler sırasıyla 392,23 ve 588,34 mm. İkisi de “Önerilmez” ve bant alanı boş. 500 Hz, 150 mm göz ve 400 mm sınırında iki dizi de korunuyor ve geometrik tahmin 500–1144 Hz oluyor. Tam 196 mm'lik kuyu, 196 mm sınırında kırpılmış sayılmıyor. |
| M03 | Sayısallaştırılan Bolt konturunda 1 ∶ 1,5 ∶ 1,5 dışarıda, 1 ∶ 1,7 ∶ 2,1 içeride. Çizgiye 0,02 oran birimi yakın sonuçlar sınır bandında gösteriliyor. Gerçek frekans çakışmaları seçilen odanın ilk 25 moduna kadar ayrıca sayılıyor. |
| M04, M09 | Yüzey ve kesit örneklemesi mod indekslerine uyum sağlıyor. 15 × 4 × 3 m odada (40,0,0) modu 7.202 benzersiz yüzey noktasıyla temsil ediliyor. X=0,1875 m'de düğüm ve X=0,375 m'de −1 elde edildi. Geçersiz çözünürlük reddediliyor, 32.768 noktalık bütçe aşılırsa ilgili görünüm uyarı veriyor. |
| M05, M10 | Hacme bağlı RT60 tahmini sürekli. Ekran RT60'ın kaynağını ve tahmini değerdeki ±%20 değişimin Schroeder eşiğine etkisini veriyor. RT60=0,0049 s ve 125 m³ için sonuçta aynı RT60 korunuyor ve geçiş frekansı yaklaşık 12,52 Hz çıkıyor. |
| M06 | Ses hızı, frekans sınırı, sıralama ve çakışma denetimi tam duyarlıkla çalışıyor. Bağımsız analitik karşılaştırmada 100 oda ve 20.568 modun frekans, indeks, tip ve sıralaması doğrulandı. |

### Program ve kullanım

| Bulgu ve öneri | Uygulanan değişiklik |
|---|---|
| U01, U08, U11 · Öneri 2 | Seçim indeks üçlüsüyle korunuyor. Boyut değiştiğinde aynı indeks yeni odanın yüzeylerini kullanıyor. Tam frekansa bağlı hedef ile elle girilen sabit hedef arasında geçiş yapılabiliyor. |
| U02, U03, U04, U07 · Öneri 1 | Boş veya geçersiz oda girdisi eski sonucu temizliyor. Odaya bağlı karar için güncel hesap gerekiyor. Bağımsız panel tasarımında geçerli sıcaklık yeterli oda girdisi. QRD ve Skyline kendi uyarılarını gösteriyor. Seçicide desteklenen 7, 11, 13 ve 17 sıraları var. |
| U06 · Öneri 3 ve 4 | Düzenlemeler arka planda birleştiriliyor, eski hesap iptal ediliyor. RT60 değişiklikleri mod listesini yeniden üretmiyor. Motor yalnız fiziksel olarak mümkün indeksleri tarıyor ve iki milyon gerçek modla sınırlı. 42,7 m küp ve 500 Hz artık 1.026.719 modla hesaplanıyor. |
| U05, U10 · Öneri 5 | Basınç görünümü kameraya dönük yüzleri çiziyor. İşaret lejantı, X/Y/Z kesitleri, konum ve sığdırma eklendi. QRD çiziminde kuyu, bölücü ve derinlik, Skyline çiziminde blok kenarı ve yüksekliği fiziksel oranlarıyla gösteriliyor. |
| U09, U12, U13 · Öneri 6 ve 7 | Dar ekranda oda, liste, basınç, dağılım ve panel sekmelerine geçilebiliyor. Geri düğmesi modülü açan pencereye dönüyor. Türkçe mod tipleri, 100 satırlık sayfalar, indeksle arama, Schroeder altı ve yakın/eş frekans filtreleri, üçte bir oktav başına mod sayıları eklendi. |
| Öneri 7 · Dosyalar | Adlandırılmış oda/panel senaryoları karşılaştırılıp uygulanabiliyor ve ayrı birer `.e4p06` dosyası olarak saklanabiliyor. Tüm modlar ile kuyu/hücre tabloları CSV'ye, bir periyotluk fiziksel panel yüzeyleri milimetre ölçeğinde DXF'ye yazılıyor. Kayıtta önceki sürüm `.bak` dosyasında korunuyor. |

### Performans

Aynı bilgisayarda, Release sürümünde ısınmış hesap motoruyla 40 × 40 × 40 m ve 500 Hz örneğinde mod sayısı **845.092** kaldı. Çekirdek hesap süresi **212–232 ms'den 112–121 ms'ye**, hesap başına bellek tahsisi **70,81 MiB'den 48,36 MiB'ye** indi. Süreler pencerenin açılmasını ve çizimi kapsamıyor.

## Düzeltme öncesi inceleme

Dikdörtgen odanın özfrekansları ve mod tipleri temel doğrulama örnekleriyle uyuştu. Tasarım kararını etkileyen hatalar özellikle üç çıktıda görüldü. Bazı oda oranları Bolt bölgesinin yanlış tarafında gösteriliyor. Yüksek mertebeli bir modun basınç haritası tüm odada tek renk olabiliyor. Kuyu derinlikleri kırpılıp tasarım dizisi bozulduğunda difüzör yine “Uygun” sonucu verebiliyor.

**23 bulgunun 10’u matematiksel hesaplarda, 13’ü program davranışında.** Dokuz P1 bulgusu tasarım kararını veya kullanıcının hesap girdisini etkiliyor. Dokuz P2 bulgusu belirli koşullarda yanlış yorum, sonuç kaybı ya da belirgin bekleme yaratıyor. Beş P3 bulgusu gösterim, gezinme veya çekirdek API sınırlarıyla ilgili. Aksi belirtilmedikçe sayısal bulgular güncel kod çalıştırılarak elde edildi. Ölçülen süreler bu bilgisayara aittir.

## 1. Matematiksel hesaplar

### Doğru çalışan hesaplar

| Kontrol | Referans ve gözlem |
|---|---|
| Temel frekanslar ve mod tipleri | Rijit duvarlı, boş dikdörtgen odada frekans, ses hızının yarısıyla üç eksendeki `n/L` terimlerinin kareler toplamının karekökünün çarpımıdır. 5 × 4 × 3 m, 20 °C ve 500 Hz sınırında **942 mod** bulundu. Bunların 33’ü eksenel, 277’si teğetsel, 632’si eğik. İlk eksenel mod **34,32 Hz**. |
| Bağımsız oda örneği | 5 × 4 × 2,6 m odada ilk üç frekans **34,32, 42,90 ve 54,94 Hz**. COMSOL’un boş oda için yayımladığı analitik tablodaki ilk üç değer sırasıyla 34,3, 42,9 ve 54,9 Hz. |
| Eş frekanslı bağımsız modlar | 4 m küpte 86 Hz’e kadar **42,90 Hz’de üç**, **60,67 Hz’de üç**, **74,31 Hz’de bir** ve **85,80 Hz’de üç** mod bulundu. Aynı frekansta farklı indekslerin ayrı listelenmesi doğru. |
| Schroeder frekansı | Hacim 60 m³ ve girilmiş RT60 = 0,60 s için `2000 × √(RT60/V)` = **200,0 Hz**. Bu değer istatistiksel modal örtüşme hakkında bir tahmindir. |
| Basınç ve kuyu dizileri | Rijit duvarlar için üç kosinüsün çarpımı, doğrudan nokta hesabında düğümü ve karşıt fazları verir. N = 7 QRD kalıntıları **0, 1, 4, 2, 2, 4, 1** sırasındadır. Skyline aynı sırada 49 hücre üretir. |

[Dikdörtgen oda analitik karşılaştırması](https://doc.comsol.com/6.4/doc/com.comsol.help.models.mph.eigenmodes_of_room/eigenmodes_of_room.html) · [BBC Research, düşük frekansta oda cevabı](https://downloads.bbc.co.uk/rd/pubs/reports/1992-08.pdf) · [M06 hesap testleri](../../src/Kst.Acoustics.Tests/Program.cs#L943)

### M01 · P1 · Bozulmuş difüzör dizisine “Uygun” kararı veriliyor

250 Hz hedef, 343,2 m/s ses hızı, N = 7, 70 mm kuyu genişliği ve 40 mm derinlik sınırında QRD sonucu **0, 40, 40, 40, 40, 40, 40 mm** oldu. Skyline’da da yalnız 0 ve 40 mm kaldı. Her iki sonuç **“Uygun”** ve **4290–2451,4 Hz** çalışma bandı gösterdi. QRD ayrıca gerçek dizilimin oluşmadığı uyarısını verdi. Uygunluk kararı hedef frekansı ve Schroeder eşiğini kullanıyor. Oluşan derinlikleri ve bant uçlarının sırasını denetlemiyor. Önce geometrinin hedef diziyi ve geçerli bir bandı sağlayıp sağlamadığı kontrol edilmeli. [QRD kırpma denetimi](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/QrdDiffuserCalculator.cs#L38) · [Uygunluk kararı](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/DiffuserSuitabilityAnalyzer.cs#L9)

### M02 · P1 · Gösterilen çalışma bandı, difüzörün fiziksel tasarımından çıkarılamıyor

500 Hz hedef, 343,2 m/s, N = 7, 150 mm göz ve 400 mm sınırında kırpılma yok. En derin QRD kuyusu **196,1 mm**, en derin Skyline hücresi **294,2 mm**. Program alt sınırları sırasıyla **875,1 ve 583,3 Hz** verdi. İki dizi de aynı 500 Hz tasarım dalga boyundan üretilmişti. Derinlik denkleminden geri hesapta `f₀ = c × sₘₐₓ / (2 × N × dₘₐₓ)` kullanılır. Motorun alt sınırında `sₘₐₓ/N` çarpanı yoktur. Ayrıca kuyu genişliği 20 mm’ye düşürülürse QRD alt sınırı değişmez. Oysa ideal periyodik panelin periyodu 140 mm’ye düşer ve dik gelişte ilk sıfır dışı yayılan kırınım mertebesi yaklaşık **2451 Hz**’de başlar. Nominal tasarım frekansı, derinlik/genişlik sınırları ve ölçümle doğrulanmış saçılma aralığı ayrı gösterilmeli. [QRD bant hesabı](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/QrdDiffuserCalculator.cs#L38) · [Skyline bant hesabı](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/SkylineDiffuserCalculator.cs#L42) · [Lock ve Holloway, tasarım ve periyot koşulları, §3.1](https://www.acoustics.asn.au/conference_proceedings/AAS2015/papers/p81.pdf#page=7)

### M03 · P1 · Bolt bölgesi hem yanlış kabul hem yanlış ret üretiyor

**4,5 × 4,5 × 3 m** odanın normalize oranı **1 : 1,5 : 1,5**. Program “Bolt bölgesi içerisinde” ve “akustik olarak tercih edilir” dedi. Yayımlanmış Bolt konturunda bu nokta dışarıda. İlk iki eksenel mod **38,13 Hz**’de tam çakışıyor. Ters yönde, **6,3 × 5,1 × 3 m** odanın **1 : 1,7 : 2,1** noktası konturun içindeyken program dışarıda dedi. Kod kaba dikdörtgen sınırlar ve iki doğru kullanıyor. Yayımlanmış konturla doğrulanmış bir sınır uygulanmalı. Odaya özgü çakışmalar ayrıca hesaplanan modlardan gösterilmeli. [Bölge kararı](../../src/Kst.Acoustics.Core/RoomModes/RoomRatioAnalyzer.cs#L50) · [Klipsch tarafından izinle yayımlanan Bolt diyagramı, s. 2](https://assets.klipsch.com/files/Dope_680201_v9n1.pdf#page=2)

### M04 · P1 · Sabit yüzey ızgarası düğümleri ve karşıt fazı bütünüyle kaçırabiliyor

**15 × 4 × 3 m**, 20 °C ve 500 Hz üst sınırında **(40,0,0)** modu **457,61 Hz** olarak listelendi. Altı yüzeydeki **2.646 örneğin tamamı +1** çıktı. Aynı motor noktasal hesapta yüzey üzerindeki X = 0,1875 m için yaklaşık **0**, X = 0,375 m için **−1** veriyor. Her eksende 20 aralık kullanıldığından örnekler aynı faza denk geliyor. Her eksenin örnek sayısı seçili mod indeksine göre belirlenmeli. Çözünürlük bütçesi yetmiyorsa eksik ayrıntı işaretlenmeli veya kesit sunulmalı. [Sabit örnekleme](../../src/Kst.Acoustics.Core/RoomModes/PressureFieldSampler.cs#L14) · [Noktasal basınç](../../src/Kst.Acoustics.Core/RoomModes/PressureFieldSampler.cs#L57)

### M05 · P2 · Hacme bağlı RT60 tahmini küçük boyut değişiminde tasarım uyarısını değiştiriyor

RT60 boşken **4,99 × 4 × 2 m** odanın hacmi 39,92 m³, tahmini RT60 değeri 0,35 s ve Schroeder frekansı **187,3 Hz**. Uzunluk 1 cm artırılınca 40 m³ eşiği geçiliyor. Tahmin 0,45 s, geçiş frekansı **212,1 Hz** oluyor. Aynı **145 Hz** difüzör hedefi ikinci durumda Schroeder uyarısı alıyor. Hacim dilimleri arasındaki sıçrama, ölçülen bir sönüm değişimi izlenimi veriyor. Girdi tahminiyken eşik duyarlılığı gösterilmeli ve oda tedavisini etkileyen kararda ölçülmüş RT60 tercih edilmeli. [Hacim dilimleri](../../src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs#L128) · [Difüzör eşiği](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/DiffuserSuitabilityAnalyzer.cs#L21)

### M06 · P2 · Erken yuvarlama üst sınır ve frekans sırasını değiştiriyor

20 °C’de kullanılan denklem **343,2146227 m/s** verir. Motor ara değeri **343,21**’e yuvarlar. **1,11 × 1 × 1 m** odada 773 Hz sınırında **(5,0,0)** modunun tam frekansı **773,00591 Hz** iken mod kabul edildi. Başka bir örnekte, **5,01 × 4,99 × 3,15 m** odada analitik olarak **153,67524 Hz** olan mod, **153,66752 Hz** olan modun önüne geçti. Listede ikisi de 153,67 Hz. Etki küçük ama sınırdaki sayıyı ve yakın mod analizini değiştiriyor. Hesaplama, eleme ve sıralama tam duyarlıkla yapılmalı. Yuvarlama gösterime bırakılmalı. [Ses hızı](../../src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs#L95) · [Mod kaydı ve sıralama](../../src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs#L58)

### M07 · P2 · Kırpılma sınırına eşit derinlik hatalı uyarı veriyor

343 m/s, 500 Hz ve N = 7 için QRD’nin kuramsal azami derinliği tam **196 mm**. Sınır 196 mm girilince her kuyu hedef değerini koruduğu halde kırpılma uyarısı oluştu. Ters yönde, çekirdek API’ye **100,06 mm** sınır verilince yuvarlanan fiziksel sonuç **100,1 mm** oldu. Kırpılma bayrağı ham derinliğin sınırı aşıp aşmadığına göre tutulmalı. İmalat adımına yuvarlanan değer de sınırı korumalı. [Derinlik ve uyarı](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/QrdDiffuserCalculator.cs#L27) · [Skyline derinlikleri](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/SkylineDiffuserCalculator.cs#L29)

### M08 · P2 · Çekirdek API özel bant sınırlarını doğrulamıyor

İsteğe bağlı alt ve üst sınırlar **1100 / 1000 Hz** verildiğinde ters bant kabul edildi. Alt sınır `NaN`, üst sınır **−7 Hz** iken de QRD sonucu “Uygun” kaldı. Mevcut pencerede kullanıcı bu alanları girmiyor. Hesaplayıcıyı çağıran başka bir akış, geçersiz değerleri geçerli tasarım sonucu olarak alabiliyor. Sonluluk, pozitiflik ve bant sırası girişte denetlenmeli. [QRD doğrulaması](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/QrdDiffuserCalculator.cs#L54) · [Skyline doğrulaması](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/SkylineDiffuserCalculator.cs#L60)

### M09 · P3 · Geçersiz yüzey çözünürlüğünde sayısal olarak bozuk sonuç dönüyor

`SampleSurface` çözünürlüğü **0** olduğunda altı nokta döndü ve altısının da basıncı `NaN` oldu. **−1** sessizce boş liste verdi. Normal arayüz 20 kullanıyor. Çözünürlük için geçerli bir aralık tanımlanmalı ve aralık dışı istek tek anlamlı sonuç üretmeli. [Yüzey örnekleyicisi](../../src/Kst.Acoustics.Core/RoomModes/PressureFieldSampler.cs#L39)

### M10 · P3 · Etkin RT60 çıktısı ve türetilen Schroeder değeri tutarsız olabiliyor

5 m kenarlı küpte çekirdeğe **0,0049 s** girildiğinde sonuçtaki etkin RT60 **0,00 s**, aynı girişle hesaplanan Schroeder frekansı **12,5 Hz** oldu. Ayrı bir sayısal sınır deneyinde, 0,1 m kenarlı küp ve sonlu en büyük `double` RT60 ile sonuç uyarısız sonsuza çıktı. İkinci değer arayüz sınırlarının dışındadır. Etkin RT60 sayısal sonuçta tam duyarlıkla tutulmalı ve türetilen değer sonluluk denetiminden geçmeli. [RT60 ve Schroeder hesabı](../../src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs#L77)

## 2. Program davranışı

### U01 · P1 · Oda düzenlemesi seçili modu ve kullanıcının difüzör hedefini siliyor

**5 × 4,5 × 3 m** odada **(1,1,0)** modu **51,30 Hz**’de seçildi, difüzör hedefi elle **257,5 Hz** yapıldı. Yalnız RT60’ı **0,7 s** yapmak seçimi **(1,0,0)** moduna, her iki difüzörün hedefini **34,3 Hz**’e döndürdü. Üst frekansı 500’den 600 Hz’e çıkarmak da hâlâ listede bulunan seçimi düşürdü. Seçim indeks üçlüsüyle korunmalı ve “seçili modu izle / elle gir” tercihi olmalı. [İlk moda dönüş](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L118) · [Seçimin hedefi değiştirmesi](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L140)

### U02 · P1 · Zorunlu alan boşken Hesapla eski girdiyle başarı gösteriyor

Genişlik alanındaki **4 m** silinip giriş tamamlandı. Denetim boş ve doğrulama hatalıydı. **Hesapla** etkin kaldı. Tıklandığında görünüm modelinde kalan 4 m kullanıldı ve normal durum mesajıyla **942 mod** tekrar yayımlandı. Girdi doğrulaması komutu ve sonuçların güncellik işaretini birlikte yönetmeli. Kullanıcı hangi alanı tamamlaması gerektiğini görmeli. [Genişlik alanı](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L35) · [Hesapla komutu](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L94)

### U03 · P1 · Oda hesabı reddedilse bile difüzör odaya uygun gösterilebiliyor

**100 × 100 × 100 m, 2 kHz** girdisi güvenli iş sınırını aştı. Oda özeti **0 m/s**, boş RT60 ve sıfır mod gösterdi. Aynı durumda hedef elle **1.000 Hz** seçildiğinde her iki difüzör **“Uygun”**, QRD uyarı alanı **“Uyarı yok”** gösterdi. Bağımsız bir panel geometrisi hesaplanabilir. Ancak kullanılabilir oda sonucu yokken odaya bağlı uygunluk ve yerleşim önerisi belirsiz olarak işaretlenmeli. [Boş oda sonucu](../../src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs#L27) · [Ses hızı yedeği ve Schroeder aktarımı](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L174)

### U04 · P1 · Skyline’a özgü kırpılma uyarısı ekrana ulaşmıyor

**500 Hz**, N = 7, 70 mm göz, 220 mm sınırında QRD’nin 196,1 mm’lik en derin kuyusu sığıyor. Skyline’ın **294,2 mm** gerektiren hücreleri **220 mm**’ye kırpılıyor. Skyline hesaplayıcısı uyarı üretti. Ekrandaki ortak uyarı ve uygunluk alanı QRD sonucuna bağlı olduğu için Skyline seçiliyken onun uyarısı görünmedi. Etkin sekme kendi durumunu ve uyarılarını göstermeli. [Ekran bağları](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L225) · [Skyline uyarısı](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/SkylineDiffuserCalculator.cs#L45)

### U05 · P1 · Karşıt duvarlar arasında kamera döndüğünde basınç işareti değişmiyor

**(1,0,0)** modunda X = 0 duvarı +1, karşı duvar −1 değerindedir. Gerçek basınç denetiminin 360 × 360 piksel çiziminde iki karşıt bakış için kamera 180° çevrildi. Her iki görüntünün merkez pikseli de **mavi, #3A88C8** çıktı. Noktalar derinliğe göre sıralanmıyor ve opak çiziliyor. Son çizilen X yüzü diğerini örtüyor. Öndeki yüz çizilmeli veya görünen/gizli yüzleri açıkça ayıran bir kesit kullanılmalı. [Çizim sırası](../../src/Kst.Acoustics.App/Controls/RoomModePressureControl.cs#L124) · [Altı yüzün sırası](../../src/Kst.Acoustics.Core/RoomModes/PressureFieldSampler.cs#L18)

### U06 · P2 · Her düzenleme arayüzü bekletiyor ve aynı iki difüzörü tekrar hesaplatıyor

**10 × 9 × 8 m** odada gerçek frekans denetimini **1800 → 1900 → 1800 Hz** değiştirmek, sırasıyla **445.576 → 523.442 → 445.576** satır yayımladı. Arayüz iş parçacığındaki gecikmeler **159 / 130 / 113 ms**, düzenleme başına tahsis **45,5–50,5 MiB** ölçüldü. Küçük bir odada tek RT60 düzenlemesi de bir oda sonucuyla birlikte QRD ve Skyline sonucunu **ikişer kez** yayımladı. Mod frekansları RT60’a bağlı değildir. Ağır hesabı arka plana almak ve yalnız değişen girdiye bağlı sonuçları yenilemek iki maliyeti de azaltır. [Girdi olayları](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L76) · [İki hesap yolu](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L128)

### U07 · P2 · Asal sıra seçicisinin kendi artırma düğmesi geçersiz tasarım oluşturuyor

Varsayılan **7** değerinde bir kez artırma **9** veriyor. Desteklenen sıralar **7, 11, 13, 17**. Her iki tasarım boşalıyor. QRD’de **0–0 Hz** ve **0 × 600 × 0 mm** görünmesi geçersiz girişi ölçülmüş sonuç gibi sunuyor. Seçim doğrudan desteklenen dört değerden yapılmalı. Hatalı durumda sayısal kartlar boş gösterilmeli. [Asal sıra denetimi](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L195) · [Desteklenen sıralar](../../src/Kst.Acoustics.Core/RoomModes/Diffusers/QrdDiffuserCalculator.cs#L90)

### U08 · P2 · Otomatik hedefi elle yeniden girmek mümkün olmayabiliyor

İlk mod **34,32 Hz**, otomatik difüzör hedefi **34,3 Hz**. Hedef alanı alt sınırı **40 Hz** ve gösterim tam sayı. İlk otomatik değeri **34** gösterdi. Alan 250 Hz iken **34,3** elle yazılıp odak değiştirildiğinde **250** geri geldi. Ayrıca girilen **257,5 Hz** hesapta korunurken ekranda **258** görüldü. Otomatik ve elle giriş aynı aralığı ve gösterim hassasiyetini kullanmalı. [Hedef denetimi](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L190) · [Otomatik hedef](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L145)

### U09 · P2 · Dar pencerede sonuç tablosu ve Skyline çizimi kayboluyor

Gerçek pencere **1100 × 480** iken mod tablosu 390 birim genişlikteydi. **800 × 480**’de 90’a, **640 × 480**’de sıfıra düştü. **600 × 480**’de Skyline çiziminin genişliği ve hücre tablosunun alanı da sıfırdı. Sabit 260 birimlik giriş paneli ve 350 birimlik basınç paneli kalan alanı tüketiyor. Dar düzende giriş, tablo ve sahne sekme veya alt alta panellerle erişilebilir olmalı. [Ana yerleşim](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L13) · [Basınç paneli](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L111) · [Skyline yerleşimi](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L282)

### U10 · P2 · Difüzör önizlemesi farklı fiziksel oranlara aynı resmi veriyor

Aynı 480 × 260 çizim alanında **420 × 300 × 196 mm** ve **1050 × 900 × 196 mm** QRD panelleri piksel düzeyinde aynı görüntüyü üretti. Skyline’da da **340 × 340 × 323 mm** ile **2550 × 2550 × 323 mm** aynı göründü. Görüntü eleman sayısına ve göreli derinliğe göre boyutlandırılıyor. Ortak “Panel yüksekliği” girdisi de kare Skyline panelinin boyunu değiştirmiyor. İmalat oranlarını okumaya elverişli bir görünüm için ortak fiziksel ölçek ve ölçü çizgileri, göreli görünümde ise “şematik” etiketi kullanılmalı. [QRD çizimi](../../src/Kst.Acoustics.App/Controls/QrdDiffuserPreviewControl.cs#L59) · [Skyline ölçeği](../../src/Kst.Acoustics.App/Controls/SkylineDiffuserPreviewControl.cs#L47)

### U11 · P3 · Görünüm modelinde değişmeyen mod, eski oda yüzeylerini taşıyabiliyor

Tablo bağlı olmadan görünüm modelinde genişlik **4 → 3,6 m** yapıldı. İlk eksenel modun indeksleri ve frekansı eşit kaldığından seçim değişikliği olayı çalışmadı. Eski 2.646 noktanın **609’u** yeni odanın dışında, en büyük Y hâlâ **4 m** idi. Aynı işlem mevcut masaüstü penceresinde tablo seçiminin yenilenmesiyle doğru sonuç verdi. Örnekleme oda boyutlarına da bağlanırsa yeniden kullanım ve arayüz değişiklikleri tablo olayının yan etkisine bağlı kalmaz. [Seçim ve örnekleme](../../src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs#L140) · [Modun değer eşitliği](../../src/Kst.Acoustics.Core/RoomModes/RoomMode.cs#L6)

### U12 · P3 · Geri düğmesi modülü açan ekrana dönmüyor

Mühendislik ana ekranından açılan M06 o ekranın konum ve boyutunu devraldı. **Geri** ile akustik başlatıcısı farklı boyut ve konumda açıldı. Geri dönüş hedefi pencereyi açan akıştan alınmalı ve pencere yerleşimi korunmalı. [Mühendislik giriş noktası](../../src/Kst.Acoustics.App/Views/EngineeringHomeWindow.axaml.cs#L97) · [Geri işlemi](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml.cs#L13)

### U13 · P3 · Türkçe arayüzde mod tipi İngilizce kalıyor

Türkçe yerel ayarla gerçek tabloda ve seçili mod kartında **Axial, Tangential, Oblique** gösterildi. İki görünümün aynı Türkçe karşılıkları kullanması, filtre ve sonuç okuma işlemlerinde terminolojiyi tutarlı kılar. [Tablo](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L147) · [Seçili mod](../../src/Kst.Acoustics.App/Views/RoomModesWindow.axaml#L165)

### Doğrulamanın kapsamı

Çözüm **Release, 0 hata ve 0 uyarı** ile derlendi. Otomatik testlerde ana paket **270/270**, metraj **38/38** geçti. Ayrı konsol koşularında akustik **800/800**, Core **121/121** geçti. Akustik konsolundaki **10 kontrol doğrudan M06’ya** aitti. Ekran bulguları gerçek Avalonia kontrollerinin ekransız çalıştırılmasıyla sınandı. UI dışındaki örnekler ilgili maddelerde “çekirdek API” veya “görünüm modeli” olarak belirtilmiştir. Fiziksel panelin saçılma katsayısı ve ölçülmüş bir odanın frekans cevabı bu deneylerde ölçülmedi. [Mevcut M06 regresyonları](../../src/Kst.Acoustics.Tests/Program.cs#L207) · [Hesap büyüklüğü koruması](../../src/Kst.Acoustics.Tests/ModuleAuditRegressionTests.cs#L118)

## 3. Daha hızlı ve kolay kullanım için öneriler

| Öncelik | Değişiklik | Kabul ölçütü |
|---|---|---|
| 1 | **Girdi ve karar durumunu birleştirin.** Eksik oda, bağımsız panel tasarımı, kırpılmış panel ve geçerli oda/panel değerlendirmesine ayrı durum verin. Her difüzör kendi uyarısını ve hedef dizi için gereken derinliği göstersin. | Boş genişlikle yeni hesap yayımlanmaz. 250 Hz / 40 mm örneğinde gerekli ideal derinlikler QRD için yaklaşık **392 mm**, Skyline için **588 mm** gösterilir. |
| 2 | **Seçimi koruyun.** Tabloda indeks üçlüsüyle seçim yapın. Elle girilen hedefi kilitleme, “seçili modu kullan” ve geçerli asal sıra seçenekleri ekleyin. | RT60 veya üst frekans değiştiğinde hâlâ mevcut olan seçili mod ve elle girilmiş 257,5 Hz korunur. |
| 3 | **Yalnız değişen hesabı çalıştırın.** Boyut, sıcaklık veya frekans sınırı değişince modal listeyi yenileyin. RT60 düzenlemesinde geçiş frekansını ve ona bağlı yorumu güncelleyin. Arka planda son isteği çalıştırın, eski işi iptal edin. | Seri girişler tek güncel sonuç verir. 10 × 9 × 8 m / 1900 Hz örneğinde düzenleme sırasında arayüz girdiyi almaya devam eder. |
| 4 | **Mod aramasını fiziken mümkün indekslerle sınırlayın.** Her `nx, ny` için kalan frekans bütçesinden azami `nz` değerini çıkarın. İş ve sonuç belleği sınırlarını koruyun. Yüz binlerce satır için filtre ve sayfalı/isteğe bağlı liste düşünün. | 40 m küp / 500 Hz referansında **845.092 mod** aynı kalır. Bugünkü çekirdek ölçümü **212–232 ms** ve çalıştırma başına **70,81 MiB**. Hız ve tahsis sonraki sürümde aynı veriyle karşılaştırılabilir. |
| 5 | **Basınç haritasını seçilen moda göre örnekleyin.** Düğüm, pozitif ve negatif faz lejantı, eksen/kot işaretleri ve X/Y/Z kesiti ekleyin. Köşe ve kenar örneklerini paylaşın. Varsayılan 2.646 yüzey örneğinin **2.402’si** benzersiz konumdur. | (40,0,0) örneğinde yüzeyde hem işaret değişimi hem düğüm görülür. Karşıt bakışlarda ilgili ön duvarın rengi değişir. |
| 6 | **Mod listesini tasarım sorularına göre süzün.** Eksenel/teğetsel/eğik filtreleri, Schroeder altı görünümü, yakın veya eş frekanslı mod grupları ve üçte bir oktav başına mod sayısı sunun. Gruplanan modların indeksleri ayrı seçilebilsin. | 4 m küpte 42,90 Hz grubunun üç bağımsız modu ve üç ayrı basınç şekli erişilebilir kalır. |
| 7 | **Dar ekran ve çıktı akışını tamamlayın.** Giriş, liste ve çizim arasında hızlı geçiş sağlayın. Mod tablosu ile kuyu/hücre dizisi için birimli CSV, tasarım karşılaştırması için oda ve panel girdilerini içeren kaydedilebilir senaryo düşünün. DXF üretiminde bölücü kalınlığı ve fiziksel ölçek açık tanımlansın. CSV/DXF modül belgelerinde ileri fazdır. | 640 × 480’de tüm ana sonuçlara erişilir. CSV’ye aktarılan mod sayısı, frekanslar ve panel ölçüleri ekrandaki hesapla eşleşir. |
