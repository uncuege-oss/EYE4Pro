using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.ViewModels;

public partial class SoundInsulationViewModel : ViewModelBase, IDisposable
{
    private string _designId = Guid.NewGuid().ToString();
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string? _templateName;
    private string? _templateDescription;
    private double _studSpacingMeters;
    private bool _restoring;
    private bool _disposed;

    [ObservableProperty] private string _name = "Yeni Duvar Sistemi";
    [ObservableProperty] private double _studSpacingMm;
    [ObservableProperty] private string _connectionType = "None";
    [ObservableProperty] private CalculationMethod _selectedMethod = CalculationMethod.Empirical;
    [ObservableProperty] private bool _showTmmOverlay;
    [ObservableProperty] private SoundInsulationLayerViewModel? _selectedLayer;
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private string _calculationStatus = "";
    [ObservableProperty] private WallAssembly? _currentAssembly;
    [ObservableProperty] private SoundInsulationResult? _calculationResult;
    [ObservableProperty] private SoundInsulationResult? _tmmOverlayResult;
    [ObservableProperty] private CompositeResult? _compositeResult;
    [ObservableProperty] private IReadOnlyList<SoundInsulationResult> _comparisonCurves = [];
    [ObservableProperty] private string _comparisonDifferenceText = "";

    public Window? DialogOwner { get; set; }
    internal Func<bool>? CommitNumberFields { get; set; }
    internal Action? DiscardNumberDrafts { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RatingText))] private bool _hasInvalidInput;
    internal Func<bool>? HasPendingNumberFields { get; set; }
    internal bool CommitInputs() => CommitNumberFields?.Invoke() ?? true;
    internal bool HasPendingInputs => HasPendingNumberFields?.Invoke() == true;
    public ObservableCollection<SoundInsulationLayerViewModel> Layers { get; } = [];
    public ObservableCollection<SoundInsulationInfoRow> WarningRows { get; } = [];
    public ObservableCollection<SoundInsulationInfoRow> CriticalFrequencyRows { get; } = [];
    public ObservableCollection<SoundInsulationComparisonRow> ComparisonRows { get; } = [];
    public ObservableCollection<CompositeElementViewModel> CompositeElements { get; } = [];

    public IReadOnlyList<string> ConnectionTypeOptions { get; } =
        ["None", "Direct", "ResilientChannel", "Clips"];

    public string RatingText => HasInvalidInput ? "Geçersiz giriş · İşaretli alanı düzeltin" : CalculationResult switch
    {
        null => CalculationStatus,
        { GlazingReference: { } glass } => glass.C.HasValue && glass.Ctr.HasValue
            ? $"{glass.Rw} ({glass.C}; {glass.Ctr}) dB" : $"{glass.Rw} dB",
        { IsPreview: true, TransmissionLossValues.Count: > 0 } => "Rw için Tam hesap",
        { } full => FormatRating(full.RwRating)
    };
    public string StcText => CalculationResult?.RwRating?.Stc?.ToString() ?? "—";
    public string OitcText => CalculationResult?.RwRating?.Oitc?.ToString() ?? "—";
    public string ReliabilityText => CalculationResult is { } result ? $"{result.ReliabilityScore:F0}/100" : "—";
    public IReadOnlyList<int> LimitingFrequencies => CalculationResult?.RwRating?.LimitingFrequencies ?? [];
    public bool HasLimitingFrequencies => LimitingFrequencies.Count > 0;
    public string CompositeRatingText => FormatRating(CompositeResult?.RwRating);
    public bool HasCompositeResult => CompositeResult is not null;
    public string CompositeWarning => string.Join(" ", CompositeResult?.Warnings ?? []);
    public double CompositeTotalArea => CompositeResult?.TotalArea ?? 0;
    public string ResonanceText => string.Join(", ",
        (CalculationResult?.ResonanceFrequencies ?? []).Select(frequency => $"{frequency:F1} Hz"));
    public bool HasResonance => CalculationResult?.ResonanceFrequencies.Count > 0;

    public SoundInsulationViewModel()
    {
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _previewTimer.Tick += OnPreviewTick;

        var catalog = SoundInsulationLibraryService.ReadLibrary();
        _allMaterials = catalog.Materials;
        StatusMessage = catalog.Warning ?? "";
        ApplyMaterialFilter();

        _restoring = true;
        SelectedLayer = AddLayerCore(_allMaterials.FirstOrDefault(m => m.Id == "GYP_STD") ?? _allMaterials[0], .0125);
        _restoring = false;
        InitializeDocument();
        InvalidateCalculation();
    }

    partial void OnNameChanged(string value) => DesignEdited();
    partial void OnDescriptionChanged(string value) => DesignEdited();
    partial void OnCalculationStatusChanged(string value) => OnPropertyChanged(nameof(RatingText));
    partial void OnSelectedLayerChanged(SoundInsulationLayerViewModel? oldValue, SoundInsulationLayerViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }
    partial void OnStudSpacingMmChanged(double value)
    {
        _studSpacingMeters = value / 1000;
        DesignEdited();
    }
    partial void OnConnectionTypeChanged(string value) => DesignEdited();
    partial void OnSelectedMethodChanged(CalculationMethod value) => DesignEdited();
    partial void OnShowTmmOverlayChanged(bool value) => DesignEdited();

    partial void OnCalculationResultChanged(SoundInsulationResult? value)
    {
        NotifyResultDetails();
        OnPropertyChanged(nameof(RatingText));
        OnPropertyChanged(nameof(StcText));
        OnPropertyChanged(nameof(OitcText));
        OnPropertyChanged(nameof(ReliabilityText));
        OnPropertyChanged(nameof(LimitingFrequencies));
        OnPropertyChanged(nameof(HasLimitingFrequencies));
        OnPropertyChanged(nameof(ResonanceText));
        OnPropertyChanged(nameof(HasResonance));
        WarningRows.Clear();
        CriticalFrequencyRows.Clear();
        if (value is null) return;

        foreach (var warning in value.Warnings)
            WarningRows.Add(new SoundInsulationInfoRow("Uyarı", warning));
        if (value.RwRating?.MissingFrequencies is { Count: > 0 } missing)
            WarningRows.Add(new SoundInsulationInfoRow("Eksik bant", $"{string.Join(", ", missing)} Hz"));
        foreach (var (label, frequency) in (value.CriticalFrequencies ?? []).OrderBy(pair => pair.Value))
            CriticalFrequencyRows.Add(new SoundInsulationInfoRow(label, $"{frequency:F0} Hz"));
    }

    partial void OnCompositeResultChanged(CompositeResult? value)
    {
        NotifyFacade();
        OnPropertyChanged(nameof(HasCompositeResult));
        OnPropertyChanged(nameof(CompositeRatingText));
        OnPropertyChanged(nameof(CompositeWarning));
        OnPropertyChanged(nameof(CompositeTotalArea));
    }

    internal static string FormatRating(RwRatingResult? rating) => rating is { IsValid: true }
        ? $"{rating.Rw} ({rating.C}; {rating.Ctr}) dB"
        : "Hesaplanamadı";

    internal static string MethodText(CalculationMethod method) => method switch
    {
        CalculationMethod.Empirical => "Ampirik",
        CalculationMethod.Hybrid => "Hibrit",
        _ => "TMM"
    };

    private void DesignEdited()
    {
        if (_restoring || _disposed) return;
        for (int i = 0; i < Layers.Count; i++) Layers[i].LayerNumber = i + 1;
        TrackDocumentEdit();
        InvalidateCalculation();
    }

    [RelayCommand]
    private void AddLayer()
    {
        var material = FilteredMaterials.FirstOrDefault(m => SoundInsulationLayerViewModel.KindOf(m) == SoundInsulationLayerViewModel.Solid)
            ?? _allMaterials.First(m => SoundInsulationLayerViewModel.KindOf(m) == SoundInsulationLayerViewModel.Solid);
        SelectedLayer = AddLayerCore(material, .0125);
        DesignEdited();
    }

    private SoundInsulationLayerViewModel AddLayerCore(SoundInsulationMaterial material, double thickness,
        SoundInsulationLayer? savedLayer = null, int? index = null)
    {
        var layer = new SoundInsulationLayerViewModel(material, thickness, savedLayer);
        layer.PropertyChanged += OnLayerChanged;
        layer.RefreshOptions(FilteredMaterials, _allMaterials);
        Layers.Insert(index ?? Layers.Count, layer);
        layer.LayerNumber = Layers.IndexOf(layer) + 1;
        return layer;
    }

    private void OnLayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SoundInsulationLayerViewModel.InputVersion))
            DesignEdited();
    }

    [RelayCommand]
    private void RemoveLayer(SoundInsulationLayerViewModel? layer)
    {
        layer ??= SelectedLayer;
        if (layer is null || !Layers.Remove(layer)) return;
        layer.PropertyChanged -= OnLayerChanged;
        if (ReferenceEquals(SelectedLayer, layer)) SelectedLayer = null;
        DesignEdited();
    }

    [RelayCommand]
    private void SelectLayer(SoundInsulationLayerViewModel? layer) => SelectedLayer = layer;

    [RelayCommand]
    private void MoveLayerUp(SoundInsulationLayerViewModel? layer)
    {
        layer ??= SelectedLayer;
        if (layer is not null) MoveLayerTo(layer, Layers.IndexOf(layer) - 1);
    }

    [RelayCommand]
    private void MoveLayerDown(SoundInsulationLayerViewModel? layer)
    {
        layer ??= SelectedLayer;
        if (layer is not null) MoveLayerTo(layer, Layers.IndexOf(layer) + 1);
    }

    public void MoveLayerTo(SoundInsulationLayerViewModel layer, int index)
    {
        var from = Layers.IndexOf(layer);
        if (from >= 0 && from != index && index >= 0 && index < Layers.Count)
        {
            Layers.Move(from, index);
            SelectedLayer = layer;
            DesignEdited();
        }
    }

    [RelayCommand]
    private void DuplicateLayer(SoundInsulationLayerViewModel? layer)
    {
        layer ??= SelectedLayer;
        if (layer is null) return;
        var index = Layers.IndexOf(layer);
        if (index < 0) return;
        var copy = layer.ToModel();
        SelectedLayer = AddLayerCore(copy.Material, copy.Thickness, copy, index + 1);
        DesignEdited();
    }

    public WallAssembly CaptureAssembly() => new(_designId, Name, Layers.Select(l => l.ToModel()).ToArray(),
        Description, _studSpacingMeters, ConnectionType, SelectedMethod)
        { TemplateName = TemplateName, TemplateDescription = _templateDescription };

    private void ReplaceLayers(WallAssembly assembly)
    {
        foreach (var layer in Layers) layer.PropertyChanged -= OnLayerChanged;
        Layers.Clear();
        _designId = assembly.Id;
        TemplateName = assembly.TemplateName;
        _templateDescription = assembly.TemplateDescription;
        Description = assembly.Description;
        Name = assembly.Name;
        StudSpacingMm = assembly.StudSpacing * 1000;
        _studSpacingMeters = assembly.StudSpacing;
        ConnectionType = assembly.ConnectionType;
        SelectedMethod = assembly.Method;
        foreach (var layer in assembly.Layers)
            AddLayerCore(layer.Material, layer.Thickness, layer);
        SelectedLayer = Layers.FirstOrDefault();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewTimer.Stop();
        _calculationCancellation?.Cancel();
        _savedResultsCancellation?.Cancel();
        _glassComparisonCancellation?.Cancel();
        foreach (var layer in Layers) layer.PropertyChanged -= OnLayerChanged;
        foreach (var row in ComparisonRows) row.PropertyChanged -= OnComparisonChanged;
        foreach (var row in CompositeElements) row.PropertyChanged -= OnCompositeChanged;
    }
}

