using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.RoomModes;

namespace Kst.Acoustics.App.ViewModels;

public sealed record ModeBandCount(double CenterHz, int Count);

public partial class RoomModesViewModel
{
    private const int PageSize = 100;
    private const double NeighborTolerance = 1.0;
    private IReadOnlyList<RoomMode> _filteredModes = [];
    private IReadOnlyList<ModeBandCount> _lastDistribution = [];
    private RoomMode? _selectedMode;
    private int _pageIndex;
    private bool _changingPage;
    private CancellationTokenSource? _filterCancellation;

    [ObservableProperty] private IReadOnlyList<RoomMode> _pageModes = [];
    [ObservableProperty] private IReadOnlyList<ModeBandCount> _distributionRows = [];
    [ObservableProperty] private int _modeTypeFilter;
    [ObservableProperty] private int _frequencyFilter;
    [ObservableProperty] private bool _belowSchroeder;
    [ObservableProperty] private bool _isFiltering;
    [ObservableProperty] private string _modeIndexQuery = "";
    [ObservableProperty] private string _modeSearchMessage = "";
    private bool _settingFilters;
    public IReadOnlyList<string> ModeTypeOptions { get; } = ["Tüm tipler", "Eksenel", "Teğetsel", "Eğik"];
    public IReadOnlyList<string> FrequencyOptions { get; } = ["Tüm frekanslar", "Eş frekanslı", "Yakın (≤1 Hz)"];

