# M04 Codex — Ses Bariyeri ve Çevresel Gürültü

Bu dosya yeni oturum başlangıcında hızlı referans için tutulur. Ayrıntılı kronolojik günlük değildir; yalnızca güncel kararlar, kapsam, hesap varsayımları, kritik sınırlamalar ve önemli kaynak alanları yazılır.

---

## 1. Kimlik

| Alan | Değer |
|------|-------|
| Program | EYE4PRO Acoustics |
| Modül | M04 — Ses Bariyeri ve Çevresel Gürültü |
| Amaç | Bina cephesinde bariyer öncesi/sonrası dış gürültü seviyelerini hesaplamak ve görselleştirmek |
| Referans yaklaşım | ISO 9613-2 eğilimleri, Maekawa, Kurze-Anderson |
| Stack | C# + Avalonia (`net10.0`) |
| UI dili | Türkçe |
| Durum | Tamamlandı; gelişmiş modelleme ve bakım sürüyor |

---

## 2. Modül Kapsamı

Aktif kapsam:
- Dikdörtgen prizma bina modeli
- Bina ön cephesinde otomatik alıcı grid
- Noktasal, çok noktalı, çizgisel ve trafik kaynakları
- Tek veya çoklu düz bariyer senaryosu
- Bariyer yüksekliği, uzunluğu, alt kotu, cephe mesafesi, merkez X ve etkinlik durumu. Kalınlık malzeme kaydında tutulur.
- Bariyer malzeme kütüphanesi ve manuel/Excel malzeme girişi
- 8 oktav bant hesabı: `63, 125, 250, 500, 1000, 2000, 4000, 8000 Hz`
- Bariyersiz, bariyerli ve insertion loss sonuçları
- `dB(A)` geniş bant sonuç
- Cephe renk haritası, alıcı sonuç tablosu ve frekans tablosu
- Orbit kamera, pan ve zoom destekli yazılım tabanlı 3B/izometrik önizleme
- Çok sayfalı PDF, alıcı ve oktav CSV çıktısı, Excel malzeme tablosu ve ölçülmüş kaynak spektrumu aktarımı

Kapsam dışı / ileri faz:
- Resmi sertifikasyon veya ÇED hesabı
- Tam CNOSSOS/FHWA/NMPB resmi trafik modeli
- BEM/FEM veya tam dalga çözücü
- Topografya, meteoroloji sınıfları, rüzgar ve sıcaklık gradyanı
- Çok cepheli kentsel kanyon için tam ray tracing

---

## 3. Koordinat ve Geometri Kuralları

- `X`: bina cephesi boyunca yatay eksen
- `Y`: bina önünden kaynak yönüne mesafe ekseni
- `Z`: yükseklik ekseni
- Ön cephe Y koordinatı `Building.CenterY` değeridir. Bariyerin dünya Y koordinatı `CenterY - DistanceFromBuilding`, alıcınınki `CenterY - FacadeReceiverOffset` olur.
- Nokta ve çizgi kaynaklarının koordinatları dünyaya göredir. İki perde arasındaki kaynak yalnız alıcı yönünde kalan perdelerle etkileşir.
- Alıcı grid tek satır/sütun durumunda merkezlenmelidir.
- Kaynak, bariyer ve bina sıralaması doğrulanmalı; hatalı geometri uyarı üretmelidir.

---

## 4. Hesap Kuralları

Temel seviye yaklaşımı:
- `Lp(f) = Lw(f) + Dc(f) - A(f)`
- `A(f) = Adiv + Aatm + Agr + Abar + Amisc`

Aktif bileşenler:
- Geometrik yayılım
- Standart basınçta ISO 9613-1 bant merkezi katsayılarıyla atmosferik absorpsiyon
- Basitleştirilmiş zemin etkisi / ayar bağlı düzeltme
- Bariyer kırınımı
- Bariyer malzeme iletim yolu
- Sınırlı absorptif yüz etkisi
- Sınırlı cephe-bariyer yansıma cezası

