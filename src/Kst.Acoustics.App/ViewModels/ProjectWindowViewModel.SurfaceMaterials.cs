using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.ViewModels;

/// <summary>
/// Materyaller sekmesindeki yüzey listesi panelinin tek satırı. Bir yüzey için
/// halihazırda çözülmüş (override veya kategori varsayılanı) materyali ve override
/// işaretini gösterir; UI'da seçim kutusunu kontrol eder.
/// </summary>
public sealed class SurfaceMaterialRowViewModel : ViewModelBase
{
    public int    Id       { get; }
    public string Name     { get; }
    public string Category { get; }

    public AcousticMaterial AssignedMaterial
    {
        get => _assignedMaterial;
        private set => SetProperty(ref _assignedMaterial, value);
    }
    private AcousticMaterial _assignedMaterial;

    public bool IsOverride
    {
        get => _isOverride;
        private set
        {
            if (SetProperty(ref _isOverride, value))
            {
                OnPropertyChanged(nameof(MaterialDisplay));
                OnPropertyChanged(nameof(OverrideBadge));
            }
        }
    }
    private bool _isOverride;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
    private bool _isSelected;

    public bool HasValidAssignment { get; private set; }
    public string? MissingMaterialId { get; private set; }
    public string MaterialDisplay => MissingMaterialId is null ? AssignedMaterial.DisplayName :
        $"{AssignedMaterial.DisplayName} (eksik atama: {MissingMaterialId})";
    public string OverrideBadge => MissingMaterialId is not null ? "⚠" : IsOverride ? "★" : "";

    public SurfaceMaterialRowViewModel(int id, string name, string category, EffectiveSurfaceMaterial effective)
    {
        Id = id;
        Name = name;
        Category = category;
        _assignedMaterial = effective.Material;
        _isOverride = effective.IsOverride;
        HasValidAssignment = effective.IsAssigned && effective.MissingMaterialId is null;
        MissingMaterialId = effective.MissingMaterialId;
    }

    internal void Update(EffectiveSurfaceMaterial effective)
    {
        AssignedMaterial = effective.Material;
        IsOverride = effective.IsOverride;
        HasValidAssignment = effective.IsAssigned && effective.MissingMaterialId is null;
        MissingMaterialId = effective.MissingMaterialId;
        OnPropertyChanged(nameof(MaterialDisplay));
        OnPropertyChanged(nameof(OverrideBadge));
    }
}

public sealed partial class ProjectWindowViewModel
{
    public const string SurfaceMaterialFilterAll = "(Tümü)";

    // Anahtar: surface.Id.ToString() — kalıcı saklama formatıyla aynı (AcousticsProject.SurfaceMaterials)
    private readonly Dictionary<string, string> _surfaceMaterialOverrides = new();

