using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.ViewModels;

public partial class NoiseBarrierViewModel
{
    private readonly NoiseBarrierGeometryCache _geometryCache = new();
    private CancellationTokenSource? _solveCancellation;
    private Task<NoiseBarrierProject?>? _pendingSolve;
    private NoiseBarrierProject? _fullResult;
    private bool _pendingIsPreview;
    private int _solveRevision;
    private bool _updatingSelection;
    private bool _hasShownReceivers;
    private (double X, double Y, double Z)? _receiverLocation;

    [ObservableProperty] private bool _isCalculating;
    [ObservableProperty] private bool _hasFullResult;
    [ObservableProperty] private string _calculationStatus = "Önizleme bekliyor…";

    private static (double X, double Y, double Z) PointKey(ReceiverPoint receiver) =>
        (Math.Round(receiver.X, 7), Math.Round(receiver.Y, 7), Math.Round(receiver.Z, 7));

    private void InvalidateCalculation()
    {
        StopCalculation();
        _fullResult = null;
        if (Project.Receivers.Any(receiver => receiver.LevelNoBarrier.Count > 0 || receiver.LevelWithBarrier.Count > 0))
            Project.Receivers = Project.Receivers.Select(CloneReceiverPosition).ToList();
        Project.ValidationWarnings.Clear();
        HasFullResult = false;
        CalculationStatus = "Önizleme bekliyor…";
        IsCalculating = false;
        ShowScene(Project.Building, [], preserveLocation: true);
        UpdateSummary([]);
        ValidationWarnings.Clear();
        ShowLibraryWarning();
        if (DialogOwner is not null && _planEditDepth == 0) _previewTimer.Start();
    }

    private void StopCalculation()
    {
        _previewTimer.Stop();
        _solveRevision++;
        var previous = Interlocked.Exchange(ref _solveCancellation, null);
        try { previous?.Cancel(); } catch (ObjectDisposedException) { }
        _pendingSolve = null;
    }

    public void SchedulePreview()
    {
        if (!_disposed && _planEditDepth == 0 && _fullResult is null && _pendingSolve is null)
        {
            _previewTimer.Stop();
            _previewTimer.Start();
        }
    }

    private async void OnPreviewTick(object? sender, EventArgs args)
    {
        _previewTimer.Stop();
        await StartCalculationAsync(preview: true);
    }

    [RelayCommand]
    private async Task UpdateSimulationAsync() => await EnsureFullResultAsync();

    [RelayCommand]
    private async Task CalculateAsync() => await EnsureFullResultAsync();

    public Task<NoiseBarrierProject?> EnsureFullResultAsync()
    {
        NoticePlanEdit();
        return StartCalculationAsync(preview: false);
    }

    private Task<NoiseBarrierProject?> StartCalculationAsync(bool preview)
    {
        if (_disposed || _planEditInvalidated) return Task.FromResult<NoiseBarrierProject?>(null);
        if (_fullResult is { } complete) return Task.FromResult<NoiseBarrierProject?>(complete);
        if (_pendingSolve is { IsCompleted: false } pending && (preview || !_pendingIsPreview))
            return pending;

        StopCalculation();
        int revision = _solveRevision;
        var cancellation = new CancellationTokenSource();
        _solveCancellation = cancellation;
        _pendingIsPreview = preview;
        IsCalculating = true;
        CalculationStatus = preview ? "Önizleme hesaplanıyor…" : "Tam hesap sürüyor…";
        var project = CaptureProjectInputs();
        return _pendingSolve = RunCalculationAsync(project, preview, revision, cancellation);
    }

    private async Task<NoiseBarrierProject?> RunCalculationAsync(NoiseBarrierProject snapshot, bool preview,
        int revision, CancellationTokenSource cancellation)
    {
        try
        {
            var convergence = await Task.Run(() => CalculateSnapshot(snapshot, preview, cancellation.Token), cancellation.Token);
            if (_disposed || cancellation.IsCancellationRequested || revision != _solveRevision) return null;
            PublishCalculation(snapshot, preview, convergence);
            return snapshot;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return null; }
        catch (Exception ex)
        {
            if (!_disposed && revision == _solveRevision)
                CalculationStatus = $"Hesap tamamlanamadı. {ex.Message}";
            return null;
        }
        finally
        {
            if (ReferenceEquals(Interlocked.CompareExchange(ref _solveCancellation, null, cancellation), cancellation))
                IsCalculating = false;
            cancellation.Dispose();
        }
    }

    // Synchronous entry point retained for callers performing their own off-UI orchestration and regression probes.
    public void UpdateSimulation()
    {
        if (_disposed || _planEditInvalidated) return;
        if (!BarrierRows.SequenceEqual(Project.Barriers) || !SourceRows.SequenceEqual(Project.Sources))
            PopulateRows();
        NoticePlanEdit();
        StopCalculation();
        IsCalculating = false;
        var snapshot = CaptureProjectInputs();
        var convergence = CalculateSnapshot(snapshot, false, CancellationToken.None);
        PublishCalculation(snapshot, false, convergence);
    }