Genel kurallar:
- Verilen ve desteklenen oktavlar hedef güce normalize edilir. Eksik bantlar boş kalır. Boş spektrumda toplam güç sekiz banda eşit enerjiyle dağılır.
- `OverallLw`, kaynak spektrumunu enerji bazlı hedef toplam seviyeye normalize eder.
- Çoklu kaynaklar aritmetik değil enerji toplamıyla birleşir.
- A-ağırlıklama bant sonuçlarından enerji toplamıyla üretilir.
- Bariyer zayıflatması negatif değer üretmemelidir.
- Sayısal sonuçlarda `NaN`/`Infinity` güvenli şekilde engellenmelidir.

---

## 5. Bariyer Kırınım ve İletim Kuralları

- Kırınım üst, sol ve sağ kenarları ve yerden yüksek perdede alt kenarı değerlendirir. Her sonlu kenarın en kısa geçiş noktası hesaplanır.
- Yol farkı:
  `delta = d1 + d2 - d0`
- Fresnel sayısı:
  `N = 2 * delta / lambda`
- Maekawa ve Kurze-Anderson yardımcı formülleri ortak `NoiseBarrierDiffraction` alanında tutulur.
- Sonlu uzunluk etkisi yan kenar kaçaklarıyla hesaba katılır.
- Bariyer malzemesinin `TL/R(f)` değeri düşükse toplam performans malzeme iletim yolu tarafından sınırlanır.
- Diffracted ve transmitted enerji yolları enerji bazlı birleştirilir.
- Absorptif yüzler tam yansıma modeli değildir; kırınım/kaçak enerjisi ve yansıma cezası üzerinde sınırlı katkı olarak modellenir.

---

## 6. Çoklu Bariyer Kuralları

- Proje bir bariyer listesi içerir. Boş liste bariyersiz referans hesabına izin verir.
- Ardışık perdelerin üst yolu görünür kenarlar üzerinden hesaplanır. Yan ve alt kaçaklarda etkili tek perde yaklaşımı kullanılır.
- Malzeme iletimi bant bazındadır. Eksik TL verisinde kullanılan Rw tahmini uyarılarda gösterilir.
- Seçili alıcı için çizilen yol, motorun o hesapta sakladığı temsilî kırınım yoludur. Hesaplanmamış alıcılar ayrı gösterilir.

---

## 7. Trafik ve Çizgisel Kaynak Kuralları

- Çizgi gücü segmentlere paylaştırılır. Trafik emisyonu metre başına güç olarak uygulanır. Her segmentte geometrik yayılım analitik olarak bütünleştirilir. Sıfır debi ses katkısı üretmez.
- Trafik kaynakları debi, ortalama hız ve ağır taşıt oranından oktav spektrumu üretir.
- Trafik için seçilebilir önizleme profilleri:
  - CNOSSOS-EU benzeri
  - FHWA TNM benzeri
  - NMPB Routes benzeri
- Bu profiller resmi standart tabloları değildir; davranış trendi veren mühendislik önizleme modelleridir.
- Trafik kaynağı seçiliyken manuel `OverallLw` alanı kullanıcı beklentisini bozmasın diye gizlenir; motor trafik parametrelerini esas alır.
- Hafif ve ağır taşıtların spektral ağırlıkları farklıdır. Profilin hız ve ağır taşıt oranına tepkisi mühendislik tahminidir.

---

## 8. Malzeme Kütüphanesi

Bariyer malzemesi alanları:
- Kimlik, ad, kategori
- Kalınlık
- Yüzey kütlesi
- `Rw` / genel `TL`
- 8 oktav `TL` bantları
- 8 oktav absorpsiyon bantları
- `NRC`
- Kaynak
- Güven / confidence
- Notlar

