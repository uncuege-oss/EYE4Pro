using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.RoomModes;
using Kst.Acoustics.Core.RoomModes.Diffusers;

namespace Kst.Acoustics.App.ViewModels;

public partial class RoomModesViewModel
{
    [ObservableProperty] private bool _followSelectedMode = true;
    [ObservableProperty] private bool _independentPanel;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiffuserTargetFrequency)), NotifyPropertyChangedFor(nameof(ManualTargetInput))]
    private double? _diffuserTargetInput = 250;
    [ObservableProperty] private int _diffuserPrimeOrder = 7;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiffuserWellWidthMm))] private double? _wellWidthInput = 70;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiffuserPanelHeightMm))] private double? _panelHeightInput = 600;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiffuserDividerThicknessMm))] private double? _dividerThicknessInput = 0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiffuserMaxDepthMm))] private double? _maxDepthInput = 250;
    [ObservableProperty] private DiffuserDesignResult? _diffuserResult;
    [ObservableProperty] private SkylineDiffuserResult? _skylineResult;
    [ObservableProperty] private int _activeDiffuserIndex;

    private bool _syncingTarget;
    private readonly record struct PanelInputs(double Frequency, int Order, double Width, double Depth, double Speed, double? Schroeder);
    private PanelInputs? _lastSkylineInputs;
    private (PanelInputs Common, double Height, double Divider)? _lastQrdInputs;
    private SkylineDiffuserResult? _cachedSkyline;
    private DiffuserDesignResult? _cachedQrd;
    public double DiffuserTargetFrequency { get => DiffuserTargetInput ?? double.NaN; set => DiffuserTargetInput = value; }
    public double? ManualTargetInput
    {
        get => DiffuserTargetInput;
        set
        {
            if (ManualTargetEnabled) DiffuserTargetInput = value;
        }
    }
    public double DiffuserWellWidthMm { get => WellWidthInput ?? double.NaN; set => WellWidthInput = value; }
    public double DiffuserPanelHeightMm { get => PanelHeightInput ?? double.NaN; set => PanelHeightInput = value; }
    public double DiffuserDividerThicknessMm { get => DividerThicknessInput ?? double.NaN; set => DividerThicknessInput = value; }
    public double DiffuserMaxDepthMm { get => MaxDepthInput ?? double.NaN; set => MaxDepthInput = value; }
    public IReadOnlyList<int> PrimeOrders => QrdDiffuserCalculator.SupportedPrimeOrders;
    public DiffuserType ActiveDiffuserType
    {
        get => ActiveDiffuserIndex == 1 ? DiffuserType.Skyline2D : DiffuserType.Qrd1D;
        set => ActiveDiffuserIndex = value == DiffuserType.Skyline2D ? 1 : 0;
    }
    public bool IsQrdActive => ActiveDiffuserIndex == 0;
    public bool ManualTargetEnabled => !FollowSelectedMode;
    public DiffuserPanelResult? ActivePanelResult => IsQrdActive ? DiffuserResult : SkylineResult;
    public bool HasPanelResult => ActivePanelResult is not null;

    private string? CommonPanelError =>
        DiffuserTargetInput is not (> 0 and <= 4000) ? "Hedef frekans için 0–4000 Hz arasında pozitif bir değer girin." :
        !QrdDiffuserCalculator.IsSupportedPrime(DiffuserPrimeOrder) ? "Desteklenen bir asal sıra seçin." :
        WellWidthInput is not (>= 20 and <= 300) ? "Kuyu veya hücre genişliği 20–300 mm olmalı." :
        MaxDepthInput is not (>= 40 and <= 1000) ? "Maksimum derinlik 40–1000 mm olmalı." : null;
    private string? QrdInputError => PanelHeightInput is not (>= 200 and <= 3000) ? "QRD panel yüksekliği 200–3000 mm olmalı." :
        DividerThicknessInput is not (>= 0 and <= 100) ? "Bölücü kalınlığı 0–100 mm olmalı." : null;
    public bool HasValidPanelInputs => CommonPanelError is null && (!IsQrdActive || QrdInputError is null);
    private bool HasPanelContext => IndependentPanel ? TemperatureInput is >= -50 and <= 100 :
        HasCurrentResult && (!FollowSelectedMode || SelectedMode != null);

    public string PanelStatusText => !HasPanelContext ? (IndependentPanel ? "Bağımsız panel için geçerli bir sıcaklık girin." :
        FollowSelectedMode && HasCurrentResult ? "Hedef alınacak bir mod yok. Elle hedef girin veya frekans aralığını değiştirin." :
        "Oda sonucu bekleniyor. Bağımsız panel hesabı için bağımsız tasarımı seçin.") :
        CommonPanelError ?? (IsQrdActive ? QrdInputError : null) ?? ActivePanelResult?.RoomContextText ?? "";

    partial void OnDiffuserTargetInputChanged(double? value)
    {
        if (_syncingTarget) return;
        if (FollowSelectedMode)
        {
            _syncingTarget = true;
            try { FollowSelectedMode = false; }
            finally { _syncingTarget = false; }
        }
        PanelEdited();
    }

    partial void OnFollowSelectedModeChanged(bool value)
    {
        OnPropertyChanged(nameof(ManualTargetEnabled));
        if (_syncingTarget || _batching) return;
        if (value && SelectedMode != null) SyncTarget(SelectedMode.Frequency);
        PanelEdited();
    }

    partial void OnIndependentPanelChanged(bool value)
    {
        if (value && FollowSelectedMode)
        {
            FollowSelectedMode = false;
            return;
        }
        PanelEdited();
    }

    partial void OnDiffuserPrimeOrderChanged(int value) => PanelEdited();
    partial void OnWellWidthInputChanged(double? value) => PanelEdited();
    partial void OnPanelHeightInputChanged(double? value) => PanelEdited();
    partial void OnDividerThicknessInputChanged(double? value) => PanelEdited();
    partial void OnMaxDepthInputChanged(double? value) => PanelEdited();

    partial void OnActiveDiffuserIndexChanged(int value)
    {
        InputRevision++;
        OnPropertyChanged(nameof(ActiveDiffuserType));
        OnPropertyChanged(nameof(IsQrdActive));
        NotifyPanel();
    }

    private void SyncTarget(double frequency)
    {
        _syncingTarget = true;
        try { DiffuserTargetInput = frequency; }
        finally { _syncingTarget = false; }
    }

    private void PanelEdited()
    {
        if (_batching || IsDisposed) return;
        InputRevision++;
        CalculateDiffuser();
    }

    [RelayCommand]
    public void CalculateDiffuser()
    {
        if (HasPanelContext && CommonPanelError == null)
        {
            var input = new DiffuserDesignInput
            {
                Type = DiffuserType.Qrd1D, TargetFrequencyHz = DiffuserTargetFrequency,
                PrimeOrder = DiffuserPrimeOrder, WellWidthMm = DiffuserWellWidthMm, MaxDepthLimitMm = DiffuserMaxDepthMm,
                PanelHeightMm = DiffuserPanelHeightMm, DividerThicknessMm = DiffuserDividerThicknessMm,
                SoundSpeed = IndependentPanel ? RoomModeCalculator.CalculateSpeedOfSound(Temperature) : Result!.SpeedOfSound,
                SchroederFrequencyHz = IndependentPanel ? null : Result!.SchroederFrequency
            };
            var common = new PanelInputs(input.TargetFrequencyHz, input.PrimeOrder, input.WellWidthMm, input.MaxDepthLimitMm,
                input.SoundSpeed, input.SchroederFrequencyHz);
            var qrdInputs = (common, input.PanelHeightMm, input.DividerThicknessMm);
            if (QrdInputError == null && _lastQrdInputs != qrdInputs)
            {
                _cachedQrd = QrdDiffuserCalculator.Calculate(input);
                _lastQrdInputs = qrdInputs;
            }
            DiffuserResult = QrdInputError == null ? _cachedQrd : null;
            if (_lastSkylineInputs != common)
            {
                input.Type = DiffuserType.Skyline2D;
                _cachedSkyline = SkylineDiffuserCalculator.Calculate(input);
                _lastSkylineInputs = common;
            }
            SkylineResult = _cachedSkyline;
        }
        else
        {
            DiffuserResult = null;
            SkylineResult = null;
        }
        NotifyPanel();
    }

    private void NotifyPanel()
    {
        OnPropertyChanged(nameof(HasValidPanelInputs));
        OnPropertyChanged(nameof(ActivePanelResult));
        OnPropertyChanged(nameof(HasPanelResult));
        OnPropertyChanged(nameof(PanelStatusText));
    }
}
