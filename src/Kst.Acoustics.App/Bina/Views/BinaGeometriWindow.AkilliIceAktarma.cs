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
        KontrolListesiAyarla(sonuc.Sonuc.KontrolListesi.Where(k => geo.Katlar.Contains(k.Kat)).ToList());
        PlanCanvas?.FitAll();
        int bakilacak = _kontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi);
        _vm.DurumMesaji = $"{geo.BinaAdi}: {geo.Katlar.Count} kat, {geo.Katlar.Sum(k => k.Odalar.Count)} oda, " +
                          $"{geo.Katlar.Sum(k => k.Acikliklar.Count(a => !a.IptalEdildi))} açıklık. Kontrol listesinde {bakilacak} madde var; kaydetmeden önce gözden geçirin.";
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
            .OrderBy(k => k.Tur switch { KontrolOgesiTuru.KontrolMaddesi => 0, KontrolOgesiTuru.Uyari => 1, KontrolOgesiTuru.Reddedildi => 2, _ => 3 })
            .ToList();
        _kontrolListesiYazilirken = true;
        KontrolListesiList.ItemsSource = ogeler.Select(o => new ListBoxItem
        {
            Tag = o,
            Padding = new Avalonia.Thickness(10, 4),
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12,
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
            }
        }).ToList();
        _kontrolListesiYazilirken = false;
        KontrolBasligiYenile();
    }

    private void KontrolBasligiYenile()
    {
        var kat = _vm.SeciliKat;
        int buKat = _kontrolListesi.Count(k => k.Kat == kat && k.Tur != KontrolOgesiTuru.Uygulandi);
        int toplam = _kontrolListesi.Count(k => k.Tur != KontrolOgesiTuru.Uygulandi);
        KontrolListesiBaslik.Text = $"KONTROL LİSTESİ · bu katta {buKat}, toplam {toplam} madde";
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
