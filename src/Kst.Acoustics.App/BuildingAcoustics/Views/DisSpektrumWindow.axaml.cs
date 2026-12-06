using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Kst.Acoustics.App.BuildingAcoustics.ViewModels;
using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Models;

namespace Kst.Acoustics.App.BuildingAcoustics.Views;

public partial class DisSpektrumWindow : Window
{
    private readonly List<TextBox> _bantGirdileri = [];
    private readonly BinaProjesiViewModel? _vm;
    private bool _dolduruluyor;

    public DisSpektrumWindow() => InitializeComponent();

    public DisSpektrumWindow(BinaProjesiViewModel vm) : this()
    {
        _vm = vm;
        var proje = vm.Proje;
        var kaynaklar = vm.DisGurultuSpektrumKaynaklari.Where(k => k.Deger != SpektrumVeriKaynagi.Varsayilan).ToArray();
        Kaynak.ItemsSource = kaynaklar.Select(k => k.Etiket).ToArray();
        Kaynak.SelectedIndex = Math.Max(0, Array.FindIndex(kaynaklar, k => k.Deger == proje.DisGurultuSpektrumKaynagi));
        Agirlik.ItemsSource = new[] { "A (dBA bantları)", "Z (ağırlıksız)" };
        Agirlik.SelectedIndex = (int)proje.DisGurultuAgirligi;
        Donem.ItemsSource = Enum.GetValues<DisSpektrumDonemi>().Select(DisSpektrumTaslagi.DonemAdi).ToArray();
        Donem.SelectedIndex = (int)proje.DisGurultuDonemi;
        foreach (var frekans in DisGurultuServisi.ExtendedThirdOctaveFreqler)
        {
            var girdi = new TextBox { PlaceholderText = "dB" };
            var panel = new StackPanel { Margin = new Avalonia.Thickness(0, 0, 7, 6) };
            panel.Children.Add(new TextBlock { Text = $"{frekans} Hz" });
            panel.Children.Add(girdi);
            Bantlar.Children.Add(panel);
            _bantGirdileri.Add(girdi);
            girdi.TextChanged += (_, _) => Onizle();
            girdi.AddHandler(KeyDownEvent, BantTusunaBasildi, RoutingStrategies.Tunnel);
        }
        Agirlik.SelectionChanged += (_, _) => Onizle();
        Donem.SelectionChanged += (_, _) => Onizle();
        if (DisGurultuServisi.TamDisGurultuSpektrumuVar(proje)) Doldur(proje.DisGurultuThirdOctave);
        else Onizle();
    }

    private void Doldur(IReadOnlyList<double> degerler)
    {
        _dolduruluyor = true;
        for (int i = 0; i < _bantGirdileri.Count; i++)
            _bantGirdileri[i].Text = degerler[i].ToString("G", CultureInfo.CurrentCulture);
        _dolduruluyor = false;
        Onizle();
    }

    private bool Oku(out double[] bantlar, out string hata) =>
        DisSpektrumTaslagi.MetniOku(string.Join("\t", _bantGirdileri.Select(g => g.Text ?? "")), out bantlar, out hata);

    private void Onizle()
    {
        if (_dolduruluyor || _vm == null) return;
        Uygula.IsEnabled = Oku(out var bantlar, out var hata);
        Hata.Text = hata;
        Ozet.Text = Uygula.IsEnabled ? DisSpektrumTaslagi.Ozet(bantlar,
            (DisSpektrumAgirligi)Agirlik.SelectedIndex, (DisSpektrumDonemi)Donem.SelectedIndex, _vm.Proje.DisGurultuDb) : "";
    }

    private async void BantTusunaBasildi(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox hucre || e.Key != Key.V ||
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
        e.Handled = true;
        await PanodanYapistir(hucre);
    }

    private async void Yapistir_OnClick(object? sender, RoutedEventArgs e) => await PanodanYapistir(null);

    private async System.Threading.Tasks.Task PanodanYapistir(TextBox? hucre)
    {
        try
        {
            var metin = Clipboard == null ? null : await Clipboard.TryGetTextAsync();
            if (string.IsNullOrWhiteSpace(metin)) { Hata.Text = "Panoda yapıştırılacak bant düzeyi yok."; return; }
            if (hucre != null && metin.Trim().IndexOfAny(['\t', '\n', '\r', ';', ' ']) < 0)
            {
                hucre.SelectedText = metin.Trim();
                return;
            }
            if (DisSpektrumTaslagi.MetniOku(metin ?? "", out var degerler, out var hata)) Doldur(degerler);
            else Hata.Text = hata;
        }
        catch (Exception ex) { Hata.Text = $"Pano okunamadı. {ex.Message}"; }
    }

    private void Uygula_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || !Oku(out var bantlar, out _)) return;
        var kaynak = _vm.DisGurultuSpektrumKaynaklari.First(k => k.Etiket == Kaynak.SelectedItem as string);
        _vm.SpektrumUygula(bantlar, kaynak.Deger, (DisSpektrumAgirligi)Agirlik.SelectedIndex, (DisSpektrumDonemi)Donem.SelectedIndex);
        Close();
    }

    private void Varsayilan_OnClick(object? sender, RoutedEventArgs e)
    {
        _vm?.SpektrumUygula([], SpektrumVeriKaynagi.Varsayilan, DisSpektrumAgirligi.A, DisSpektrumDonemi.Lgag);
        Close();
    }

    private void Iptal_OnClick(object? sender, RoutedEventArgs e) => Close();
}
