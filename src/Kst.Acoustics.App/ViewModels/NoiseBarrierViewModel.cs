using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.ViewModels;

public partial class NoiseBarrierViewModel : ViewModelBase, IDisposable
{
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _restoring;
    private bool _disposed;
    private int _planEditDepth;
    private bool _planEditInvalidated;

    [ObservableProperty] private NoiseBarrierProject _project = new();
    [ObservableProperty] private NoiseBarrierProject? _sceneProject;
    [ObservableProperty] private IReadOnlyList<ReceiverPoint> _displayedReceivers = [];
    [ObservableProperty] private NoiseBarrierMaterial? _selectedMaterial;
    [ObservableProperty] private BarrierModel? _selectedBarrier;
    [ObservableProperty] private NoiseSource? _selectedSource;
    [ObservableProperty] private ReceiverPoint? _selectedReceiver;
    [ObservableProperty] private int _simulationRevision;

    public Window? DialogOwner { get; set; }
    public ObservableCollection<BarrierModel> BarrierRows { get; } = [];
    public ObservableCollection<NoiseSource> SourceRows { get; } = [];
    public ObservableCollection<NoiseBarrierMaterial> Materials { get; } = [];
    public ObservableCollection<string> ValidationWarnings { get; } = [];
    public ObservableCollection<ReceiverBandRow> SelectedReceiverBands { get; } = [];
    public SourceType[] SourceTypes { get; } = Enum.GetValues<SourceType>();
    public TrafficEmissionModel[] TrafficModels { get; } = Enum.GetValues<TrafficEmissionModel>();
    public DiffractionMethod[] DiffractionMethods { get; } = Enum.GetValues<DiffractionMethod>();

    [ObservableProperty] private string _averageNoBarrierText = "—";
    [ObservableProperty] private string _averageWithBarrierText = "—";
    [ObservableProperty] private string _averageInsertionLossText = "—";
    [ObservableProperty] private string _meanReceiverInsertionLossText = "—";
    [ObservableProperty] private string _minimumInsertionLossText = "—";
    [ObservableProperty] private string _maximumInsertionLossText = "—";
    [ObservableProperty] private string _criticalReceiverText = "—";
    [ObservableProperty] private string _minimumImprovementReceiverText = "—";

    [ObservableProperty] private string _newMaterialName = "Özel Bariyer Paneli";
    [ObservableProperty] private double _newMaterialRw = 30;
    [ObservableProperty] private double _newMaterialNrc = 0.05;
    [ObservableProperty] private double _newMaterialTl63 = 30;
    [ObservableProperty] private double _newMaterialTl125 = 30;
    [ObservableProperty] private double _newMaterialTl250 = 30;
    [ObservableProperty] private double _newMaterialTl500 = 30;
    [ObservableProperty] private double _newMaterialTl1k = 30;
    [ObservableProperty] private double _newMaterialTl2k = 30;
    [ObservableProperty] private double _newMaterialTl4k = 30;
    [ObservableProperty] private double _newMaterialTl8k = 30;
    [ObservableProperty] private double _newMaterialAlpha63 = 0.05;
    [ObservableProperty] private double _newMaterialAlpha125 = 0.05;
    [ObservableProperty] private double _newMaterialAlpha250 = 0.05;
    [ObservableProperty] private double _newMaterialAlpha500 = 0.05;
    [ObservableProperty] private double _newMaterialAlpha1k = 0.05;
    [ObservableProperty] private double _newMaterialAlpha2k = 0.05;
    [ObservableProperty] private double _newMaterialAlpha4k = 0.05;
    [ObservableProperty] private double _newMaterialAlpha8k = 0.05;
    [ObservableProperty] private string _manualMaterialCategory = "Özel";
    [ObservableProperty] private double _manualMaterialThicknessMm = 100;
    [ObservableProperty] private double _manualMaterialSurfaceMass = 35;

    public string ProjectName
    {
        get => Project.Name;
        set
        {
            if (string.Equals(Project.Name, value, StringComparison.Ordinal)) return;
            Project.Name = value ?? "";
            OnPropertyChanged();
            NoticePlanEdit();
        }
    }

    public NoiseBarrierViewModel()
    {
        _previewTimer.Tick += OnPreviewTick;
        _restoring = true;
        try
        {
            LoadMaterials();
            Project = CreateDefaultProject();
        }
        finally { _restoring = false; }

        InitializeHistory();
        InvalidateCalculation();
    }

