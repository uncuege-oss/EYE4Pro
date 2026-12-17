using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.App.Bina.Views;

// m50 akıllı içe aktarma Faz 5 (plan §3): "Mimari Proje Yükle…" tek düğmesi ve kontrol listesi paneli.
public partial class BinaGeometriWindow
{
    private List<AkilliKontrolOgesi> _kontrolListesi = [];
    private bool _kontrolAbone;
    private bool _kontrolListesiYazilirken;
    // Faz 6: açık binanın arşiv kaydı; kaydedildikçe düzeltilmiş model arşive eklenir (plan §6).
    private string? _akilliArsivKlasoru;
    private int _akilliBinaSirasi;
    private Kst.Acoustics.Core.Bina.Models.BinaGeometri? _akilliGeo;

    private async void AkilliIceAktar_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!await KaydedilmemisDegisiklikOnayiAl("Kaydedilmemiş değişiklikler var. Mimari proje yüklemek mevcut binanın yerine yeni bir bina açar. Devam edilsin mi?"))
            return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Mimari Proje Seç",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Mimari CAD Projesi") { Patterns = ["*.dwg", "*.dxf"] }]
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        if (string.IsNullOrWhiteSpace(path)) return;

        var pencere = new AkilliIceAktarmaWindow(path);
        var sonuc = await pencere.ShowDialog<AkilliIceAktarmaPencereSonucu?>(this);
        if (pencere.DonusturucuEksik is { } eksik) { await DonusturucuEksikAsync(eksik); return; }
        if (sonuc is null) { _vm.DurumMesaji = "Mimari proje yükleme iptal edildi; mevcut bina değiştirilmedi."; return; }
        if (sonuc.ElleYukle) { await ElleYukleAsync(path); return; }

        var bina = sonuc.Sonuc!.Binalar[sonuc.SeciliBina];
        var geo = bina.Geometri;
        geo.BinaAdi = bina.Ad is "" ? Path.GetFileNameWithoutExtension(path) : bina.Ad;
        _vm.Geo = geo;
        _vm.UndoYiginlariniTemizle();
        _vm.Kirlet(); // kaydedilmemiş yeni bina
        _sonIceriAktarmaCizimi = null;
        _sonIceriAktarmaRaporu = null;
        _akilliArsivKlasoru = sonuc.Sonuc.ArsivKlasoru;
        _akilliBinaSirasi = sonuc.SeciliBina;
        _akilliGeo = geo;
        KontrolListesiAyarla(sonuc.Sonuc.KontrolListesi.Where(k => geo.Katlar.Contains(k.Kat)).ToList());
        PlanCanvas?.FitAll();
        int bakilacak = _kontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi);
        _vm.DurumMesaji = $"{geo.BinaAdi}: {geo.Katlar.Count} kat, {geo.Katlar.Sum(k => k.Odalar.Count)} oda, " +
                          $"{geo.Katlar.Sum(k => k.Acikliklar.Count(a => !a.IptalEdildi))} açıklık. Kontrol listesinde {bakilacak} madde var; kaydetmeden önce gözden geçirin.";
    }

    /// Akıllı içe aktarılmış bina kaydedildi: düzeltilmiş hali arşive eklenir ve üretilen modelle farkı durum çubuğuna yazılır.
    private void AkilliDuzeltmeyiArsivle()
    {
        if (_akilliArsivKlasoru is null || !ReferenceEquals(_akilliGeo, _vm.Geo)) return;
        int bakilan = _kontrolListesi.Count(k => k.Bakildi);
        var fark = AkilliArsiv.DuzeltmeyiKaydet(_akilliArsivKlasoru, _akilliBinaSirasi, _vm.Geo, bakilan);
        if (fark is not null)
            _vm.DurumMesaji += $"  ·  Kalite arşivi: üretilen modele göre {fark.Toplam} düzeltme ({fark.Ozet()}).";
    }

    private async void YapayZekaAyarlari_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => await new YapayZekaAyarlariWindow().ShowDialog<bool>(this);

    // ── Kontrol listesi ─────────────────────────────────────────────────────

    private void KontrolListesiAyarla(List<AkilliKontrolOgesi> liste)
    {
        _kontrolListesi = liste;
        if (!_kontrolAbone)
        {
            _kontrolAbone = true;
            _vm.PropertyChanged += KontrolVmDegisti;
        }
        KontrolListesiPanel.IsVisible = liste.Count > 0;
        KontrolListesiYenile();
    }

    private void KontrolVmDegisti(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_vm.Geo))
        {
            // Başka dosya açıldı ya da yeni bina: liste o binaya ait değil.
            if (!_kontrolListesi.Any(k => _vm.Geo.Katlar.Contains(k.Kat)))
            {
                _kontrolListesi = [];
                KontrolListesiPanel.IsVisible = false;
            }
        }
        else if (e.PropertyName == nameof(_vm.SeciliKat))
        {
            if (PlanCanvas is { } c) c.VurguNoktasi = null;
            if (KontrolTumKatlar.IsChecked != true) KontrolListesiYenile();
            else KontrolBasligiYenile();
        }
    }

    private void KontrolTumKatlar_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => KontrolListesiYenile();

    private void KontrolListesiGizle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => KontrolListesiPanel.IsVisible = false;

    /// Gizlenmiş listeyi yeniden açar ("İçe Aktarma Raporu" düğmesinin yanından erişilebilir olsun diye).
    private void KontrolListesiGoster()
    {
        if (_kontrolListesi.Count == 0) return;
        KontrolListesiPanel.IsVisible = true;
        KontrolListesiYenile();
    }

    private void KontrolListesiYenile()
    {
        if (KontrolListesiList is null) return;
        bool tum = KontrolTumKatlar.IsChecked == true;
        var kat = _vm.SeciliKat;
        var ogeler = _kontrolListesi.Where(k => tum || k.Kat == kat)
            .OrderBy(k => k.Bakildi)
            .ThenBy(k => k.Tur switch { KontrolOgesiTuru.KontrolMaddesi => 0, KontrolOgesiTuru.Uyari => 1, KontrolOgesiTuru.Reddedildi => 2, _ => 3 })
            .ToList();
        _kontrolListesiYazilirken = true;
        KontrolListesiList.ItemsSource = ogeler.Select(o => new ListBoxItem
        {
            Tag = o,
            Padding = new Avalonia.Thickness(6, 2, 10, 2),
            Content = KontrolSatiri(o, tum)
        }).ToList();
        _kontrolListesiYazilirken = false;
        KontrolBasligiYenile();
    }

    /// Faz 6: madde satırı; uygulanmış düzeltme dışındaki maddelerde "Bakıldı" kutusu vardır.
    private Control KontrolSatiri(AkilliKontrolOgesi o, bool tum)
    {
        var metin = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Opacity = o.Bakildi ? 0.45 : 1,
            Foreground = Brush.Parse(o.Tur switch
            {
                KontrolOgesiTuru.Uygulandi => "#5FC48A", KontrolOgesiTuru.Reddedildi => "#8FA5B8",
                KontrolOgesiTuru.KontrolMaddesi => "#F0D060", _ => "#F0A04B",
            }),
            Text = (o.Tur switch
            {
                KontrolOgesiTuru.Uygulandi => "✓ Düzeltildi: ", KontrolOgesiTuru.Reddedildi => "– Uygulanmayan öneri: ",
                KontrolOgesiTuru.KontrolMaddesi => "● Kontrol: ", _ => "▲ Uyarı: ",
            }) + (tum ? o.Kat.Ad + " · " : "") + o.Metin
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("28,*") };
        if (o.Tur != KontrolOgesiTuru.Uygulandi)
        {
            var kutu = new CheckBox { IsChecked = o.Bakildi, MinWidth = 0, Padding = new Avalonia.Thickness(0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            ToolTip.SetTip(kutu, "Bakıldı");
            Avalonia.Automation.AutomationProperties.SetName(kutu, "Bakıldı");
            kutu.IsCheckedChanged += (_, _) =>
            {
                BakildiIsaretle(o, kutu.IsChecked == true);
                metin.Opacity = o.Bakildi ? 0.45 : 1;
            };
            grid.Children.Add(kutu);
        }
        Grid.SetColumn(metin, 1);
        grid.Children.Add(metin);
        return grid;
    }

    /// Maddeyi bakıldı işaretler; kat notundaki satır "[bakıldı] " önekiyle güncellenir (format değişmez, `.e4bina` ile saklanır).
    private void BakildiIsaretle(AkilliKontrolOgesi o, bool bakildi)
    {
        if (o.Bakildi == bakildi) return;
        string eski = o.NotMetni;
        o.Bakildi = bakildi;
        int i = o.Kat.IceriAktarimNotlari.IndexOf(eski);
        if (i >= 0) o.Kat.IceriAktarimNotlari[i] = o.NotMetni;
        _vm.Kirlet();
        KontrolBasligiYenile();
    }

    private void KontrolBasligiYenile()
    {
        var kat = _vm.SeciliKat;
        int buKat = _kontrolListesi.Count(k => k.Kat == kat && k.Tur != KontrolOgesiTuru.Uygulandi && !k.Bakildi);
        int toplam = _kontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi && !k.Bakildi);
        int bakilan = _kontrolListesi.Count(k => k.Bakildi);
        KontrolListesiBaslik.Text = $"KONTROL LİSTESİ · bu katta {buKat}, toplam {toplam} madde bekliyor" + (bakilan > 0 ? $" · {bakilan} bakıldı" : "");
    }

    private void KontrolListesi_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_kontrolListesiYazilirken || KontrolListesiList.SelectedItem is not ListBoxItem { Tag: AkilliKontrolOgesi o }) return;
        if (!_vm.Geo.Katlar.Contains(o.Kat)) return;
        if (_vm.SeciliKat != o.Kat) _vm.SeciliKat = o.Kat;

        Point2D? nokta = o.Konum;
        if (o.Oda is { } oda && o.Kat.Odalar.Contains(oda))
        {
            _vm.SeciliOdaId = oda.Id;
            nokta ??= PoligonYardimci.Centroid(oda.Poligon.ToList());
        }
        if (o.Aciklik is { } a && o.Kat.Acikliklar.Contains(a))
        {
            _vm.SeciliAciklikId = a.Id;
            nokta ??= new Point2D((a.Bas.X + a.Bit.X) / 2, (a.Bas.Y + a.Bit.Y) / 2);
        }
        if (PlanCanvas is not { } c) return;
        c.VurguNoktasi = o.Konum;
        if (nokta is { } n)
            Dispatcher.UIThread.Post(() => c.Odakla(n, o.Oda is not null && o.Konum is null ? 1.0 : 2.5), DispatcherPriority.Background);
    }
}
