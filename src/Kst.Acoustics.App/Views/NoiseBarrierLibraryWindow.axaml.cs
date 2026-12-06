using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.ComponentModel;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.Views;

public partial class NoiseBarrierLibraryWindow : Window
{
    public static readonly DirectProperty<NoiseBarrierLibraryWindow, NoiseBarrierLibraryRow?> SelectedDraftMaterialProperty =
        AvaloniaProperty.RegisterDirect<NoiseBarrierLibraryWindow, NoiseBarrierLibraryRow?>(
            nameof(SelectedDraftMaterial), window => window.SelectedDraftMaterial, (window, value) => window.SelectedDraftMaterial = value);
    public static readonly DirectProperty<NoiseBarrierLibraryWindow, bool> IsSelectedUserMaterialProperty =
        AvaloniaProperty.RegisterDirect<NoiseBarrierLibraryWindow, bool>(
            nameof(IsSelectedUserMaterial), window => window.IsSelectedUserMaterial);
    public static readonly DirectProperty<NoiseBarrierLibraryWindow, string> EditorStatusProperty =
        AvaloniaProperty.RegisterDirect<NoiseBarrierLibraryWindow, string>(
            nameof(EditorStatus), window => window.EditorStatus);

    private readonly NoiseBarrierViewModel? _viewModel;
    private NoiseBarrierLibraryRow? _selectedDraftMaterial;
    private bool _isSelectedUserMaterial;
    private bool _saving;
    private string _editorStatus = "";

    public ObservableCollection<NoiseBarrierLibraryRow> DraftMaterials { get; } = [];

    public NoiseBarrierLibraryRow? SelectedDraftMaterial
    {
        get => _selectedDraftMaterial;
        set
        {
            SetAndRaise(SelectedDraftMaterialProperty, ref _selectedDraftMaterial, value);
            SetAndRaise(IsSelectedUserMaterialProperty, ref _isSelectedUserMaterial,
                value?.CanEdit == true);
        }
    }

    public bool IsSelectedUserMaterial => _isSelectedUserMaterial;

    public string EditorStatus
    {
        get => _editorStatus;
        private set => SetAndRaise(EditorStatusProperty, ref _editorStatus, value);
    }

    public NoiseBarrierLibraryWindow() : this(null) { }

    public NoiseBarrierLibraryWindow(NoiseBarrierViewModel? viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = this;
        if (viewModel is not null)
        {
            foreach (var material in viewModel.BeginMaterialLibraryEdit())
            {
                var builtIn = NoiseBarrierLibraryService.IsBuiltIn(material.Id);
                DraftMaterials.Add(new(material, builtIn ? "Yerleşik" : "Kullanıcı", !builtIn));
            }
            foreach (var material in viewModel.Project.EmbeddedMaterials)
                DraftMaterials.Add(new(material.Copy(), "Projeye gömülü", false));
            SelectedDraftMaterial = DraftMaterials.FirstOrDefault();
        }
    }

    private void Copy_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_saving || SelectedDraftMaterial is not { } selected)
            return;

        var copy = selected.Material.Copy();
        copy.Name = $"{selected.Name} (Kopya)";
        copy.Id = NoiseBarrierViewModel.CreateCatalogMaterialId(copy.Name,
            DraftMaterials.Select(row => row.Material).Concat(_viewModel?.Materials ?? []));
        copy.Source = $"Kullanıcı kopyası · {selected.Name}";
        var row = new NoiseBarrierLibraryRow(copy, "Kullanıcı", true);
        DraftMaterials.Add(row);
        SelectedDraftMaterial = row;
        EditorStatus = "Kopyayı düzenleyip kaydedin.";
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_saving)
            Close();
    }

    private async void Save_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_saving || _viewModel is null)
            return;

        _saving = true;
        EditorStatus = "Kütüphane kaydediliyor…";
        try
        {
            var users = DraftMaterials.Where(row => row.CanEdit).Select(row => row.Material).ToArray();
            await _viewModel.CommitMaterialLibraryEditAsync(users, SelectedDraftMaterial?.Material.Id);
            _viewModel.MaterialStatusText = "Kütüphane kaydedildi.";
            _saving = false;
            Close();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            EditorStatus = $"Kütüphane kaydedilemedi. {ex.Message}";
        }
        finally { _saving = false; }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_saving)
            e.Cancel = true;
        base.OnClosing(e);
    }
}

public sealed class NoiseBarrierLibraryRow(NoiseBarrierMaterial material, string provenance, bool canEdit) : ObservableObject
{
    public NoiseBarrierMaterial Material { get; } = material;
    public string Provenance { get; } = provenance;
    public bool CanEdit { get; } = canEdit;

    public string Name
    {
        get => Material.Name;
        set => SetProperty(Material.Name, value, Material, static (row, name) => row.Name = name);
    }

    public double? Tl63 { get => GetLoss(63); set => SetBand(Material.TransmissionLoss, 63, value); }
    public double? Tl125 { get => GetLoss(125); set => SetBand(Material.TransmissionLoss, 125, value); }
    public double? Tl250 { get => GetLoss(250); set => SetBand(Material.TransmissionLoss, 250, value); }
    public double? Tl500 { get => GetLoss(500); set => SetBand(Material.TransmissionLoss, 500, value); }
    public double? Tl1k { get => GetLoss(1000); set => SetBand(Material.TransmissionLoss, 1000, value); }
    public double? Tl2k { get => GetLoss(2000); set => SetBand(Material.TransmissionLoss, 2000, value); }
    public double? Tl4k { get => GetLoss(4000); set => SetBand(Material.TransmissionLoss, 4000, value); }
    public double? Tl8k { get => GetLoss(8000); set => SetBand(Material.TransmissionLoss, 8000, value); }

    public double? Alpha63 { get => GetAlpha(63); set => SetBand(Material.AbsorptionCoefficients, 63, value); }
    public double? Alpha125 { get => GetAlpha(125); set => SetBand(Material.AbsorptionCoefficients, 125, value); }
    public double? Alpha250 { get => GetAlpha(250); set => SetBand(Material.AbsorptionCoefficients, 250, value); }
    public double? Alpha500 { get => GetAlpha(500); set => SetBand(Material.AbsorptionCoefficients, 500, value); }
    public double? Alpha1k { get => GetAlpha(1000); set => SetBand(Material.AbsorptionCoefficients, 1000, value); }
    public double? Alpha2k { get => GetAlpha(2000); set => SetBand(Material.AbsorptionCoefficients, 2000, value); }
    public double? Alpha4k { get => GetAlpha(4000); set => SetBand(Material.AbsorptionCoefficients, 4000, value); }
    public double? Alpha8k { get => GetAlpha(8000); set => SetBand(Material.AbsorptionCoefficients, 8000, value); }

    private double? GetLoss(int band) => Material.TransmissionLoss.TryGetValue(band, out var value) ? value : null;
    private double? GetAlpha(int band) => Material.AbsorptionCoefficients.TryGetValue(band, out var value) ? value : null;

    private static void SetBand(Dictionary<double, double> bands, int band, double? value)
    {
        if (value.HasValue)
            bands[band] = value.Value;
        else
            bands.Remove(band);
    }
}