    private readonly List<SurfaceMaterialRowViewModel> _allSurfaceMaterialRows = new();
    private ILookup<string, SurfaceMaterialRowViewModel> _surfaceRowsByCategory = Array.Empty<SurfaceMaterialRowViewModel>().ToLookup(r => r.Category, StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<SurfaceMaterialRowViewModel> SurfaceMaterialRows { get; } = new();
    public ObservableCollection<string>                       SurfaceMaterialCategoryFilters { get; } = new();
    public ObservableCollection<AcousticMaterial>             SurfaceMaterialChoices { get; } = new();

    public string? SelectedSurfaceMaterialCategoryFilter
    {
        get => _selectedSurfaceMaterialCategoryFilter;
        set
        {
            if (SetProperty(ref _selectedSurfaceMaterialCategoryFilter, value))
                RefreshSurfaceMaterialFilter();
        }
    }
    private string? _selectedSurfaceMaterialCategoryFilter;

    public string SurfaceMaterialSearchText
    {
        get => _surfaceMaterialSearchText;
        set
        {
            if (SetProperty(ref _surfaceMaterialSearchText, value))
                RefreshSurfaceMaterialFilter();
        }
    }
    private string _surfaceMaterialSearchText = "";

    public AcousticMaterial? SelectedSurfaceMaterialChoice
    {
        get => _selectedSurfaceMaterialChoice;
        set => SetProperty(ref _selectedSurfaceMaterialChoice, value);
    }
    private AcousticMaterial? _selectedSurfaceMaterialChoice;

    public string SurfaceMaterialOverrideSummary
    {
        get => _surfaceMaterialOverrideSummary;
        private set => SetProperty(ref _surfaceMaterialOverrideSummary, value);
    }
    private string _surfaceMaterialOverrideSummary = "";

    private void InitSurfaceMaterials()
    {
        // Mevcut overrides'ı projeden al
        _surfaceMaterialOverrides.Clear();
        foreach (var kvp in _project.SurfaceMaterials)
        {
            if (!string.IsNullOrWhiteSpace(kvp.Value))
                _surfaceMaterialOverrides[kvp.Key] = kvp.Value;
        }



        // Materyal seçenekleri (favoriler)
        RefreshSurfaceMaterialChoices();

        // Satırları oluştur
        RebuildSurfaceMaterialRows();
    }

    private void RefreshSurfaceMaterialChoices()
    {
        SurfaceMaterialChoices.Clear();
        foreach (var m in MaterialDatabase.Instance.Favorites)
            SurfaceMaterialChoices.Add(m);
        if (!SurfaceMaterialChoices.Contains(MaterialLibrary.Default))
            SurfaceMaterialChoices.Insert(0, MaterialLibrary.Default);
        SelectedSurfaceMaterialChoice = SurfaceMaterialChoices.FirstOrDefault();
    }

    private void RebuildSurfaceMaterialRows()
    {
        var categoryMaterials = BuildCategoryMaterialMap();
        var selected = _allSurfaceMaterialRows.Where(row => row.IsSelected).Select(row => row.Id).ToHashSet();
        var validIds = _workingSurfaces.Select(s => s.Id.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        foreach (var key in _surfaceMaterialOverrides.Keys.Where(id => !validIds.Contains(id)).ToArray())
            _surfaceMaterialOverrides.Remove(key);

        _allSurfaceMaterialRows.Clear();
        foreach (var s in _workingSurfaces.OrderBy(s => s.Category).ThenBy(s => s.Id))
        {
            var row = new SurfaceMaterialRowViewModel(s.Id, s.Name, s.Category, MaterialResolver.Resolve(s, _surfaceMaterialOverrides, categoryMaterials));
            row.IsSelected = selected.Contains(s.Id);
            _allSurfaceMaterialRows.Add(row);
        }
        _surfaceRowsByCategory = _allSurfaceMaterialRows.ToLookup(r => r.Category, StringComparer.OrdinalIgnoreCase);
        var filter = SelectedSurfaceMaterialCategoryFilter;
        SurfaceMaterialCategoryFilters.Clear();
        SurfaceMaterialCategoryFilters.Add(SurfaceMaterialFilterAll);
        foreach (var group in _surfaceRowsByCategory)
            SurfaceMaterialCategoryFilters.Add(group.Key);
        _selectedSurfaceMaterialCategoryFilter = filter is not null && _surfaceRowsByCategory.Contains(filter) ? filter : SurfaceMaterialFilterAll;
        OnPropertyChanged(nameof(SelectedSurfaceMaterialCategoryFilter));
        RefreshSurfaceMaterialFilter();
        RefreshSurfaceMaterialOverrideSummary();
        RefreshCategoryOverrideBadges();
        RefreshMaterialStatus();
    }

    private void RefreshSurfaceMaterialFilter()
    {
        var category = SelectedSurfaceMaterialCategoryFilter;
        var search = SurfaceMaterialSearchText?.Trim() ?? "";
        bool categoryAll = string.IsNullOrEmpty(category) || category == SurfaceMaterialFilterAll;

        SurfaceMaterialRows.Clear();
        foreach (var row in _allSurfaceMaterialRows)
        {
            if (!categoryAll && !row.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrEmpty(search))
            {
                bool match = row.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || row.Category.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || row.Id.ToString(CultureInfo.InvariantCulture).Contains(search);
                if (!match) continue;
            }

            SurfaceMaterialRows.Add(row);
        }
    }

    private void RefreshSurfaceMaterialOverrideSummary()
    {
        OnPropertyChanged(nameof(SelectedMaterialDetail));
        var n = _surfaceMaterialOverrides.Count;
        SurfaceMaterialOverrideSummary = n == 0
            ? "Tüm yüzeyler kategori varsayılanını kullanıyor."
            : $"{n} yüzey kendi malzemesini kullanıyor.";
    }

    /// <summary>Seçili tüm satırlar için override materyali atar.</summary>
    public void AssignMaterialToSelectedSurfaces() =>
        AssignMaterial(SurfaceMaterialRows.Where(r => r.IsSelected).ToArray());

    public void AssignMaterialToViewportSelection()
    {
        var ids = SelectedSurfaceIds.ToHashSet();
        if (ids.Count == 0 && HighlightedSurfaceId is int highlighted) ids.Add(highlighted);
        AssignMaterial(_allSurfaceMaterialRows.Where(row => ids.Contains(row.Id)).ToArray());
    }

    private void AssignMaterial(IReadOnlyList<SurfaceMaterialRowViewModel> selected)
    {
        if (SelectedSurfaceMaterialChoice is not { } mat)
        {
            StatusMessage = "Önce atanacak malzemeyi seçin.";
            return;
        }
        if (selected.Count == 0)
        {
            StatusMessage = "Önce bir veya daha fazla yüzey seçin.";
            return;
        }

        foreach (var row in selected)
        {
            _surfaceMaterialOverrides[row.Id.ToString(CultureInfo.InvariantCulture)] = mat.Id;
            row.Update(new EffectiveSurfaceMaterial(mat, true, true, null));
        }

        MarkDirty();
        InvalidateSimulationResult("Yüzey materyali değiştirildi.");
        RefreshMaterialStatus();
        RefreshSurfaceMaterialOverrideSummary();
        RefreshCategoryOverrideBadges();
        StatusMessage = $"{selected.Count} yüzeye {mat.DisplayName} atandı.";
    }

    /// <summary>Seçili satırların override'ını kaldırır; kategori varsayılanına döner.</summary>
    public void ResetSelectedSurfacesToDefault()
    {
        var selected = SurfaceMaterialRows.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0)
        {
            StatusMessage = "Önce listede yüzey(ler) seçin.";
            return;
        }

        var categoryMaterials = BuildCategoryMaterialMap();
        foreach (var row in selected)
        {
            _surfaceMaterialOverrides.Remove(row.Id.ToString(CultureInfo.InvariantCulture));
            row.Update(ResolveSurfaceMaterial(row.Id, categoryMaterials.GetValueOrDefault(row.Category)));
        }

        MarkDirty();
        InvalidateSimulationResult("Yüzey materyal override'ı kaldırıldı.");
        RefreshMaterialStatus();
        RefreshSurfaceMaterialOverrideSummary();
        RefreshCategoryOverrideBadges();
        StatusMessage = $"{selected.Count} yüzey kategori varsayılanına döndürüldü.";
    }

    private EffectiveSurfaceMaterial ResolveSurfaceMaterial(int surfaceId, string? categoryMaterialId) =>
        MaterialResolver.Resolve(_surfaceMaterialOverrides.GetValueOrDefault(surfaceId.ToString(CultureInfo.InvariantCulture)), categoryMaterialId);

    /// <summary>Kategori satırı materyali değiştiğinde veya yüzey override'ı değiştiğinde
    /// kategori satırının override sayacını güncelle.</summary>
    private void RefreshCategoryOverrideBadges()
    {
        // Her kategori için: bu kategoride kaç yüzey override'a sahip
        var overrideCountsByCategory = _workingSurfaces
            .Where(s => _surfaceMaterialOverrides.ContainsKey(s.Id.ToString(CultureInfo.InvariantCulture)))
            .GroupBy(s => s.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        foreach (var row in CategoryMaterialRows)
        {
            overrideCountsByCategory.TryGetValue(row.Category, out var count);
            row.OverrideCount = count;
        }
    }

    /// <summary>Kategori atama UI'ında bir materyal değişirse, override'ı olmayan satırların
    /// gösterimini güncelle.</summary>
    internal void OnCategoryMaterialChanged(string category)
    {
        MarkDirty();
        InvalidateSimulationResult($"'{category}' kategori materyali değiştirildi.");
        var categoryId = CategoryMaterialRows.FirstOrDefault(r => r.Category.Equals(category, StringComparison.OrdinalIgnoreCase))?.PersistedMaterialId;
        foreach (var row in _surfaceRowsByCategory[category])
        {
            if (row.IsOverride) continue;
            row.Update(ResolveSurfaceMaterial(row.Id, categoryId));
        }
        RefreshMaterialStatus();
        OnPropertyChanged(nameof(SelectedMaterialDetail));
    }

    /// <summary>
    /// DataGrid'in mevcut seçimi değiştiğinde çağrılır: tüm satırların IsSelected'ı
    /// senkron edilir, 3D viewport'taki HighlightedSurfaceId + SelectedSurfaceIds güncellenir.
    /// </summary>
    public void UpdateSurfaceMaterialSelection(IReadOnlyList<SurfaceMaterialRowViewModel> selectedRows)
    {
        var selectedSet = selectedRows.Select(r => r.Id).ToHashSet();
        foreach (var row in _allSurfaceMaterialRows)
            row.IsSelected = selectedSet.Contains(row.Id);

        SelectedSurfaceIds   = selectedSet.ToArray();
        HighlightedSurfaceId = selectedRows.Count > 0 ? selectedRows[^1].Id : null;
    }

    internal IReadOnlyDictionary<string, string> BuildSurfaceMaterialMap()
    {
        // Sadece geçerli yüzey ID'leri için tut
        var validIds = _workingSurfaces.Select(s => s.Id.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        return _surfaceMaterialOverrides
            .Where(kvp => validIds.Contains(kvp.Key))
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);
    }
}
