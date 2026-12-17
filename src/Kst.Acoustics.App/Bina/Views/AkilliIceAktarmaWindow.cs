using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;
using Kst.Acoustics.YapayZeka;

namespace Kst.Acoustics.App.Bina.Views;

/// Pencerenin sonucu: açılacak yapı ya da elle (katman seçerek) yükleme isteği.
public sealed record AkilliIceAktarmaPencereSonucu(AkilliIceAktarmaSonucu? Sonuc, int SeciliBina, bool ElleYukle);

/// <summary>
/// m50 akıllı içe aktarma Faz 5 (plan §3): tek hamlede DWG → bina geometrisi.
/// 1) Hazırlık ücretsizdir (dönüştürme + özet + önbellek). 2) Kullanıcı sağlayıcıyı ve en fazla tutarı görüp onaylar.
/// 3) YORUM → model → KONTROL → güvenlik ağı; her adımda iptal edilebilir. 4) Özet ve açılacak yapının seçimi.
/// </summary>
public sealed class AkilliIceAktarmaWindow : Window
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly string _yol;
    private readonly YorumOnbellegi _onbellek = new();
    private YapayZekaAyarlari _ayar = YapayZekaAyarlari.Yukle();
    private AkilliIceAktarmaHazirligi? _hazirlik;
    private CancellationTokenSource? _iptal;

    private readonly Dictionary<AkilliAdim, TextBlock> _adimlar = new();
    private readonly ContentControl _govde = new();
    private readonly TextBlock _durum = new() { Foreground = Brush.Parse("#A8BED0"), TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _dugmeler = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };

    /// Hazırlıkta çevirici bulunamadıysa çağıran "Gerekli Programlar" akışını açabilsin diye.
    public CadDonusturucuYokException? DonusturucuEksik { get; private set; }

    public AkilliIceAktarmaWindow(string yol)
    {
        _yol = yol;
        Title = "Akıllı İçe Aktarma (Yapay Zekâ)";
        Width = 680;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 820;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush.Parse("#0F1922");

        var adimPaneli = new StackPanel { Spacing = 3 };
        foreach (var (adim, ad) in new[]
                 {
                     (AkilliAdim.Donusturme, "Çizim dönüştürülüyor (ODA)"), (AkilliAdim.Ozet, "Çizim özeti"),
                     (AkilliAdim.Yorum, "Yapay zekâ yorumu"), (AkilliAdim.Model, "Katlar, odalar ve açıklıklar"),
                     (AkilliAdim.Kontrol, "Yapay zekâ kontrolü (kat görüntüleri)"), (AkilliAdim.GuvenlikAgi, "Güvenlik ağı ve M08 denemesi"),
                 })
        {
            var t = new TextBlock { Text = "○  " + ad, Tag = ad, Foreground = Brush.Parse("#6F879B") };
            _adimlar[adim] = t;
            adimPaneli.Children.Add(t);
        }

        Content = new DockPanel
        {
            Margin = new Thickness(20, 16),
            Children =
            {
                Ust(new StackPanel
                {
                    Spacing = 4, Margin = new Thickness(0, 0, 0, 10),
                    Children =
                    {
                        new TextBlock { Text = "Akıllı İçe Aktarma", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#F0F7FC") },
                        new TextBlock { Text = Path.GetFileName(yol), Foreground = Brush.Parse("#8BA4BA"), TextTrimming = TextTrimming.CharacterEllipsis },
                    }
                }),
                Ust(new Border { Background = Brush.Parse("#132332"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 10), Child = adimPaneli }),
                Alt(new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0), Children = { _durum, _dugmeler } }),
                new ScrollViewer { Content = _govde, MaxHeight = 440 }
            }
        };

        Opened += async (_, _) => await HazirlaAsync();
        Closing += (_, e) =>
        {
            if (_iptal is null) return;
            e.Cancel = true;
            _iptal.Cancel();
            _durum.Text = "İptal ediliyor…";
        };
    }

    private static Control Ust(Control c) { DockPanel.SetDock(c, Dock.Top); return c; }
    private static Control Alt(Control c) { DockPanel.SetDock(c, Dock.Bottom); return c; }

    private static Button Dugme(string metin, bool vurgulu = false)
    {
        var b = new Button { Content = metin, MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (vurgulu) b.Classes.Add("accent");
        return b;
    }

    private void Dugmeler(params Button[] d)
    {
        _dugmeler.Children.Clear();
        foreach (var b in d) _dugmeler.Children.Add(b);
    }

    private void AdimDurumu(AkilliAdim adim, char isaret, string renk)
    {
        if (!_adimlar.TryGetValue(adim, out var t)) return;
        t.Text = $"{isaret}  {t.Tag}";
        t.Foreground = Brush.Parse(renk);
    }

    private AkilliAdim? _etkin;
    private void Ilerle(AkilliIlerleme i)
    {
        if (_etkin is { } once && once != i.Adim) AdimDurumu(once, '✓', "#5FC48A");
        _etkin = i.Adim == AkilliAdim.Bitti ? null : i.Adim;
        if (_etkin is { } a) AdimDurumu(a, '◐', "#F0D060");
        _durum.Text = i.Mesaj;
    }

    private void Atla(AkilliAdim adim, string neden) { AdimDurumu(adim, '–', "#6F879B"); if (_adimlar.TryGetValue(adim, out var t)) t.Text += $" ({neden})"; }

    // ── 1. Hazırlık (ücretsiz) ─────────────────────────────────────────────

    private async Task HazirlaAsync()
    {
        _iptal = new CancellationTokenSource();
        var iptal = Dugme("İptal");
        iptal.Click += (_, _) => _iptal?.Cancel();
        Dugmeler(iptal);
        try
        {
            _hazirlik = await AkilliIceAktarmaServisi.HazirlaAsync(_yol, _onbellek, new Progress<AkilliIlerleme>(Ilerle), _iptal.Token);
            AdimDurumu(AkilliAdim.Donusturme, '✓', "#5FC48A");
            AdimDurumu(AkilliAdim.Ozet, '✓', "#5FC48A");
            _etkin = null;
            _iptal = null;
            OnayGoster();
        }
        catch (CadDonusturucuYokException ex)
        {
            _iptal = null;
            DonusturucuEksik = ex;
            Close(null);
        }
        catch (OperationCanceledException) { _iptal = null; Close(null); }
        catch (Exception ex) { _iptal = null; HataGoster("Çizim hazırlanamadı: " + ex.Message, tekrar: false); }
    }

    // ── 2. Onay ────────────────────────────────────────────────────────────

    private void OnayGoster()
    {
        var h = _hazirlik!;
        var panel = new StackPanel { Spacing = 10 };
        var secenekler = new List<(RadioButton Dugme, SaglayiciTanimi Tanim)>();
        CheckBox? onbellekKutusu = null;
        if (h.OnbellekYorumu is not null)
        {
            onbellekKutusu = new CheckBox { IsChecked = true, [Avalonia.Automation.AutomationProperties.NameProperty] = "Kayıtlı yorumu kullan", Foreground = Brush.Parse("#D8E6F0"), Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = h.OnbellekKontrolu
                    ? $"Bu çizim için kayıtlı yorumu ve kontrol cevabını kullan ({h.OnbellekKaynagi ?? "önceki yükleme"}); çağrı yapılmaz, ücret çıkmaz"
                    : $"Bu çizim için kayıtlı yorumu kullan ({h.OnbellekKaynagi ?? "önceki yükleme"}); yorum çağrısı yapılmaz" } };
            panel.Children.Add(onbellekKutusu);
        }
        panel.Children.Add(new TextBlock { Text = "Sağlayıcı", Foreground = Brush.Parse("#C8E4F4"), FontWeight = FontWeight.SemiBold });
        foreach (var t in YapayZekaSaglayicilari.Tum)
        {
            bool hazir = _ayar.AnahtarBul(t.AnahtarDegiskeni).Anahtar is not null;
            var r = new RadioButton
            {
                GroupName = "saglayici", IsEnabled = hazir, Foreground = Brush.Parse("#D8E6F0"),
                Content = t.Ad + (hazir ? "" : "  (anahtar yok: Ayarlar…)")
            };
            secenekler.Add((r, t));
            panel.Children.Add(r);
        }
        var varsayilan = secenekler.FirstOrDefault(s => s.Dugme.IsEnabled && s.Tanim.Kod == _ayar.VarsayilanSaglayici);
        if (varsayilan.Dugme is null) varsayilan = secenekler.FirstOrDefault(s => s.Dugme.IsEnabled);
        if (varsayilan.Dugme is not null) varsayilan.Dugme.IsChecked = true;
        // Seçili sağlayıcının modeli ve effort'u (varsayılanı ayardan; Başlat'ta yeni varsayılan olarak kaydedilir).
        var secimler = YapayZekaSaglayicilari.Tum.ToDictionary(t => t.Kod, t => (Model: _ayar.ModelSec(t), Effort: _ayar.EffortSec(t)));
        var modelSatiri = new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Margin = new Thickness(28, 0, 0, 0) };
        panel.Children.Add(modelSatiri);
        var kontrol = new CheckBox { IsChecked = _ayar.KontrolYap, Foreground = Brush.Parse("#D8E6F0"), Content = "Model kurulduktan sonra KONTROL çağrısı yap (kat görüntüleriyle denetim)" };
        panel.Children.Add(kontrol);
        var tutar = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#F0D060") };
        panel.Children.Add(tutar);
        panel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#8BA4BA"), FontSize = 12,
            Text = "Sağlayıcıya çizimin metin özeti (katman, blok ve etiket adları, sınırlar) ve kontrol için kat görüntüleri gider; DWG dosyasının kendisi gönderilmez. " +
                   $"Hazırlık {h.Sure.TotalSeconds.ToString("0.0", Tr)} sn sürdü."
        });

        // Seçili sağlayıcı olaydan izlenir: yeni düğmenin "seçildi" olayı eskisinin seçimi kalkmadan gelir.
        SaglayiciTanimi? seciliTanim = secenekler.FirstOrDefault(s => s.Dugme.IsChecked == true).Tanim;
        SaglayiciTanimi? Secili() => seciliTanim;
        AkilliIceAktarmaSecenekleri Secenek() => new()
        {
            Saglayici = Secili() is { } t ? YapayZekaSaglayicilari.Olustur(t, _ayar, secimler[t.Kod].Model) : null,
            OnbellegiKullan = onbellekKutusu?.IsChecked != false,
            KontrolYap = kontrol.IsChecked == true,
            Effort = Secili() is { } e ? secimler[e.Kod].Effort : "medium",
            Arsiv = _ayar.ArsiveYaz ? new AkilliArsiv() : null,
        };
        var baslat = Dugme("Başlat", vurgulu: true);
        void Guncelle()
        {
            var o = Secenek();
            bool yorumVar = o.OnbellegiKullan && h.OnbellekYorumu is not null;
            baslat.IsEnabled = o.Saglayici is not null || yorumVar;
            if (o.Saglayici is null)
                tutar.Text = yorumVar ? "Sağlayıcı yok: kayıtlı yorumla ücretsiz kurulur" + (o.KontrolYap ? "; kontrol yalnız önbellekte varsa uygulanır." : ".")
                                      : "Bir sağlayıcı seçin ya da Ayarlar'dan API anahtarı girin.";
            else
            {
                double enFazla = h.EnFazlaTutar(o.Saglayici, o);
                tutar.Text = enFazla <= 0 ? "Bu yükleme ücretsiz: yorum" + (o.KontrolYap ? " ve kontrol" : "") + " kayıtlı" + (o.KontrolYap ? "." : ", kontrol kapalı.")
                    : $"Tahmini en fazla tutar: ${enFazla.ToString("0.00", Tr)} ({o.Saglayici.Ad} {o.Saglayici.Model}, effort {o.Effort}). " +
                      (yorumVar ? "Yorum kayıtlı (ücretsiz); tutar yalnız kontrol çağrısı içindir. " : $"Yorum girişi ≈{(h.YorumGirisTahmini / 1000).ToString("0", Tr)} bin token. ") + "Gerçek tutar genelde bunun altındadır " +
                      "(Yeşilova: yorum $0,19, kontrol $0,07).";
            }
        }
        void ModelSatiriniKur()
        {
            modelSatiri.Children.Clear();
            if (seciliTanim is not { } t) return;
            var gecici = new YapayZekaAyarlari { Effort = secimler[t.Kod].Effort };
            gecici.TercihAyarla(t, secimler[t.Kod].Model, secimler[t.Kod].Effort);
            var (m, e) = YapayZekaAyarlariWindow.ModelSecicileri(gecici, t, (model, effort) => { secimler[t.Kod] = (model, effort); Guncelle(); });
            modelSatiri.Children.Add(new TextBlock { Text = "Model", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#A8BED0") });
            modelSatiri.Children.Add(m);
            modelSatiri.Children.Add(new TextBlock { Text = "Effort", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#A8BED0") });
            modelSatiri.Children.Add(e);
        }
        foreach (var s in secenekler)
            s.Dugme.IsCheckedChanged += (_, _) =>
            {
                if (s.Dugme.IsChecked == true) { seciliTanim = s.Tanim; ModelSatiriniKur(); }
                else if (seciliTanim == s.Tanim) seciliTanim = secenekler.FirstOrDefault(x => x.Dugme.IsChecked == true).Tanim;
                Guncelle();
            };
        ModelSatiriniKur();
        kontrol.IsCheckedChanged += (_, _) => Guncelle();
        if (onbellekKutusu is not null) onbellekKutusu.IsCheckedChanged += (_, _) => Guncelle();
        Guncelle();

        baslat.Click += async (_, _) =>
        {
            if (Secili() is { } t)
            {
                // Bu yüklemede seçilen model ve effort, sağlayıcının yeni varsayılanı olur.
                _ayar.TercihAyarla(t, secimler[t.Kod].Model, secimler[t.Kod].Effort);
                try { _ayar.Kaydet(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            await CalistirAsync(Secenek());
        };
        var ayarlar = Dugme("Ayarlar…");
        ayarlar.Click += async (_, _) =>
        {
            await new YapayZekaAyarlariWindow().ShowDialog<bool>(this);
            _ayar = YapayZekaAyarlari.Yukle();
            OnayGoster();
        };
        var elle = Dugme("Katman Seçerek Yükle");
        elle.Click += (_, _) => Close(new AkilliIceAktarmaPencereSonucu(null, 0, ElleYukle: true));
        var vazgec = Dugme("Vazgeç");
        vazgec.Click += (_, _) => Close(null);
        _govde.Content = panel;
        _durum.Text = "Çizim hazır. Onayınız olmadan yapay zekâ çağrısı yapılmaz.";
        Dugmeler(baslat, ayarlar, elle, vazgec);
    }

    // ── 3. Çalıştırma ──────────────────────────────────────────────────────

    private async Task CalistirAsync(AkilliIceAktarmaSecenekleri o)
    {
        foreach (var a in new[] { AkilliAdim.Yorum, AkilliAdim.Model, AkilliAdim.Kontrol, AkilliAdim.GuvenlikAgi })
            AdimDurumu(a, '○', "#6F879B");
        foreach (var t in _adimlar.Values) t.Text = "○  " + t.Tag;
        AdimDurumu(AkilliAdim.Donusturme, '✓', "#5FC48A");
        AdimDurumu(AkilliAdim.Ozet, '✓', "#5FC48A");
        if (o.OnbellegiKullan && _hazirlik!.OnbellekYorumu is not null) Atla(AkilliAdim.Yorum, "kayıtlı yorum");
        if (!o.KontrolYap) { Atla(AkilliAdim.Kontrol, "kapalı"); Atla(AkilliAdim.GuvenlikAgi, "kontrol yok"); }

        _iptal = new CancellationTokenSource();
        var iptal = Dugme("İptal");
        iptal.Click += (_, _) => { _iptal?.Cancel(); _durum.Text = "İptal ediliyor…"; };
        Dugmeler(iptal);
        _govde.Content = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#8BA4BA"),
            Text = "Yapay zekâ çağrıları dosyanın büyüklüğüne göre 30 sn ile birkaç dakika sürebilir. İptal ederseniz o ana kadar yapılan çağrı yine ücretlendirilebilir."
        };
        try
        {
            var sonuc = await AkilliIceAktarmaServisi.CalistirAsync(_hazirlik!, o, _onbellek, new Progress<AkilliIlerleme>(Ilerle), _iptal.Token);
            _iptal = null;
            foreach (var a in _adimlar.Keys.Where(a => (_adimlar[a].Text ?? "").StartsWith('◐'))) AdimDurumu(a, '✓', "#5FC48A");
            if (o.KontrolYap && sonuc.Cagrilar.All(c => c.Asama != "KONTROL")) Atla(AkilliAdim.Kontrol, "yapılmadı");
            else if (sonuc.Cagrilar.Any(c => c.Asama == "KONTROL" && c.Onbellek)) Atla(AkilliAdim.Kontrol, "kayıtlı kontrol");
            BittiGoster(sonuc);
        }
        catch (OperationCanceledException)
        {
            _iptal = null;
            if (_etkin is { } a) AdimDurumu(a, '✗', "#F07060");
            HataGoster("İçe aktarma iptal edildi; mevcut bina değiştirilmedi.", tekrar: true);
        }
        catch (Exception ex)
        {
            _iptal = null;
            if (_etkin is { } a) AdimDurumu(a, '✗', "#F07060");
            HataGoster(ex is AkilliIceAktarmaHatasi ? ex.Message : $"Beklenmeyen hata ({ex.GetType().Name}): {ex.Message}", tekrar: true);
        }
    }

    private void HataGoster(string mesaj, bool tekrar)
    {
        _govde.Content = new TextBlock { Text = mesaj, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#F0A080") };
        _durum.Text = "";
        var liste = new List<Button>();
        if (tekrar && _hazirlik is not null)
        {
            var yeniden = Dugme("Seçeneklere Dön", vurgulu: true);
            yeniden.Click += (_, _) => OnayGoster();
            liste.Add(yeniden);
        }
        var elle = Dugme("Katman Seçerek Yükle");
        elle.Click += (_, _) => Close(new AkilliIceAktarmaPencereSonucu(null, 0, ElleYukle: true));
        var kapat = Dugme("Kapat");
        kapat.Click += (_, _) => Close(null);
        liste.Add(elle);
        liste.Add(kapat);
        Dugmeler(liste.ToArray());
    }

    // ── 4. Sonuç ───────────────────────────────────────────────────────────

    private void BittiGoster(AkilliIceAktarmaSonucu s)
    {
        var panel = new StackPanel { Spacing = 8 };
        var yapilar = new List<RadioButton>();
        foreach (var (b, i) in s.Binalar.Select((b, i) => (b, i)))
        {
            int oda = b.Katlar.Sum(k => k.Oda), adli = b.Katlar.Sum(k => k.AdliOda);
            int kapi = b.Geometri.Katlar.Sum(k => k.Acikliklar.Count(a => !a.IptalEdildi && a.Tip == Core.Bina.Models.BinaAciklikTipi.Kapi && !CizimKontrolPaketi.Yansima(a)));
            int pencere = b.Geometri.Katlar.Sum(k => k.Acikliklar.Count(a => !a.IptalEdildi && a.Tip == Core.Bina.Models.BinaAciklikTipi.Pencere && !CizimKontrolPaketi.Yansima(a)));
            string metin = $"{(b.Ad is "" ? Path.GetFileNameWithoutExtension(_yol) : b.Ad)}: {b.Geometri.Katlar.Count} kat, {oda} oda ({adli} adlı), {kapi} kapı, {pencere} pencere";
            var ozel = b.Geometri.Katlar.SelectMany(k => k.OzelDogramalar).ToList();
            if (ozel.Count > 0)
            {
                int menfez = ozel.Count(d => d.Tur == Core.Bina.Models.DogramaTuru.Menfez);
                if (menfez > 0) metin += $", {menfez} menfez";
                if (ozel.Count > menfez) metin += $" ({ozel.Count-menfez} cam grubunun panelleri pencere sayısına dahil)";
            }
            if (s.Binalar.Count > 1)
            {
                var r = new RadioButton { GroupName = "yapi", Content = metin, IsChecked = i == 0, Foreground = Brush.Parse("#E4F0F8") };
                yapilar.Add(r);
                panel.Children.Add(r);
            }
            else panel.Children.Add(new TextBlock { Text = metin, Foreground = Brush.Parse("#E4F0F8"), FontWeight = FontWeight.SemiBold });
        }
        if (s.Binalar.Count > 1)
            panel.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#8BA4BA"), FontSize = 12,
                Text = "Çizimde birden çok yapı var; M50 bir yapıyı açar. Diğerini aynı dosyayı yeniden yükleyerek açabilirsiniz (kayıtlı yorum kullanılır, ücret çıkmaz)."
            });
        foreach (var c in s.Cagrilar)
            panel.Children.Add(new TextBlock
            {
                Foreground = Brush.Parse("#A8BED0"), FontSize = 12,
                Text = c.Onbellek ? $"{c.Asama}: önbellekten ({c.Kaynak}), ücretsiz"
                    : $"{c.Asama}: {c.Kaynak} {c.Model}, {c.Giris.ToString("N0", Tr)} + {c.Cikis.ToString("N0", Tr)} token, {c.Sure.TotalSeconds.ToString("0", Tr)} sn, ${c.Tutar.ToString("0.000", Tr)}"
            });
        int uygulanan = s.KontrolListesi.Count(k => k.Tur == KontrolOgesiTuru.Uygulandi);
        int bakilacak = s.KontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi);
        panel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#F0D060"),
            Text = $"Kontrol listesi: {uygulanan} düzeltme uygulandı, {bakilacak} madde bakılmayı bekliyor. Liste M50'de katların altında açılır; maddeye tıklayınca çizimde gösterilir."
        });
        if (!string.IsNullOrWhiteSpace(s.KontrolOzeti))
            panel.Children.Add(new TextBlock { Text = "Kontrol özeti: " + s.KontrolOzeti, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#C8D8E4"), FontSize = 12 });
        if (s.ArsivKlasoru is not null)
            panel.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#8BA4BA"), FontSize = 12,
                Text = "Bu yükleme kalite arşivine yazıldı. M50'de kaydettiğinizde düzeltmeleriniz de arşive eklenir ve üretilen modelle farkı ölçülür (çizim dosyası arşive yazılmaz)."
            });
        foreach (var n in s.Notlar.Take(8))
            panel.Children.Add(new TextBlock { Text = "• " + n, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#8BA4BA"), FontSize = 12 });

        var ac = Dugme("M50'de Aç", vurgulu: true);
        ac.Click += (_, _) => Close(new AkilliIceAktarmaPencereSonucu(s, Math.Max(0, yapilar.FindIndex(r => r.IsChecked == true)), false));
        var vazgec = Dugme("Vazgeç");
        vazgec.Click += (_, _) => Close(null);
        _govde.Content = panel;
        _durum.Text = s.ToplamTutar > 0 ? $"Tamamlandı. Bu yüklemenin tutarı ≈${s.ToplamTutar.ToString("0.000", Tr)}." : "Tamamlandı. Ücretli çağrı yapılmadı.";
        Dugmeler(ac, vazgec);
    }
}
