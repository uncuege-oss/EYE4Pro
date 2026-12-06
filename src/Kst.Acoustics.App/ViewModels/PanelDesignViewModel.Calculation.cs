using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.ViewModels;

public partial class PanelDesignViewModel
{
    internal Window? DialogOwner { get; set; }
    [ObservableProperty] private LayerViewModel? _previewLayer;
    public DxfAnalysisResult? PreviewAnalysis => PreviewLayer?.Analysis;
    public string PreviewMeasure => PreviewAnalysis is { PanelBounds: { } b } a
        ? $"{(b.MaxX-b.MinX)*a.UnitScaleToMeters*1000:G6} × {(b.MaxY-b.MinY)*a.UnitScaleToMeters*1000:G6} mm · {a.HoleCount} açıklık · %{a.OpenAreaRatio*100:G5}"
        : "Ölçülü görünüm için DXF deseni olan bir katman seçin.";
    partial void OnPreviewLayerChanged(LayerViewModel? value)
    {
        OnPropertyChanged(nameof(PreviewAnalysis)); OnPropertyChanged(nameof(PreviewMeasure));
    }
    [ObservableProperty] private string _designName = "Panel tasarımı";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _isCalculating;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private double _importProgress;
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string _diffuseModelName = "Yerel tepki (bölmeli)";
    [ObservableProperty] private List<GraphPoint> _referenceNormal = [];
    [ObservableProperty] private List<GraphPoint> _referenceDiffuse = [];
    [ObservableProperty] private string _comparisonSummary = "";
    [ObservableProperty] private bool _showBothCurves = true;
    public IReadOnlyList<string> DiffuseOptions => ["Yerel tepki (bölmeli)", "Açılı yayılım (bölmesiz)"];
    public double TotalThickness => Layers.Where(l => l.IsIncludedInCalculation).Sum(l => l.Thickness);
    public string ResonanceLabel => HelmholtzResonance > 0 ? $"{HelmholtzResonance:N1} Hz" : "Bu dizilim için tanımsız";
    public List<GraphPoint> SecondaryPoints => !ShowBothCurves ? [] : ShowRandomIncidence ? PlotPoints : PlotPointsRandom;
    public List<GraphPoint> ReferencePoints => ShowRandomIncidence ? ReferenceDiffuse : ReferenceNormal;
    public string SecondaryLegend => ShowRandomIncidence ? "Normal geliş" : "Rastgele geliş";
    public string PrimaryLegend => ShowRandomIncidence ? "Rastgele geliş" : "Normal geliş";
    private (string Name, double Nrc, double AlphaW)? _reference;
    private CancellationTokenSource? _calculationCancel;
    private Task<PanelDesignCalculation>? _calculation;
    private int _revision, _cancelEpoch, _paintedRevision = -1;
    private bool _disposed, _batchEdit;
    private DiffuseFieldModel CurrentDiffuse => DiffuseModelName == DiffuseOptions[1]
        ? DiffuseFieldModel.ExtendedReaction : DiffuseFieldModel.LocallyReacting;

    partial void OnDesignNameChanged(string value) { if (!_batchEdit && !_disposed) TrackEdit(); }
    partial void OnDiffuseModelNameChanged(string value) { OnPropertyChanged(nameof(CalculationLabel)); UpdateCalculations(); }
    partial void OnShowBothCurvesChanged(bool value) => OnPropertyChanged(nameof(SecondaryPoints));
    partial void OnHelmholtzResonanceChanged(double value) => OnPropertyChanged(nameof(ResonanceLabel));

    private void InvalidateCalculation()
    {
        ++_revision;
        _calculationCancel?.Cancel();
        _calculation = null;
        IsCalculating = true;
        _debounceTimer.Stop();
        _debounceTimer.Start();
        OnPropertyChanged(nameof(TotalThickness));
        if (PreviewLayer is null || !Layers.Contains(PreviewLayer)) PreviewLayer = Layers.FirstOrDefault(l => l.Analysis != null) ?? Layers.FirstOrDefault();
        OnPreviewLayerChanged(PreviewLayer);
        var custom = Layers.Where(l => l.IsIncludedInCalculation && l.Analysis is not null).ToArray();
        if (custom.Length > 0)
        {
            DxfQualitySummary = string.Join("\n", custom.Select(l => $"{l.Name} · {BuildDxfQualitySummary(l.Analysis!)}"));
            DxfQualityDetails = string.Join("\n", custom.Select(l => $"{l.Name}\n{BuildDxfQualityDetails(l.Analysis!)}"));
        }
        else ResetDxfQualityState();
        CalculationAssumptionSummary = $"Rijit arkalık · {DiffuseModelName} · frekans bantlarında eşit güç/Hz. Geometri puanı DXF okumasına aittir.";
        var warnings = new List<string>();
        foreach (var row in Layers.Where(l => l.IsIncludedInCalculation))
        {
            if (row.Model is PerforatedLayer p)
            {
                if (p.CustomOpenings is {Count: > 0})
                {
                    if (row.Analysis?.Quality is { } q) warnings.AddRange(q.Warnings.Select(w => $"{row.Name} · {w}"));
                    else warnings.AddRange(BuildCustomOpeningWarnings(p));
                }
                else if (p.HoleSpacing < p.HoleDiameter) warnings.Add($"{row.Name} · Delik çapı aks aralığını aşıyor.");
                if (p.OpenAreaRatio > .45 || p.OpenAreaRatio < .0001) warnings.Add($"{row.Name} · Açık alan %{p.OpenAreaRatio*100:G4}. Modelin geçerliliği bu oranda sınırlı.");
                if (!row.UsesCustomOpenings && p.HoleSpacing < .002) warnings.Add($"{row.Name} · Aks aralığı 2 mm altında.");
            }
            if (row.Model is PorousLayer porous && (porous.IsFrequencyOutsideEmpiricalRange(44.7) || porous.IsFrequencyOutsideEmpiricalRange(11221)))
                warnings.Add($"{row.Name} · Deneysel aralık {porous.FlowResistivity*PorousLayer.EmpiricalXMin:G5}–{porous.FlowResistivity*PorousLayer.EmpiricalXMax:G5} Hz. Dışında sınır katsayıları kullanılır.");
        }
        WarningMessage = string.Join("\n", warnings.Distinct());
    }

