using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.PanelDesign;
using Kst.Acoustics.Core.Projects;
using System.Threading.Tasks;

namespace Kst.Acoustics.App.ViewModels;

public partial class PanelDesignViewModel : ViewModelBase
{
    private const string DefaultDxfQualitySummary = "DXF kalite analizi: özel desen yüklenmedi.";
    private const string DefaultCalculationAssumptionSummary = "Varsayım: TMM, rijit arkalık ve lokal reaksiyon yaklaşımı.";

    [ObservableProperty]
    private ObservableCollection<LayerViewModel> _layers = new();

    [ObservableProperty]
    private double _nrc;

    [ObservableProperty]
    private double _alphaW;

    [ObservableProperty]
    private string _alphaWLabel = "0.00";

    [ObservableProperty]
    private string _absorptionClass = "-";

    [ObservableProperty]
    private double _helmholtzResonance;

    [ObservableProperty]
    private List<GraphPoint> _plotPoints = new(); // Normal incidence

    [ObservableProperty]
    private List<GraphPoint> _plotPointsRandom = new();

    [ObservableProperty]
    private bool _showRandomIncidence;

    public List<GraphPoint> DisplayedPlotPoints => ShowRandomIncidence ? PlotPointsRandom : PlotPoints;

    public string PlotModeLabel => ShowRandomIncidence ? "Grafik: Rastgele Geliş" : "Grafik: Normal Geliş";

    public string CalculationLabel => $"TMM · {DiffuseModelName}";

    private readonly Avalonia.Threading.DispatcherTimer _debounceTimer;

    [ObservableProperty]
    private string _warningMessage = string.Empty;

