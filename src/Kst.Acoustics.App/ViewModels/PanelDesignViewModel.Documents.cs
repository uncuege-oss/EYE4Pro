using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.App.Views;

namespace Kst.Acoustics.App.ViewModels;

public sealed record PanelDesignFile(int Version, string Name, string DiffuseModel,
    bool UseMeasuredScattering, string ScatteringBands, string ScatteringSource, PanelLayerState[] Layers, string LibraryId = "")
{
    public PanelDesignFile Prepare(CancellationToken cancellation = default)
    {
        if (Version != 1 || Layers is null || Name is null || Layers.Length > 10 ||
            DiffuseModel is not ("Yerel tepki (bölmeli)" or "Açılı yayılım (bölmesiz)"))
            throw new InvalidDataException("Tasarım dosyasının sürümü, katmanları veya hesap yöntemi desteklenmiyor.");
        return this with { Layers = Layers.Select(l => l?.Prepare(cancellation) ??
            throw new InvalidDataException("Eksik katman.")).ToArray() };
    }
}

public partial class PanelDesignViewModel
{
    private static readonly FilePickerFileType PanelFileType = new("EYE4PRO panel tasarımı") { Patterns = ["*.e4p02"] };
    private readonly List<PanelDesignFile> _history = [];
    private PanelDesignFile? _lastState;
    private string? _currentPath;
    private DispatcherTimer? _recoveryTimer;
    private FileStream? _sessionLock;
    private string? _recoveryPath;
    private readonly SemaphoreSlim _recoveryWrites = new(1, 1);
    private readonly SemaphoreSlim _fileOperations = new(1, 1);
    internal string RecoveryFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EYE4PRO","M02","Kurtarma");