public partial class SoundInsulationLayerViewModel : ObservableObject
{
    public const string Solid = "Masif levha";
    public const string Air = "Hava boşluğu";
    public const string Porous = "Gözenekli dolgu";

    private string _kind;
    private SoundInsulationMaterial _material;
    private SoundInsulationMaterial _catalogSelection;
    private bool _updatingOptions;
    private IReadOnlyList<SoundInsulationMaterial> _flatCatalog = [];
    private IReadOnlyList<SoundInsulationMaterial> _filteredCatalog = [];
    [ObservableProperty] private double _thicknessMm;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _layerNumber;
    public ObservableCollection<SoundInsulationMaterial> MaterialOptions { get; } = [];
    public IReadOnlyList<SoundInsulationMaterialChoice> MaterialChoices { get; private set; } = [];
    public IReadOnlyList<SoundInsulationMaterialDifference> MaterialDifferences { get; private set; } = [];
    public bool HasMaterialDifferences => MaterialDifferences.Count > 0;
    public SoundInsulationMaterialChoice? SelectedChoice
    {
        get => MaterialChoices.FirstOrDefault(item => ReferenceEquals(item.Material, _catalogSelection));
        set { if (value is not null) SelectedMaterial = value.Material; }
    }
    private double _originalThickness;

    public IReadOnlyList<string> LayerKindOptions { get; } = [Solid, Air, Porous];
    public int InputVersion { get; private set; }
    public SoundInsulationMaterial Material => _material;

