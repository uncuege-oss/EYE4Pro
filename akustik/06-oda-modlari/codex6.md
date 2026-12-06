# M06 Codex — Oda Modları Hesabı

Bu dosya yeni oturum başlangıcında hızlı referans için tutulur. Ayrıntılı kronolojik günlük değildir; yalnızca güncel kararlar, kapsam, hesap varsayımları, kritik sınırlamalar ve önemli kaynak alanları yazılır.

---

## 1. Kimlik

| Alan | Değer |
|------|-------|
| Program | EYE4PRO Acoustics |
| Modül | M06 — Oda Modları Hesabı |
| Amaç | Dikdörtgen odalarda düşük frekans modlarını, basınç dağılımını ve difüzör ön tasarımını hesaplamak |
| Modül kodu | OM |
| UI rengi | `#C49BE4` |
| Stack | C# + Avalonia (`net10.0`) |
| UI dili | Türkçe |
| Durum | Oda hesabı, panel ön tasarımı, basınç kesitleri, senaryolar ve CSV/DXF çıktıları kullanımda |

---

## 2. Modül Kapsamı

Aktif kapsam:
- Dikdörtgen oda için axial, tangential ve oblique mod frekansları
- Varsayılan 500 Hz, kullanıcı tarafından 0,01–2000 Hz arasında ayarlanabilen üst sınır
- Sıcaklığa bağlı ses hızı
- Schroeder geçiş frekansı
- Oda oran analizi ve Bolt bölgesi yaklaşımı
- Seçili mod için 3D basınç haritası
- Döndürülebilen oda görünümü ve konumu ayarlanabilen X/Y/Z basınç kesitleri
- QRD 1D difüzör ön tasarımı
- Skyline 2D difüzör ön tasarımı
- Düşük frekansta difüzör uygunluk uyarıları

- Mod tipi, yakın veya eş frekans ve Schroeder altı filtreleri, indeksle arama ve üçte bir oktav başına mod sayısı
- Tüm modların ve etkin panel dizisinin birimli CSV çıktısı, panel yüzeylerinin milimetre ölçeğinde üç boyutlu DXF çıktısı
- Adlandırılmış oda ve panel senaryolarını karşılaştırma, uygulama ve `.e4p06` dosyası olarak kaydetme

---

## 3. Fizik Kuralları

Mod frekansı:

```text
f(nx, ny, nz) = (c / 2) * sqrt((nx/Lx)^2 + (ny/Ly)^2 + (nz/Lz)^2)
```

Ses hızı:

```text
c = 331.3 * sqrt(1 + T / 273.15)
```

Mod tipleri:
- Axial: yalnız 1 indeks > 0
- Tangential: tam 2 indeks > 0
- Oblique: 3 indeks > 0

Schroeder geçiş frekansı:

```text
fs = 2000 * sqrt(RT60 / V)
```

Kurallar:
- RT60 boş ya da sıfırsa hacme bağlı sürekli bir eğriyle tahmin edilir. Arayüz tahminin kaynağını ve RT60 değerindeki ±%20 değişimin Schroeder eşiğine etkisini bildirir.
- Frekans sıralaması ve üst sınır karşılaştırması tam duyarlıkla yapılır. Kapasite sınırı, frekans aralığına giren iki milyon moddur.
- Normalize oda oranları yayımlanmış Bolt konturunun sayısallaştırılmış yaklaşımıyla karşılaştırılır. Kontura 0,02 oran birimi yakınlık ayrıca gösterilir. İlk 25 moda kadar komşu frekans çakışmaları sayılır.
- Hatalı oda boyutu, sıcaklık, maksimum frekans veya RT60 çökme yerine uyarılı boş sonuç üretmelidir.
- Modlar özellikle Schroeder frekansı altında anlamlıdır; kullanıcıya bu sınır görünür olmalıdır.

---

## 4. Basınç Haritası Kuralları

Seçili mod için basınç alanı:

```text
p(x, y, z) = cos(nx*pi*x/Lx) * cos(ny*pi*y/Ly) * cos(nz*pi*z/Lz)
```

Kurallar:
- Değer aralığı normalize olarak `-1 .. +1` kalmalıdır.
- `+1` sıkışma, `-1` seyrelme, `0` nötr bölge olarak gösterilir.
- Oda wireframe kutu olarak çizilir.
- Her eksende seçili modun düğüm ve uç değerleri örneklenir. Kenar ve köşeler paylaşılır. Yüzey veya kesit için 32.768 örnek bütçesi aşılırsa görünüm uyarı verir.
- Tabloda mod seçimi değişince basınç haritası aynı modla güncellenir.
- Kamera orbit, pan/zoom ve sağ tık döndürme mantığıyla çalışır.

---

## 5. Difüzör Tasarımı Kuralları

QRD 1D derinlik dizisi:

```text
s(n) = n^2 mod N
d(n) = s(n) * lambda / (2N)
```

Skyline 2D hücre dizisi:

```text
s(x,y) = (x^2 + y^2) mod N
d(x,y) = s(x,y) * lambda / (2N)
```

Kurallar:
- `N` asal sıra değeridir; desteklenen tipik değerler `7, 11, 13, 17`.
- Hedef frekans seçili moda veya kullanıcı girdisine bağlı olabilir.
- Her panel kendi gerekli derinliğini, üretilen derinliği, kırpılan eleman sayısını ve uygunluk kararını verir. Dizi bozulmuşsa sonuç “Önerilmez” olur ve bant gösterilmez.
- Nominal hedef, periyodun kırınım eşiği ve göz genişliğinin üst sınırı ayrı gösterilir. Bunlardan çıkarılan bant geometrik bir ön tahmindir. Saçılmanın doğrulanması ölçüm gerektirir.
- QRD periyodu N × (net kuyu genişliği + bölücü kalınlığı) olarak alınır. Bir periyotta N−1 tam iç bölücü ve iki kenarda yarım bölücü vardır. Skyline panelde bitişik kare bloklar kullanılır.
- Schroeder frekansının belirgin altında kalan hedeflerde difüzör yerine bas tuzağı veya ayarlı yutucu önerisi verilmelidir.
- Skyline görünümü `N x N` kare hücreden oluşur ve izometrik 3B önizleme ile gösterilir.

