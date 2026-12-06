using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.ViewModels;

public partial class SoundInsulationViewModel
{
    private readonly DispatcherTimer _previewTimer;
    private CancellationTokenSource? _calculationCancellation;
    private CancellationTokenSource? _savedResultsCancellation;
    private Task? _savedResultsWork;
    private Task<SoundInsulationResult?>? _activeCalculation;
    private int _calculationRevision;
    private bool _activeIsPreview;
    private bool _adjustingComparisonSelection;

    [ObservableProperty] private bool _useGrossWallArea;
    [ObservableProperty] private double _grossWallAreaM2 = 10;

    private void InvalidateCalculation()
    {
        _calculationRevision++;
        _glassComparisonCancellation?.Cancel();
        GlassMethodComparison = "";
        _calculationCancellation?.Cancel();
        _activeCalculation = null;
        _previewTimer.Stop();
        CurrentAssembly = CaptureAssembly();
        CalculationResult = null;
        TmmOverlayResult = null;
        CalculationStatus = "Önizleme bekliyor…";
        _previewTimer.Start();
    }

    private async void OnPreviewTick(object? sender, EventArgs args)
    {
        _previewTimer.Stop();
        await GetCalculationAsync(preview: true);
    }

    [RelayCommand]
    private Task CalculateAsync() => GetCalculationAsync(preview: false);

    public Task<SoundInsulationResult?> CalculateCurrentAsync() => GetCalculationAsync(preview: false);

    private Task<SoundInsulationResult?> GetCalculationAsync(bool preview)
    {
        if (_disposed || (!preview && !CommitInputs())) return Task.FromResult<SoundInsulationResult?>(null);
        _previewTimer.Stop();
        if (CalculationResult is { } existing && (!existing.IsPreview || preview))
            return Task.FromResult<SoundInsulationResult?>(existing);
        if (_activeCalculation is { IsCompleted: false } active && (!_activeIsPreview || preview))
            return active;

        _calculationCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _calculationCancellation = cancellation;
        _activeIsPreview = preview;
        int revision = _calculationRevision;
        var assembly = CaptureAssembly();
        var overlay = ShowTmmOverlay;
        CalculationStatus = preview ? "Önizleme hesaplanıyor…" : "Tam hesap sürüyor…";
        return _activeCalculation = RunCalculationAsync(assembly, overlay, preview, revision, cancellation);
    }

    private async Task<SoundInsulationResult?> RunCalculationAsync(WallAssembly assembly, bool overlay,
        bool preview, int revision, CancellationTokenSource cancellation)
    {
        try
        {
            var result = await Task.Run(() => SoundInsulationCalculator.CalculateWithOverlay(
                assembly, overlay, preview, cancellation.Token), cancellation.Token);
            if (_disposed || cancellation.IsCancellationRequested || revision != _calculationRevision) return null;

            CalculationResult = result.Result;
            TmmOverlayResult = result.Overlay;
            CalculationStatus = result.Result.TransmissionLossValues.Count == 0 ? "Geçerli hesap sonucu yok"
                : preview ? "Önizleme · Rw için Tam hesap"
                : "Tam hesap hazır";
            return result.Result;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            if (!_disposed && revision == _calculationRevision && !cancellation.IsCancellationRequested)
                CalculationStatus = $"Hesap tamamlanamadı. {ex.Message}";
            return null;
        }
        finally
        {
            if (ReferenceEquals(_calculationCancellation, cancellation)) _calculationCancellation = null;
            cancellation.Dispose();
        }
    }

    [RelayCommand]
    private async Task AddComparisonAsync()
    {
        var result = await CalculateCurrentAsync();
        if (_disposed || !ReferenceEquals(result, CalculationResult) || result is null) return;
        if (result.TransmissionLossValues.Count == 0)
        {
            StatusMessage = "Karşılaştırma için geçerli bir hesap gerekli.";
            return;
        }

        AddComparisonRow(new SoundInsulationComparisonRow(result.Assembly, result.Assembly.Name,
            ComparisonRows.Count(row => row.IsVisibleOnChart) < 2, result));
        TrackDocumentEdit();
    }

    private void AddComparisonRow(SoundInsulationComparisonRow row)
    {
        row.PropertyChanged += OnComparisonChanged;
        ComparisonRows.Add(row);
        RefreshComparisonCurves();
    }

    [RelayCommand]
    private void RemoveComparison(SoundInsulationComparisonRow? row)
    {
        if (row is null || !ComparisonRows.Remove(row)) return;
        row.PropertyChanged -= OnComparisonChanged;
        RefreshComparisonCurves();
        TrackDocumentEdit();
    }

