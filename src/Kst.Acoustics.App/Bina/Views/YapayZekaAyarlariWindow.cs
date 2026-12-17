using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kst.Acoustics.YapayZeka;

namespace Kst.Acoustics.App.Bina.Views;

/// <summary>
/// m50 akıllı içe aktarma Faz 5 (plan §4.6): yapay zekâ sağlayıcısı, effort, kontrol çağrısı ve API anahtarları.
/// Anahtar Windows DPAPI ile yalnız bu kullanıcı için şifrelenir; ekranda yalnız maskeli hâli görünür.
/// Ortam değişkeni (ANTHROPIC_API_KEY / OPENAI_API_KEY) tanımlıysa o önceliklidir.
/// </summary>
public sealed class YapayZekaAyarlariWindow : Window
{
    private readonly YapayZekaAyarlari _ayar = YapayZekaAyarlari.Yukle();
    private readonly StackPanel _anahtarlar = new() { Spacing = 10 };
    private readonly TextBlock _durum = new() { Foreground = Brush.Parse("#A8BED0"), TextWrapping = TextWrapping.Wrap };

    public YapayZekaAyarlariWindow()
    {
        Title = "Yapay Zekâ Ayarları";
        Width = 620;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brush.Parse("#0F1922");

        var saglayici = new ComboBox { MinWidth = 220 };
        saglayici.Items.Add("Her yüklemede sor");
        foreach (var t in YapayZekaSaglayicilari.Tum) saglayici.Items.Add($"{t.Ad} — {t.VarsayilanModel}");
        int secili = Array.FindIndex(YapayZekaSaglayicilari.Tum, t => t.Kod == _ayar.VarsayilanSaglayici);
        saglayici.SelectedIndex = secili + 1;

        string[] effortlar = ["low", "medium", "high"];
        var effort = new ComboBox { MinWidth = 120, ItemsSource = effortlar, SelectedItem = effortlar.Contains(_ayar.Effort) ? _ayar.Effort : "medium" };
        var kontrol = new CheckBox { Content = "Model kurulduktan sonra KONTROL çağrısı yap (kat görüntüleriyle denetim)", IsChecked = _ayar.KontrolYap, Foreground = Brush.Parse("#D8E6F0") };
        var arsiv = new CheckBox
        {
            Content = "Yüklemeleri kalite arşivine yaz (özet, yorum, üretilen ve kaydedilen model; çizim dosyası yazılmaz)",
            IsChecked = _ayar.ArsiveYaz, Foreground = Brush.Parse("#D8E6F0"),
        };

        var kaydet = new Button { Content = "Kaydet", MinWidth = 110, Classes = { "accent" }, HorizontalContentAlignment = HorizontalAlignment.Center };
        kaydet.Click += (_, _) =>
        {
            _ayar.VarsayilanSaglayici = saglayici.SelectedIndex <= 0 ? "" : YapayZekaSaglayicilari.Tum[saglayici.SelectedIndex - 1].Kod;
            _ayar.Effort = effort.SelectedItem as string ?? "medium";
            _ayar.KontrolYap = kontrol.IsChecked == true;
            _ayar.ArsiveYaz = arsiv.IsChecked == true;
            _ayar.Kaydet();
            Close(true);
        };
        var vazgec = new Button { Content = "Vazgeç", MinWidth = 110, HorizontalContentAlignment = HorizontalAlignment.Center };
        vazgec.Click += (_, _) => Close(false);

        AnahtarlariCiz();
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16), Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Yapay Zekâ Ayarları", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#F0F7FC") },
                new TextBlock
                {
                    Text = "Akıllı içe aktarma çizim özetini ve kat görüntülerini seçtiğiniz sağlayıcıya gönderir. Her çağrı sağlayıcı hesabınızdan ücretlendirilir; " +
                           "tahmini tutar her yüklemede gösterilir ve onayınız olmadan çağrı yapılmaz.",
                    Foreground = Brush.Parse("#8BA4BA"), TextWrapping = TextWrapping.Wrap
                },
                Satir("Sağlayıcı", saglayici),
                Satir("Effort", effort),
                kontrol,
                arsiv,
                new TextBlock { Text = "API anahtarları", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse("#C8E4F4"), Margin = new Thickness(0, 6, 0, 0) },
                _anahtarlar,
                _durum,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { kaydet, vazgec } }
            }
        };
    }

    private static Control Satir(string etiket, Control deger) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = 10,
        Children = { new TextBlock { Text = etiket, Width = 90, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush.Parse("#A8BED0") }, deger }
    };

    private void AnahtarlariCiz()
    {
        _anahtarlar.Children.Clear();
        foreach (var t in YapayZekaSaglayicilari.Tum)
        {
            var (anahtar, kaynak) = _ayar.AnahtarBul(t.AnahtarDegiskeni);
            string durum = kaynak switch
            {
                YapayZekaAyarlari.AnahtarKaynagi.Ortam => $"Ortam değişkeninden: {YapayZekaAyarlari.Maskele(anahtar!)} ({t.AnahtarDegiskeni}; programdaki kayıttan önceliklidir)",
                YapayZekaAyarlari.AnahtarKaynagi.Ayar => $"Programda şifreli kayıtlı: {YapayZekaAyarlari.Maskele(anahtar!)}",
                _ => "Anahtar yok",
            };
            var giris = new TextBox { PasswordChar = '•', PlaceholderText = "Yeni anahtarı yapıştırın", Width = 300 };
            var kaydet = new Button { Content = "Anahtarı Kaydet" };
            kaydet.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(giris.Text)) { _durum.Text = "Önce anahtarı yapıştırın."; return; }
                try
                {
                    _ayar.AnahtarAyarla(t.AnahtarDegiskeni, giris.Text);
                    _ayar.Kaydet();
                    _durum.Text = $"{t.Ad} anahtarı şifrelenerek kaydedildi.";
                }
                catch (Exception ex) { _durum.Text = "Anahtar kaydedilemedi: " + ex.Message; }
                AnahtarlariCiz();
            };
            var sil = new Button { Content = "Kaydı Sil", IsEnabled = _ayar.SifreliAnahtarlar.ContainsKey(t.AnahtarDegiskeni) };
            sil.Click += (_, _) =>
            {
                _ayar.AnahtarAyarla(t.AnahtarDegiskeni, null);
                _ayar.Kaydet();
                _durum.Text = $"{t.Ad} anahtarının programdaki kaydı silindi.";
                AnahtarlariCiz();
            };
            _anahtarlar.Children.Add(new Border
            {
                Background = Brush.Parse("#132332"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10),
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = $"{t.Ad} · {t.VarsayilanModel} · giriş ${t.GirisFiyati}/M, çıkış ${t.CikisFiyati}/M token", Foreground = Brush.Parse("#E4F0F8"), FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = durum, Foreground = Brush.Parse(kaynak == YapayZekaAyarlari.AnahtarKaynagi.Yok ? "#F0A04B" : "#5FC48A"), TextWrapping = TextWrapping.Wrap },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { giris, kaydet, sil } }
                    }
                }
            });
        }
    }
}
