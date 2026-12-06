using CommunityToolkit.Mvvm.ComponentModel;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.ViewModels;

public partial class LayerViewModel : ViewModelBase
{
    private readonly AcousticLayer _model;
    private static readonly IReadOnlyList<string> PatternNames = ["Düz", "Şaşırtmalı"];

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private bool _isIncludedInCalculation = true;

    public AcousticLayer Model => _model;
    public DxfAnalysisResult? Analysis { get; private set; }
    public string? DxfSource { get; private set; }
    public string ImportCaption => $"DXF al · {Name}";
    public bool CanEditPattern => !UsesCustomOpenings;
    public IReadOnlyList<string> FabricMounts => ["Sabit", "Serbest asılı"];
    public IReadOnlyList<string> PorousModels => ["Miki", "Delany–Bazley"];
    public string FabricMountName
    {
        get => _model is FabricLayer { Mounting: FabricMounting.FreelySuspended } ? FabricMounts[1] : FabricMounts[0];
        set
        {
            if (_model is not FabricLayer f || !FabricMounts.Contains(value) || value == FabricMountName) return;
            f.Mounting = value == FabricMounts[1] ? FabricMounting.FreelySuspended : FabricMounting.Fixed;
            OnPropertyChanged();
            OnLayerChanged();
        }
    }
    public string PorousModelName
    {
        get => _model is PorousLayer { Model: PorousModel.DelanyBazley } ? PorousModels[1] : PorousModels[0];
        set
        {
            if (_model is not PorousLayer p || !PorousModels.Contains(value) || value == PorousModelName) return;
            p.Model = value == PorousModels[1] ? PorousModel.DelanyBazley : PorousModel.Miki;
            OnPropertyChanged();
            OnLayerChanged();
        }
    }

    partial void OnNameChanged(string value) { OnPropertyChanged(nameof(ImportCaption)); OnLayerChanged(); }
    internal static IReadOnlyList<PerforationOpening> GetOpenings(DxfAnalysisResult r) =>
        (r.Openings ?? []).Select(o => new PerforationOpening(o.Area / r.TotalArea,
            o.HydraulicDiameterMeters, o.Circularity, o.AspectRatio, o.ShapeType)).ToArray();

    internal void RestoreMetadata(PanelLayerState state)
    {
        Analysis = state.Analysis;
        DxfSource = state.DxfText;
        DxfEntities = Analysis?.Entities;
        _selectedFabricPreset = state.FabricPreset;
        FabricMeasurementSource = state.FabricSource ?? "";
    }

    public void SetDesignDxf(DxfAnalysisResult result, string content)
    {
        if (_model is not PerforatedLayer panel || result.HasGeometryErrors || result.HoleCount == 0)
            throw new InvalidDataException("Katman veya açıklık geometrisi geçersiz.");
        panel.HoleDiameter = result.EquivalentRadiusMeters * 2;
        panel.OpenAreaRatio = result.OpenAreaRatio;
        panel.HoleSpacing = PerforatedLayer.CalculateSpacingForOpenAreaRatio(panel.HoleDiameter, panel.OpenAreaRatio, panel.HolePattern);
        Analysis = result;
        DxfSource = content;
        ApplyDxfImport(result.Entities, GetOpenings(result));
        OnPropertyChanged(nameof(HoleDiameter));
        OnPropertyChanged(nameof(HoleSpacing));
        OnPropertyChanged(nameof(OpenAreaRatio));
    }

    public void ConvertToRegular()
    {
        if (_model is not PerforatedLayer p || !UsesCustomOpenings) return;
        ClearDxfImportState(p);
        if (Name.StartsWith("Özel Desenli Panel (", StringComparison.Ordinal)) Name = "Delikli Panel";
        OnLayerChanged();
    }

    public LayerViewModel(AcousticLayer model, string name)
    {
        _model = model;
        _name = name;
    }

    public double Thickness
    {
        get => _model.Thickness * 1000.0; // UI uses mm
        set
        {
            double clamped = Math.Clamp(value, 0.0, 5000.0);
            if (!SameNumber(Thickness, clamped) && SetProperty(_model.Thickness, clamped / 1000.0, _model, (m, v) => m.Thickness = v))
            {
                OnPropertyChanged(nameof(Thickness));
                OnLayerChanged();
            }
        }
    }