Kurallar:
- Yerleşik malzemelerde kaynak ve güven alanları dolu olmalıdır.
- Kütüphane okuma/yazma hataları sessiz yutulmamalı; `LastError` veya durum mesajıyla görünür olmalıdır.
- Excel şablonu 8 oktav `TL` ve `Alpha` değerleriyle round-trip yapabilmelidir.
- Genel Rw/NRC ve ayrıntılı bant girişi seçilebilir. Excel aktarımı başlıkları ve fiziksel sınırları denetler. Hatalı satır ve hücreler belirtilir.
- Atanan malzemeler proje dosyasında saklanır. Eski tek bariyerli dosyalar açılışta dönüştürülür. Sürüm ve içerik kontrolleri tamamlanınca etkin proje değiştirilir.
- Kullanıcı `.dwg` gibi yanlış çıktı uzantısı verirse sahte format üretilmemelidir.

---

## 9. UI İş Akışı

- Ana ekran sol/orta/sağ düzenindedir:
  - Sol/sağ paneller: senaryo, kaynak, bariyer ve malzeme girişleri
  - Orta: geniş önizleme/3B sahne
  - Alt/yan: sonuç tabloları, seçili alıcı ve frekans detayları
- Kaynak tipine göre ilgisiz UI alanları gizlenmelidir.
- `NoiseSource.Type` değişimi `IsLineLike`, `IsTraffic`, `ShowManualLw` görünürlüklerini tetiklemelidir.
- Numeric ve seçim değişiklikleri binding modele yazıldıktan sonra hesaplanmalıdır.
- Aynı `Project` nesnesinin iç değeri değiştiğinde önizleme `SimulationRevision` ile yeniden çizilmelidir.
- Geri düğmesi modülü açan ekrana döner. Yeni, aç, geri ve kapat akışlarında kaydedilmemiş girdi korunur.
- Plan araçları kaynakları, çizgi uçlarını ve bariyerleri taşır. Hızlı önizleme en çok 8 × 6 fiziksel alıcı kullanır. Tam hesap arka planda seçilen ızgarayı işler.
- Tam çözümde çizgi adımı 2 m’den başlanarak gerektiğinde 1 ve 0,5 m’ye indirilir. Alıcıların bant, dB(A) ve iyileştirme sonuçları için yakınsama eşiği 0,2 dB’dir. Ek çalışma sınırına ulaşılırsa sonuç uyarıyla yayımlanır.
- Beş hazır senaryo, geri al/yinele ve oturum içinde bariyer alternatiflerini karşılaştırma komutları vardır.
- Görünür tüm metinler Türkçe olmalıdır.

---

## 10. Görselleştirme Kuralları

- Önizleme harici 3B paket gerektirmez; Avalonia çizim primitifleri ve yazılım projeksiyonu kullanır.
- Orbit, pan ve zoom desteklenir.
- Trafik ve çizgisel kaynaklar iki uçlarıyla gösterilir. Seçili eleman vurgulanır. Devre dışı elemanlar gri görünür.
- Cephe alıcı hücreleri sonuç seviyesine göre renklendirilir.
- Harita ve lejant aynı ölçeği kullanır. Önce/sonra seviyeleri 30–80 dB(A), iyileştirme 0–15 dB aralığında renklendirilir. İyileştirmesi 2, 5 veya 10 dB altında kalan alıcılar işaretlenebilir.
- Önizleme tam fiziksel ray tracing değildir; hesap geometrisini okunur kılan mühendislik görselidir.

---

## 11. Raporlama

Rapor içeriği:
- Proje adı
- Bina ölçüleri
- Bariyer listesi, boyutlar ve malzemeler
- Kaynak tipi ve kaynak parametreleri
- Alıcı grid bilgisi
- Hesap ayarları
- Frekans bandı sonuçları
- Bariyersiz/bariyerli karşılaştırma
- Ortalama, minimum, maksimum ve kritik alıcı sonuçları
- Model sınırlamaları ve güvenilirlik uyarıları

Mevcut PDF:
- Uygulamadaki SkiaSharp ile üretilen Türkçe çok sayfalı rapor, atanan malzemeleri, kaynak emisyonunu, çevre ayarlarını, tüm alıcıları ve oktav sonuçlarını taşır. PDF ve CSV güncel tam hesaptan üretilir.
- Grafik ve cephe haritası içeren gelişmiş rapor şablonu ayrı geliştirme konusudur.

