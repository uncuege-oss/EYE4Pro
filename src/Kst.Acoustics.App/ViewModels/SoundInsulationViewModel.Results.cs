using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.ViewModels;

public partial class SoundInsulationViewModel
{
    [ObservableProperty] private string _selectedBandDetail = "";
    [ObservableProperty] private string _glassMethodComparison = "";
    [ObservableProperty] private bool _showGlassReference;
    private CancellationTokenSource? _glassComparisonCancellation;
    public IReadOnlyList<int> AffectedBands => (CalculationResult?.CappedBands ?? []).Union(LimitingFrequencies).Order().ToArray();
    public string QualityDetails => string.Join(Environment.NewLine, CalculationResult?.QualityFactors ?? []);
    public string RatingReason => CalculationResult is { IsPreview: false, RwRating.IsValid: false } result
        ? string.Join(" ", result.Warnings.Concat(result.RwRating.MissingFrequencies is { Count: > 0 } missing
            ? [$"Eksik bantlar: {string.Join(", ", missing)} Hz."] : [])) : "";
    public bool HasGlazing => CalculationResult?.IsGlazing == true;
    public bool HasCalibratedGlass => CalculationResult?.GlazingReference?.CalibratedThirdOctaveBands.Count > 0;
    public string RatingTitle => CalculationResult?.GlazingReference is { } reference
        ? reference.C.HasValue ? "Yayımlanmış cam referansı · Rw (C; Ctr)" : "Cam referansı · Ara değer Rw"
        : HasGlazing ? "Cam modeli tahmini · Rw (C; Ctr)" : "Rw (C; Ctr)";
    public string GlassModelSummary
    {
        get
        {
            if (CalculationResult is not { IsGlazing: true } result) return "";
            if (result.GlazingReference is not { } reference) return "Bu kesitle eşleşen ürün referansı bulunamadı.";
            var raw = result.IsPreview ? "Model Rw için Tam hesap" : $"Ham {MethodText(result.Assembly.Method)} tahmini · {FormatRating(result.RwRating)}";
            if (result.RwRating is { IsValid: true } model)
                raw += $" · Referanstan fark {model.Rw - reference.Rw:+0;-0;0} dB";
            return $"{reference.Description} · {reference.Basis}{Environment.NewLine}{raw}{Environment.NewLine}{result.GlazingValidity}".TrimEnd();
        }
    }
    public string GlassReferenceText
    {
        get
        {
            if (CalculationResult is not { IsGlazing: true } result) return "";
            if (result.GlazingReference is not { } reference) return "Bu cam kesiti için eşleşen yayımlanmış numune yok.";
            string rating = reference.C.HasValue ? $"{reference.Rw} ({reference.C}; {reference.Ctr})" : reference.Rw.ToString();
            var lines = new List<string> { reference.Description, reference.Basis, $"Referans Rw {rating} dB" };
            if (result.RwRating is { IsValid: true } model)
                lines.Add($"Model − referans Rw {model.Rw - reference.Rw:+0;-0;0} dB");
            if (reference.OctaveBands.Count > 0)
            {
                var octaves = GlazingReference.GetModelOctaveBands(result.TransmissionLossValues);
                lines.Add("Oktav · Referans / model (fark), dB");
                foreach (var (frequency, published) in reference.OctaveBands)
                    if (octaves.TryGetValue(frequency, out var predicted))
                        lines.Add($"{frequency} Hz · {published:G} / {predicted:F1} ({predicted - published:+0.0;-0.0;0.0})");
                lines.Add("Model oktavları beyaz kaynak spektrumuna göre birleştirilmiştir.");
            }
            lines.Add(reference.SourceUrl);
            if (reference.ThirdOctaveRanges.Count > 0)
            {
                lines.Add(reference.RangeNote);
                foreach (var (hz, range) in reference.ThirdOctaveRanges)
                    if (result.TransmissionLossValues.TryGetValue(hz, out var level))
                        lines.Add($"{hz} Hz · {range.Minimum:F1}–{range.Maximum:F1} dB · Model {level:F1} dB");
                lines.Add(reference.RangeSourceUrl);
            }
            if (reference.CalibratedThirdOctaveBands.Count > 0)
            {
                lines.Add(reference.CalibrationNote);
                lines.Add(reference.CalibrationSourceUrl);
            }
            return string.Join(Environment.NewLine, lines);
        }
    }