    [RelayCommand]
    private void CancelCalculation()
    {
        StopCalculation();
        IsCalculating = false;
        CalculationStatus = "Hesap iptal edildi.";
    }

    private NoiseBarrierLineConvergence? CalculateSnapshot(NoiseBarrierProject snapshot, bool preview, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var engine = new NoiseBarrierEngine(snapshot, snapshot.EmbeddedMaterials, _geometryCache);
        engine.GenerateReceivers();
        if (!preview) return engine.RunConvergedSimulation(token);
        SamplePreviewGrid(snapshot);
        engine.RunSimulation(token);
        return null;
    }

    private static void SamplePreviewGrid(NoiseBarrierProject snapshot)
    {
        var building = snapshot.Building;
        int columns = building.FacadeGridColumns;
        int rows = building.FacadeGridRows;
        if (columns <= 0 || rows <= 0 || snapshot.Receivers.Count == 0
            || snapshot.Receivers.Count != (long)columns * rows || (columns <= 8 && rows <= 6))
            return;

        var selectedColumns = IndexSample(columns, 8);
        var selectedRows = IndexSample(rows, 6);
        snapshot.Receivers = selectedRows.SelectMany(row => selectedColumns
            .Select(column => snapshot.Receivers[row * columns + column])).ToList();
        building.FacadeGridColumns = selectedColumns.Length;
        building.FacadeGridRows = selectedRows.Length;
    }

    private static int[] IndexSample(int count, int limit)
    {
        if (count <= limit) return Enumerable.Range(0, count).ToArray();
        return Enumerable.Range(0, limit).Select(index => (int)Math.Round(index * (count - 1d) / (limit - 1))).ToArray();
    }

    private void PublishCalculation(NoiseBarrierProject result, bool preview, NoiseBarrierLineConvergence? convergence)
    {
        if (!preview)
        {
            _fullResult = result;
            var gridLocations = result.Receivers.Select(PointKey).ToHashSet();
            var disabledOutsideGrid = Project.Receivers.Where(receiver => !receiver.IsEnabled && !gridLocations.Contains(PointKey(receiver)));
            Project.Receivers = result.Receivers.Select(CloneReceiverWithResult)
                .Concat(disabledOutsideGrid.Select(CloneReceiverPosition)).ToList();
        }

        Project.ValidationWarnings = result.ValidationWarnings.ToList();
        bool anyResults = result.Receivers.Any(receiver => receiver.HasResult);
        HasFullResult = !preview && anyResults;
        CalculationStatus = !anyResults ? "Hesaplanabilir alıcı sonucu yok."
            : preview ? $"Önizleme · {result.Receivers.Count} alıcı"
            : $"Tam hesap hazır · {result.Receivers.Count} alıcı";
        if (convergence is { } line)
        {
            string step = line.MaximumSegmentLength.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
            CalculationStatus += line.Status switch
            {
                NoiseBarrierLineConvergenceStatus.Converged => $" · Çizgisel kaynaklar {step} m adımda yakınsadı",
                NoiseBarrierLineConvergenceStatus.AlreadyAtMinimumStep => $" · Çizgisel kaynak adımı ≤ {step} m",
                NoiseBarrierLineConvergenceStatus.WorkLimit or NoiseBarrierLineConvergenceStatus.ResolutionLimit =>
                    $" · {step} m adımda çizgisel kaynak yakınsaması doğrulanamadı",
                _ => ""
            };
        }
        ShowScene(result.Building, result.Receivers, preserveLocation: preview);
        UpdateSummary(result.Receivers);
        UpdateWarnings();
        SimulationRevision++;
    }

    private static ReceiverPoint CloneReceiverWithResult(ReceiverPoint original)
    {
        var receiver = CloneReceiverPosition(original);
        receiver.LevelNoBarrier = new(original.LevelNoBarrier);
        receiver.LevelWithBarrier = new(original.LevelWithBarrier);
        receiver.TotalDbANoBarrier = original.TotalDbANoBarrier;
        receiver.TotalDbAWithBarrier = original.TotalDbAWithBarrier;
        receiver.InsertionLoss = original.InsertionLoss;
        return receiver;
    }