---

## 12. Kritik Dikkat Notları

- Kısa bariyerde yan kaçaklar insertion loss'u düşürmelidir.
- Bariyer yükseldikçe genel zayıflama artma eğilimi göstermelidir.
- Görüş çizgisi kapanmıyorsa insertion loss sıfıra yakın kalmalıdır.
- Düşük `TL` malzeme, kırınım hesabı iyi görünse bile toplam performansı sınırlamalıdır.
- Trafik modeli resmi CNOSSOS/FHWA/NMPB değildir; raporda önizleme modeli olduğu belirtilmelidir.
- Absorpsiyon katsayıları tam cephe yansıma/akustik ışın modeli yerine sınırlı ceza/bonus olarak kullanılır.
- Proje ve kütüphane kayıtları atomik ve yedeklidir. Bilinmeyen şema sürümü proje açılışını durdurur.

---

## 13. Önemli Kaynak Alanları

Core:
- `src/Kst.Acoustics.Core/NoiseBarrier/`
- `src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierEngine.cs`
- `src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierDiffraction.cs`
- `src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierProject.cs`
- `src/Kst.Acoustics.Core/NoiseBarrier/BarrierModel.cs`
- `src/Kst.Acoustics.Core/NoiseBarrier/NoiseBarrierLibraryService.cs`

App:
- `src/Kst.Acoustics.App/Views/NoiseBarrierView.axaml`
- `src/Kst.Acoustics.App/ViewModels/NoiseBarrierViewModel.cs`
- `src/Kst.Acoustics.App/Controls/NoiseBarrierPreviewControl.cs`
- `src/Kst.Acoustics.App/Views/NoiseBarrierLibraryWindow.axaml`

Test:
- `src/Kst.Acoustics.Tests/`

---

## 14. Korunması Gereken Regresyon Alanları

- Maekawa referans noktaları
- Kurze-Anderson referans noktaları
- Bariyer yükseldikçe insertion loss artışı
- Kısa bariyerde yan kaçak performans düşüşü
- Düşük `TL` malzemenin performansı sınırlaması
- Görüş çizgisi kapanmıyorsa insertion loss'un sıfıra yakın kalması
- Çizgisel kaynak hesabının sonlu ve kararlı kalması
- Trafik parametrelerinden gerçekçi kaynak seviyesi üretimi
- Trafik model ailelerinin farklı sonuç üretmesi
- Absorptif bariyerin yansıma cezasını düşürmesi
- Excel malzeme şablonu round-trip
- Çoklu bariyerde ikinci yüksek bariyerin sonucu artırması
- Devre dışı bariyerin hesaba katılmaması

---

## 15. Doğrulama Komutları

Sık kullanılan kontroller:

```bash
dotnet build src/Kst.Acoustics.slnx
dotnet build src/Kst.Acoustics.App/Kst.Acoustics.App.csproj
dotnet run --project src/Kst.Acoustics.Tests/Kst.Acoustics.Tests.csproj
```

Son bilinen genel hedef:
- Build: 0 hata
- M04 regresyonları dahil mevcut test paketi geçmeli

---

## 16. Oturum Başlangıç Akışı

1. `maincodex.md` oku.
2. Bu dosyayı oku.
3. Hesap değişikliği için önce `Core/NoiseBarrier` dosyalarını incele.
4. UI değişikliği için `NoiseBarrierView`, `NoiseBarrierViewModel` ve `NoiseBarrierPreviewControl` dosyalarını kontrol et.
5. Bariyer formülü veya trafik modeli değişirse regresyon testi ekle.
6. Malzeme kütüphanesi değişirse Excel round-trip davranışını kontrol et.
7. Görünür UI metinlerinde Türkçe karakter kontrolü yap.

## 5 Kasım 2026 — sıralı modül denetimi

Bütün kaynaklar kapalıyken etkin kaynak yok uyarısı veriliyor (A05).

Ayrıntılı hata listesi ve doğrulama: depo kökündeki `modul-denetimi-2026-11-05.md`.
