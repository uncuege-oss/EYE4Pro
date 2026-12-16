using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Kst.Acoustics.Core.Common.DisProgramlar;

namespace Kst.Acoustics.App.Views;

/// <summary>
/// m50 planı §5.2: EYE4PRO'nun ihtiyaç duyduğu dış programları listeler; eksik olanı resmi siteden
/// indirip kurmayı, elde olan kurulum dosyasından kurmayı veya yolu elle seçmeyi sağlar.
/// İlk çalıştırmada sihirbaz olarak da açılır.
/// </summary>
public sealed class GerekliProgramlarWindow : Window
{
    private readonly bool _ilkCalistirma;
    private readonly DisProgramAyarlari _ayarlar = DisProgramAyarlari.Yukle();
    private readonly DisProgramKurulumServisi _kurulum = new();
    private readonly StackPanel _liste = new() { Spacing = 10 };
    private readonly TextBlock _durum = new() { Foreground = Brush.Parse("#A8BED0"), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _ilerleme = new() { Minimum = 0, Maximum = 1, Height = 6, IsVisible = false };
    private readonly List<Button> _islemDugmeleri = [];
    private CancellationTokenSource? _iptal;

    public GerekliProgramlarWindow() : this(ilkCalistirma: false) { }

    public GerekliProgramlarWindow(bool ilkCalistirma)
    {
        _ilkCalistirma = ilkCalistirma;
        Title = ilkCalistirma ? "EYE4PRO İlk Kurulum — Gerekli Programlar" : "Gerekli Programlar";
        Width = 720;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 760;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush.Parse("#0F1922");

        var kapat = new Button { Content = ilkCalistirma ? "Daha Sonra" : "Kapat", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        kapat.Click += (_, _) => Close();
        var tara = new Button { Content = "Yeniden Tara", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        tara.Click += async (_, _) => await YenileAsync();
        _islemDugmeleri.Add(tara);

        Content = new DockPanel
        {
            Margin = new Thickness(20, 16),
            Children =
            {
                Ust(new StackPanel
                {
                    Spacing = 6, Margin = new Thickness(0, 0, 0, 12),
                    Children =
                    {
                        new TextBlock { Text = "Gerekli Programlar", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#F0F7FC") },
                        new TextBlock
                        {
                            Text = ilkCalistirma
                                ? "EYE4PRO bazı işler için ücretsiz dış programlar kullanır. Eksik olanları şimdi kurabilir ya da daha sonra Ana Sayfa'daki \"Gerekli Programlar\" düğmesinden kurabilirsiniz."
                                : "EYE4PRO'nun kullandığı dış programlar. Kurulum dosyaları programla gelmez; resmi siteden indirilir ve dijital imzası doğrulanmadan çalıştırılmaz.",
                            Foreground = Brush.Parse("#8BA4BA"), TextWrapping = TextWrapping.Wrap
                        }
                    }
                }),
                Alt(new StackPanel
                {
                    Spacing = 8, Margin = new Thickness(0, 12, 0, 0),
                    Children =
                    {
                        _ilerleme, _durum,
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { tara, kapat } }
                    }
                }),
                new ScrollViewer { Content = _liste }
            }
        };

        Opened += async (_, _) => await YenileAsync();
        Closing += (_, e) =>
        {
            if (_iptal is not null) { e.Cancel = true; _durum.Text = "İşlem sürerken pencere kapatılamaz. Önce \"İptal\" deyin."; return; }
            if (_ilkCalistirma && !_ayarlar.IlkCalistirmaTamamlandi) AyarKaydet(a => a.IlkCalistirmaTamamlandi = true);
        };
    }

    private static Control Ust(Control c) { DockPanel.SetDock(c, Dock.Top); return c; }
    private static Control Alt(Control c) { DockPanel.SetDock(c, Dock.Bottom); return c; }

    private DisProgramAlgilayici Algilayici() => new(_ayarlar);

    private async Task YenileAsync()
    {
        _durum.Text = "Bilgisayar taranıyor…";
        var algilayici = Algilayici();
        var sonuclar = await Task.Run(algilayici.HepsiniTara);
        _liste.Children.Clear();
        _islemDugmeleri.RemoveAll(d => d.Tag is "kart");
        foreach (var s in sonuclar) _liste.Children.Add(Kart(s));
        int eksik = sonuclar.Count(s => !s.Kurulu && s.Kayit.Gereklilik == DisProgramGerekliligi.Gerekli);
        _durum.Text = eksik == 0 ? "Gerekli programların tümü kurulu." : $"{eksik} gerekli program eksik.";
    }

    private Control Kart(AlgilamaSonucu s)
    {
        var k = s.Kayit;
        bool eksikGerekli = !s.Kurulu && k.Gereklilik == DisProgramGerekliligi.Gerekli;
        var durumRengi = s.Kurulu ? "#5FC48A" : eksikGerekli ? "#F0A04B" : "#8FA5B8";

        var dugmeler = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        if (k.Kurulum == KurulumBicimi.Msi && OperatingSystem.IsWindows())
        {
            var indir = Dugme(s.Kurulu ? "Güncelle (İndir ve Kur)" : "İndir ve Kur", vurgulu: !s.Kurulu);
            indir.Click += async (_, _) => await IndirVeKurAsync(k);
            dugmeler.Children.Add(indir);
            var sec = Dugme("Kurulum Dosyasını Seç…");
            sec.Click += async (_, _) => await DosyadanKurAsync(k);
            dugmeler.Children.Add(sec);
        }
        var yol = Dugme("Yolu Elle Seç…");
        yol.Click += async (_, _) => await YoluSecAsync(k);
        dugmeler.Children.Add(yol);
        if (_ayarlar.ElleSecilenYollar.ContainsKey(k.Id))
        {
            var sifirla = Dugme("Elle Seçimi Kaldır");
            sifirla.Click += async (_, _) => { AyarKaydet(a => a.ElleSecilenYollar.Remove(k.Id)); await YenileAsync(); };
            dugmeler.Children.Add(sifirla);
        }
        var sayfa = Dugme("İndirme Sayfası");
        sayfa.Click += async (_, _) => await SayfaAcAsync(k.IndirmeSayfasi);
        dugmeler.Children.Add(sayfa);

        var icerik = new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new TextBlock { Text = k.Ad, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#F0F7FC") },
                        Sutun(new TextBlock
                        {
                            Text = k.Gereklilik == DisProgramGerekliligi.Gerekli ? "Gerekli" : "İsteğe bağlı",
                            Foreground = Brush.Parse("#8BA4BA"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center
                        }, 1)
                    }
                },
                new TextBlock { Text = k.Amac, Foreground = Brush.Parse("#CAD5DF"), TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "Kullanan modüller: " + string.Join(", ", k.KullananModuller), Foreground = Brush.Parse("#8BA4BA"), FontSize = 11 },
                new TextBlock { Text = s.DurumMetni, Foreground = Brush.Parse(durumRengi), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            }
        };
        if (s.Yol is not null)
            icerik.Children.Add(new SelectableTextBlock { Text = s.Yol, Foreground = Brush.Parse("#8BA4BA"), FontSize = 11, TextWrapping = TextWrapping.Wrap });
        if (k.KurulumNotu is not null)
            icerik.Children.Add(new TextBlock { Text = k.KurulumNotu, Foreground = Brush.Parse("#6F8799"), FontSize = 11, TextWrapping = TextWrapping.Wrap });
        icerik.Children.Add(dugmeler);

        return new Border
        {
            Background = Brush.Parse("#132331"), BorderBrush = Brush.Parse(eksikGerekli ? "#8A5A2B" : "#22384A"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10), Child = icerik
        };
    }

    private static Control Sutun(Control c, int sutun) { Grid.SetColumn(c, sutun); return c; }

    private Button Dugme(string metin, bool vurgulu = false)
    {
        var b = new Button { Content = metin, Margin = new Thickness(0, 0, 6, 4), Tag = "kart" };
        if (vurgulu) { b.Background = Brush.Parse("#176CA6"); b.Foreground = Brushes.White; }
        _islemDugmeleri.Add(b);
        return b;
    }

    private void Mesgul(bool mesgul, string? metin = null)
    {
        foreach (var d in _islemDugmeleri) d.IsEnabled = !mesgul;
        _ilerleme.IsVisible = mesgul;
        _ilerleme.IsIndeterminate = mesgul;
        if (metin is not null) _durum.Text = metin;
    }

    private async Task IndirVeKurAsync(DisProgramKaydi k)
    {
        _iptal = new CancellationTokenSource();
        Mesgul(true, $"{k.Ad} indiriliyor…");
        try
        {
            var durum = new Progress<string>(m => _durum.Text = m);
            var ilerleme = new Progress<double>(o => { _ilerleme.IsIndeterminate = false; _ilerleme.Value = o; });
            var sonuc = await _kurulum.IndirVeKurAsync(k, Algilayici(), durum, ilerleme, _iptal.Token);
            await SonucuGosterAsync(sonuc);
        }
        finally { _iptal.Dispose(); _iptal = null; Mesgul(false); }
    }

    private async Task DosyadanKurAsync(DisProgramKaydi k)
    {
        var dosyalar = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"{k.Ad} kurulum dosyasını seçin",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Windows Installer (*.msi)") { Patterns = ["*.msi"] }]
        });
        if (dosyalar.FirstOrDefault()?.TryGetLocalPath() is not string yol) return;
        _iptal = new CancellationTokenSource();
        Mesgul(true, "Kurulum dosyası doğrulanıyor…");
        try
        {
            var durum = new Progress<string>(m => _durum.Text = m);
            await SonucuGosterAsync(await _kurulum.DosyadanKurAsync(k, yol, Algilayici(), durum, _iptal.Token));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            _durum.Text = "Kurulum başlatılamadı: " + ex.Message;
        }
        finally { _iptal.Dispose(); _iptal = null; Mesgul(false); }
    }