    public SoundInsulationMaterial? SelectedMaterial
    {
        get => _catalogSelection;
        set
        {
            if (_updatingOptions || value is null || ReferenceEquals(_catalogSelection, value) || KindOf(value) != _kind) return;
            SetMaterial(value);
            InputChanged();
        }
    }

    public string LayerKind
    {
        get => _kind;
        set
        {
            if (!LayerKindOptions.Contains(value) || _kind == value) return;
            var material = _flatCatalog.FirstOrDefault(item => KindOf(item) == value);
            if (material is null) return;

            _kind = value;
            SetMaterial(material);
            OnPropertyChanged(nameof(LayerKind));
            InputChanged();
        }
    }

    public SoundInsulationLayerViewModel(SoundInsulationMaterial material, double thicknessMeters,
        SoundInsulationLayer? savedLayer = null)
    {
        _material = material.Copy();
        _catalogSelection = material;
        _originalThickness = thicknessMeters;
        _thicknessMm = thicknessMeters * 1000;
        _kind = savedLayer is null ? KindOf(material)
            : savedLayer.HasPorousFill ? Porous : savedLayer.IsAirGap ? Air : Solid;
    }

    internal static string KindOf(SoundInsulationMaterial material) => material.Category switch
    {
        "Boşluk" => Air,
        "Dolgu" => Porous,
        _ => Solid
    };