    public PanelDesignFile CaptureDocument() => new(1, DesignName, DiffuseModelName,
        UseMeasuredScattering, ScatteringBandsText, ScatteringSource, Layers.Select(PanelLayerState.Capture).ToArray(), LibraryMaterialId);
    public bool CanUndo => _history.Count > 0;

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_batchEdit && !_disposed && e.PropertyName is (nameof(UseMeasuredScattering) or nameof(ScatteringBandsText) or nameof(ScatteringSource) or nameof(LibraryMaterialId))) TrackEdit();
    }

    private void TrackEdit()
    {
        if (_lastState is { } old)
        {
            if (_history.Count == 60) _history.RemoveAt(0);
            _history.Add(old);
        }
        _lastState = CaptureDocument();
        IsDirty = true;
        OnPropertyChanged(nameof(CanUndo));
        _recoveryTimer?.Stop();
        _recoveryTimer?.Start();
    }

    private void RunEdit(Action action)
    {
        _batchEdit = true;
        try { action(); }
        finally { _batchEdit = false; }
        UpdateCalculations();
    }

    private void Restore(PanelDesignFile file)
    {
        _batchEdit = true;
        try
        {
            foreach (var layer in Layers) layer.LayerChanged -= OnLayerChanged;
            Layers.Clear();
            DesignName = file.Name;
            DiffuseModelName = file.DiffuseModel;
            UseMeasuredScattering = file.UseMeasuredScattering;
            ScatteringBandsText = file.ScatteringBands ?? "";
            ScatteringSource = file.ScatteringSource ?? "";
            LibraryMaterialId = file.LibraryId ?? "";
            UpdateExistingLibraryEntry = false;
            foreach (var item in file.Layers)
            {
                var row = item.CreateRow();
                row.LayerChanged += OnLayerChanged;
                Layers.Add(row);
            }
            _lastState = file;
        }
        finally { _batchEdit = false; }
        InvalidateCalculation();
    }

    [RelayCommand] private void Undo()
    {
        if (_history.Count == 0) return;
        var previous = _history[^1];
        _history.RemoveAt(_history.Count-1);
        Restore(previous);
        IsDirty = true;
        OnPropertyChanged(nameof(CanUndo));
        _recoveryTimer?.Start();
        StatusMessage = "Son değişiklik geri alındı.";
    }

    [RelayCommand] private void MoveUp(LayerViewModel row) => Move(row, -1);
    [RelayCommand] private void MoveDown(LayerViewModel row) => Move(row, 1);
    private void Move(LayerViewModel row, int step)
    {
        int from = Layers.IndexOf(row), to = from + step;
        if (from >= 0 && to >= 0 && to < Layers.Count) RunEdit(() => Layers.Move(from, to));
    }

    [RelayCommand] private void Duplicate(LayerViewModel row)
    {
        if (Layers.Count >= 10) { StatusMessage = "En çok 10 katman eklenebilir."; return; }
        var copy = (PanelLayerState.Capture(row) with { Name = row.Name + " (kopya)" }).CreateRow();
        copy.LayerChanged += OnLayerChanged;
        RunEdit(() => Layers.Insert(Layers.IndexOf(row) + 1, copy));
    }

    [RelayCommand] private void ConvertPattern(LayerViewModel row) => RunEdit(row.ConvertToRegular);

    private async Task<bool> WithFileOperation(Func<Task<bool>> action)
    {
        await _fileOperations.WaitAsync();
        try { return !_disposed && await action(); }
        finally { _fileOperations.Release(); }
    }

    public Task<bool> ConfirmLeaveAsync() => WithFileOperation(ConfirmLeaveCoreAsync);

    private async Task<bool> ConfirmLeaveCoreAsync()
    {
        if (!IsDirty) return true;
        if (DialogOwner is not { } owner) return false;
        var action = await PanelDecision.Ask(owner, "Tasarımı kaydet", $"{DesignName} üzerinde kaydedilmemiş değişiklikler var.",
            "Kaydet", "Kaydetmeden devam et", "Vazgeç");
        return action == 2 || (action == 1 && await SaveDesignToFileAsync());
    }

    [RelayCommand] private Task SaveDesignAsync() => WithFileOperation(() => SaveDesignToFileAsync());
    [RelayCommand] private Task SaveDesignAsAsync() => WithFileOperation(() => SaveDesignToFileAsync(true));

    private async Task<bool> SaveDesignToFileAsync(bool chooseFile = false)
    {
        try
        {
            var path = _currentPath;
            if (chooseFile || path is null)
            {
                if (DialogOwner is null) return false;
                var file = await DialogOwner.StorageProvider.SaveFilePickerAsync(new() {
                    Title = "Panel tasarımını kaydet", DefaultExtension = "e4p02", FileTypeChoices = [PanelFileType],
                    SuggestedFileName = string.Concat(DesignName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".e4p02"
                });
                if (file is null) return false;
                path = file.TryGetLocalPath() ?? throw new IOException("Yerel bir dosya konumu seçin.");
            }
            var saved = _lastState;
            await WriteDocumentAsync(path, CaptureDocument());
            _currentPath = path;
            IsDirty = !ReferenceEquals(saved, _lastState);
            if (!IsDirty) await ClearRecoveryAsync();
            StatusMessage = $"Tasarım kaydedildi · {path}";
            return !IsDirty;
        }
        catch (Exception ex) { StatusMessage = $"Tasarım kaydedilemedi: {ex.Message}"; return false; }
    }

    [RelayCommand] private Task OpenDesignAsync() => WithFileOperation(OpenDesignCoreAsync);

    private async Task<bool> OpenDesignCoreAsync()
    {
        if (DialogOwner is not { } owner) return false;
        try
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new() { Title = "Panel tasarımını aç", FileTypeFilter = [PanelFileType] });
            if (files.Count == 0) return false;
            var path = files[0].TryGetLocalPath() ?? throw new IOException("Yerel bir dosya seçin.");
            // Validate first. Saving the current file in the prompt can replace the selected path.
            var file = await ReadDocumentAsync(path);
            bool saveMightReplace = IsDirty;
            if (_disposed || !await ConfirmLeaveCoreAsync()) return false;
            if (saveMightReplace && string.Equals(Path.GetFullPath(path), _currentPath is null ? null : Path.GetFullPath(_currentPath), StringComparison.OrdinalIgnoreCase))
                file = await ReadDocumentAsync(path);
            await ClearRecoveryAsync();
            OpenedDocument(file, path);
            return true;
        }
        catch (Exception ex) { StatusMessage = $"Tasarım açılamadı: {ex.Message}"; return false; }
    }

    private void OpenedDocument(PanelDesignFile file, string path)
    {
        Restore(file);
        _currentPath = path;
        IsDirty = false;
        _history.Clear();
        OnPropertyChanged(nameof(CanUndo));
        StatusMessage = $"Tasarım açıldı · {path}";
    }

    internal async Task OpenInitialFileAsync(string path)
    {
        try
        {
            var file = await ReadDocumentAsync(path);
            if (!_disposed) OpenedDocument(file, path);
        }
        catch (Exception ex) { StatusMessage = $"Tasarım açılamadı: {ex.Message}"; }
    }

    public static Task WriteDocumentAsync(string path, PanelDesignFile file) => Task.Run(async () =>
    {
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, file);
                stream.Flush(true);
            }
            File.Move(pending, path, true);
        }
        finally { if (File.Exists(pending)) File.Delete(pending); }
    });

    public static Task<PanelDesignFile> ReadDocumentAsync(string path) => Task.Run(async () =>
    {
        await using var stream = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<PanelDesignFile>(stream);
        return file?.Prepare() ?? throw new InvalidDataException("Boş tasarım dosyası.");
    });

    internal async Task StartRecoveryAsync(Window owner, bool offerRecovery = true)
    {
        try
        {
            if (_disposed) return;
            Directory.CreateDirectory(RecoveryFolder);
            var id = Guid.NewGuid().ToString("N");
            _recoveryPath = Path.Combine(RecoveryFolder, id + ".e4p02");
            _sessionLock = File.Open(_recoveryPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            _recoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            _recoveryTimer.Tick += async (_, _) =>
            {
                _recoveryTimer.Stop();
                await SaveRecoveryAsync();
            };
            if (!offerRecovery) return;
            foreach (var path in Directory.GetFiles(RecoveryFolder, "*.e4p02").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                FileStream claim;
                try { claim = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) { continue; }
                using (claim)
                {
                    if (!File.Exists(path)) continue;
                    var action = await PanelDecision.Ask(owner, "Kurtarılabilir panel tasarımı",
                        $"Son otomatik kayıt · {File.GetLastWriteTime(path):g}", "Kurtar", "Kaydı sil", "Daha sonra");
                    if (action == 1)
                    {
                        var recovered = await ReadDocumentAsync(path);
                        Restore(recovered);
                        IsDirty = true;
                        await WriteDocumentAsync(_recoveryPath, recovered);
                        File.Delete(path);
                        StatusMessage = $"{DesignName} kurtarıldı. Kalıcı konum için Kaydet’i kullanın.";
                    }
                    else if (action == 2) File.Delete(path);
                }
                if (!File.Exists(path)) File.Delete(path + ".lock");
                break;
            }
        }
        catch (Exception ex) { StatusMessage = $"Otomatik kurtarma: {ex.Message}"; }
    }

    private async Task SaveRecoveryAsync()
    {
        await _recoveryWrites.WaitAsync();
        try
        {
            if (!_disposed && IsDirty && _recoveryPath is not null)
                await WriteDocumentAsync(_recoveryPath, CaptureDocument());
        }
        catch (Exception ex) { StatusMessage = $"Kurtarma kopyası yazılamadı: {ex.Message}"; }
        finally { _recoveryWrites.Release(); }
    }

    private async Task ClearRecoveryAsync()
    {
        _recoveryTimer?.Stop();
        await _recoveryWrites.WaitAsync();
        try { if (_recoveryPath is not null) File.Delete(_recoveryPath); }
        finally { _recoveryWrites.Release(); }
    }

    internal async Task FinishClosingAsync()
    {
        try { await ClearRecoveryAsync(); }
        catch (Exception ex) { StatusMessage = $"Kurtarma kopyası temizlenemedi: {ex.Message}"; }
    }

    private void EndRecovery()
    {
        _recoveryTimer?.Stop();
        _sessionLock?.Dispose();
        if (_recoveryPath is not null)
        {
            try { File.Delete(_recoveryPath + ".lock"); } catch (IOException) { }
        }
    }
}
