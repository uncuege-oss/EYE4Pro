using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.RoomModes;
using Kst.Acoustics.Core.RoomModes.Diffusers;

namespace Kst.Acoustics.App.ViewModels;

public partial class RoomModesViewModel : ViewModelBase, IDisposable
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LengthX))] private double? _lengthXInput = 5;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LengthY))] private double? _lengthYInput = 4;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LengthZ))] private double? _lengthZInput = 3;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Temperature))] private double? _temperatureInput = 20;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MaxFrequency))] private double? _maxFrequencyInput = 500;
    [ObservableProperty] private double? _rt60;
    [ObservableProperty] private RoomModeResult? _result;
    [ObservableProperty] private List<PressurePoint> _pressurePoints = [];
    [ObservableProperty] private string _pressureSamplingNotice = "";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _isCalculating;
    [ObservableProperty] private bool _hasCurrentResult;

    public double LengthX { get => LengthXInput ?? double.NaN; set => LengthXInput = value; }
    public double LengthY { get => LengthYInput ?? double.NaN; set => LengthYInput = value; }
    public double LengthZ { get => LengthZInput ?? double.NaN; set => LengthZInput = value; }
    public double Temperature { get => TemperatureInput ?? double.NaN; set => TemperatureInput = value; }
    public double MaxFrequency { get => MaxFrequencyInput ?? double.NaN; set => MaxFrequencyInput = value; }
    public bool HasValidRoomInputs => RoomInputError is null;
    public bool IsDisposed { get; private set; }
    public int InputRevision { get; private set; }
    public Window? DialogOwner { get; set; }
    public Action? RequestClose { get; set; }
    public (int X, int Y, int Z)? SelectedIndices => _preferredMode;
    public string RoomSummary => !HasCurrentResult || Result is not { } result ? "—" :
        $"{result.Modes.Count:N0} mod   ·   c = {result.SpeedOfSound:F2} m/s   ·   Schroeder {result.SchroederFrequency:F1} Hz";
    public string ReverberationSummary => !HasCurrentResult || Result is not { } result ? "" :
        $"RT60 {result.EffectiveRT60:G5} s · {(result.IsRT60Estimated ? "hacimden tahmin" : "kullanıcı girdisi")}";

    private string? RoomInputError =>
        LengthXInput is not (>= 0.1 and <= 100) ? "Uzunluk için 0,1–100 m arasında bir değer girin." :
        LengthYInput is not (>= 0.1 and <= 100) ? "Genişlik için 0,1–100 m arasında bir değer girin." :
        LengthZInput is not (>= 0.1 and <= 100) ? "Yükseklik için 0,1–100 m arasında bir değer girin." :
        TemperatureInput is not (>= -50 and <= 100) ? "Sıcaklık için −50 ile 100 °C arasında bir değer girin." :
        MaxFrequencyInput is not (>= 0.01 and <= 2000) ? "Üst frekans için 0,01–2000 Hz arasında bir değer girin." :
        Rt60.HasValue && Rt60 is not (>= 0 and <= 10) ? "RT60 için 0–10 s arasında bir değer girin veya alanı boş bırakın." : null;

    private CancellationTokenSource? _roomCancellation;
    private Task<bool>? _roomTask;
    private RoomModeInput? _lastInput;
    private RoomModeResult? _lastValidResult;
    private (int X, int Y, int Z)? _preferredMode;
    private bool _batching;
    private bool _publishing;
    private int _roomGeneration;

    public RoomModesViewModel() => Calculate();

    partial void OnLengthXInputChanged(double? value) => RoomEdited();
    partial void OnLengthYInputChanged(double? value) => RoomEdited();
    partial void OnLengthZInputChanged(double? value) => RoomEdited();
    partial void OnTemperatureInputChanged(double? value) => RoomEdited();
    partial void OnMaxFrequencyInputChanged(double? value) => RoomEdited();
    partial void OnRt60Changed(double? value) => RoomEdited();

    public void ApplyInputChanges(Action edits, (int X, int Y, int Z)? selectedIndices = null)
    {
        ArgumentNullException.ThrowIfNull(edits);
        _batching = true;
        try
        {
            edits();
            _preferredMode = selectedIndices;
        }
        finally
        {
            _batching = false;
            RoomEdited();
        }
    }

    private void RoomEdited()
    {
        if (_batching || IsDisposed) return;
        InputRevision++;
        CalculateCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasValidRoomInputs));
        QueueCalculation(debounce: true);
    }

    private RoomModeInput CaptureInput() => new()
    {
        LengthX = LengthX, LengthY = LengthY, LengthZ = LengthZ,
        Temperature = Temperature, MaxFrequency = MaxFrequency, RT60 = Rt60
    };

    private static bool SameGeometry(RoomModeInput? first, RoomModeInput second) => first != null &&
        first.LengthX == second.LengthX && first.LengthY == second.LengthY && first.LengthZ == second.LengthZ &&
        first.Temperature == second.Temperature && first.MaxFrequency == second.MaxFrequency;

    private void StopRoomWork()
    {
        _roomGeneration++;
        _roomCancellation?.Cancel();
        _roomCancellation = null;
        _roomTask = null;
        StopFilterWork();
    }

    private void ClearRoom()
    {
        _publishing = true;
        try
        {
            HasCurrentResult = false;
            Result = null;
            SetMode(null);
            ClearModeList();
            PressurePoints = [];
            PressureSamplingNotice = "";
        }
        finally { _publishing = false; }
        CalculateDiffuser();
        NotifyRoomSummary();
    }

    private void QueueCalculation(bool debounce)
    {
        StopRoomWork();
        ClearRoom();
        if (RoomInputError is { } error)
        {
            IsCalculating = false;
            StatusMessage = error;
            return;
        }
        IsCalculating = true;
        StatusMessage = "Oda modları hesaplanıyor…";
        var source = new CancellationTokenSource();
        _roomCancellation = source;
        _roomTask = ComputeRoomAsync(CaptureInput(), _roomGeneration, source, debounce);
    }

    private async Task<bool> ComputeRoomAsync(RoomModeInput input, int generation, CancellationTokenSource source, bool debounce)
    {
        try
        {
            if (debounce) await Task.Delay(160, source.Token);
            var previous = _lastValidResult;
            bool reuse = previous != null && SameGeometry(_lastInput, input);
            var output = await Task.Run(() =>
            {
                var result = reuse ? RoomModeCalculator.UpdateReverberation(input, previous!) :
                    RoomModeCalculator.Calculate(input, source.Token);
                return (result, bands: reuse ? _lastDistribution : CountBands(result.Modes, source.Token));
            }, source.Token);
            if (generation != _roomGeneration || source.IsCancellationRequested || IsDisposed) return false;
            PublishRoom(input, output.result, output.bands);
            return HasCurrentResult;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            if (generation == _roomGeneration && !IsDisposed)
                StatusMessage = $"Oda hesabı tamamlanamadı. {ex.Message}";
            return false;
        }
        finally
        {
            if (_roomCancellation == source)
            {
                _roomCancellation = null;
                IsCalculating = false;
            }
            source.Dispose();
        }
    }

    public Task<bool> EnsureCurrentResultAsync()
    {
        if (IsDisposed || !HasValidRoomInputs) return Task.FromResult(false);
        if (HasCurrentResult) return Task.FromResult(true);
        if (_roomTask is not null) return _roomTask;
        QueueCalculation(debounce: false);
        return _roomTask ?? Task.FromResult(false);
    }

    [RelayCommand(CanExecute = nameof(HasValidRoomInputs))]
    private async Task CalculateAsync() => await EnsureCurrentResultAsync();

    // Compatibility entry point for synchronous callers. Window edits and commands use the cancellable path above.
    public void Calculate()
    {
        if (IsDisposed) return;
        StopRoomWork();
        ClearRoom();
        IsCalculating = false;
        if (RoomInputError is { } error) { StatusMessage = error; return; }
        var input = CaptureInput();
        bool reuse = _lastValidResult != null && SameGeometry(_lastInput, input);
        var result = reuse ? RoomModeCalculator.UpdateReverberation(input, _lastValidResult!) : RoomModeCalculator.Calculate(input);
        PublishRoom(input, result, reuse ? _lastDistribution : CountBands(result.Modes, default));
    }

    [RelayCommand]
    private void CancelCalculation()
    {
        if (!IsCalculating) return;
        StopRoomWork();
        IsCalculating = false;
        StatusMessage = "Hesap iptal edildi.";
    }

    private void PublishRoom(RoomModeInput input, RoomModeResult result, IReadOnlyList<ModeBandCount> distribution)
    {
        _publishing = true;
        try
        {
            Result = result;
            HasCurrentResult = result.IsValid;
            StatusMessage = result.Warnings.Count > 0 ? string.Join(" ", result.Warnings) :
                result.Modes.Count == 0 ? "Seçilen frekans aralığında oda modu yok." : "Hesap tamamlandı.";
            if (HasCurrentResult)
            {
                _lastInput = input;
                _lastValidResult = result;
                _lastDistribution = distribution;
                DistributionRows = distribution;
                SetMode(FindMode(result.Modes, _preferredMode, input, result.SpeedOfSound) ?? result.Modes.FirstOrDefault());
                RefreshModeList();
                UpdatePressureField();
            }
        }
        finally { _publishing = false; }
        CalculateDiffuser();
        NotifyRoomSummary();
    }

    private void NotifyRoomSummary()
    {
        OnPropertyChanged(nameof(RoomSummary));
        OnPropertyChanged(nameof(ReverberationSummary));
        OnPropertyChanged(nameof(SelectedModeText));
        OnPropertyChanged(nameof(SelectedGroupText));
    }

    private void UpdatePressureField()
    {
        if (SelectedMode is not { } mode || _lastInput is not { } input)
        {
            PressurePoints = [];
            PressureSamplingNotice = "";
            return;
        }
        var shape = (input.LengthX, input.LengthY, input.LengthZ, mode.Nx, mode.Ny, mode.Nz);
        if (_pressureShape != shape)
        {
            _sampledPoints = PressureFieldSampler.SampleSurface(mode, input, out _pressureLimited);
            _pressureShape = shape;
        }
        PressurePoints = _sampledPoints;
        PressureSamplingNotice = _pressureLimited ? "Yüzey örnekleme sınırına ulaşıldı. Kesit için eksen seçin." : "";
    }

    private (double X, double Y, double Z, int Nx, int Ny, int Nz)? _pressureShape;
    private List<PressurePoint> _sampledPoints = [];
    private bool _pressureLimited;

    [RelayCommand]
    private void Close() => RequestClose?.Invoke();

    public void Dispose()
    {
        IsDisposed = true;
        StopRoomWork();
    }
}