    [ObservableProperty]
    private string _dxfQualitySummary = DefaultDxfQualitySummary;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDxfQualityDetails))]
    private string _dxfQualityDetails = string.Empty;

    public bool HasDxfQualityDetails => !string.IsNullOrWhiteSpace(DxfQualityDetails);

    [ObservableProperty]
    private string _calculationAssumptionSummary = DefaultCalculationAssumptionSummary;

    // DXF analysis belongs to each individual panel layer.

    partial void OnShowRandomIncidenceChanged(bool value) { OnPropertyChanged(nameof(DisplayedPlotPoints)); OnPropertyChanged(nameof(PlotModeLabel)); OnPropertyChanged(nameof(SecondaryPoints)); OnPropertyChanged(nameof(ReferencePoints)); OnPropertyChanged(nameof(PrimaryLegend)); OnPropertyChanged(nameof(SecondaryLegend)); }
    partial void OnPlotPointsChanged(List<GraphPoint> value) { OnPropertyChanged(nameof(DisplayedPlotPoints)); OnPropertyChanged(nameof(SecondaryPoints)); }
    partial void OnPlotPointsRandomChanged(List<GraphPoint> value) { OnPropertyChanged(nameof(DisplayedPlotPoints)); OnPropertyChanged(nameof(SecondaryPoints)); }

    public PanelDesignViewModel()
    {
        _debounceTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        _debounceTimer.Tick += async (_, _) =>
        {
            _debounceTimer.Stop();
            await RefreshDisplayAsync();
        };
        LoadPreset("Stüdyo bas paneli");
        IsDirty = false;
        _history.Clear();
    }

    [RelayCommand] public void ApplyStudioBassTrapPreset() => LoadPreset("Stüdyo bas paneli");
    [RelayCommand] public void ApplyVocalBoothPreset() => LoadPreset("Vokal kabini");
    [RelayCommand] public void ApplyCeilingTilePreset() => LoadPreset("Tavan paneli");

    private void LoadPreset(string preset)
    {
        RunEdit(() =>
        {
            foreach (var layer in Layers) layer.LayerChanged -= OnLayerChanged;
            Layers.Clear();
            DesignName = preset;
            UseMeasuredScattering = false; ScatteringBandsText = ""; ScatteringSource = ""; LibraryMaterialId = ""; UpdateExistingLibraryEntry = false;
            if (preset == "Stüdyo bas paneli")
            {
                AddLayer("Delikli panel", CreatePerforatedLayer(.012, .006, .05, HolePattern.Square));
                AddLayer("Kaya yünü", new PorousLayer { Thickness = .05, FlowResistivity = 35000 });
                AddLayer("Hava boşluğu", new AirLayer { Thickness = .2 });
            }
            else if (preset == "Vokal kabini")
            {
                AddLayer("Delikli panel", CreatePerforatedLayer(.004, .003, .20, HolePattern.Staggered));
                AddLayer("Kumaş", new FabricLayer { Thickness = .0002 });
                AddLayer("Akustik sünger", new PorousLayer { Thickness = .04, FlowResistivity = 8000 });
                AddLayer("Hava boşluğu", new AirLayer { Thickness = .02 });
            }
            else
            {
                AddLayer("Metal tavan paneli", CreatePerforatedLayer(.001, .002, .18, HolePattern.Square));
                AddLayer("SoundTex S 100", new FabricLayer { Thickness = .0002 });
                AddLayer("Cam yünü", new PorousLayer { Thickness = .02, FlowResistivity = 15000 });
            }
        });
    }
    [RelayCommand]
    private void AddPorousLayer() => AddLayer("Yeni Gözenekli Katman", new PorousLayer { Thickness = 0.050, FlowResistivity = 5000 });

    [RelayCommand]
    private void AddAirLayer() => AddLayer("Yeni Hava Boşluğu", new AirLayer { Thickness = 0.050 });

    [RelayCommand]
    private void AddFabricLayer() => AddLayer("SoundTex Kumaş", new FabricLayer { Thickness = 0.0002, SpecificFlowResistance = 500, SurfaceDensity = 0.06 });

    [RelayCommand]
    private void AddPerforatedLayer() => AddLayer("Yeni Delikli Panel", CreatePerforatedLayer(0.012, 0.008, 0.15, HolePattern.Square));

    [RelayCommand]
    private void RemoveLayer(LayerViewModel layer)
    {
        if (layer != null)
        {
            layer.LayerChanged -= OnLayerChanged;
            Layers.Remove(layer);
            UpdateCalculations();
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ImportDxfAsync(LayerViewModel? target, CancellationToken token)
    {
        if (DialogOwner is not { } owner || target is null || !target.IsPerforated) return;
        try
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = $"{target.Name} için DXF seçin", FileTypeFilter = [new("DXF") { Patterns = ["*.dxf"] }]
            });
            if (files.Count == 0) return;
            IsImporting = true;
            ImportProgress = 0;
            StatusMessage = $"{target.Name} için {files[0].Name} okunuyor…";
            using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            string content = await reader.ReadToEndAsync(token);
            var progress = new Progress<double>(fraction => ImportProgress = Math.Clamp(fraction * 100, 0, 100));
            var result = await Task.Run(() => new DxfPanelParser().Parse(content, token, progress), token);
            token.ThrowIfCancellationRequested();
            if (result.HoleCount == 0 || result.HasGeometryErrors)
            {
                StatusMessage = $"{files[0].Name}: " + (result.DiagnosticMessages.Count > 0
                    ? string.Join(" ", result.DiagnosticMessages) : "Panel sınırı içinde kapalı açıklık bulunamadı.");
                if (result.HasGeometryErrors && result.PreviewContours.Count > 0)
                    await Views.PanelDxfReview.ShowAsync(owner, target.Name, result, token);
                return;
            }
            var chosen = await Views.PanelDxfReview.ShowAsync(owner, target.Name, result, token);
            if (chosen is null || !Layers.Contains(target) || token.IsCancellationRequested) return;
            RunEdit(() => target.SetDesignDxf(chosen, content));
            PreviewLayer = target;
            StatusMessage = $"{target.Name} · {files[0].Name} · {chosen.HoleCount} açıklık aktarıldı.";
        }
        catch (OperationCanceledException) { StatusMessage = "DXF aktarımı iptal edildi."; }
        catch (Exception ex) { StatusMessage = $"DXF açılamadı: {ex.Message}"; }
        finally { IsImporting = false; }
    }
    private void AddLayer(string name, AcousticLayer model)
    {
        if (Layers.Count >= 10)
        {
            WarningMessage = "Maksimum 10 katman desteklenir.";
            return;
        }

        var vm = new LayerViewModel(model, name);
        vm.LayerChanged += OnLayerChanged;
        Layers.Add(vm);
        UpdateCalculations();
    }

    private static PerforatedLayer CreatePerforatedLayer(double thickness, double holeDiameter, double openAreaRatio, HolePattern pattern)
    {
        return new PerforatedLayer
        {
            Thickness = thickness,
            HoleDiameter = holeDiameter,
            OpenAreaRatio = openAreaRatio,
            HoleSpacing = PerforatedLayer.CalculateSpacingForOpenAreaRatio(holeDiameter, openAreaRatio, pattern),
            HolePattern = pattern
        };
    }

    private void OnLayerChanged(object? sender, EventArgs e) => UpdateCalculations();

    private void UpdateCalculations()
    {
        if (_batchEdit || _disposed) return;
        TrackEdit();
        InvalidateCalculation();
    }


    private static IReadOnlyList<string> BuildCustomOpeningWarnings(PerforatedLayer layer)
    {
        var warnings = new List<string>();
        var openings = layer.CustomOpenings;
        if (openings is not { Count: > 0 }) return warnings;

        double minDh = openings.Min(o => o.HydraulicDiameter);
        double maxDh = openings.Max(o => o.HydraulicDiameter);
        double maxAspect = openings.Max(o => o.AspectRatio);
        double minCircularity = openings.Min(o => o.Circularity);
        double tOverDh = minDh > 0 ? layer.Thickness / minDh : double.PositiveInfinity;

        if (layer.OpenAreaRatio > 0.45)
            warnings.Add("⚠️ Özel DXF: Açık alan oranı %45 üzeri; model doğruluğu azalır.");
        if (minDh < 0.001)
            warnings.Add("⚠️ Özel DXF: Minimum hidrolik çap 1 mm altında; üretim toleransı ve viskoz kayıplar kritik.");
        if (maxDh / Math.Max(minDh, 1e-9) > 6.0)
            warnings.Add("⚠️ Özel DXF: Açıklık boyut dağılımı 6x üzerinde; panel davranışı heterojen olabilir.");
        if (tOverDh < 0.1 || tOverDh > 5.0)
            warnings.Add($"⚠️ Özel DXF: t/Dh={tOverDh:F2}; delikli levha yaklaşımı bu aralıkta daha yaklaşık sonuç verir.");
        if (maxAspect >= 8.0)
            warnings.Add("⚠️ Özel DXF: Çok uzun slot/yarık açıklık var; slot modeli yaklaşık katsayılarla kullanıldı.");
        if (minCircularity < 0.20)
            warnings.Add("⚠️ Özel DXF: Çok düşük dairesellikli açıklık var; FEA/BEM veya ölçüm doğrulaması önerilir.");

        return warnings;
    }

    private static string BuildDxfQualitySummary(DxfAnalysisResult result)
    {
        var q = result.Quality;
        if (q == null) return DefaultDxfQualitySummary;

        return $"DXF kalite analizi: {q.ConfidenceLabel} ({q.ConfidenceScore}/100) | " +
               $"{result.HoleCount} açıklık | " +
               $"boşluk %{result.OpenAreaRatio * 100:F2} | " +
               $"Dh {q.MinHydraulicDiameterMeters * 1000:F1}-{q.MaxHydraulicDiameterMeters * 1000:F1} mm | " +
               $"slot/serbest {q.SlotLikeOpeningCount}";
    }

    public static IReadOnlyList<string> BuildDxfQualityItems(DxfAnalysisResult result)
    {
        var q = result.Quality;
        if (q == null) return Array.Empty<string>();

        var items = new List<string>
        {
            $"- Güven skoru: {q.ConfidenceLabel} ({q.ConfidenceScore}/100).",
            $"- Geometri: {result.HoleCount} açıklık, %{result.OpenAreaRatio * 100:F2} boşluk, {result.TotalAreaSquareMeters:F3} m² panel alanı."
        };

        if (result.Openings is { Count: > 0 })
        {
            items.Add(
                $"- Hidrolik çap: min {q.MinHydraulicDiameterMeters * 1000:F2} mm, " +
                $"ort {q.MeanHydraulicDiameterMeters * 1000:F2} mm, " +
                $"max {q.MaxHydraulicDiameterMeters * 1000:F2} mm.");
        }

        if (q.SlotLikeOpeningCount > 0 || q.FreeShapeOpeningCount > 0 || q.OpenGuideEntityCount > 0)
        {
            items.Add(
                $"- Şekil kontrolü: {q.SlotLikeOpeningCount} slot/serbest, " +
                $"{q.FreeShapeOpeningCount} serbest biçim, " +
                $"{q.OpenGuideEntityCount} açık rehber çizgi hesap dışı.");
        }

        if (result.InvalidNumericValueCount > 0)
            items.Add($"- Okuma kontrolü: {result.InvalidNumericValueCount} sayısal DXF değeri okunamadı.");

        foreach (var warning in q.Warnings)
            items.Add($"- Kontrol: {warning}");

        return items;
    }

    private static string BuildDxfQualityDetails(DxfAnalysisResult result)
        => string.Join("\n", BuildDxfQualityItems(result));



    private void ResetDxfQualityState()
    {
        // No active custom panel remains.
        DxfQualitySummary = DefaultDxfQualitySummary;
        DxfQualityDetails = string.Empty;
        CalculationAssumptionSummary = DefaultCalculationAssumptionSummary;
    }

}

public record struct GraphPoint(double X, double Y);
