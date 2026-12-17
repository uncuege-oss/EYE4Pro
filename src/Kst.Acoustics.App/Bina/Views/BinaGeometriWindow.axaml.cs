using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Kst.Acoustics.App.Bina.ViewModels;
using Kst.Acoustics.App.Views;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using BinaServices = Kst.Acoustics.Core.Bina.Services;

namespace Kst.Acoustics.App.Bina.Views;

public partial class BinaGeometriWindow : Window
{
    private readonly BinaGeometriViewModel _vm = new();
    private bool _kapanisOnaylandi;
    private BinaKat? _sonIceriAktarmaCizimi;
    private string? _sonIceriAktarmaRaporu;

    // Geri butonunun döneceği pencere fabrikası — her launcher kendi tipini iletir.
    private readonly Func<Window>? _geriPencere;

    // Parameterless ctor: Avalonia AXAML loader için zorunlu.
    public BinaGeometriWindow() : this(null) { }

    public BinaGeometriWindow(Func<Window>? geriPencere)
    {
        InitializeComponent();
        DataContext = _vm;
        _geriPencere = geriPencere;
        Opened += OnOpened;
        Closing += OnWindowClosing;
    }

    private BinaKat? _izlenenKat; // DxfGoster/BloklariGoster PropertyChanged aboneliği için