    private NoiseBarrierProject CreateDefaultProject() => new()
    {
        Barriers =
        [
            new BarrierModel
            {
                Name = "Bariyer 1",
                MaterialId = SelectedMaterial?.Id ?? Materials.FirstOrDefault()?.Id ?? ""
            }
        ],
        Sources =
        [
            new NoiseSource
            {
                Name = "Noktasal kaynak 1", X = 0, Y = -20, Z = 0.5,
                XEnd = 25, YEnd = -20, OverallLw = 105
            }
        ]
    };

    partial void OnProjectChanged(NoiseBarrierProject? oldValue, NoiseBarrierProject newValue)
    {
        if (oldValue is not null)
            oldValue.Building.PropertyChanged -= OnEditableInputChanged;
        newValue.Building.PropertyChanged += OnEditableInputChanged;
        PopulateRows();

        OnPropertyChanged(nameof(ProjectName));
        if (!_restoring)
        {
            ResetReceiverSelection();
            NoticePlanEdit();
        }
    }

    private void PopulateRows()
    {
        foreach (var row in BarrierRows) row.PropertyChanged -= OnEditableInputChanged;
        foreach (var row in SourceRows) row.PropertyChanged -= OnEditableInputChanged;
        BarrierRows.Clear();
        SourceRows.Clear();
        foreach (var barrier in Project.Barriers)
        {
            barrier.PropertyChanged += OnEditableInputChanged;
            BarrierRows.Add(barrier);
        }
        foreach (var source in Project.Sources)
        {
            source.PropertyChanged += OnEditableInputChanged;
            SourceRows.Add(source);
        }
        SelectedBarrier = BarrierRows.FirstOrDefault();
        SelectedSource = SourceRows.FirstOrDefault();
    }

