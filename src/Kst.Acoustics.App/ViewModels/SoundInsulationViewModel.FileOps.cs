using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.SoundInsulation;
using Kst.Acoustics.App.Views;

namespace Kst.Acoustics.App.ViewModels;

public partial class SoundInsulationViewModel
{
    private static readonly FilePickerFileType ExcelType = new("Excel malzeme dosyası") { Patterns = ["*.xlsx"] };
    private static readonly FilePickerFileType CsvType = new("CSV malzeme dosyası") { Patterns = ["*.csv"] };
    private static readonly FilePickerFileType TextType = new("Metin raporu") { Patterns = ["*.txt"] };

    private IReadOnlyList<SoundInsulationMaterial> _allMaterials = [];
    private string? _catalogBeforeEdit;
    private Dictionary<string, string> _userMaterialsBeforeEdit = new(StringComparer.OrdinalIgnoreCase);
    private Window? _libraryOwner;

    [ObservableProperty] private IReadOnlyList<SoundInsulationMaterial> _filteredMaterials = [];
    [ObservableProperty] private string _materialSearch = "";
    [ObservableProperty] private bool _showOnlyFavorites;
    [ObservableProperty] private string _libraryStatus = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsCustomMaterialSelected))]
    private SoundInsulationMaterial? _selectedCatalogMaterial;

    public ObservableCollection<SoundInsulationMaterial> Catalog { get; } = [];
    public bool IsCustomMaterialSelected => SelectedCatalogMaterial is { IsBuiltIn: false };

    partial void OnMaterialSearchChanged(string value) => ApplyMaterialFilter();
    partial void OnShowOnlyFavoritesChanged(bool value) => ApplyMaterialFilter();

    private void ApplyMaterialFilter()
    {
        var term = MaterialSearch.Trim();
        FilteredMaterials = _allMaterials.Where(material => (!ShowOnlyFavorites || material.IsFavorite)
                && (term.Length == 0 || Matches(material.Name) || Matches(material.Category) || Matches(material.SubCategory)
                    || Matches(material.Source) || Matches(material.Reference) || Matches(material.Manufacturer)))
            .OrderBy(material => material.Category).ThenBy(material => material.Name).ToArray();
        foreach (var layer in Layers) layer.RefreshOptions(FilteredMaterials, _allMaterials);

        bool Matches(string? value) => value?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true;
    }

    public void BeginLibraryEdit(Window? owner = null)
    {
        _libraryOwner = owner;
        var latest = SoundInsulationLibraryService.ReadLibrary();
        _allMaterials = latest.Materials;
        ApplyMaterialFilter();
        Catalog.Clear();
        foreach (var material in _allMaterials) Catalog.Add(material.Copy());
        SelectedCatalogMaterial = Catalog.FirstOrDefault();
        _catalogBeforeEdit = JsonSerializer.Serialize(Catalog);
        _userMaterialsBeforeEdit = Catalog.Where(material => !material.IsBuiltIn)
            .ToDictionary(material => material.Id, SerializeWithoutFavorite, StringComparer.OrdinalIgnoreCase);
        LibraryStatus = latest.Warning ?? "";
    }

    public void EndLibraryEdit()
    {
        _catalogBeforeEdit = null;
        _userMaterialsBeforeEdit.Clear();
        _libraryOwner = null;
        SelectedCatalogMaterial = null;
        Catalog.Clear();
    }

    public bool CommitLibraryEdit()
    {
        try
        {
            if (_catalogBeforeEdit is null || _catalogBeforeEdit == JsonSerializer.Serialize(Catalog)) return true;
            foreach (var material in Catalog.Where(material => !material.IsBuiltIn))
            {
                if (_userMaterialsBeforeEdit.TryGetValue(material.Id, out var previous)
                    && previous == SerializeWithoutFavorite(material)) continue;
                if (SoundInsulationLibraryService.GetMaterialValidationError(material) is { } error)
                {
                    LibraryStatus = $"{material.Name} · {error}";
                    SelectedCatalogMaterial = material;
                    return false;
                }
            }
            var baseline = JsonSerializer.Deserialize<List<SoundInsulationMaterial>>(_catalogBeforeEdit)!;
            _allMaterials = SoundInsulationLibraryService.SaveCatalogChanges(baseline, Catalog);
            ApplyMaterialFilter();
            StatusMessage = "Malzeme kütüphanesi kaydedildi.";
            _catalogBeforeEdit = null;
            return true;
        }
        catch (Exception ex)
        {
            LibraryStatus = $"Kütüphane kaydedilemedi. {ex.Message}";
            return false;
        }
    }

    private static string SerializeWithoutFavorite(SoundInsulationMaterial material)
    {
        var copy = material.Copy();
        copy.IsFavorite = false;
        return JsonSerializer.Serialize(copy);
    }

    [RelayCommand]
    private void CopyLibraryMaterial()
    {
        if (SelectedCatalogMaterial is not { } source) return;
        var copy = source.Copy();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name += " (kopya)";
        copy.IsBuiltIn = false;
        Catalog.Add(copy);
        SelectedCatalogMaterial = copy;
        LibraryStatus = "Kullanıcı malzemesi eklendi. Değişiklikler pencere kapatılırken kaydedilir.";
    }

    [RelayCommand]
    private void ToggleFavorite(SoundInsulationMaterial? material)
    {
        if (material is null || !Catalog.Contains(material)) return;
        material.IsFavorite = !material.IsFavorite;
        LibraryStatus = material.IsFavorite ? "Favorilere eklendi." : "Favorilerden çıkarıldı.";

        // Catalog materials are data records. Replace the row to refresh simple UI bindings.
        int index = Catalog.IndexOf(material);
        var updated = material.Copy();
        Catalog[index] = updated;
        SelectedCatalogMaterial = updated;
    }

    [RelayCommand]
    private void RemoveLibraryMaterial()
    {
        if (SelectedCatalogMaterial is not { IsBuiltIn: false } material) return;
        Catalog.Remove(material);
        SelectedCatalogMaterial = Catalog.FirstOrDefault();
        LibraryStatus = "Kullanıcı malzemesi kütüphaneden çıkarıldı.";
    }

    [RelayCommand]
    private async Task ImportExcelAsync()
    {
        if (DialogOwner is null) return;
        try
        {
            var files = await DialogOwner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Excel veya CSV'den malzeme aktar",
                FileTypeFilter = [ExcelType, CsvType]
            });
            if (files.Count == 0) return;
            var path = RequireLocalPath(files[0]);
            var useExcel = string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase);
            var sheets = await Task.Run<IReadOnlyList<SoundInsulationMaterialImportResult>>(() => useExcel
                ? SoundInsulationLibraryService.InspectMaterialWorksheets(path)
                : [SoundInsulationStorageService.ImportMaterialsFromCsvDetailed(path)]);
            if (_disposed) return;
            if (!sheets.Any(sheet => sheet.Rows.Count > 0))
            {
                StatusMessage = "Aktarılabilir malzeme bulunamadı. " + string.Join(Environment.NewLine, sheets.SelectMany(s => s.Warnings));
                return;
            }
            var imported = await MaterialImportPreview.ChooseAsync(DialogOwner, Path.GetFileName(path), Name, sheets, _allMaterials);
            if (imported is null || _disposed) return;
            var warnings = imported.Warnings.ToList();
            var baseline = _allMaterials.ToList();
            var next = baseline.ToList();
            var ids = new HashSet<string>(next.Select(material => material.Id), StringComparer.OrdinalIgnoreCase);
            int accepted = 0;
            foreach (var row in imported.Rows)
            {
                if (!ids.Add(row.Material.Id))
                {
                    warnings.Add($"Satır {row.RowNumber} · {row.Material.Id} kimliği zaten kayıtlı.");
                    continue;
                }

                next.Add(row.Material);
                accepted++;
            }

            if (accepted > 0)
            {
                var merged = await Task.Run(() => SoundInsulationLibraryService.SaveCatalogChanges(baseline, next));
                if (_disposed) return;
                _allMaterials = merged;
                ApplyMaterialFilter();
            }
            StatusMessage = $"{accepted} malzeme aktarıldı."
                + (warnings.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, warnings) : "");
        }
        catch (Exception ex) { StatusMessage = $"Malzemeler aktarılamadı. {ex.Message}"; }
    }

    [RelayCommand]
    private Task ExportExcelAsync() => SaveMaterialTransferAsync(true, template: true);

    [RelayCommand]
    private Task ExportMaterialExcelAsync() => SaveMaterialTransferAsync(true, template: false);

    [RelayCommand]
    private Task ExportCsvAsync() => SaveMaterialTransferAsync(false, template: false);

    private async Task SaveMaterialTransferAsync(bool useExcel, bool template)
    {
        var owner = _libraryOwner ?? DialogOwner;
        if (owner is null) return;
        var source = _catalogBeforeEdit is null ? _allMaterials : Catalog;
        var materials = source.Select(material => material.Copy()).ToList();
        try
        {
            var type = useExcel ? ExcelType : CsvType;
            var extension = useExcel ? "xlsx" : "csv";
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = template ? "Excel şablonunu kaydet" : "Malzeme kütüphanesini dışa aktar",
                DefaultExtension = extension,
                FileTypeChoices = [type],
                SuggestedFileName = (template ? "Malzeme_Sablonu" : "Ses_Yalitimi_Malzemeleri") + "." + extension
            });
            if (file is null) return;
            var path = RequireLocalPath(file);
            await Task.Run(() =>
            {
                if (template) SoundInsulationLibraryService.GenerateExcelTemplate(path);
                else if (useExcel) SoundInsulationLibraryService.ExportToExcel(path, materials);
                else SoundInsulationStorageService.ExportMaterialsToCsv(materials, path);
            });
            SetTransferStatus($"Dosya kaydedildi · {path}");
        }
        catch (Exception ex) { SetTransferStatus($"Dosya kaydedilemedi. {ex.Message}"); }
    }

    private void SetTransferStatus(string message)
    {
        StatusMessage = message;
        if (_libraryOwner is not null) LibraryStatus = message;
    }

    [RelayCommand]
    private Task ExportTextReportAsync() => SaveCalculationExportAsync(false);

    [RelayCommand]
    private Task ExportBandTableAsync() => SaveCalculationExportAsync(true);

    private async Task SaveCalculationExportAsync(bool bandsOnly)
    {
        if (DialogOwner is not { } owner) return;
        try
        {
            var result = await CalculateCurrentAsync();
            if (_disposed || result is null || !ReferenceEquals(result, CalculationResult)) return;
            if (_savedResultsWork is { } work) await work;
            if (_disposed || !ReferenceEquals(result, CalculationResult)) return;

            var alternatives = ComparisonRows.Where(row => row.Result is not null).Select(row =>
                row.Result! with { Assembly = row.Assembly with { Name = row.Name } }).ToList();
            if (TmmOverlayResult is { } overlay)
                alternatives.Add(overlay with { Assembly = overlay.Assembly with { Name = $"{overlay.Assembly.Name} · TMM karşılaştırması" } });
            var (suggested, report) = bandsOnly
                ? ($"Bantlar_{SafeFileName(result.Assembly.Name)}.tsv",
                    SoundInsulationReportService.GenerateBandTable(result, CompositeResult, alternatives))
                : BuildReport(result, CompositeResult, alternatives);
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = bandsOnly ? "Yüksek hassasiyetli bant tablosunu kaydet" : "Ses yalıtımı raporunu kaydet",
                DefaultExtension = bandsOnly ? "tsv" : "txt",
                FileTypeChoices = bandsOnly ? [new FilePickerFileType("Sekmeyle ayrılmış bant tablosu") { Patterns = ["*.tsv"] }] : [TextType],
                SuggestedFileName = suggested
            });
            if (file is null) return;

            var path = RequireLocalPath(file);
            await GuvenliDosyaYazmaServisi.YazAsync(path, report);
            StatusMessage = $"Rapor kaydedildi · {path}";
        }
        catch (Exception ex) { StatusMessage = $"Rapor kaydedilemedi. {ex.Message}"; }
    }

    public static (string Name, string Text) BuildReport(SoundInsulationResult result, CompositeResult? composite,
        IReadOnlyList<SoundInsulationResult>? comparisons = null) =>
        ($"Rapor_{SafeFileName(result.Assembly.Name)}.txt", SoundInsulationReportService.GenerateTextReport(result, composite, comparisons));
}