    // Properties for PorousLayer
    public bool IsAir => _model is AirLayer;
    public bool IsPorous => _model is PorousLayer;
    public bool IsFabric => _model is FabricLayer;
    public double FlowResistivity
    {
        get => _model is PorousLayer p ? p.FlowResistivity : 0;
        set
        {
            double clamped = Math.Clamp(value, 1.0, 1_000_000.0);
            if (_model is PorousLayer p && !SameNumber(p.FlowResistivity, clamped))
            {
                p.FlowResistivity = clamped;
                OnPropertyChanged();
                OnLayerChanged();
            }
        }
    }

    public IReadOnlyList<string> FabricPresetOptions => ["Özel", "SoundTex S 65", "SoundTex S 100", "SoundTex S 130"];

    public string SelectedFabricPreset
    {
        get => _selectedFabricPreset;
        set
        {
            if (value is null || !FabricPresetOptions.Contains(value)) return;
            if (SetProperty(ref _selectedFabricPreset, value) && _model is FabricLayer f)
            {
                if (value == "SoundTex S 65") FabricLayer.ApplySoundTex65(f);
                else if (value == "SoundTex S 100") FabricLayer.ApplySoundTex100(f);
                else if (value == "SoundTex S 130") FabricLayer.ApplySoundTex130(f);
                
                OnPropertyChanged(nameof(SpecificFlowResistance));
                OnPropertyChanged(nameof(SurfaceDensity));
                OnLayerChanged();
            }
        }
    }
    private string _selectedFabricPreset = "Özel";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FabricSourceLabel))]
    private string _fabricMeasurementSource = "";
    public string FabricSourceLabel => string.IsNullOrWhiteSpace(FabricMeasurementSource)
        ? "Ölçüm kaynağı belirtilmedi" : FabricMeasurementSource.Trim();
    partial void OnFabricMeasurementSourceChanged(string value) => OnLayerChanged();

    public double SpecificFlowResistance
    {
        get => _model is FabricLayer f ? f.SpecificFlowResistance : 0;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 100_000.0);
            if (_model is FabricLayer f && !SameNumber(f.SpecificFlowResistance, clamped))
            {
                f.SpecificFlowResistance = clamped;
                _selectedFabricPreset = "Özel";
                OnPropertyChanged(nameof(SelectedFabricPreset));
                OnPropertyChanged();
                OnLayerChanged();
            }
        }
    }

    public double SurfaceDensity
    {
        get => _model is FabricLayer f ? f.SurfaceDensity : 0;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 5.0);
            if (_model is FabricLayer f && !SameNumber(f.SurfaceDensity, clamped))
            {
                f.SurfaceDensity = clamped;
                _selectedFabricPreset = "Özel";
                OnPropertyChanged(nameof(SelectedFabricPreset));
                OnPropertyChanged();
                OnLayerChanged();
            }
        }
    }

    // Properties for PerforatedLayer
    public bool IsPerforated => _model is PerforatedLayer;
    public bool UsesCustomOpenings => _model is PerforatedLayer { CustomOpenings.Count: > 0 };
    public int CustomOpeningCount => _model is PerforatedLayer { CustomOpenings.Count: > 0 } p ? p.CustomOpenings.Count : 0;
    public IReadOnlyList<string> HolePatternOptions => PatternNames;

    public string HolePatternName
    {
        get => _model is PerforatedLayer p && p.HolePattern == HolePattern.Staggered ? "Şaşırtmalı" : "Düz";
        set
        {
            if (_model is not PerforatedLayer p || UsesCustomOpenings || !PatternNames.Contains(value)) return;

            var pattern = value == "Şaşırtmalı" ? HolePattern.Staggered : HolePattern.Square;
            if (p.HolePattern == pattern) return;

            p.HolePattern = pattern;
            ClearDxfImportState(p);
            p.OpenAreaRatio = PerforatedLayer.CalculateOpenAreaRatio(p.HoleDiameter, p.HoleSpacing, p.HolePattern);
            OnPropertyChanged();
            OnPropertyChanged(nameof(OpenAreaRatio));
            OnLayerChanged();
        }
    }

    private bool _isUpdating;

    // Avalonia's decimal editor round-trips a double through a shorter decimal representation.
    private static bool SameNumber(double a, double b) => Math.Abs(a-b) <= 1e-13 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    public double OpenAreaRatio
    {
        get => _model is PerforatedLayer p ? p.OpenAreaRatio * 100.0 : 0; // UI uses %
        set
        {
            if (_isUpdating || UsesCustomOpenings) return;
            double clamped = Math.Clamp(
                value,
                0.0,
                PerforatedLayer.MaxOpenAreaRatio * 100.0);
            if (_model is PerforatedLayer p && !SameNumber(p.OpenAreaRatio * 100.0, clamped))
            {
                _isUpdating = true;
                try
                {
                    p.OpenAreaRatio = clamped / 100.0;
                    ClearDxfImportState(p);
                    p.HoleSpacing = PerforatedLayer.CalculateSpacingForOpenAreaRatio(p.HoleDiameter, p.OpenAreaRatio, p.HolePattern);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HoleSpacing));
                    OnLayerChanged();
                }
                finally { _isUpdating = false; }
            }
        }
    }

    public double HoleDiameter
    {
        get => _model is PerforatedLayer p ? p.HoleDiameter * 1000.0 : 0; // UI uses mm
        set
        {
            if (_isUpdating || UsesCustomOpenings) return;
            double clamped = Math.Clamp(value, 0.01, 200.0);
            if (_model is PerforatedLayer p && !SameNumber(p.HoleDiameter * 1000.0, clamped))
            {
                _isUpdating = true;
                try
                {
                    p.HoleDiameter = clamped / 1000.0;
                    ClearDxfImportState(p);
                    p.OpenAreaRatio = PerforatedLayer.CalculateOpenAreaRatio(p.HoleDiameter, p.HoleSpacing, p.HolePattern);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(OpenAreaRatio));
                    OnLayerChanged();
                }
                finally { _isUpdating = false; }
            }
        }
    }

    public double HoleSpacing
    {
        get => _model is PerforatedLayer p ? p.HoleSpacing * 1000.0 : 0; // UI uses mm
        set
        {
            if (_isUpdating || UsesCustomOpenings) return;
            double clamped = Math.Clamp(value, 0.1, 1000.0);
            if (_model is PerforatedLayer p && !SameNumber(p.HoleSpacing * 1000.0, clamped))
            {
                _isUpdating = true;
                try
                {
                    p.HoleSpacing = clamped / 1000.0;
                    ClearDxfImportState(p);
                    p.OpenAreaRatio = PerforatedLayer.CalculateOpenAreaRatio(p.HoleDiameter, p.HoleSpacing, p.HolePattern);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(OpenAreaRatio));
                    OnLayerChanged();
                }
                finally { _isUpdating = false; }
            }
        }
    }

    [ObservableProperty]
    private IReadOnlyList<DxfEntity>? _dxfEntities;

    public void ApplyDxfImport(
        IReadOnlyList<DxfEntity> entities,
        IReadOnlyList<PerforationOpening>? customOpenings)
    {
        if (_model is not PerforatedLayer p) return;

        p.CustomOpenings = customOpenings;
        DxfEntities = entities;
        OnPropertyChanged(nameof(CanEditPattern));
        OnPropertyChanged(nameof(UsesCustomOpenings));
        OnPropertyChanged(nameof(CustomOpeningCount));
        OnLayerChanged();
    }

    public event EventHandler? LayerChanged;

    private void OnLayerChanged() => LayerChanged?.Invoke(this, EventArgs.Empty);

    partial void OnIsIncludedInCalculationChanged(bool value) => OnLayerChanged();

    private void ClearDxfImportState(PerforatedLayer layer)
    {
        bool hadCustomOpenings = layer.CustomOpenings is { Count: > 0 };
        bool hadDxfEntities = DxfEntities is { Count: > 0 };

        Analysis = null;
        DxfSource = null;
        layer.CustomOpenings = null;
        if (DxfEntities != null)
            DxfEntities = null;

        if (hadCustomOpenings || hadDxfEntities)
        {
            OnPropertyChanged(nameof(CanEditPattern));
        OnPropertyChanged(nameof(UsesCustomOpenings));
            OnPropertyChanged(nameof(CustomOpeningCount));
        }
    }
}