    private void OnEditableInputChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(NoiseSource.IsTraffic) or nameof(NoiseSource.IsLineLike) or nameof(NoiseSource.ShowManualLw))
            return;
        if (_planEditDepth > 0 && !_restoring)
        {
            if (!_planEditInvalidated)
            {
                _planEditInvalidated = true;
                InvalidateCalculation();
            }
            return;
        }
        NoticePlanEdit();
    }

    public void BeginPlanEdit() => _planEditDepth++;

    public void CommitPlanEdit()
    {
        if (_planEditDepth == 0 || --_planEditDepth > 0) return;
        var invalidated = _planEditInvalidated;
        _planEditInvalidated = false;
        NoticePlanEdit();
        if (invalidated && DialogOwner is not null) SchedulePreview();
    }

    internal void CommitPendingEdits()
    {
        if (_planEditDepth == 0) NoticePlanEdit();
        else
        {
            _planEditDepth = 1;
            CommitPlanEdit();
        }
    }

    [RelayCommand]
    public void NoticePlanEdit()
    {
        if (_disposed || _restoring || _planEditDepth > 0) return;
        if (TrackInputEdit())
            InvalidateCalculation();
    }

    [RelayCommand]
    public void AddBarrier()
    {
        var index = BarrierRows.Count + 1;
        AddBarrierAt(Project.Building.CenterX, Project.Building.CenterY - 5 - (index - 1) * 8);
    }

    public BarrierModel? AddBarrierAt(double centerX, double worldY)
    {
        var distance = Project.Building.CenterY - worldY;
        if (!double.IsFinite(centerX) || !double.IsFinite(distance) || distance <= 0)
        {
            CalculationStatus = "Bariyeri cephenin kaynak tarafına yerleştirin.";
            return null;
        }

        var barrier = new BarrierModel
        {
            Name = $"Bariyer {NextNameNumber(BarrierRows.Select(row => row.Name), "Bariyer")}",
            DistanceFromBuilding = distance, CenterX = centerX, BaseZ = Project.Building.BaseZ,
            MaterialId = SelectedMaterial?.Id ?? ""
        };
        AttachBarrier(barrier);
        return barrier;
    }

    private void AttachBarrier(BarrierModel barrier)
    {
        Project.Barriers.Add(barrier);
        barrier.PropertyChanged += OnEditableInputChanged;
        BarrierRows.Add(barrier);
        SelectedBarrier = barrier;
        NoticePlanEdit();
    }

    [RelayCommand]
    public void RemoveBarrier(BarrierModel? barrier)
    {
        barrier ??= SelectedBarrier;
        if (barrier is null || !Project.Barriers.Remove(barrier)) return;
        barrier.PropertyChanged -= OnEditableInputChanged;
        BarrierRows.Remove(barrier);
        if (ReferenceEquals(SelectedBarrier, barrier)) SelectedBarrier = BarrierRows.LastOrDefault();
        NoticePlanEdit();
    }

    [RelayCommand]
    public void AddSource() => AddSourceAt(Project.Building.CenterX, Project.Building.CenterY - 25, SourceType.Point);

    public NoiseSource? AddSourceAt(double worldX, double worldY, SourceType type, double? endX = null, double? endY = null)
    {
        if (!double.IsFinite(worldX) || !double.IsFinite(worldY)
            || endX is { } x && !double.IsFinite(x) || endY is { } y && !double.IsFinite(y))
            return null;

        var source = new NoiseSource
        {
            Name = $"Kaynak {NextNameNumber(SourceRows.Select(row => row.Name), "Kaynak")}",
            Type = type,
            X = worldX, Y = worldY, Z = Project.Building.BaseZ + 0.5,
            XEnd = endX ?? worldX + 25, YEnd = endY ?? worldY
        };
        AttachSource(source);
        return source;
    }

    private void AttachSource(NoiseSource source)
    {
        Project.Sources.Add(source);
        source.PropertyChanged += OnEditableInputChanged;
        SourceRows.Add(source);
        SelectedSource = source;
        NoticePlanEdit();
    }

    [RelayCommand]
    public void RemoveSource(NoiseSource? source)
    {
        source ??= SelectedSource;
        if (source is null || !Project.Sources.Remove(source)) return;
        source.PropertyChanged -= OnEditableInputChanged;
        SourceRows.Remove(source);
        if (ReferenceEquals(SelectedSource, source)) SelectedSource = SourceRows.LastOrDefault();
        NoticePlanEdit();
    }

    [RelayCommand]
    private void SuggestLineEnd(NoiseSource? source)
    {
        source ??= SelectedSource;
        if (source is null || !source.IsLineLike || !SourceRows.Contains(source)
            || !double.IsFinite(source.X) || !double.IsFinite(source.Y)) return;

        BeginPlanEdit();
        try
        {
            source.XEnd = source.X + 25;
            source.YEnd = source.Y;
        }
        finally { CommitPlanEdit(); }
    }

    [RelayCommand]
    private void ApplyMaterialToBarrier(BarrierModel? barrier)
    {
        barrier ??= SelectedBarrier;
        if (barrier is not null && SelectedMaterial is { } material)
            SetBarrierMaterial(barrier, material);
    }

    internal void SetBarrierMaterial(BarrierModel barrier, NoiseBarrierMaterial material)
    {
        if (!_restoring && BarrierRows.Contains(barrier) && Materials.Contains(material))
            barrier.MaterialId = material.Id;
    }

    [RelayCommand]
    private void FillManualBands()
    {
        NewMaterialTl63 = NewMaterialTl125 = NewMaterialTl250 = NewMaterialTl500 = NewMaterialRw;
        NewMaterialTl1k = NewMaterialTl2k = NewMaterialTl4k = NewMaterialTl8k = NewMaterialRw;
        NewMaterialAlpha63 = NewMaterialAlpha125 = NewMaterialAlpha250 = NewMaterialAlpha500 = NewMaterialNrc;
        NewMaterialAlpha1k = NewMaterialAlpha2k = NewMaterialAlpha4k = NewMaterialAlpha8k = NewMaterialNrc;
        ManualUseBandValues = true;
    }

    private static int NextNameNumber(IEnumerable<string> names, string prefix)
    {
        var known = names.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        int number = 1;
        while (known.Contains($"{prefix} {number}")) number++;
        return number;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewTimer.Stop();
        _previewTimer.Tick -= OnPreviewTick;
        StopCalculation();
        Project.Building.PropertyChanged -= OnEditableInputChanged;
        foreach (var row in BarrierRows) row.PropertyChanged -= OnEditableInputChanged;
        foreach (var row in SourceRows) row.PropertyChanged -= OnEditableInputChanged;
    }
}

public sealed record ReceiverBandRow(double FrequencyHz, double NoBarrierDb, double WithBarrierDb, double InsertionLossDb);