    [RelayCommand]
    private async Task CompareGlassMethodsAsync()
    {
        var active = await CalculateCurrentAsync();
        if (_disposed || active is not { IsGlazing: true } || !ReferenceEquals(active, CalculationResult)) return;
        if (!string.IsNullOrEmpty(GlassMethodComparison)) return;
        var revision = _calculationRevision;
        using var cancellation = new CancellationTokenSource();
        _glassComparisonCancellation = cancellation;
        try
        {
            var overlay = TmmOverlayResult;
            var results = await Task.Run(() => Enum.GetValues<CalculationMethod>().Select(method =>
                method == active.Assembly.Method ? active : overlay is { IsPreview: false } && overlay.Assembly.Method == method
                ? overlay : SoundInsulationCalculator.Calculate(active.Assembly with { Method = method },
                    cancellationToken: cancellation.Token)).ToArray(), cancellation.Token);
            if (_disposed || revision != _calculationRevision || cancellation.IsCancellationRequested) return;
            var ratings = results.Where(r => r.RwRating?.IsValid == true).Select(r => r.RwRating!.Rw).ToArray();
            GlassMethodComparison = string.Join(Environment.NewLine, results.Select(r =>
                $"{MethodText(r.Assembly.Method)} · {FormatRating(r.RwRating)}"));
            if (ratings.Length > 1) GlassMethodComparison += $"{Environment.NewLine}Yöntemler arası Rw farkı {ratings.Max() - ratings.Min()} dB";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) { if (!_disposed && revision == _calculationRevision) StatusMessage = $"Yöntemler karşılaştırılamadı. {ex.Message}"; }
        finally { if (ReferenceEquals(_glassComparisonCancellation, cancellation)) _glassComparisonCancellation = null; }
    }

    [RelayCommand]
    private void ExplainBand(int frequency)
    {
        if (CalculationResult is not { } result) return;
        var reasons = new List<string>();
        if (result.CappedBands.Contains(frequency)) reasons.Add("Modelin yalıtım tavanı uygulandı. Derece sınırlandırılmış eğriden hesaplanır.");
        if (LimitingFrequencies.Contains(frequency)) reasons.Add("Bu bant ISO 717-1 referans eğrisinin altında kalarak Rw değerini sınırlar.");
        SelectedBandDetail = $"{frequency} Hz · {string.Join(" ", reasons)}";
    }

    public string FacadeAreas
    {
        get
        {
            var openingArea = CompositeElements.Where(row => row.Role != CompositeElementViewModel.Wall).Sum(row => row.AreaM2);
            var wallArea = UseGrossWallArea ? GrossWallAreaM2 - openingArea :
                CompositeElements.Where(row => row.Role == CompositeElementViewModel.Wall).Sum(row => row.AreaM2);
            return $"Brüt {wallArea + openingArea:F2} m² · Net duvar {wallArea:F2} m² · Açıklık {openingArea:F2} m²";
        }
    }
    public int? WorstFacadeBand => FacadeDifference()?.Frequency;
    public string FacadeDifferenceText => FacadeDifference() is { } difference
        ? $"Ana duvara göre en büyük azalma · {difference.Frequency} Hz · {difference.Loss:F1} dB"
        : CompositeResult?.TransmissionLossValues.Count > 0 && CalculationResult?.TransmissionLossValues.Count > 0
            ? "Ortak bantlarda ana duvara göre azalma yok." : "";
    private (int Frequency, double Loss)? FacadeDifference()
    {
        if (CalculationResult is not { } main || CompositeResult is not { } facade) return null;
        (int Frequency, double Loss)? worst = null;
        foreach (var (band, level) in main.TransmissionLossValues)
            if (facade.TransmissionLossValues.TryGetValue(band, out var other) && level - other > (worst?.Loss ?? 0))
                worst = (band, level - other);
        return worst;
    }
    private void NotifyResultDetails()
    {
        SelectedBandDetail = "";
        OnPropertyChanged(nameof(AffectedBands));
        OnPropertyChanged(nameof(RatingReason));
        OnPropertyChanged(nameof(QualityDetails));
        OnPropertyChanged(nameof(HasGlazing));
        OnPropertyChanged(nameof(HasCalibratedGlass));
        OnPropertyChanged(nameof(RatingTitle));
        OnPropertyChanged(nameof(GlassModelSummary));
        OnPropertyChanged(nameof(GlassReferenceText));
        NotifyFacade();
    }
    private void NotifyFacade()
    {
        OnPropertyChanged(nameof(FacadeAreas));
        OnPropertyChanged(nameof(WorstFacadeBand));
        OnPropertyChanged(nameof(FacadeDifferenceText));
    }
}