    partial void OnThicknessMmChanged(double value)
    {
        _originalThickness = value / 1000;
        InputChanged();
    }

    private void InputChanged()
    {
        InputVersion++;
        OnPropertyChanged(nameof(InputVersion));
    }

    private void SetMaterial(SoundInsulationMaterial value)
    {
        _catalogSelection = value;
        _material = value.Copy();
        UpdateOptions();
        OnPropertyChanged(nameof(Material));
        OnPropertyChanged(nameof(SelectedMaterial));
    }

    internal void RefreshOptions(IReadOnlyList<SoundInsulationMaterial> filtered,
        IReadOnlyList<SoundInsulationMaterial> catalog)
    {
        _filteredCatalog = filtered;
        _flatCatalog = catalog;
        UpdateOptions();
        OnPropertyChanged(nameof(SelectedMaterial));
    }

    private void UpdateOptions()
    {
        var current = _flatCatalog.FirstOrDefault(material => string.Equals(material.Id, _catalogSelection.Id,
            StringComparison.OrdinalIgnoreCase) && !ReferenceEquals(material, _catalogSelection));
        MaterialDifferences = current is null ? [] : SoundInsulationMaterialDifference.Compare(_catalogSelection, current);
        var options = _filteredCatalog.Where(item => KindOf(item) == _kind
            && !ReferenceEquals(item, _catalogSelection) && (!ReferenceEquals(item, current) || HasMaterialDifferences)).ToArray();
        _updatingOptions = true;
        try
        {
            if (!MaterialOptions.Contains(_catalogSelection)) MaterialOptions.Insert(0, _catalogSelection);
            foreach (var option in options)
                if (!MaterialOptions.Contains(option)) MaterialOptions.Add(option);
            for (int i = MaterialOptions.Count - 1; i >= 0; i--)
                if (!ReferenceEquals(MaterialOptions[i], _catalogSelection) && !options.Contains(MaterialOptions[i]))
                    MaterialOptions.RemoveAt(i);
            MaterialChoices = MaterialOptions.Select(item => new SoundInsulationMaterialChoice(item,
                !HasMaterialDifferences ? item.Name : ReferenceEquals(item, _catalogSelection)
                ? $"{item.Name} · Projede kayıtlı" : ReferenceEquals(item, current)
                ? $"{item.Name} · Güncel kütüphane" : item.Name)).ToArray();
            OnPropertyChanged(nameof(MaterialChoices));
            OnPropertyChanged(nameof(SelectedChoice));
            OnPropertyChanged(nameof(MaterialDifferences));
            OnPropertyChanged(nameof(HasMaterialDifferences));
        }
        finally { _updatingOptions = false; }
    }

    public SoundInsulationLayer ToModel() =>
        new(_material.Copy(), _originalThickness, _kind != Solid, _kind == Porous);
}

