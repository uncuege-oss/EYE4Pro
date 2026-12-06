using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.App.Views;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.ViewModels;

public partial class NoiseBarrierViewModel
{
    private static readonly JsonSerializerOptions HistoryJson = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private readonly Stack<DocumentState> _undo = new();
    private readonly Stack<DocumentState> _redo = new();
    private DocumentState? _currentEdit;
    private string? _savedFingerprint;
    private bool _confirmingDeparture;
    private sealed record DocumentState(NoiseBarrierProject Draft, string Fingerprint);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DocumentTitle))]
    private bool _isDirty;

    public string DocumentTitle => $"Ses Bariyeri ve Çevresel Gürültü · {Project.Name}{(IsDirty ? " *" : "")}";
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    private void InitializeHistory()
    {
        _undo.Clear();
        _redo.Clear();
        var fingerprint = CaptureFileInputFingerprint();
        _currentEdit = new(CaptureProjectInputs(), fingerprint);
        _savedFingerprint = fingerprint;
        RefreshDocumentStatus();
    }

    private bool TrackInputEdit()
    {
        string fingerprint = CaptureFileInputFingerprint();
        if (string.Equals(fingerprint, _currentEdit?.Fingerprint, StringComparison.Ordinal)) return false;

        if (_currentEdit is { } previous)
        {
            _undo.Push(previous);
            if (_undo.Count > 60)
            {
                var newest = _undo.Take(60).Reverse().ToArray();
                _undo.Clear();
                foreach (var edit in newest) _undo.Push(edit);
            }
        }
        _redo.Clear();
        _currentEdit = new(CaptureProjectInputs(), fingerprint);
        RefreshDocumentStatus();
        return true;
    }

    private void RefreshDocumentStatus()
    {
        IsDirty = !string.Equals(_currentEdit?.Fingerprint, _savedFingerprint, StringComparison.Ordinal);
        OnPropertyChanged(nameof(DocumentTitle));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    internal void MarkSaved(string fingerprint)
    {
        if (_disposed) return;
        NoticePlanEdit();
        _savedFingerprint = fingerprint;
        RefreshDocumentStatus();
    }

    internal string CaptureFileInputFingerprint() => JsonSerializer.Serialize(new
    {
        Project.Name,
        Project.CreatedAt,
        Project.Building,
        Project.Barriers,
        Project.Sources,
        DisabledReceivers = Project.Receivers.Where(r => !r.IsEnabled).OrderBy(r => r.X).ThenBy(r => r.Y).ThenBy(r => r.Z)
            .Select(r => PointKey(r)).Select(position => new { position.X, position.Y, position.Z }),
        UsedMaterials = GetAssignedMaterials(),
        Project.Method,
        Project.AirTemperature,
        Project.RelativeHumidity,
        Project.GroundAbsorption,
        Project.EnableFacadeReflections,
        Project.FacadeReflectionCoefficient,
        Project.BarrierReflectionCoefficient,
        Project.MaxReflectionOrder
    }, HistoryJson);

    public NoiseBarrierProject CaptureProjectInputs() => CloneProjectInputs(Project, GetAssignedMaterials());

    private IEnumerable<NoiseBarrierMaterial> GetAssignedMaterials()
    {
        var assigned = Project.Barriers.Select(b => b.MaterialId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Materials.Where(m => assigned.Contains(m.Id)).OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase);
    }

    private static NoiseBarrierProject CloneProjectInputs(NoiseBarrierProject input, IEnumerable<NoiseBarrierMaterial> assigned) =>
        new()
        {
            Name = input.Name,
            CreatedAt = input.CreatedAt,
            Building = CloneBuilding(input.Building),
            Barriers = input.Barriers.Select(CloneBarrier).ToList(),
            Sources = input.Sources.Select(CloneSource).ToList(),
            Receivers = input.Receivers.Select(CloneReceiverPosition).ToList(),
            EmbeddedMaterials = assigned.Select(m => m.Copy()).ToList(),
            Method = input.Method,
            AirTemperature = input.AirTemperature,
            RelativeHumidity = input.RelativeHumidity,
            GroundAbsorption = input.GroundAbsorption,
            EnableFacadeReflections = input.EnableFacadeReflections,
            FacadeReflectionCoefficient = input.FacadeReflectionCoefficient,
            BarrierReflectionCoefficient = input.BarrierReflectionCoefficient,
            MaxReflectionOrder = input.MaxReflectionOrder
        };

    private static BuildingModel CloneBuilding(BuildingModel building) => new()
    {
        Width = building.Width, Depth = building.Depth, Height = building.Height, FloorHeight = building.FloorHeight,
        FacadeGridColumns = building.FacadeGridColumns, FacadeGridRows = building.FacadeGridRows,
        FacadeReceiverOffset = building.FacadeReceiverOffset, CenterX = building.CenterX, CenterY = building.CenterY,
        BaseZ = building.BaseZ
    };

    private static BarrierModel CloneBarrier(BarrierModel barrier) => new()
    {
        Name = barrier.Name, Length = barrier.Length, Height = barrier.Height,
        DistanceFromBuilding = barrier.DistanceFromBuilding, CenterX = barrier.CenterX, BaseZ = barrier.BaseZ,
        MaterialId = barrier.MaterialId, IsEnabled = barrier.IsEnabled,
        HasAbsorptiveSourceSide = barrier.HasAbsorptiveSourceSide, HasAbsorptiveReceiverSide = barrier.HasAbsorptiveReceiverSide
    };

    private static NoiseSource CloneSource(NoiseSource source) => new()
    {
        Name = source.Name, IsEnabled = source.IsEnabled, Type = source.Type,
        X = source.X, Y = source.Y, Z = source.Z, XEnd = source.XEnd, YEnd = source.YEnd,
        Lw = source.Lw is { } bands ? new Dictionary<double, double>(bands) : null!,
        OverallLw = source.OverallLw, TrafficFlowVehiclesPerHour = source.TrafficFlowVehiclesPerHour,
        AverageSpeedKmh = source.AverageSpeedKmh, HeavyVehiclePercent = source.HeavyVehiclePercent,
        TrafficModel = source.TrafficModel
    };

    private static ReceiverPoint CloneReceiverPosition(ReceiverPoint receiver) => new()
    {
        Id = receiver.Id, X = receiver.X, Y = receiver.Y, Z = receiver.Z,
        FloorIndex = receiver.FloorIndex, IsEnabled = receiver.IsEnabled
    };

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (_currentEdit is not { } current || !_undo.TryPop(out var previous)) return;
        _redo.Push(current);
        RestoreEdit(previous);
        FileStatusText = "Son değişiklik geri alındı.";
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (_currentEdit is not { } current || !_redo.TryPop(out var next)) return;
        _undo.Push(current);
        RestoreEdit(next);
        FileStatusText = "Değişiklik yeniden uygulandı.";
    }

    private void RestoreEdit(DocumentState state)
    {
        _restoring = true;
        try
        {
            Project = CloneProjectInputs(state.Draft, state.Draft.EmbeddedMaterials);
            var restored = state.Draft.EmbeddedMaterials;
            var restoreIds = restored.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            ApplyLibraryCatalogChange(Materials.Where(m => !restoreIds.Contains(m.Id)).Concat(restored).ToArray(), SelectedMaterial?.Id);
        }
        finally { _restoring = false; }
        _currentEdit = state;
        RefreshDocumentStatus();
        InvalidateCalculation();
    }

    internal void CommitLoadedProject(NoiseBarrierProject project, IReadOnlyList<NoiseBarrierMaterial> scopedMaterials,
        string? path)
    {
        if (_disposed) return;
        _currentProjectPath = path;
        _restoring = true;
        try
        {
            Project = CloneProjectInputs(project, project.EmbeddedMaterials);
            foreach (var barrier in Project.Barriers)
            {
                var material = scopedMaterials.FirstOrDefault(entry => string.Equals(entry.Id, barrier.MaterialId, StringComparison.OrdinalIgnoreCase));
                if (material is not null) barrier.MaterialId = material.Id;
            }
            ApplyLibraryCatalogChange(scopedMaterials, Project.Barriers.FirstOrDefault()?.MaterialId);
            ResetReceiverSelection();
            OnDocumentReplaced();
        }
        finally { _restoring = false; }

        InitializeHistory();
        InvalidateCalculation();
    }

    partial void OnDocumentReplaced();

    internal void ApplyLibraryCatalogChange(IReadOnlyList<NoiseBarrierMaterial> catalog, string? selectedId)
    {
        var restoreInProgress = _restoring;
        _restoring = true;
        try
        {
            var staged = catalog.Select(material => material.Copy()).ToArray();
            Materials.Clear();
            foreach (var material in staged) Materials.Add(material);
            SelectedMaterial = Materials.FirstOrDefault(m => string.Equals(m.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? Materials.FirstOrDefault();
            foreach (var barrier in BarrierRows) barrier.RefreshMaterialSelection();
        }
        finally { _restoring = restoreInProgress; }
        NoticePlanEdit();
    }

    [RelayCommand]
    private Task NewProjectAsync() => WithDocumentOperationAsync(NewProjectCoreAsync);

    private async Task NewProjectCoreAsync()
    {
        if (!await ConfirmLeaveAsync() || _disposed) return;

        _restoring = true;
        try
        {
            LoadMaterials();
            Project = CreateDefaultProject();
            _currentProjectPath = null;
            ResetReceiverSelection();
            OnDocumentReplaced();
        }
        finally { _restoring = false; }

        InitializeHistory();
        InvalidateCalculation();
        FileStatusText = "Yeni proje oluşturuldu.";
    }

    public async Task<bool> ConfirmLeaveAsync()
    {
        CommitPendingEdits();
        if (_disposed || _confirmingDeparture) return false;
        if (!IsDirty) return true;
        if (DialogOwner is not { } owner) return false;
        _confirmingDeparture = true;
        try
        {
            var choice = await PanelDecision.Ask(owner, "Ses bariyeri projesi",
                $"{Project.Name} projesinde kaydedilmemiş değişiklikler var.",
                "Kaydet", "Kaydetmeden devam et", "Vazgeç");
            return choice == 2 || (choice == 1 && await SaveProjectCoreAsync() && !IsDirty);
        }
        finally { _confirmingDeparture = false; }
    }
}
