using System.Text.Json;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.App.Views;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.ViewModels;

public sealed record SoundInsulationProjectFile(int Version, WallAssembly Wall,
    SoundInsulationAlternativeFile[] Alternatives, SoundInsulationComponentFile[] Components,
    bool ShowTmmOverlay = false, bool UseGrossWallArea = false, double GrossWallAreaM2 = 10);

public sealed record SoundInsulationAlternativeFile(WallAssembly Wall, string Name, bool IsVisibleOnChart);
public sealed record SoundInsulationComponentFile(WallAssembly Wall, double AreaM2, string Role,
    IReadOnlyDictionary<int, double>? MeasuredSpectrum = null);

public partial class SoundInsulationViewModel
{
    private static readonly JsonSerializerOptions ProjectJson = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
    private static readonly FilePickerFileType ProjectFileType = new("EYE4PRO ses yalıtımı projesi")
    {
        Patterns = ["*.e4p03"]
    };
    private static readonly FilePickerFileType LegacyProjectFileType = new("Eski duvar dosyası")
    {
        Patterns = ["*.json"]
    };
    private static readonly string RecentFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "m03-recent.json");

    private readonly SemaphoreSlim _documentOperations = new(1, 1);
    private sealed class DocumentState(SoundInsulationProjectFile file, string? areaIndependentJson = null)
    {
        private string? _json;
        private string? _shape = areaIndependentJson;
        public SoundInsulationProjectFile File { get; } = file;
        public string Json => _json ??= SerializeDocument(File);
        public string Shape => _shape ??= SerializeDocument(File with { GrossWallAreaM2 = 0,
            Components = File.Components.Select(member => member with { AreaM2 = 0 }).ToArray() });
        public bool Matches(DocumentState other) => ReferenceEquals(this, other) ||
            (File.GrossWallAreaM2 == other.File.GrossWallAreaM2 && File.Components.Length == other.File.Components.Length
            && File.Components.Select(row => row.AreaM2).SequenceEqual(other.File.Components.Select(row => row.AreaM2))
            && Shape == other.Shape);
    }
    // A scalar change keeps only its target and prior value in history. Restoring it retains all computed spectra.
    private sealed record HistoryEntry(DocumentState? Document, int AreaIndex = -1, double Area = 0);
    private readonly List<HistoryEntry> _undo = [];
    private readonly Stack<HistoryEntry> _redo = new();
    private DocumentState _document = null!;
    private DocumentState? _saved;
    private string? _projectPath;
    private string? _recoveredOriginalPath;
    internal long DocumentGeneration { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DocumentTitle))]
    private bool _isDirty;
    [ObservableProperty] private IReadOnlyList<string> _recentProjects = [];

    public string DocumentTitle => $"Ses Yalıtımı ve Duvar Paneli · {Name}{(IsDirty ? " *" : "")}";
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public SoundInsulationProjectFile CaptureProject() => new(1, CaptureAssembly(),
        ComparisonRows.Select(row => new SoundInsulationAlternativeFile(row.Assembly.Snapshot(),
            row.Name, row.IsVisibleOnChart)).ToArray(),
        CompositeElements.Select(row => new SoundInsulationComponentFile(row.Assembly.Snapshot(), row.AreaM2,
            row.Role, row.MeasuredSpectrum is null ? null : new Dictionary<int, double>(row.MeasuredSpectrum))).ToArray(),
        ShowTmmOverlay, UseGrossWallArea, GrossWallAreaM2);

    private void InitializeDocument()
    {
        var file = CaptureProject();
        _saved = _document = new(file);
        RecentProjects = ReadRecentProjects();
    }

    private void TrackDocumentEdit()
    {
        if (_restoring || _disposed) return;
        var file = CaptureProject();
        var json = SerializeDocument(file);
        if (_document.Json == json) return;
        PushUndo(new(_document));
        _document = new(file);
        UpdateDocumentState();
    }

    private void PushUndo(HistoryEntry entry)
    {
        if (_undo.Count >= 60) _undo.RemoveAt(0);
        _undo.Add(entry);
        _redo.Clear();
    }

    private void TrackAreaEdit(int index, double value)
    {
        var previous = index < 0 ? _document.File.GrossWallAreaM2 : _document.File.Components[index].AreaM2;
        if (previous == value) return;
        PushUndo(new(null, index, previous));
        StoreArea(index, value);
        UpdateDocumentState();
    }

    private void StoreArea(int index, double area)
    {
        var file = _document.File;
        if (index < 0) file = file with { GrossWallAreaM2 = area };
        else
        {
            var members = (SoundInsulationComponentFile[])file.Components.Clone();
            members[index] = members[index] with { AreaM2 = area };
            file = file with { Components = members };
        }
        _document = new(file, _document.Shape);
    }

    private void UpdateDocumentState()
    {
        IsDirty = _saved is null || !_document.Matches(_saved);
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(DocumentTitle));
    }

    [RelayCommand]
    private void Undo()
    {
        if (!CanUndo) return;
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Push(ApplyHistory(previous));
        UpdateDocumentState();
        StatusMessage = "Son değişiklik geri alındı.";
    }

    [RelayCommand]
    private void Redo()
    {
        if (!CanRedo) return;
        var next = _redo.Pop();
        _undo.Add(ApplyHistory(next));
        UpdateDocumentState();
        StatusMessage = "Değişiklik yeniden uygulandı.";
    }

    private HistoryEntry ApplyHistory(HistoryEntry entry)
    {
        if (entry.Document is { } state)
        {
            var inverse = new HistoryEntry(_document);
            RestoreDocument(state);
            return inverse;
        }
        var index = entry.AreaIndex;
        var inverseArea = index < 0 ? GrossWallAreaM2 : CompositeElements[index].AreaM2;
        _restoring = true;
        try
        {
            if (index < 0) GrossWallAreaM2 = entry.Area;
            else CompositeElements[index].AreaM2 = entry.Area;
        }
        finally { _restoring = false; }
        StoreArea(index, entry.Area);
        CalculateComposite();
        return new(null, index, inverseArea);
    }

    private void RestoreDocument(DocumentState state)
    {
        var file = state.File;
        DiscardNumberDrafts?.Invoke();
        _restoring = true;
        try
        {
            foreach (var row in ComparisonRows) row.PropertyChanged -= OnComparisonChanged;
            foreach (var row in CompositeElements) row.PropertyChanged -= OnCompositeChanged;
            ComparisonRows.Clear();
            CompositeElements.Clear();
            ReplaceLayers(file.Wall);
            ShowTmmOverlay = file.ShowTmmOverlay;
            GrossWallAreaM2 = file.GrossWallAreaM2;
            UseGrossWallArea = file.UseGrossWallArea;
            foreach (var alternative in file.Alternatives)
                AddComparisonRow(new SoundInsulationComparisonRow(alternative.Wall, alternative.Name, alternative.IsVisibleOnChart));
            foreach (var member in file.Components)
                AddCompositeRow(new CompositeElementViewModel(member.Wall, member.AreaM2, member.Role, member.MeasuredSpectrum));
        }
        finally { _restoring = false; }

        _document = state;
        UpdateDocumentState();
        InvalidateCalculation();
        RefreshComparisonCurves();
        CalculateComposite();
        RefreshSavedResults();
    }

    private void OpenDocument(SoundInsulationProjectFile file, string? path)
    {
        DocumentGeneration++;
        _recoveredOriginalPath = null;
        _projectPath = string.Equals(Path.GetExtension(path), ".e4p03", StringComparison.OrdinalIgnoreCase)
            ? path : null;
        _undo.Clear();
        _redo.Clear();
        _saved = new(file);
        RestoreDocument(_saved);
        if (_projectPath is not null) RememberProject(_projectPath);
    }

    [RelayCommand]
    private Task NewProjectAsync() => WithDocumentOperationAsync(async () =>
    {
        if (!await ConfirmLeaveCoreAsync()) return false;
        OpenDocument(new(1, new WallAssembly(Guid.NewGuid().ToString(), "Yeni Duvar Sistemi", []), [], []), null);
        StatusMessage = "Yeni proje oluşturuldu.";
        return true;
    });

    [RelayCommand]
    private Task SaveProjectAsync() => WithDocumentOperationAsync(() => SaveProjectCoreAsync(false));

    [RelayCommand]
    private Task SaveProjectAsAsync() => WithDocumentOperationAsync(() => SaveProjectCoreAsync(true));

    [RelayCommand]
    private Task OpenProjectAsync() => WithDocumentOperationAsync(async () =>
    {
        if (DialogOwner is null) return false;
        try
        {
            var files = await DialogOwner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Ses yalıtımı projesini aç",
                FileTypeFilter = [ProjectFileType, LegacyProjectFileType]
            });
            if (files.Count == 0) return false;
            return await OpenProjectPathCoreAsync(RequireLocalPath(files[0]));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Proje açılamadı. {ex.Message}";
            return false;
        }
    });

    [RelayCommand]
    private Task OpenRecentAsync(string? path) =>
        path is null ? Task.CompletedTask : OpenProjectPathAsync(path);

    public Task<bool> OpenProjectPathAsync(string path) =>
        WithDocumentOperationAsync(() => OpenProjectPathCoreAsync(path));

    private async Task<bool> OpenProjectPathCoreAsync(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            // Parse before prompting so malformed files cannot discard work in progress.
            SoundInsulationProjectFile file;
            bool recovered = false;
            try { file = await ReadProjectFileAsync(path); }
            catch (Exception primaryError) when (File.Exists(path + ".bak") && DialogOwner is not null)
            {
                var backup = path + ".bak";
                try { file = await ReadProjectFileAsync(backup); }
                catch (Exception backupError)
                {
                    throw new InvalidDataException($"Ana dosya: {primaryError.Message} Yedek: {backupError.Message}");
                }
                if (await PanelDecision.Ask(DialogOwner, "Ses yalıtımı projesini kurtar",
                    $"Ana dosya okunamadı. {primaryError.Message}\n\nYedek: {file.Wall.Name} · {File.GetLastWriteTime(backup):g}\n{backup}",
                    "Yedekten aç", "Vazgeç") != 1) return false;
                recovered = true;
            }
            var savedBeforePrompt = _saved;
            if (!await ConfirmLeaveCoreAsync() || _disposed) return false;
            if (savedBeforePrompt != _saved && string.Equals(path, _projectPath, StringComparison.OrdinalIgnoreCase))
            {
                file = await ReadProjectFileAsync(path);
                recovered = false;
                if (IsDirty)
                {
                    StatusMessage = "Proje okunurken yeni düzenleme yapıldı. Açma işlemini yeniden başlatın.";
                    return false;
                }
            }
            if (_disposed) return false;
            OpenDocument(file, recovered ? null : path);
            if (recovered)
            {
                _recoveredOriginalPath = path;
                _saved = null;
                UpdateDocumentState();
            }
            StatusMessage = recovered ? $"Yedekten açıldı · {path}.bak · Kurtarılan projeyi ayrı dosyaya kaydedin."
                : $"Proje açıldı · {path}";
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Proje açılamadı. {ex.Message}";
            return false;
        }
    }

    private async Task<bool> SaveProjectCoreAsync(bool choosePath)
    {
        try
        {
            if (!CommitInputs()) return false;
            var path = _projectPath;
            if (choosePath || path is null)
            {
                if (DialogOwner is null) return false;
                var file = await DialogOwner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Ses yalıtımı projesini kaydet",
                    DefaultExtension = "e4p03",
                    FileTypeChoices = [ProjectFileType],
                    SuggestedFileName = SafeFileName(Name) + (_recoveredOriginalPath is null ? "" : "_kurtarılan") + ".e4p03"
                });
                if (file is null) return false;
                path = RequireLocalPath(file);
                if (string.Equals(Path.GetFullPath(path), _recoveredOriginalPath, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Kurtarılan proje için ana dosyadan farklı bir ad seçin.");
                if (!path.EndsWith(".e4p03", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Proje dosyası .e4p03 uzantılı olmalıdır.");
            }

            var snapshot = _document;
            await GuvenliDosyaYazmaServisi.YazAsync(path, snapshot.Json);
            _projectPath = path;
            _saved = snapshot;
            _recoveredOriginalPath = null;
            UpdateDocumentState();
            RememberProject(path);
            StatusMessage = $"Proje kaydedildi · {path}";
            return !IsDirty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Proje kaydedilemedi. {ex.Message}";
            return false;
        }
    }

    public Task<bool> ConfirmLeaveAsync() => WithDocumentOperationAsync(ConfirmLeaveCoreAsync);

    private async Task<bool> ConfirmLeaveCoreAsync()
    {
        if (!IsDirty && !HasPendingInputs) return true;
        if (DialogOwner is not { } owner) return false;
        int choice = await PanelDecision.Ask(owner, "Ses yalıtımı projesi",
            $"{Name} projesinde kaydedilmemiş değişiklikler var.",
            "Kaydet", "Kaydetmeden devam et", "Vazgeç");
        return choice == 2 || (choice == 1 && await SaveProjectCoreAsync(false));
    }

    private async Task<bool> WithDocumentOperationAsync(Func<Task<bool>> action)
    {
        if (!await _documentOperations.WaitAsync(0))
        {
            StatusMessage = "Açık proje işleminin bitmesini bekleyin.";
            return false;
        }

        try { return !_disposed && await action(); }
        finally { _documentOperations.Release(); }
    }

    public static Task WriteProjectFileAsync(string path, SoundInsulationProjectFile file) =>
        GuvenliDosyaYazmaServisi.YazAsync(path, SerializeDocument(ValidateDocument(file)));

    public static async Task<SoundInsulationProjectFile> ReadProjectFileAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        if (json.AsSpan().TrimStart().StartsWith("[", StringComparison.Ordinal))
        {
            var walls = SoundInsulationStorageService.DeserializeAssemblies(json);
            if (walls is not { Count: > 0 }) throw new InvalidDataException("Dosyada duvar sistemi yok.");
            var alternatives = walls.Skip(1).Select(wall =>
                new SoundInsulationAlternativeFile(wall, wall.Name, false)).ToArray();
            return ValidateDocument(new SoundInsulationProjectFile(1, walls[0], alternatives, []));
        }

        return ValidateDocument(JsonSerializer.Deserialize<SoundInsulationProjectFile>(json, ProjectJson));
    }

    private static string SerializeDocument(SoundInsulationProjectFile file) =>
        JsonSerializer.Serialize(file, ProjectJson);

    private static SoundInsulationProjectFile ValidateDocument(SoundInsulationProjectFile? file)
    {
        if (file is null || file.Version != 1 || file.Alternatives is null || file.Components is null)
            throw new InvalidDataException("Proje dosyasının sürümü veya içeriği desteklenmiyor.");

        static bool IsWallValid(WallAssembly? wall) => wall is { Layers: not null, Name: not null, Id: not null }
            && Enum.IsDefined(wall.Method) && double.IsFinite(wall.StudSpacing)
            && wall.Layers.All(layer => layer is { Material: not null } && double.IsFinite(layer.Thickness));

        if (!IsWallValid(file.Wall) || file.Alternatives.Any(row => row is null || !IsWallValid(row.Wall) || row.Name is null)
            || file.Components.Any(row => row is null || !IsWallValid(row.Wall) || !double.IsFinite(row.AreaM2)
                || row.Role is not (CompositeElementViewModel.Wall or CompositeElementViewModel.Door or CompositeElementViewModel.Window)
                || row.MeasuredSpectrum?.Any(band => !SoundInsulationConstants.ThirdOctaveBands.Contains(band.Key)
                    || !double.IsFinite(band.Value) || band.Value < 0) == true)
            || !double.IsFinite(file.GrossWallAreaM2))
            throw new InvalidDataException("Projede eksik katman veya geçersiz bileşen tanımı var.");

        foreach (var wall in new[] { file.Wall }.Concat(file.Alternatives.Select(item => item.Wall))
                     .Concat(file.Components.Select(item => item.Wall)))
            for (int i = 0; i < wall.Layers.Count; i++)
                if (wall.Layers[i] is { HasPorousFill: true, IsAirGap: false })
                    throw new InvalidDataException($"{wall.Name} · Katman {i + 1} ({wall.Layers[i].Material.Name}): gözenekli dolgu bir boşluk katmanı olmalıdır.");

        // Version 1 originally stored a template's narrative in the editable design description.
        var samples = SoundInsulationLibrary.GetSampleAssemblies();
        WallAssembly MigrateDescription(WallAssembly wall)
        {
            if (wall.TemplateName is not null || string.IsNullOrWhiteSpace(wall.Description)) return wall;
            var sample = samples.FirstOrDefault(item => item.Description == wall.Description);
            return sample is null ? wall : wall with { TemplateName = sample.Name, TemplateDescription = sample.Description, Description = "" };
        }
        return file with { Wall = MigrateDescription(file.Wall),
            Alternatives = file.Alternatives.Select(item => item with { Wall = MigrateDescription(item.Wall) }).ToArray(),
            Components = file.Components.Select(item => item with { Wall = MigrateDescription(item.Wall) }).ToArray() };
    }

    private static string RequireLocalPath(IStorageItem item) => item.TryGetLocalPath()
        ?? throw new IOException("Yerel bir dosya konumu seçin.");

    private static string SafeFileName(string name)
    {
        var clean = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(clean) ? "Ses_Yalitimi" : clean;
    }

    private static string[] ReadRecentProjects()
    {
        try
        {
            return File.Exists(RecentFilePath)
                ? (JsonSerializer.Deserialize<string[]>(File.ReadAllText(RecentFilePath)) ?? [])
                    .Where(File.Exists).Take(10).ToArray()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    private void RememberProject(string path)
    {
        var fullPath = Path.GetFullPath(path);
        RecentProjects = new[] { fullPath }.Concat(ReadRecentProjects()
            .Where(item => !string.Equals(item, fullPath, StringComparison.OrdinalIgnoreCase))).Take(10).ToArray();
        try { GuvenliDosyaYazmaServisi.Yaz(RecentFilePath, JsonSerializer.Serialize(RecentProjects)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