---

## 6. UI İş Akışı

- Oda, Modlar, Basınç, Dağılım ve Difüzör sekmeleri ayrı açılır. Modlar 100 satırlık sayfalarda listelenir. Tüm modlar CSV komutu filtrelerden bağımsız olarak hesabın tamamını yazar.
- Ardışık düzenlemelerde son giriş arka planda hesaplanır. Yalnız RT60 değiştiğinde mevcut mod listesi kullanılır. Seçim indekslerle korunur. Elle girilen hedef, “Seçili modu kullan” seçilene kadar korunur.
- Oda hesabında hata varsa odaya bağlı panel değerlendirmesi durur. “Bağımsız panel” geçerli sıcaklık ve panel girdileriyle çalışır.
- CSV dosyasında ayırıcı noktalı virgül, ondalık işareti virgüldür. DXF birimi milimetredir. QRD tabanı ön yüzden geriye doğru, Skyline üstleri tabandan yukarı doğru modellenir.
- Uyarı ve durum mesajları kullanıcıya görünür olmalıdır.
- Difüzör tasarımı ayrı sekmede veya aynı pencere içinde net ayrılmış bir bölümde gösterilir.
- Görünür tüm metinler Türkçe olmalıdır.

---

## 7. Kritik Dikkat Notları

- İlk axial mod frekansı oda boyutuyla tutarlı olmalıdır.
- Basınç örnekleri normalize sınır dışına taşmamalıdır.
- Geçersiz girişler hesap motorunda güvenli ele alınmalıdır.
- RT60 tahmini kullanıcı girdisinin yerine sessizce geçmemeli; tahmin olduğu belirtilmelidir.
- Düşük modal frekanslarda QRD difüzör önerisi yanıltıcı olabilir; uygunluk uyarısı korunmalıdır.
- QRD/Skyline derinlik dizileri asal sıra ve maksimum derinlik sınırına göre regresyonla korunmalıdır.

---

## 8. Önemli Kaynak Alanları

Core:
- `src/Kst.Acoustics.Core/RoomModes/RoomMode.cs`
- `src/Kst.Acoustics.Core/RoomModes/RoomModeType.cs`
- `src/Kst.Acoustics.Core/RoomModes/RoomModeInput.cs`
- `src/Kst.Acoustics.Core/RoomModes/RoomModeResult.cs`
- `src/Kst.Acoustics.Core/RoomModes/RoomModeCalculator.cs`
- `src/Kst.Acoustics.Core/RoomModes/RoomRatioAnalyzer.cs`
- `src/Kst.Acoustics.Core/RoomModes/PressureFieldSampler.cs`
- `src/Kst.Acoustics.Core/RoomModes/Diffusers/`

App:
- `src/Kst.Acoustics.App/ViewModels/RoomModesViewModel.cs`
- `src/Kst.Acoustics.App/Views/RoomModesWindow.axaml`
- `src/Kst.Acoustics.App/Views/RoomModesWindow.axaml.cs`
- `src/Kst.Acoustics.App/Controls/RoomModePressureControl.cs`
- `src/Kst.Acoustics.App/Controls/QrdDiffuserPreviewControl.cs`

Test:
- `src/Kst.Acoustics.Tests/`

---

## 9. Korunması Gereken Regresyon Alanları

- İlk axial mod frekansı
- Geçersiz giriş uyarıları
- RT60 tahmini
- Basınç örneklerinin normalize kalması
- QRD kalıntı dizisi
- Skyline hücre dizisi
- Düşük frekans difüzör uygunluk uyarısı
- Maksimum derinlik kırpması

---

## 10. Doğrulama Komutları

Sık kullanılan kontroller:

```bash
dotnet build src/Kst.Acoustics.slnx -c Release
dotnet test src/Kst.Acoustics.Tests/Kst.Acoustics.Tests.csproj -c Release --no-build --filter FullyQualifiedName~M06
dotnet test src/Kst.Acoustics.slnx -c Release --no-build
```

Son bilinen genel hedef:
- Build: 0 hata
- M06 regresyonları dahil mevcut test paketi geçmeli

---

## 11. Oturum Başlangıç Akışı

1. `maincodex.md` oku.
2. Bu dosyayı oku.
3. Mod hesabı için önce `Core/RoomModes` dosyalarını incele.
4. Difüzör değişikliği için `Core/RoomModes/Diffusers` dosyalarını incele.
5. UI değişikliği için `RoomModesViewModel`, `RoomModesWindow` ve ilgili kontrol dosyalarını kontrol et.
6. Formülasyon/görsel örnekleme değişirse regresyon testi ekle veya mevcut M06 testlerini çalıştır.
7. Görünür UI metinlerinde Türkçe karakter kontrolü yap.

## 5 Kasım 2026 — sıralı modül denetimi

Kasım sürümünde aday mod sayısı için iki milyonluk sınır getirilmişti. 4 Aralık düzeltmesi bu sınırı frekans aralığına gerçekten giren modlara uyguluyor. [M06 incelemesi ve doğrulama sonuçları](m06-hata-incelemesi.md)

Ayrıntılı hata listesi ve doğrulama: depo kökündeki `modul-denetimi-2026-11-05.md`.