    private void OnComparisonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_adjustingComparisonSelection) return;
        if (e.PropertyName is nameof(SoundInsulationComparisonRow.Name) or nameof(SoundInsulationComparisonRow.IsVisibleOnChart))
        {
            if (e.PropertyName == nameof(SoundInsulationComparisonRow.IsVisibleOnChart)
                && sender is SoundInsulationComparisonRow { IsVisibleOnChart: true } selected)
            {
                _adjustingComparisonSelection = true;
                try
                {
                    foreach (var row in ComparisonRows.Where(row => row != selected && row.IsVisibleOnChart).Reverse().Skip(1))
                        row.IsVisibleOnChart = false;
                }
                finally { _adjustingComparisonSelection = false; }
            }
            RefreshComparisonCurves();
            TrackDocumentEdit();
        }
        else if (e.PropertyName == nameof(SoundInsulationComparisonRow.Result)) RefreshComparisonCurves();
    }

    private void RefreshComparisonCurves()
    {
        ComparisonCurves = ComparisonRows.Where(row => row.IsVisibleOnChart && row.Result is not null).Take(2)
            .Select(row => row.Result! with { Assembly = row.Result.Assembly with { Name = row.Name } }).ToArray();
        ComparisonDifferenceText = ComparisonCurves.Count == 2
            ? FormatComparisonDifference(ComparisonCurves[0], ComparisonCurves[1]) : "";
    }

    private static string FormatComparisonDifference(SoundInsulationResult a, SoundInsulationResult b)
    {
        var rows = new List<string>
        {
            $"A · {a.Assembly.Name} · {FormatRating(a.RwRating)}",
            $"B · {b.Assembly.Name} · {FormatRating(b.RwRating)}",
            $"B − A · Kalınlık {(b.Assembly.TotalThickness - a.Assembly.TotalThickness) * 1000:+0.0;-0.0;0.0} mm · " +
                $"Yüzey kütlesi {b.Assembly.TotalSurfaceMass - a.Assembly.TotalSurfaceMass:+0.0;-0.0;0.0} kg/m²"
        };
        if (a.RwRating is { IsValid: true } ratingA && b.RwRating is { IsValid: true } ratingB)
            rows.Add($"B − A · Rw {ratingB.Rw - (long)ratingA.Rw:+0;-0;0} dB · Ctr {ratingB.Ctr - (long)ratingA.Ctr:+0;-0;0} dB");

        var common = a.TransmissionLossValues.Where(pair => double.IsFinite(pair.Value)
            && b.TransmissionLossValues.TryGetValue(pair.Key, out var other) && double.IsFinite(other)).ToArray();
        if (common.Length > 0)
        {
            var weakestA = common.MinBy(pair => pair.Value);
            var weakestB = common.MinBy(pair => b.TransmissionLossValues[pair.Key]);
            var difference = common.MaxBy(pair => Math.Abs(b.TransmissionLossValues[pair.Key] - pair.Value));
            rows.Add($"En düşük ortak bant · A {weakestA.Key} Hz ({weakestA.Value:F1} dB) · " +
                $"B {weakestB.Key} Hz ({b.TransmissionLossValues[weakestB.Key]:F1} dB)");
            rows.Add($"En büyük bant farkı · {difference.Key} Hz · B − A " +
                $"{b.TransmissionLossValues[difference.Key] - difference.Value:+0.0;-0.0;0.0} dB");
        }
        return string.Join(Environment.NewLine, rows);
    }

    [RelayCommand]
    private async Task AddCompositeElementAsync()
    {
        var result = await CalculateCurrentAsync();
        if (_disposed || !ReferenceEquals(result, CalculationResult) || result is null) return;
        if (result.TransmissionLossValues.Count == 0)
        {
            StatusMessage = "Kompozite eklemek için geçerli bir hesap gerekli.";
            return;
        }

        AddCompositeRow(new CompositeElementViewModel(result.Assembly, 10.0,
            CompositeElementViewModel.Wall, result: result));
        TrackDocumentEdit();
    }

    private void AddCompositeRow(CompositeElementViewModel row)
    {
        row.PropertyChanged += OnCompositeChanged;
        CompositeElements.Add(row);
        CalculateComposite();
    }

    [RelayCommand]
    private void RemoveCompositeElement(CompositeElementViewModel? row)
    {
        if (row is null || !CompositeElements.Remove(row)) return;
        row.PropertyChanged -= OnCompositeChanged;
        CalculateComposite();
        TrackDocumentEdit();
    }

    private void OnCompositeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_restoring || _disposed) return;
        if (e.PropertyName == nameof(CompositeElementViewModel.AreaM2) && sender is CompositeElementViewModel member)
        {
            var index = CompositeElements.IndexOf(member);
            if (index >= 0) TrackAreaEdit(index, member.AreaM2);
            CalculateComposite();
        }
        else if (e.PropertyName == nameof(CompositeElementViewModel.Role))
            CompositeEdited();
    }

    partial void OnUseGrossWallAreaChanged(bool value) => CompositeEdited();
    partial void OnGrossWallAreaM2Changed(double value)
    {
        if (_restoring || _disposed) return;
        TrackAreaEdit(-1, value);
        CalculateComposite();
    }

    private void CompositeEdited()
    {
        if (_restoring || _disposed) return;
        TrackDocumentEdit();
        CalculateComposite();
    }

    [RelayCommand]
    private void CalculateComposite()
    {
        if (_restoring) return;
        if (CompositeElements.Count == 0)
        {
            CompositeResult = null;
            return;
        }

        var rows = CompositeElements.ToArray();
        foreach (var row in rows)
        {
            row.ShareSummary = "";
            row.IsAreaEditable = !UseGrossWallArea || row.Role != CompositeElementViewModel.Wall;
        }
        var areas = rows.Select(row => row.AreaM2).ToArray();
        if (UseGrossWallArea)
        {
            var walls = rows.Where(row => row.Role == CompositeElementViewModel.Wall).ToArray();
            if (walls.Length != 1)
            {
                CompositeResult = EmptyComposite("Brüt alan hesabında bir duvar ve varsa açıklıkları tanımlayın.");
                return;
            }

            var wallIndex = Array.IndexOf(rows, walls[0]);
            var openings = areas.Where((_, index) => index != wallIndex).Sum();
            areas[wallIndex] = GrossWallAreaM2 - openings;
            if (!double.IsFinite(areas[wallIndex]) || areas[wallIndex] <= 0)
            {
                CompositeResult = EmptyComposite("Açıklık alanlarının toplamı brüt duvar alanından küçük olmalıdır.");
                return;
            }
            walls[0].ShareSummary = $"Net alan {areas[wallIndex]:F2} m²";
        }

        var pieces = rows.Select((row, i) => new CompositeElement(row.Assembly, areas[i])
        {
            MeasuredSpectrum = row.MeasuredSpectrum,
            ComputedResult = row.Result
        }).ToList();
        if (rows.Any(row => row.Spectrum is null))
        {
            CompositeResult = EmptyComposite("Kompozit bileşenlerin eğrileri hesaplanıyor…");
            return;
        }

        // An area edit changes the energy weights. Each component spectrum remains valid.
        CompositeResult = SoundInsulationCalculator.CalculateComposite(pieces);
        if (CompositeResult.ContributionShares.TryGetValue(500, out var shares))
            for (int i = 0; i < rows.Length; i++)
                rows[i].ShareSummary = string.Join(" · ", new[]
                {
                    rows[i].ShareSummary,
                    $"500 Hz iletim payı %{100 * shares[i]:F1}"
                }.Where(value => value.Length > 0));
    }

    private static CompositeResult EmptyComposite(string warning) =>
        new([], [], RwRatingCalculator.Calculate([]), 0) { Warnings = [warning] };

    private void RefreshSavedResults()
    {
        _savedResultsCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _savedResultsCancellation = cancellation;
        var alternatives = ComparisonRows.Where(row => row.Result is null).ToArray();
        var components = CompositeElements.Where(row => row.Spectrum is null).ToArray();
        _savedResultsWork = FillSavedResultsAsync(alternatives, components, cancellation);
    }

    private async Task FillSavedResultsAsync(SoundInsulationComparisonRow[] alternatives,
        CompositeElementViewModel[] components, CancellationTokenSource cancellation)
    {
        if (alternatives.Length == 0 && components.Length == 0)
        {
            _savedResultsCancellation = null;
            cancellation.Dispose();
            return;
        }

        try
        {
            var result = await Task.Run(() => (
                Alternatives: alternatives.Select(row => SoundInsulationCalculator.Calculate(row.Assembly,
                    cancellationToken: cancellation.Token)).ToArray(),
                Components: components.Select(row => SoundInsulationCalculator.Calculate(row.Assembly,
                    cancellationToken: cancellation.Token)).ToArray()), cancellation.Token);
            if (_disposed || cancellation.IsCancellationRequested) return;
            for (int i = 0; i < alternatives.Length; i++)
                if (ComparisonRows.Contains(alternatives[i])) alternatives[i].Result = result.Alternatives[i];
            for (int i = 0; i < components.Length; i++)
                if (CompositeElements.Contains(components[i])) components[i].Result = result.Components[i];
            RefreshComparisonCurves();
            CalculateComposite();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_disposed && !cancellation.IsCancellationRequested)
                StatusMessage = $"Kayıtlı eğriler hesaplanamadı. {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_savedResultsCancellation, cancellation)) _savedResultsCancellation = null;
            cancellation.Dispose();
        }
    }
}