    private List<AcousticLayer> CaptureModels() => Layers.Where(l => l.IsIncludedInCalculation)
        .Select(l => l.Model.Snapshot()).ToList();

    private PanelDesignCalculation CalculateCurrentForOutput() =>
        _calculation is { IsCompletedSuccessfully: true } completed ? completed.Result :
        TmmCalculator.CalculateDesign(CaptureModels(), CurrentDiffuse);

    internal async Task<PanelDesignCalculation> EnsureCurrentCalculationAsync()
    {
        int epoch = _cancelEpoch;
        while (!_disposed && epoch == _cancelEpoch)
        {
            int revision = _revision;
            if (_calculation is null)
            {
                _calculationCancel?.Dispose();
                _calculationCancel = new CancellationTokenSource();
                var token = _calculationCancel.Token;
                var layers = CaptureModels();
                var mode = CurrentDiffuse;
                _calculation = Task.Run(() => TmmCalculator.CalculateDesign(layers, mode, token), token);
            }
            try
            {
                var job = _calculation;
                var result = await job;
                if (epoch != _cancelEpoch || _disposed) throw new OperationCanceledException();
                if (revision != _revision || !ReferenceEquals(job, _calculation)) continue;
                if (_paintedRevision != revision)
                {
                    _paintedRevision = revision;
                    Nrc = result.Nrc;
                    AlphaW = result.AlphaW.Value;
                    AlphaWLabel = $"{AlphaW:0.00}" + (string.IsNullOrEmpty(result.AlphaW.ShapeIndicators) ? "" : $"({result.AlphaW.ShapeIndicators})");
                    AbsorptionClass = TmmCalculator.CalculateAbsorptionClass(AlphaW);
                    HelmholtzResonance = result.ResonanceHz ?? 0;
                    PlotPoints = result.Curve.Select(p => new GraphPoint(p.Frequency, p.Normal)).ToList();
                    PlotPointsRandom = result.Curve.Select(p => new GraphPoint(p.Frequency, p.Diffuse)).ToList();
                    UpdateComparison();
                }
                IsCalculating = false;
                return result;
            }
            catch (OperationCanceledException) when (epoch == _cancelEpoch && revision != _revision && !_disposed) { }
        }
        throw new OperationCanceledException();
    }

    private async Task RefreshDisplayAsync()
    {
        try { await EnsureCurrentCalculationAsync(); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            IsCalculating = false;
            StatusMessage = $"Hesap tamamlanamadı: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelCalculation()
    {
        ++_cancelEpoch;
        _debounceTimer.Stop();
        _calculationCancel?.Cancel();
        _calculation = null;
        IsCalculating = false;
        StatusMessage = "Hesap iptal edildi. Sonuç almak için yeniden hesaplayın.";
    }
    [RelayCommand] private Task RecalculateAsync() => RefreshDisplayAsync();

    [RelayCommand] private async Task SetReferenceAsync()
    {
        try
        {
            var current = await EnsureCurrentCalculationAsync();
            _reference = (DesignName, current.Nrc, current.AlphaW.Value);
            ReferenceNormal = [..PlotPoints]; ReferenceDiffuse = [..PlotPointsRandom];
            OnPropertyChanged(nameof(ReferencePoints));
            UpdateComparison();
        }
        catch (Exception ex) { StatusMessage = $"Karşılaştırma kaydedilemedi: {ex.Message}"; }
    }
    [RelayCommand] private void ClearReference()
    {
        _reference = null;
        ReferenceNormal = []; ReferenceDiffuse = [];
        OnPropertyChanged(nameof(ReferencePoints));
        UpdateComparison();
    }
    private void UpdateComparison() => ComparisonSummary = _reference is { } r
        ? $"Referans {r.Name} · NRC {r.Nrc:0.00} / güncel {Nrc:0.00} (Δ {Nrc-r.Nrc:+0.00;-0.00;0.00}) · αw {r.AlphaW:0.00} / güncel {AlphaW:0.00} (Δ {AlphaW-r.AlphaW:+0.00;-0.00;0.00})" : "";

    internal void EndSession()
    {
        _disposed = true;
        _revision++;
        _debounceTimer.Stop();
        _calculationCancel?.Cancel();
        ImportDxfCommand.Cancel();
        EndRecovery();
    }
}