public sealed record SoundInsulationMaterialChoice(SoundInsulationMaterial Material, string Label);
public sealed record SoundInsulationMaterialDifference(string Field, string Project, string Catalog)
{
    public static IReadOnlyList<SoundInsulationMaterialDifference> Compare(SoundInsulationMaterial stored, SoundInsulationMaterial live)
    {
        var differences = new List<SoundInsulationMaterialDifference>();
        void CompareValue<T>(string name, T a, T b) where T : notnull
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
                differences.Add(new(name, Convert.ToString(a, System.Globalization.CultureInfo.CurrentCulture) ?? "",
                    Convert.ToString(b, System.Globalization.CultureInfo.CurrentCulture) ?? ""));
        }
        CompareValue("Ad", stored.Name, live.Name);
        CompareValue("Kategori", stored.Category, live.Category);
        CompareValue("Yoğunluk (kg/m³)", stored.Density, live.Density);
        CompareValue("Elastisite (Pa)", stored.YoungModulus, live.YoungModulus);
        CompareValue("Poisson oranı", stored.PoissonRatio, live.PoissonRatio);
        CompareValue("Kayıp katsayısı", stored.LossFactor, live.LossFactor);
        CompareValue("Akış özdirenci (Pa·s/m²)", stored.FlowResistivity, live.FlowResistivity);
        CompareValue("Gözeneklilik", stored.Porosity, live.Porosity);
        CompareValue("Tortuozite", stored.Tortuosity, live.Tortuosity);
        CompareValue("Viskoz uzunluk (µm)", stored.ViscousLengthUm, live.ViscousLengthUm);
        CompareValue("Termal uzunluk (µm)", stored.ThermalLengthUm, live.ThermalLengthUm);
        CompareValue("Dinamik rijitlik (MN/m³)", stored.DynamicStiffness, live.DynamicStiffness);
        CompareValue("Üretici", stored.Manufacturer, live.Manufacturer);
        CompareValue("Alt kategori", stored.SubCategory, live.SubCategory);
        CompareValue("Kaynak", stored.Source, live.Source);
        CompareValue("Veri yeterliliği", stored.Reliability, live.Reliability);
        CompareValue("Referans", stored.Reference, live.Reference);
        CompareValue("Not", stored.Note, live.Note);
        return differences;
    }
}
public sealed record SoundInsulationInfoRow(string Label, string Value);

public partial class SoundInsulationComparisonRow : ObservableObject
{
    public WallAssembly Assembly { get; }
    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _isVisibleOnChart;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RatingText))]
    private SoundInsulationResult? _result;

    public string MethodText => SoundInsulationViewModel.MethodText(Assembly.Method);
    public string RatingText => Result is null ? "Hesaplanıyor…" : SoundInsulationViewModel.FormatRating(Result.RwRating);
    public string ThicknessText => $"{Assembly.TotalThickness * 1000:F1} mm";
    public string MassText => $"{Assembly.TotalSurfaceMass:F1} kg/m²";
    public int Rw => Result?.RwRating?.Rw ?? 0;
    public double Thickness => Assembly.TotalThickness;

    public SoundInsulationComparisonRow(WallAssembly assembly, string name, bool visible, SoundInsulationResult? result = null)
    {
        Assembly = assembly.Snapshot();
        _name = name;
        _isVisibleOnChart = visible;
        _result = result;
    }
}

public partial class CompositeElementViewModel : ObservableObject
{
    public const string Wall = "Duvar";
    public const string Door = "Kapı";
    public const string Window = "Pencere";

    public WallAssembly Assembly { get; }
    public string Name => Assembly.Name;
    public IReadOnlyList<string> RoleOptions { get; } = [Wall, Door, Window];
    public IReadOnlyDictionary<int, double>? MeasuredSpectrum { get; }
    public IReadOnlyDictionary<int, double>? Spectrum => MeasuredSpectrum ?? Result?.TransmissionLossValues;
    public bool IsMeasured => MeasuredSpectrum is not null;

    [ObservableProperty] private double _areaM2;
    [ObservableProperty] private string _role;
    [ObservableProperty] private SoundInsulationResult? _result;
    [ObservableProperty] private string _shareSummary = "";
    [ObservableProperty] private bool _isAreaEditable = true;

    public CompositeElementViewModel(WallAssembly assembly, double areaM2, string role,
        IReadOnlyDictionary<int, double>? measuredSpectrum = null, SoundInsulationResult? result = null)
    {
        Assembly = assembly.Snapshot();
        MeasuredSpectrum = measuredSpectrum is null ? null : new Dictionary<int, double>(measuredSpectrum);
        _areaM2 = areaM2;
        _role = role;
        _result = result;
    }
}