    public RoomMode? SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (_publishing || _changingPage || value == null || !PageModes.Contains(value) || value == _selectedMode) return;
            SetMode(value);
            UpdatePressureField();
            if (FollowSelectedMode) CalculateDiffuser();
            InputRevision++;
        }
    }

    private void SetMode(RoomMode? value)
    {
        _selectedMode = value;
        if (value != null)
        {
            _preferredMode = (value.Nx, value.Ny, value.Nz);
            if (FollowSelectedMode) SyncTarget(value.Frequency);
        }
        OnPropertyChanged(nameof(SelectedMode));
        OnPropertyChanged(nameof(SelectedModeText));
        OnPropertyChanged(nameof(SelectedGroupText));
    }

    public static string LocalizedModeType(RoomModeType type) => type switch
    {
        RoomModeType.Axial => "Eksenel",
        RoomModeType.Tangential => "Teğetsel",
        RoomModeType.Oblique => "Eğik",
        _ => "—"
    };

    public string SelectedModeText => SelectedMode is { } mode ?
        $"{mode.Frequency:F2} Hz · {LocalizedModeType(mode.Type)} · {mode.Indices}" : "Seçili mod yok";

    public string SelectedGroupText
    {
        get
        {
            if (Result is not { } result || SelectedMode is not { } mode) return "";
            var modes = result.Modes;
            int start = LowerBound(modes, mode.Frequency - EqualityTolerance(mode.Frequency));
            int end = LowerBound(modes, Math.BitIncrement(mode.Frequency + EqualityTolerance(mode.Frequency)));
            int nearby = LowerBound(modes, Math.BitIncrement(mode.Frequency + NeighborTolerance)) -
                LowerBound(modes, mode.Frequency - NeighborTolerance) - (end - start);
            return $"Eş frekansta {end-start} mod · ±1 Hz içinde {nearby} ek mod";
        }
    }

    public string PageStatus => IsFiltering ? "Modlar süzülüyor…" : _filteredModes.Count == 0 ?
        "Gösterilecek mod yok" :
        $"{_pageIndex * PageSize + 1:N0}–{Math.Min((_pageIndex + 1) * PageSize, _filteredModes.Count):N0} / {_filteredModes.Count:N0}";
    public bool CanPreviousPage => !IsFiltering && _pageIndex > 0;
    public bool CanNextPage => !IsFiltering && (_pageIndex + 1) * PageSize < _filteredModes.Count;

    partial void OnModeTypeFilterChanged(int value) => RefreshModeList();
    partial void OnFrequencyFilterChanged(int value) => RefreshModeList();
    partial void OnBelowSchroederChanged(bool value) => RefreshModeList();

    private void StopFilterWork()
    {
        _filterCancellation?.Cancel();
        _filterCancellation = null;
        IsFiltering = false;
    }

    private void ClearModeList()
    {
        _filteredModes = [];
        _pageIndex = 0;
        PageModes = [];
        DistributionRows = [];
        ModeSearchMessage = "";
        NotifyPage();
    }

    private void RefreshModeList()
    {
        if (_settingFilters) return;
        StopFilterWork();
        if (IsDisposed || !HasCurrentResult || Result is not { } result) return;
        if (ModeTypeFilter <= 0 && FrequencyFilter <= 0 && !BelowSchroeder)
        {
            DisplayFiltered(result.Modes);
            return;
        }
        var source = new CancellationTokenSource();
        _filterCancellation = source;
        IsFiltering = true;
        NotifyPage();
        _ = FilterAsync(result, ModeTypeFilter, FrequencyFilter, BelowSchroeder, source);
    }

    [RelayCommand]
    private void GoToMode()
    {
        if (!HasCurrentResult || Result is not { } result || _lastInput is null) return;
        var fields = (ModeIndexQuery ?? "").Trim().Trim('(', ')').Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 3 || !int.TryParse(fields[0], out int x) || !int.TryParse(fields[1], out int y) ||
            !int.TryParse(fields[2], out int z) || x < 0 || y < 0 || z < 0)
        {
            ModeSearchMessage = "nx, ny ve nz için üç negatif olmayan tamsayı girin.";
            return;
        }
        var mode = FindMode(result.Modes, (x,y,z), _lastInput, result.SpeedOfSound);
        if (mode == null)
        {
            ModeSearchMessage = "Bu indeksler hesaplanan frekans aralığında bulunamadı.";
            return;
        }
        int index = FindIndex(_filteredModes, x,y,z,mode.Frequency);
        bool reset = index < 0 || IsFiltering;
        if (reset)
        {
            StopFilterWork();
            _settingFilters = true;
            try { ModeTypeFilter=0; FrequencyFilter=0; BelowSchroeder=false; }
            finally { _settingFilters=false; }
            _filteredModes = result.Modes;
            index = FindIndex(_filteredModes, x,y,z,mode.Frequency);
        }
        _pageIndex = index/PageSize;
        DisplayPage(mode);
        ModeSearchMessage = reset ? "İstenen modu göstermek için filtreler temizlendi." : "";
    }

    private async Task FilterAsync(RoomModeResult result, int type, int group, bool below, CancellationTokenSource source)
    {
        try
        {
            var modes = await Task.Run(() =>
            {
                var list = new List<RoomMode>();
                for (int i = 0; i < result.Modes.Count; i++)
                {
                    if ((i & 1023) == 0) source.Token.ThrowIfCancellationRequested();
                    var m = result.Modes[i];
                    if (below && m.Frequency > result.SchroederFrequency) break;
                    if (type > 0 && (int)m.Type != type-1) continue;
                    if (group != 0)
                    {
                        double limit = group == 1 ? EqualityTolerance(m.Frequency) : NeighborTolerance;
                        bool neighbor = (i > 0 && m.Frequency-result.Modes[i-1].Frequency <= limit) ||
                            (i+1 < result.Modes.Count && result.Modes[i+1].Frequency-m.Frequency <= limit);
                        if (!neighbor) continue;
                    }
                    list.Add(m);
                }
                return list;
            }, source.Token);
            if (source != _filterCancellation || IsDisposed) return;
            IsFiltering = false;
            DisplayFiltered(modes);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally
        {
            if (source == _filterCancellation)
            {
                _filterCancellation = null;
                IsFiltering = false;
                NotifyPage();
            }
            source.Dispose();
        }
    }

    private static double EqualityTolerance(double frequency) => Math.Max(1, Math.Abs(frequency)) * 1e-12;
    private static int LowerBound(IReadOnlyList<RoomMode> sorted, double frequency)
    {
        int lo = 0, hi = sorted.Count;
        while (lo < hi)
        {
            int mid = lo + (hi-lo)/2;
            if (sorted[mid].Frequency < frequency) lo=mid+1; else hi=mid;
        }
        return lo;
    }

    private static int FindIndex(IReadOnlyList<RoomMode> modes, int x, int y, int z, double frequency)
    {
        double epsilon = EqualityTolerance(frequency);
        for (int i = LowerBound(modes, frequency-epsilon); i<modes.Count && modes[i].Frequency <= frequency+epsilon; i++)
            if (modes[i].Nx==x && modes[i].Ny==y && modes[i].Nz==z) return i;
        return -1;
    }

    private static RoomMode? FindMode(IReadOnlyList<RoomMode> modes, (int X, int Y, int Z)? key, RoomModeInput input, double speed)
    {
        if (key is not { } k || modes.Count == 0) return null;
        double x=k.X/input.LengthX, y=k.Y/input.LengthY, z=k.Z/input.LengthZ;
        int i=FindIndex(modes,k.X,k.Y,k.Z,speed/2*Math.Sqrt(x*x+y*y+z*z));
        return i < 0 ? null : modes[i];
    }

    private void DisplayFiltered(IReadOnlyList<RoomMode> modes)
    {
        _filteredModes = modes;
        int index = SelectedMode is { } m ? FindIndex(modes, m.Nx,m.Ny,m.Nz,m.Frequency) : -1;
        _pageIndex = Math.Max(0, index)/PageSize;
        DisplayPage(index < 0 ? modes.FirstOrDefault() : modes[index]);
    }

    private void DisplayPage(RoomMode? selected)
    {
        _changingPage = true;
        try
        {
            PageModes = _filteredModes.Skip(_pageIndex*PageSize).Take(PageSize).ToArray();
            bool changed = _selectedMode != selected;
            SetMode(selected);
            if (!_publishing && changed)
            {
                UpdatePressureField();
                if (FollowSelectedMode) CalculateDiffuser();
                InputRevision++;
            }
        }
        finally { _changingPage = false; }
        NotifyPage();
    }

    private void NotifyPage()
    {
        OnPropertyChanged(nameof(PageStatus));
        OnPropertyChanged(nameof(CanPreviousPage));
        OnPropertyChanged(nameof(CanNextPage));
    }

    [RelayCommand] private void NextPage()
    {
        if (!CanNextPage) return;
        _pageIndex++;
        DisplayPage(_filteredModes[_pageIndex*PageSize]);
    }

    [RelayCommand] private void PreviousPage()
    {
        if (!CanPreviousPage) return;
        _pageIndex--;
        DisplayPage(_filteredModes[_pageIndex*PageSize]);
    }

    private static IReadOnlyList<ModeBandCount> CountBands(IReadOnlyList<RoomMode> modes, CancellationToken token)
    {
        if (modes.Count == 0) return [];
        // Frequencies are sorted. Advance the 1/3-octave edge only when entering the next band.
        int first = (int)Math.Floor(10 * Math.Log10(modes[0].Frequency / 1000) + 0.5);
        int last = (int)Math.Floor(10 * Math.Log10(modes[^1].Frequency / 1000) + 0.5);
        var counts = new int[last - first + 1];
        int index = first;
        double upper = 1000 * Math.Pow(10, (index + 0.5) / 10);
        for (int i=0; i<modes.Count; i++)
        {
            if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
            while (index < last && modes[i].Frequency >= upper)
            {
                index++;
                upper = 1000 * Math.Pow(10, (index + 0.5) / 10);
            }
            counts[index - first]++;
        }
        return counts.Select((count, offset) => new ModeBandCount(1000 * Math.Pow(10, (first + offset) / 10d), count)).ToArray();
    }
}