    private void ShowScene(BuildingModel building, IReadOnlyList<ReceiverPoint> receivers, bool preserveLocation)
    {
        var previouslySelected = _receiverLocation;
        _updatingSelection = true;
        try
        {
            SceneProject = new NoiseBarrierProject
            {
                Building = CloneBuilding(building),
                Barriers = Project.Barriers,
                Sources = Project.Sources,
                Receivers = receivers.ToList()
            };
            DisplayedReceivers = receivers;
            SelectedReceiver = previouslySelected is { } location
                ? receivers.FirstOrDefault(receiver => PointKey(receiver) == location)
                : !_hasShownReceivers ? receivers.FirstOrDefault(receiver => receiver.IsEnabled) : null;

            if (SelectedReceiver is { } selected) _receiverLocation = PointKey(selected);
            else if (!preserveLocation) _receiverLocation = null;
            _hasShownReceivers |= receivers.Count > 0;
        }
        finally { _updatingSelection = false; }
        UpdateSelectedReceiverBands();
    }

    private void ResetReceiverSelection()
    {
        _hasShownReceivers = false;
        _receiverLocation = null;
    }

    partial void OnSelectedReceiverChanged(ReceiverPoint? value)
    {
        if (_updatingSelection) return;
        _receiverLocation = value is null ? null : PointKey(value);
        UpdateSelectedReceiverBands();
    }

    [RelayCommand]
    private void SetReceiverEnabled(ReceiverPoint? receiver)
    {
        receiver ??= SelectedReceiver;
        if (receiver is null) return;
        SetReceiverEnabled(receiver, !receiver.IsEnabled);
    }

    public void SetReceiverEnabled(ReceiverPoint receiver, bool enabled)
    {
        var location = PointKey(receiver);
        var editable = Project.Receivers.FirstOrDefault(candidate => PointKey(candidate) == location);
        if (editable is null)
        {
            editable = CloneReceiverPosition(receiver);
            Project.Receivers.Add(editable);
        }

        if (editable.IsEnabled == enabled) return;
        editable.IsEnabled = enabled;
        NoticePlanEdit();
    }

    private void UpdateSummary(IEnumerable<ReceiverPoint> receivers)
    {
        var available = receivers.Where(receiver => receiver.HasResult).ToArray();
        if (available.Length == 0)
        {
            AverageNoBarrierText = AverageWithBarrierText = AverageInsertionLossText = MeanReceiverInsertionLossText =
                MinimumInsertionLossText = MaximumInsertionLossText = CriticalReceiverText = MinimumImprovementReceiverText = "—";
            return;
        }

        double noBarrier = EnergyAverage(available.Select(receiver => receiver.TotalDbANoBarrier));
        double withBarrier = EnergyAverage(available.Select(receiver => receiver.TotalDbAWithBarrier));
        var highestResidual = available.MaxBy(receiver => receiver.TotalDbAWithBarrier)!;
        var leastImprovement = available.MinBy(receiver => receiver.InsertionLoss)!;
        AverageNoBarrierText = $"{noBarrier:F1} dB(A)";
        AverageWithBarrierText = $"{withBarrier:F1} dB(A)";
        AverageInsertionLossText = $"{noBarrier - withBarrier:F1} dB";
        MeanReceiverInsertionLossText = $"{available.Average(receiver => receiver.InsertionLoss):F1} dB";
        MinimumInsertionLossText = $"{leastImprovement.InsertionLoss:F1} dB";
        MaximumInsertionLossText = $"{available.Max(receiver => receiver.InsertionLoss):F1} dB";
        CriticalReceiverText = $"R{highestResidual.Id} / Kat {highestResidual.FloorNumber} / {highestResidual.TotalDbAWithBarrier:F1} dB(A)";
        MinimumImprovementReceiverText = $"R{leastImprovement.Id} / Kat {leastImprovement.FloorNumber} / {leastImprovement.InsertionLoss:F1} dB";
    }

    private void UpdateSelectedReceiverBands()
    {
        SelectedReceiverBands.Clear();
        if (SelectedReceiver is not { HasResult: true } receiver) return;

        foreach (double frequency in NoiseBarrierEngine.OctaveBands)
            if (receiver.LevelNoBarrier.TryGetValue(frequency, out var without) &&
                receiver.LevelWithBarrier.TryGetValue(frequency, out var with))
                SelectedReceiverBands.Add(new(frequency, without, with, without - with));
    }

    private void UpdateWarnings()
    {
        ValidationWarnings.Clear();
        ShowLibraryWarning();
        foreach (var warning in Project.ValidationWarnings.Distinct())
            ValidationWarnings.Add(warning);
    }

    private void ShowLibraryWarning()
    {
        if (!string.IsNullOrWhiteSpace(NoiseBarrierLibraryService.LastError))
            ValidationWarnings.Add($"Malzeme kütüphanesi uyarısı: {NoiseBarrierLibraryService.LastError}");
    }

    private static double EnergyAverage(IEnumerable<double> levels)
    {
        var values = levels.ToArray();
        double maximum = values.Max();
        return maximum + 10 * Math.Log10(values.Average(level => Math.Pow(10, (level - maximum) / 10)));
    }
}