    private async Task SonucuGosterAsync(KurulumSonucu sonuc)
    {
        await YenileAsync();
        _durum.Text = sonuc.Mesaj;
    }

    private async Task YoluSecAsync(DisProgramKaydi k)
    {
        var dosyalar = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"{k.Ad} programını seçin ({k.ExeAdi})",
            AllowMultiple = false,
            FileTypeFilter = OperatingSystem.IsWindows()
                ? [new FilePickerFileType(k.ExeAdi) { Patterns = [k.ExeAdi] }]
                : null
        });
        if (dosyalar.FirstOrDefault()?.TryGetLocalPath() is not string yol) return;
        if (!System.IO.Path.GetFileName(yol).Equals(System.IO.Path.GetFileName(k.ExeAdi), StringComparison.OrdinalIgnoreCase) && OperatingSystem.IsWindows())
        {
            _durum.Text = $"Seçilen dosya {k.ExeAdi} değil.";
            return;
        }
        AyarKaydet(a => a.ElleSecilenYollar[k.Id] = yol);
        await YenileAsync();
        _durum.Text = $"{k.Ad} yolu kaydedildi.";
    }

    private void AyarKaydet(Action<DisProgramAyarlari> degistir)
    {
        degistir(_ayarlar);
        try { _ayarlar.Kaydet(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            _durum.Text = "Ayar kaydedilemedi: " + ex.Message;
        }
    }

    private async Task SayfaAcAsync(Uri adres)
    {
        try
        {
            if (await Launcher.LaunchUriAsync(adres)) return;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        try { Process.Start(new ProcessStartInfo(adres.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _durum.Text = "Tarayıcı açılamadı. Adres: " + adres.AbsoluteUri;
        }
    }

    /// <summary>
    /// İlk çalıştırma: gerekli bir program eksikse sihirbazı bir kez gösterir; hiçbiri eksik değilse
    /// sessizce "tamamlandı" işaretler. Aynı oturumda ikinci kez sormaz.
    /// </summary>
    public static async Task IlkCalistirmadaGosterAsync(Window sahip)
    {
        if (_ilkKontrolYapildi) return;
        _ilkKontrolYapildi = true;
        var ayarlar = DisProgramAyarlari.Yukle();
        if (ayarlar.IlkCalistirmaTamamlandi) return;
        var algilayici = new DisProgramAlgilayici(ayarlar);
        bool eksik = await Task.Run(() => algilayici.HepsiniTara()
            .Any(s => !s.Kurulu && s.Kayit.Gereklilik == DisProgramGerekliligi.Gerekli));
        if (!eksik)
        {
            ayarlar.IlkCalistirmaTamamlandi = true;
            try { ayarlar.Kaydet(); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
            return;
        }
        await new GerekliProgramlarWindow(ilkCalistirma: true).ShowDialog(sahip);
    }

    private static bool _ilkKontrolYapildi;
}