    private void OnOpened(object? sender, EventArgs e)
    {
        if (PlanCanvas is { } c)
        {
            c.OnOdaSecildi = OdayiSec;

            // Oda düzenleme callback'leri
            c.OnOdaCizimTamam     = noktalar => { _vm.OdaEkle(noktalar); PlanCanvas?.InvalidateVisual(); };
            c.OnVertexTasimaBasladi = () => _vm.UndoSnapshotAl(); // lazy-Snap: sürükleme başına tek snapshot
            c.OnVertexTasindi     = (idx, x, y) => _vm.VertexGuncelle(idx, x, y);
            c.OnVertexSilIstegi   = idx => _vm.VertexSil(idx);
            c.OnDikKoseIstegi     = _vm.DikKoseyeCevir;
            c.OdaBolIstegi        = _vm.OdayiBol;
            c.BolmeIpucu         += mesaj => _vm.DurumMesaji = mesaj;
            c.BolmeAraciDegisti  += () =>
            {
                OdaBolBtn.IsVisible = !c.OdaBolmeModu;
                BolmeIptalBtn.IsVisible = c.OdaBolmeModu;
                var cm = c.BolmeMesafesiCm;
                BolmeOlcuPanel.IsVisible = cm.HasValue;
                if (cm.HasValue) BolmeMesafeText.Text = cm.Value.ToString("0.###", CultureInfo.CurrentCulture);
            };
            c.OnKenarCiftTiklandi = (idx, x, y) => _vm.VertexEkleSonra(idx, x, y);
            c.OnCizimModuDegisti  = aktif =>
            {
                if (OdaCizBtn      is { } b1) b1.IsVisible = !aktif;
                if (OdaCizBitirBtn is { } b2) b2.IsVisible = aktif;
                if (OdaCizIptalBtn is { } b3) b3.IsVisible = aktif;
                if (aktif)
                    _vm.DurumMesaji = "Köşeleri yerleştirin. İlk noktaya tıklayarak veya çift tıklayarak bitirin. Esc ile vazgeçin.";
            };

            // Açıklık callback'leri
            c.OnAciklikSecildi = ac =>
            {
                _vm.SeciliAciklikId = ac?.Id;
                SyncAciklikPanel();
                if (ac is not null)
                {
                    string tipAd = ac.Tip == BinaAciklikTipi.Pencere ? "Pencere" : "Kapı";
                    _vm.DurumMesaji = $"Seçili: {tipAd}  ({ac.GenislikM:F2} m, kaynak: {ac.Kaynak ?? "?"})";
                }
            };
            c.OnAciklikEklendi = (bas, bit, tip) =>
            {
                _vm.AciklikEkleManuel(bas, bit, tip);
                SyncAciklikPanel();
                PlanCanvas?.InvalidateVisual();
            };
            c.OnAciklikEkleModuDegisti = aktif =>
            {
                if (KapiEkleBtn         is { } b1) b1.IsVisible = !aktif;
                if (PencereEkleBtn      is { } b2) b2.IsVisible = !aktif;
                if (AciklikEkleIptalBtn is { } b3) b3.IsVisible = aktif;
            };

            // Düşey birleşim işaretleri (⬆/⬇ etiketleri)
            c.OdaBirlesimSorgu = odaId => (
                BinaDuseyBirlesimServisi.TavanAcikMi(_vm.Geo, odaId),
                BinaDuseyBirlesimServisi.DosemeAcikMi(_vm.Geo, odaId));
        }
        _vm.PropertyChanged += OnVmPropertyChanged;
        SyncEditPanelFromVm();
        SyncIzlenenOda();
        SyncAciklikPanel();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BinaGeometriViewModel.SeciliKat) or nameof(BinaGeometriViewModel.SeciliOda)
            or nameof(BinaGeometriViewModel.SeciliOdaBilgi))
            PlanCanvas?.BolmeHedefiGuncel();
        if (e.PropertyName == nameof(BinaGeometriViewModel.SeciliKat))
            SyncEditPanelFromVm();
        else if (e.PropertyName == nameof(BinaGeometriViewModel.KatOfsetX))
            SyncOfsetXText();
        else if (e.PropertyName == nameof(BinaGeometriViewModel.KatOfsetY))
            SyncOfsetYText();
        else if (e.PropertyName == nameof(BinaGeometriViewModel.SeciliOdaId) ||
                 e.PropertyName == nameof(BinaGeometriViewModel.SeciliOdaBilgi))
            SyncIzlenenOda();
    }

    private BinaOda? _izlenenOda; // oda adı düzenlemesini dirty + repaint için izle

    private void SyncIzlenenOda()
    {
        if (_izlenenOda is not null)
            _izlenenOda.PropertyChanged -= OnOdaPropertyChanged;
        _izlenenOda = _vm.SeciliOda;
        if (_izlenenOda is not null)
            _izlenenOda.PropertyChanged += OnOdaPropertyChanged;
        SyncOdaOlcuPaneli();
    }

    private void SyncOdaOlcuPaneli()
    {
        var oda = _vm.SeciliOda;
        if (OdaTabanKotuText is { } kot) kot.Text = oda?.TabanKotuOverrideM?.ToString("0.###") ?? "";
        if (OdaYukseklikText is { } yukseklik) yukseklik.Text = oda?.YukseklikOverrideM?.ToString("0.###") ?? "";
        if (OdaKaynakAdlariText is { } adlar) adlar.Text = oda?.KaynakMahalAdlari.Count > 0
            ? oda.KaynakMahalOzeti : "Kaynak mahal adı bulunamadı.";
        if (OdaCokluAdIpucu is { } ipucu) ipucu.IsVisible = oda?.KaynakMahalAdlari.Count > 1;
    }

    private void OdaOlcu_GotFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Düzenleme sürerken başka oda seçilirse eski metni yeni odaya uygulama.
        if (sender is TextBox box) box.Tag = _vm.SeciliOdaId;
    }

    private void OdaTabanKotu_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => OdaOlcuUygula(OdaTabanKotuText, yukseklikMi: false);
    private void OdaYukseklik_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => OdaOlcuUygula(OdaYukseklikText, yukseklikMi: true);
    private void OdaTabanKotu_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Return) return;
        OdaOlcuUygula(OdaTabanKotuText, yukseklikMi: false); e.Handled = true;
    }
    private void OdaYukseklik_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Return) return;
        OdaOlcuUygula(OdaYukseklikText, yukseklikMi: true); e.Handled = true;
    }

    private void OdaOlcuUygula(TextBox? box, bool yukseklikMi)
    {
        if (box is null || _vm.SeciliOda is not { } oda) return;
        if (box.Tag is string editingId && editingId != oda.Id) { SyncOdaOlcuPaneli(); return; }
        string text = box.Text?.Trim() ?? "";
        double? value = null;
        if (text.Length > 0)
        {
            if (!double.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double parsed) || !double.IsFinite(parsed) ||
                (yukseklikMi && parsed <= 0))
            {
                _vm.DurumMesaji = yukseklikMi ? "Oda yüksekliği pozitif bir sayı olmalı; önceki değer korundu."
                    : "Oda taban kotu geçerli bir sayı olmalı; önceki değer korundu.";
                SyncOdaOlcuPaneli(); return;
            }
            value = parsed;
        }
        double? old = yukseklikMi ? oda.YukseklikOverrideM : oda.TabanKotuOverrideM;
        if (old != value)
        {
            _vm.UndoSnapshotAl();
            if (yukseklikMi) oda.YukseklikOverrideM = value;
            else oda.TabanKotuOverrideM = value;
            _vm.Kirlet();
            _vm.DurumMesaji = $"'{oda.Ad}' oda {(yukseklikMi ? "yüksekliği" : "taban kotu")} güncellendi.";
            PlanCanvas?.InvalidateVisual();
        }
        SyncOdaOlcuPaneli();
    }

    private void OnOdaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BinaOda.Ad))
        {
            _vm.Kirlet();
            PlanCanvas?.InvalidateVisual(); // canvas oda etiketini tazele
        }
    }

    private void SyncEditPanelFromVm()
    {
        var kat = _vm.SeciliKat;

        // Kat değişince eski aboneliği kes, yenisine bağlan
        if (_izlenenKat is not null)
            _izlenenKat.PropertyChanged -= OnKatPropertyChanged;
        _izlenenKat = kat;
        if (kat is not null)
            kat.PropertyChanged += OnKatPropertyChanged;

        // Yükseklik textbox
        if (KatYukseklikText is { } yt)
            yt.Text = kat?.KatYuksekligiM.ToString("F2") ?? "";
        if (KatTabanKotuText is { } zt) zt.Text = kat?.TabanKotuM?.ToString("F2") ?? "";

        SyncOfsetXText();
        SyncOfsetYText();

        // DXF dosya adı etiketi
        if (KatDxfDosyaText is { } dt)
            dt.Text = kat is not null && !string.IsNullOrEmpty(kat.DxfFilePath)
                ? Path.GetFileName(kat.DxfFilePath)
                : "";
    }

    private void OnKatPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BinaKat.DxfGoster):
            case nameof(BinaKat.BloklariGoster):
                PlanCanvas?.BolmeHedefiGuncel();
                _vm.Kirlet();
                PlanCanvas?.InvalidateVisual();
                break;
            case nameof(BinaKat.Ad):
            case nameof(BinaKat.KatYuksekligiM):
            case nameof(BinaKat.TabanKotuM):
                _vm.Kirlet();
                break;
        }
    }

    private void SyncOfsetXText()
    {
        if (OfsetXText is { } x)
            x.Text = _vm.KatOfsetX.ToString("F2");
    }

    private void KatTabanKotu_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm.SeciliKat is not { } kat) return;
        string text = KatTabanKotuText?.Text?.Trim() ?? "";
        if (text.Length == 0) kat.TabanKotuM = null;
        else if (double.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture, out double z) && double.IsFinite(z))
            kat.TabanKotuM = z;
        if (KatTabanKotuText is { } box) box.Text = kat.TabanKotuM?.ToString("F2") ?? "";
    }

    private void SyncOfsetYText()
    {
        if (OfsetYText is { } y)
            y.Text = _vm.KatOfsetY.ToString("F2");
    }

    // ── Navigasyon ────────────────────────────────────────────────────────────

    private async void Geri_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!await KapanisOnayiAl()) return;

        var hedef = _geriPencere?.Invoke() ?? new EngineeringHomeWindow();
        OpenWindowOnSameScreen(hedef);
    }

    private void OpenWindowOnSameScreen(Window win)
    {
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        var screen = Screens?.ScreenFromWindow(this);
        if (screen != null)
        {
            var area = screen.WorkingArea;
            int w = (int)(double.IsNaN(win.Width)  || win.Width  < 100 ? 1200 : win.Width);
            int h = (int)(double.IsNaN(win.Height) || win.Height < 100 ? 800  : win.Height);
            w = Math.Min(w, area.Width);
            h = Math.Min(h, area.Height);
            win.Position = new PixelPoint(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2);
        }
        else
        {
            win.Position = Position;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = win;
        win.Show();
        _kapanisOnaylandi = true;
        Close();
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_kapanisOnaylandi) return;

        e.Cancel = true;
        if (!await KapanisOnayiAl()) return;

        _kapanisOnaylandi = true;
        Close();
    }

    // ── Dosya işlemleri ───────────────────────────────────────────────────────

    private async void Yeni_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!await KaydedilmemisDegisiklikOnayiAl("Kaydedilmemiş değişiklikler var. Yeni bina geometrisi oluşturmak istiyor musunuz?"))
            return;

        _vm.Geo = BinaGeometriServisi.YeniOlustur();
        _sonIceriAktarmaCizimi = null;
        _sonIceriAktarmaRaporu = null;
        _vm.SeciliKat = null;
        _vm.UndoYiginlariniTemizle();
        _vm.DurumMesaji = "Yeni bina geometrisi oluşturuldu.";
    }

    private async void Ac_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!await KaydedilmemisDegisiklikOnayiAl("Kaydedilmemiş değişiklikler var. Başka bir dosya açmak istiyor musunuz?"))
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Bina Geometrisi Aç",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("EYE4PRO Bina Geometrisi (.e4bina)")
                { Patterns = ["*.e4bina", "*.e4bina.json"] }]
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        if (string.IsNullOrWhiteSpace(path)) return;

        DosyaAc(path);
    }

    public void DosyaAc(string path)
    {
        try
        {
            _vm.Geo = BinaGeometriServisi.Ac(path);
            _sonIceriAktarmaCizimi = null;
            _sonIceriAktarmaRaporu = null;
            _vm.SeciliKat = _vm.Geo.Katlar.Count > 0 ? _vm.Geo.Katlar[0] : null;
            _vm.UndoYiginlariniTemizle();
            _vm.DurumMesaji = $"Açıldı: {Path.GetFileName(path)}  (Rev. {_vm.Geo.GeometriRevizyon})";
        }
        catch (Exception ex)
        {
            _vm.DurumMesaji = $"Açılamadı: {ex.Message}";
        }
    }

    private async void Kaydet_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        await Kaydet();
    }

    private async void FarkliKaydet_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => await FarkliKaydet();

    private async Task<bool> Kaydet()
    {
        if (string.IsNullOrWhiteSpace(_vm.Geo.DosyaYolu))
            return await FarkliKaydet();

        if (!_vm.Geo.DosyaYolu.EndsWith(".e4bina", StringComparison.OrdinalIgnoreCase))
            return await FarkliKaydet();
        return KaydetYola(_vm.Geo.DosyaYolu);
    }

    private async Task<bool> FarkliKaydet()
    {
        var ad = string.IsNullOrWhiteSpace(_vm.Geo.BinaAdi) ? "Bina" : _vm.Geo.BinaAdi;
        var onceki = _vm.Geo.DosyaYolu;
        var onerilen = string.IsNullOrWhiteSpace(onceki) ? ad : Path.GetFileName(onceki);
        string? klasor = string.IsNullOrWhiteSpace(onceki) ? null : Path.GetDirectoryName(Path.GetFullPath(onceki));
        var konum = klasor is null ? null : await StorageProvider.TryGetFolderFromPathAsync(klasor);
        while (true)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Bina Geometrisi Kaydet",
                DefaultExtension = "e4bina",
                SuggestedFileName = BinaKayitAdi(onerilen),
                SuggestedStartLocation = konum,
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("EYE4PRO Bina Geometrisi (.e4bina)")
                    { Patterns = ["*.e4bina"] }]
            });
            if (file is null) return false;
            string secilen = file.Path.LocalPath;
            string hedef = BinaKayitAdi(secilen);
            if (hedef == secilen || !File.Exists(hedef)) return KaydetYola(hedef);
            // Uzantı düzeltilince hedef değişti. Onayı gerçek hedef için al.
            onerilen = Path.GetFileName(hedef);
            konum = await file.GetParentAsync();
        }
    }

    internal static string BinaKayitAdi(string ad)
    {
        if (ad.EndsWith(".e4bina.json", StringComparison.OrdinalIgnoreCase)) return ad[..^5];
        return ad.EndsWith(".e4bina", StringComparison.OrdinalIgnoreCase) ? ad : ad + ".e4bina";
    }

    private bool KaydetYola(string path)
    {
        try
        {
            BinaGeometriServisi.Kaydet(_vm.Geo, path);
            _vm.TemizIsaretle();
            _vm.DurumMesaji = $"Kaydedildi: {Path.GetFileName(path)}  (Rev. {_vm.Geo.GeometriRevizyon})";
            AkilliDuzeltmeyiArsivle();
            return true;
        }
        catch (Exception ex)
        {
            _vm.DurumMesaji = $"Kaydedilemedi: {ex.Message}";
            return false;
        }
    }

    // ── Kat yönetimi ──────────────────────────────────────────────────────────

    private void KatList_SelectionChanged(object? sender, Avalonia.Controls.SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is BinaKat seçilen)
        {
            _vm.SeciliKat = seçilen;
            PlanCanvas?.FitAll();
        }
    }

    private void OdaList_SelectionChanged(object? sender, Avalonia.Controls.SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is BinaOda oda)
        {
            if (_vm.SeciliOdaId != oda.Id)
                OdayiSec(oda);
            PlanCanvas?.InvalidateVisual();
        }
    }

    private void OdayiSec(BinaOda? oda)
    {
        _vm.SeciliOdaId = oda?.Id;
        if (oda is not null)
            _vm.DurumMesaji = $"{oda.Ad} ({oda.AlanM2:N2} m²)   ·   Köşeyi veya duvarı sürükleyin. Nokta eklemek için kenara çift tıklayın.";
    }

    private void KatEkle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        int no = _vm.Geo.Katlar.Count + 1;
        var kat = new BinaKat
        {
            Id = Guid.NewGuid().ToString(),
            Ad = $"Kat {no}",
            KatNo = no,
            KatYuksekligiM = 3.0
        };
        _vm.Geo.Katlar.Add(kat);
        _vm.SeciliKat = kat;
        _vm.Kirlet();
        _vm.DurumMesaji = $"'{kat.Ad}' eklendi.";
    }

    private async void DxfYukle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Mimari Proje Seç — Otomatik Bina Oluştur",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Mimari CAD Projesi") { Patterns = ["*.dwg", "*.dxf"] }]
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        if (string.IsNullOrWhiteSpace(path)) return;
        await ElleYukleAsync(path);
    }

    /// Katman seçerek (yapay zekâsız) içe aktarma; akıllı içe aktarma penceresinden de çağrılır.
    private async Task ElleYukleAsync(string path)
    {
        IsEnabled = false;
        _vm.DurumMesaji = "Mimari proje okunuyor; katman önizlemesi hazırlanıyor…";
        try
        {
            using var cad = await MimariCadDosyasi.AcAsync(path);
            var cizim = await Task.Run(() => new DxfKatPlaniParser().KatmanliOku(cad.DxfYolu));
            IsEnabled = true;
            _vm.DurumMesaji = "Katmanları açıp kapatın; hazır olduğunuzda Üret'e basın.";
            var onizleme = await new MimariKatmanSecimWindow(cizim).ShowDialog<BinaKat?>(this);
            if (onizleme is null)
            {
                _vm.DurumMesaji = "İçe aktarma iptal edildi; mevcut bina değiştirilmedi.";
                return;
            }
            IsEnabled = false;
            _vm.DurumMesaji = "Açık katmanlardan katlar, odalar ve açıklıklar üretiliyor…";
            // Üretim kat bulamasa da kaynak çizim incelenebilmeli. Bu bağımsız
            // kopya DWG oturumunun geçici DXF'i silindikten sonra da kullanılabilir.
            onizleme.DxfFilePath = path;
            var result = await Task.Run(() => new DxfKatYukleyici().OtomatikYukle(onizleme, path));
            _sonIceriAktarmaCizimi = onizleme;
            _sonIceriAktarmaRaporu = string.Join("\n\n", result.Notlar);
            foreach (var kat in result.Katlar) _vm.Geo.Katlar.Add(kat);
            if (result.Katlar.Count > 0)
            {
                for (int i = 0; i < _vm.Geo.Katlar.Count; i++) _vm.Geo.Katlar[i].KatNo = i + 1;
                _vm.SeciliKat = result.Katlar[0];
                _vm.Kirlet();
                PlanCanvas?.FitAll();
            }
            _vm.DurumMesaji = result.Katlar.Count == 0
                ? "Kat planı ayrılamadı. İçe Aktarma Raporu → Çizimi incele ile yüklenen çizimi görüntüleyebilirsiniz."
                : $"{result.Katlar.Count} kat, {result.Katlar.Sum(k => k.Odalar.Count)} oda, {result.Katlar.Sum(k => k.Acikliklar.Count)} açıklık oluşturuldu. İçe aktarma raporundaki kontrol notlarını inceleyin.";
            IsEnabled = true;
            await IceriAktarimRaporuGoster(_sonIceriAktarmaRaporu);
        }
        catch (CadDonusturucuYokException ex) { await DonusturucuEksikAsync(ex); }
        catch (Exception ex) { _vm.DurumMesaji = $"Mimari proje yüklenemedi: {ex.Message}"; }
        finally { IsEnabled = true; }
    }

    private async void IceriAktarimRaporu_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        KontrolListesiGoster();
        await IceriAktarimRaporuGoster(_sonIceriAktarmaRaporu ?? string.Join("\n\n", _vm.Geo.Katlar.SelectMany(k =>
            k.IceriAktarimNotlari.Select(n => $"{k.Ad}: {n}"))));
    }

    private async Task IceriAktarimRaporuGoster(string text)
    {
        var window = new MimariIceriAktarimRaporuWindow(text, _sonIceriAktarmaCizimi ?? _vm.SeciliKat);
        await window.ShowDialog(this);
    }
    // ── Kat sırası / silme ────────────────────────────────────────────────────

    private void KatYukari_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatYukari();
        PlanCanvas?.InvalidateVisual();
    }

    private void KatAsagi_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatAsagi();
        PlanCanvas?.InvalidateVisual();
    }

    private async void KatSil_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var kat = _vm.SeciliKat;
        if (kat is null) return;

        var onay = await OnayCal($"'{kat.Ad}' katını silmek istiyor musunuz?", "Kat Sil");
        if (!onay) return;

        _vm.KatSil();
        PlanCanvas?.FitAll();
    }

    private void KatlariHizala_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatlariHizala();
        SyncOfsetXText();
        SyncOfsetYText();
        PlanCanvas?.FitAll();
    }

    // ── Seçili kat için DXF yükleme ───────────────────────────────────────────

    private async void DxfYukleSeciliKat_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var kat = _vm.SeciliKat;
        if (kat is null) return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seçili Kat İçin DWG/DXF Planı Seç",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Mimari CAD Projesi") { Patterns = ["*.dwg", "*.dxf"] }]
        });
        var path = files.Count > 0 ? files[0].Path.LocalPath : null;
        if (string.IsNullOrWhiteSpace(path)) return;

        _vm.DurumMesaji = $"'{kat.Ad}' için katman önizlemesi hazırlanıyor…";
        IsEnabled = false;
        try
        {
            using var cad = await MimariCadDosyasi.AcAsync(path);
            var cizim = await Task.Run(() => new DxfKatPlaniParser().KatmanliOku(cad.DxfYolu));
            IsEnabled = true;
            var onizleme = await new MimariKatmanSecimWindow(cizim).ShowDialog<BinaKat?>(this);
            if (onizleme is null)
            {
                _vm.DurumMesaji = "Kat planı yükleme iptal edildi; mevcut kat değiştirilmedi.";
                return;
            }
            IsEnabled = false;
            _vm.DurumMesaji = $"'{kat.Ad}' açık katmanlardan üretiliyor…";
            var yeniKat = await Task.Run(() =>
            {
                var yukleyici = new BinaServices.DxfKatYukleyici();
                return yukleyici.Yukle(onizleme, kat.KatNo, kat.Ad, kat.KatYuksekligiM);
            });

            var eskiOdalar = kat.Odalar.ToList();
            var eskiAcikliklar = kat.Acikliklar.ToList();

            // Id kararlılığı (codex50 §3.5): yeni odalar eskilerle merkez-örtüşme
            // üzerinden eşleştirilir; eşleşmeyen eski odalar "silinmiş" sayılır.
            var silinenOdaIdler = BinaServices.OdaEslestirmeServisi.Eslestir(yeniKat.Odalar, eskiOdalar);

            kat.DxfFilePath  = path;
            // Seçili kata yeni DXF atamak önceki kaynağın katman seçimini değiştirir.
            kat.KaynakKatmanlari = yeniKat.KaynakKatmanlari;
            kat.KayitliTespitSegmentleri = yeniKat.KayitliTespitSegmentleri;
            kat.HamTespitSegmentler = yeniKat.HamTespitSegmentler;
            kat.DxfSegmentler = yeniKat.DxfSegmentler;
            kat.DxfArclar    = yeniKat.DxfArclar;
            kat.UnitWarning  = yeniKat.UnitWarning;

            // Flood-fill ile tespit edilen oda blokları kata aktarılır (Id'leri
            // yukarıda eşleştirmeyle korunmuş olabilir).
            kat.Odalar.Clear();
            foreach (var oda in yeniKat.Odalar) kat.Odalar.Add(oda);

            // Açıklıklar: manuel eklenen / iptal edilen kayıtlar eski listeden korunur,
            // otomatik tespit edilenler yeni duvar geometrisine göre yenilenir.
            var arclarTuple = kat.DxfArclar
                .Select(a => (a.Merkez, a.R, a.BasAciDeg, a.BitAciDeg))
                .ToList();
            kat.Acikliklar = BinaServices.AciklikTespitServisi.Bul(
                yeniKat.HamTespitSegmentler, arclarTuple, eskiAcikliklar);
            BinaServices.AciklikYardimci.DisindaKalanlariSil(kat);
            BinaServices.AciklikYardimci.KomsuDuvarlariTamamla(kat);
            BinaServices.AciklikTespitServisi.DegismeyenAciklikBilgileriniKoru(kat.Acikliklar, eskiAcikliklar);
            kat.SayilariYenile();
            kat.HamSegmentler = yeniKat.HamSegmentler;
            kat.HamMetinler  = yeniKat.HamMetinler;
            var odaMetinleri = MimariProjeMetinServisi.OdaYukseklikleriniUygula(kat);
            var aciklikMetinleri = MimariProjeMetinServisi.AciklikBoyutlariniUygula(kat);
            kat.IceriAktarimNotlari = yeniKat.IceriAktarimNotlari.Concat(odaMetinleri.Uyarilar)
                .Concat(aciklikMetinleri.Uyarilar).Concat(MimariGeometriKaliteServisi.Uygula(kat)).ToList();
            kat.IceriAktarimNotlari.Insert(0, $"Üretimde kullanılan katmanlar: {string.Join(", ", onizleme.KaynakKatmanlari!)}");
            if (yeniKat.UnitWarning is { } olcekNotu) kat.IceriAktarimNotlari.Insert(0, olcekNotu);
            _sonIceriAktarmaCizimi = onizleme;
            _sonIceriAktarmaCizimi.DxfFilePath = path;
            _sonIceriAktarmaRaporu = string.Join("\n\n", kat.IceriAktarimNotlari);

            // Askıda birleşim bırakma: eşleşmeyen (silinmiş sayılan) eski odaların
            // düşey birleşimleri kaldırılır (aksi halde hayalet açık tavan/döşeme kalır).
            int kaldirilanBirlesim = 0;
            foreach (var id in silinenOdaIdler)
                kaldirilanBirlesim += BinaDuseyBirlesimServisi.OdaSilindi(_vm.Geo, id);

            _vm.SeciliOdaId = null;
            _vm.SeciliAciklikId = null;
            _vm.Kirlet();

            if (KatDxfDosyaText is { } dt) dt.Text = Path.GetFileName(path);
            PlanCanvas?.FitAll();

            string uyariStr = yeniKat.UnitWarning is { } w ? $"  ⚠ {w}" : "";
            string birlesimStr = kaldirilanBirlesim > 0 ? $", {kaldirilanBirlesim} düşey birleşim kaldırıldı" : "";
            _vm.DurumMesaji = $"DXF güncellendi: '{kat.Ad}'  · {kat.Odalar.Count} oda, {kat.Acikliklar.Count} açıklık, {kat.DxfSegmentler.Count} segment{birlesimStr}{uyariStr}";
        }
        catch (CadDonusturucuYokException ex) { await DonusturucuEksikAsync(ex); }
        catch (Exception ex)
        {
            _vm.DurumMesaji = $"Kat planı yüklenemedi: {ex.Message}";
        }
        finally { IsEnabled = true; }
    }

    /// DWG seçildi ama dönüştürücü yok: kullanıcıyı doğrudan kurulum penceresine götürür.
    private async Task DonusturucuEksikAsync(CadDonusturucuYokException ex)
    {
        _vm.DurumMesaji = ex.Message;
        IsEnabled = true;
        await new Kst.Acoustics.App.Views.GerekliProgramlarWindow().ShowDialog(this);
        _vm.DurumMesaji = "Dönüştürücü kurulduysa DWG dosyasını yeniden seçin.";
    }

    // ── Kat yüksekliği TextBox ────────────────────────────────────────────────

    private void KatYukseklik_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => UygulaKatYukseklik();

    private void KatYukseklik_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) UygulaKatYukseklik();
    }

    private void UygulaKatYukseklik()
    {
        if (_vm.SeciliKat is not { } kat) return;
        if (double.TryParse(KatYukseklikText?.Text?.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double v) && v > 0)
        {
            kat.KatYuksekligiM = v;
        }
        // Geri senkronize et (geçersiz giriş eski değere döner)
        if (KatYukseklikText is { } tb) tb.Text = kat.KatYuksekligiM.ToString("F2");
    }

    // ── Ofset X TextBox + ± butonları ─────────────────────────────────────────

    private void OfsetX_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => UygulaOfsetX();

    private void OfsetX_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) UygulaOfsetX();
    }

    private void UygulaOfsetX()
    {
        if (double.TryParse(OfsetXText?.Text?.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double v))
            _vm.KatOfsetX = v;
        SyncOfsetXText();
        PlanCanvas?.InvalidateVisual();
    }

    private void OfsetXAzalt_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatOfsetX -= 0.5;
        SyncOfsetXText();
        PlanCanvas?.InvalidateVisual();
    }

    private void OfsetXArttir_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatOfsetX += 0.5;
        SyncOfsetXText();
        PlanCanvas?.InvalidateVisual();
    }

    // ── Ofset Y TextBox + ± butonları ─────────────────────────────────────────

    private void OfsetY_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => UygulaOfsetY();

    private void OfsetY_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) UygulaOfsetY();
    }

    private void UygulaOfsetY()
    {
        if (double.TryParse(OfsetYText?.Text?.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double v))
            _vm.KatOfsetY = v;
        SyncOfsetYText();
        PlanCanvas?.InvalidateVisual();
    }

    private void OfsetYAzalt_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatOfsetY -= 0.5;
        SyncOfsetYText();
        PlanCanvas?.InvalidateVisual();
    }

    private void OfsetYArttir_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.KatOfsetY += 0.5;
        SyncOfsetYText();
        PlanCanvas?.InvalidateVisual();
    }

    private void ReferansTemizle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.ReferansKat = null;
        if (ReferansKatCombo is { } c) c.SelectedItem = null;
    }

    // ── Oda çizim / düzenleme ─────────────────────────────────────────────────

    private void OdaCiz_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => PlanCanvas?.OdaCizimBaslat();

    private void OdaBol_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => PlanCanvas.OdaBolmeyeBasla();

    private void BolmeIptal_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => PlanCanvas.BolmeyiKapat("Odayı bölme işleminden vazgeçildi.");

    private void BolmeMesafe_TextChanging(object? sender, TextChangingEventArgs e)
    {
        if (sender is not TextBox { IsFocused: true } box) return;
        var metin = box.Text?.Trim() ?? "";
        if (metin.EndsWith("cm", StringComparison.OrdinalIgnoreCase)) metin = metin[..^2].TrimEnd();
        bool sayi = double.TryParse(metin.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double cm);
        PlanCanvas.BolmeMesafesiniAyarla(sayi ? cm : double.NaN);
    }

    private void BolmeMesafe_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        PlanCanvas.Focus();
        e.Handled = true;
    }

    private void OdaCizBitir_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => PlanCanvas?.OdaCizimBitir();

    private void OdaCizIptal_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.OdaCizimIptal();
        _vm.DurumMesaji = "Oda çizimi iptal edildi.";
    }

    private async void OdaSil_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var oda = _vm.SeciliOda;
        if (oda is null) return;
        var onay = await OnayCal($"'{oda.Ad}' odasını silmek istiyor musunuz?", "Oda Sil");
        if (!onay) return;
        _vm.SeciliOdaSil();
        PlanCanvas?.InvalidateVisual();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (PlanCanvas?.OdaBolmeModu == true && e.Key == Key.Escape)
        {
            PlanCanvas.BolmeyiKapat("Odayı bölme işleminden vazgeçildi.");
            e.Handled = true;
            return;
        }
        // TextBox içinde yazarken kısayollar devreye girmesin
        if (e.Source is TextBox) return;

        // Cmd/Ctrl+Z = geri al, Shift+Cmd/Ctrl+Z = yinele
        bool cmdVeyaCtrl = e.KeyModifiers.HasFlag(KeyModifiers.Meta)
                        || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (cmdVeyaCtrl && e.Key == Key.Z)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                IleriAlRedo_OnClick(null, new Avalonia.Interactivity.RoutedEventArgs());
            else
                GeriAlUndo_OnClick(null, new Avalonia.Interactivity.RoutedEventArgs());
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.Escape when PlanCanvas?.OdaCizimModu == true:
                PlanCanvas.OdaCizimIptal();
                _vm.DurumMesaji = "Oda çizimi iptal edildi.";
                e.Handled = true;
                break;
            case Key.Escape when PlanCanvas?.AciklikEkleModu == true:
                PlanCanvas.AciklikEkleIptal();
                _vm.DurumMesaji = "Açıklık yerleştirme iptal edildi.";
                e.Handled = true;
                break;
            case Key.Return or Key.Enter when PlanCanvas?.OdaCizimModu == true:
                PlanCanvas.OdaCizimBitir();
                e.Handled = true;
                break;
            case Key.Delete or Key.Back when _vm.AciklikSecili && PlanCanvas?.OdaCizimModu != true && PlanCanvas?.OdaBolmeModu != true:
                AciklikSil_OnClick(null, new Avalonia.Interactivity.RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Delete or Key.Back when _vm.OdaSecili && PlanCanvas?.OdaCizimModu != true && PlanCanvas?.OdaBolmeModu != true:
                OdaSil_OnClick(null, new Avalonia.Interactivity.RoutedEventArgs());
                e.Handled = true;
                break;
        }
    }

    // ── Undo / Redo + 3D önizleme ─────────────────────────────────────────────

    private void GeriAlUndo_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.BolmeyiKapat();
        _vm.GeriAl();
        SyncAciklikPanel();
        PlanCanvas?.InvalidateVisual();
    }

    private void IleriAlRedo_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.BolmeyiKapat();
        _vm.IleriAl();
        SyncAciklikPanel();
        PlanCanvas?.InvalidateVisual();
    }

    private void Onizleme3D_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var pencere = new Bina3DOnizlemeWindow(_vm.Geo);
        pencere.Show(this);
    }

    // ── Döşeme/tavan patlatma ─────────────────────────────────────────────────

    private void TavanPatlat_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.TavanPatlat();
        PlanCanvas?.InvalidateVisual();
    }

    private void DosemePatlat_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.DosemePatlat();
        PlanCanvas?.InvalidateVisual();
    }

    private void PatlatmaGeriAl_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.PatlatmaGeriAl();
        PlanCanvas?.InvalidateVisual();
    }

    // ── Açıklık yönetimi ──────────────────────────────────────────────────────

    private void AciklikTara_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.AciklikTara();
        PlanCanvas?.InvalidateVisual();
    }

    private void KapiEkle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.AciklikEkleBaslat(BinaAciklikTipi.Kapi);
        _vm.DurumMesaji = "Kapı yerleştirme: duvar üzerinde başlangıç ve bitiş noktasına tıklayın.";
    }

    private void PencereEkle_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.AciklikEkleBaslat(BinaAciklikTipi.Pencere);
        _vm.DurumMesaji = "Pencere yerleştirme: duvar üzerinde başlangıç ve bitiş noktasına tıklayın.";
    }

    private void AciklikEkleIptal_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PlanCanvas?.AciklikEkleIptal();
        _vm.DurumMesaji = "Açıklık yerleştirme iptal edildi.";
    }

    private async void AciklikSil_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var ac = _vm.SeciliAciklik;
        if (ac is null) return;
        string tipAd = ac.Tip == BinaAciklikTipi.Pencere ? "pencereyi" : "kapıyı";
        var onay = await OnayCal($"Seçili {tipAd} silmek istiyor musunuz?", "Açıklık Sil");
        if (!onay) return;
        _vm.SeciliAciklikSil();
        PlanCanvas?.InvalidateVisual();
    }

    private void AciklikIptal_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm.SeciliAciklikIptalToggle();
        PlanCanvas?.InvalidateVisual();
    }

    private bool _aciklikTipSyncing;

    private void AciklikTip_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_aciklikTipSyncing) return;
        var ac = _vm.SeciliAciklik;
        if (ac is null || AciklikTipCombo is not { } combo) return;
        ac.Tip = combo.SelectedIndex == 1 ? BinaAciklikTipi.Pencere : BinaAciklikTipi.Kapi;
        _vm.Kirlet();
        PlanCanvas?.InvalidateVisual();
    }

    /// Seçili açıklık değişince toolbar alanlarını doldurur.
    private void SyncAciklikPanel()
    {
        var ac = _vm.SeciliAciklik;
        _aciklikTipSyncing = true;
        if (AciklikTipCombo is { } combo)
            combo.SelectedIndex = ac?.Tip == BinaAciklikTipi.Pencere ? 1 : 0;
        _aciklikTipSyncing = false;

        if (AciklikGenislikText is { } gt)
            gt.Text = ac is null ? "" : $"{ac.GenislikM:F2} m";
        if (AciklikYukseklikText is { } yt)
            yt.Text = ac is null ? "" : ac.YukseklikM.ToString("F2");
        if (AciklikEsikText is { } et)
            et.Text = ac is null ? "" : ac.EtkinEsikYuksekligiM.ToString("F2");
        if (AciklikIptalCheck is { } ic)
            ic.IsChecked = ac?.IptalEdildi ?? false;
    }

    private void AciklikYukseklik_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => UygulaAciklikYukseklik();

    private void AciklikYukseklik_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) UygulaAciklikYukseklik();
    }

    private void UygulaAciklikYukseklik()
    {
        var ac = _vm.SeciliAciklik;
        if (ac is null) return;
        if (double.TryParse(AciklikYukseklikText?.Text?.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double v) && v > 0)
        {
            if (System.Math.Abs(ac.YukseklikM - v) > 1e-9) _vm.Kirlet();
            ac.YukseklikM = v;
        }
        if (AciklikYukseklikText is { } tb) tb.Text = ac.YukseklikM.ToString("F2");
    }

    private void AciklikEsik_LostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => UygulaAciklikEsik();

    private void AciklikEsik_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) UygulaAciklikEsik();
    }

    private void UygulaAciklikEsik()
    {
        var ac = _vm.SeciliAciklik;
        if (ac is null) return;
        if (double.TryParse(AciklikEsikText?.Text?.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double v) && v >= 0)
        {
            if (!ac.EsikYuksekligiBelirtildi || System.Math.Abs(ac.EsikYuksekligiM - v) > 1e-9) _vm.Kirlet();
            ac.EsikYuksekligiM = v; ac.EsikYuksekligiBelirtildi = true;
        }
        if (AciklikEsikText is { } tb) tb.Text = ac.EtkinEsikYuksekligiM.ToString("F2");
    }

    private enum KapanisSecimi
    {
        Iptal,
        KaydetVeCik,
        KaydetmedenCik
    }

    private async Task<bool> KapanisOnayiAl()
        => await KaydedilmemisDegisiklikOnayiAl("Modülü kapatmak istediğinize emin misiniz?");

    /// Kaydedilmemiş değişiklik varsa kullanıcıya sorar (codex §4.2); temizse sormadan devam eder.
    private async Task<bool> KaydedilmemisDegisiklikOnayiAl(string mesaj)
    {
        if (!_vm.IsDirty) return true;
        var secim = await KapanisSecimiSor(mesaj);
        switch (secim)
        {
            case KapanisSecimi.KaydetVeCik:
                return await Kaydet();
            case KapanisSecimi.KaydetmedenCik:
                return true;
            default:
                return false;
        }
    }

    private async Task<KapanisSecimi> KapanisSecimiSor(string mesaj)
    {
        var dialog = new Window
        {
            Title = "Kaydedilmemiş Değişiklikler",
            Width = 500,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Avalonia.Media.Brush.Parse("#0D1E2E")
        };

        var sonuc = KapanisSecimi.Iptal;
        var kaydet = DialogButton("Kaydet ve Devam Et", "#0E5B82", "#1A8BBF", Avalonia.Media.Brushes.White, 150);
        var kaydetmeden = DialogButton("Kaydetmeden Devam Et", "#3A1010", "#7A2020", Avalonia.Media.Brush.Parse("#F0B0B0"), 165);
        var iptal = DialogButton("İptal", "#0D2535", "#1A5070", Avalonia.Media.Brush.Parse("#C8E4F4"), 90);

        kaydet.Click += (_, _) => { sonuc = KapanisSecimi.KaydetVeCik; dialog.Close(); };
        kaydetmeden.Click += (_, _) => { sonuc = KapanisSecimi.KaydetmedenCik; dialog.Close(); };
        iptal.Click += (_, _) => dialog.Close();

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 20,
            Children =
            {
                new TextBlock
                {
                    Text = mesaj,
                    Foreground = Avalonia.Media.Brush.Parse("#B0D8F0"),
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    FontSize = 14
                },
                new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    Spacing = 12,
                    Children = { kaydet, kaydetmeden, iptal }
                }
            }
        };

        await dialog.ShowDialog(this);
        return sonuc;
    }

    private static Button DialogButton(
        string text,
        string background,
        string border,
        Avalonia.Media.IBrush foreground,
        double width)
        => new()
        {
            Content = text,
            Width = width,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            Background = Avalonia.Media.Brush.Parse(background),
            BorderBrush = Avalonia.Media.Brush.Parse(border),
            Foreground = foreground,
            Padding = new Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(6)
        };

    // ── Onay dialog yardımcısı ────────────────────────────────────────────────

    private async Task<bool> OnayCal(string mesaj, string baslik)
    {
        var dialog = new Window
        {
            Title = baslik,
            Width = 360, Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = Avalonia.Media.Brush.Parse("#0D1E2E")
        };

        var sonuc = false;
        var evet = new Button
        {
            Content = "Evet", Width = 90,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            Background = Avalonia.Media.Brush.Parse("#0E5B82"),
            BorderBrush = Avalonia.Media.Brush.Parse("#1A8BBF"),
            Foreground = Avalonia.Media.Brushes.White,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Padding = new Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(6)
        };
        var hayir = new Button
        {
            Content = "Hayır", Width = 90,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            Background = Avalonia.Media.Brush.Parse("#0D2535"),
            BorderBrush = Avalonia.Media.Brush.Parse("#1A5070"),
            Foreground = Avalonia.Media.Brush.Parse("#C8E4F4"),
            Padding = new Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(6)
        };
        evet.Click += (_, _) => { sonuc = true; dialog.Close(); };
        hayir.Click += (_, _) => dialog.Close();

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 20,
            Children =
            {
                new TextBlock
                {
                    Text = mesaj,
                    Foreground = Avalonia.Media.Brush.Parse("#B0D8F0"),
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    Spacing = 12,
                    Children = { evet, hayir }
                }
            }
        };

        await dialog.ShowDialog(this);
        return sonuc;
    }
}
