using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.App.Reports;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.ViewModels;

public partial class NoiseBarrierViewModel
{
    private static readonly FilePickerFileType ProjectFileType = new("Ses bariyeri projesi") { Patterns = ["*.kstnb"] };
    private static readonly FilePickerFileType ProjectReadFileType = new("Ses bariyeri projesi ve yedeği") { Patterns = ["*.kstnb", "*.kstnb.bak"] };
    private static readonly FilePickerFileType PdfFileType = new("PDF raporu") { Patterns = ["*.pdf"] };
    private static readonly FilePickerFileType CsvFileType = new("CSV alıcı sonuçları") { Patterns = ["*.csv"] };
    private static readonly FilePickerFileType ExcelFileType = new("Excel malzeme tablosu") { Patterns = ["*.xlsx"] };

    private static readonly string RecentFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "KstAcoustics", "noise_barrier_recent.json");

    private List<NoiseBarrierMaterial> _catalogMaterials = [];
    private string? _currentProjectPath;
    private bool _documentOperation;
    private bool _catalogWriteInProgress;

    [ObservableProperty] private string _fileStatusText = "Yeni proje";
    [ObservableProperty] private string _materialStatusText = "Kütüphane hazır.";
    [ObservableProperty] private bool _manualUseBandValues;
    [ObservableProperty] private IReadOnlyList<string> _recentProjects = ReadRecentFiles();

    private IStorageProvider? FilePicker =>
        DialogOwner?.StorageProvider ??
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;

    private void LoadMaterials()
    {
        _catalogMaterials = NoiseBarrierLibraryService.LoadLibrary();
        Materials.Clear();
        foreach (var material in _catalogMaterials)
            Materials.Add(material.Copy());
        SelectedMaterial = Materials.FirstOrDefault();
        MaterialStatusText = NoiseBarrierLibraryService.LastError ?? "Kütüphane hazır.";
    }

    [RelayCommand]
    private Task SaveProjectAsync() => WithDocumentOperationAsync(() => SaveProjectCoreAsync());

    [RelayCommand]
    private Task SaveProjectAsAsync() => WithDocumentOperationAsync(() => SaveProjectCoreAsync(choosePath: true));

    private async Task<bool> SaveProjectCoreAsync(bool choosePath = false)
    {
        try
        {
            var path = _currentProjectPath;
            if (choosePath || path is null)
                path = await PickSavePathAsync("Ses bariyeri projesini kaydet", "Ses_Bariyeri.kstnb", "kstnb", ProjectFileType);
            if (path is null || _disposed)
                return false;

            var liveProject = Project;
            var fingerprint = CaptureFileInputFingerprint();
            var inputs = CaptureProjectInputs();
            await Task.Run(() => NoiseBarrierProjectStorage.WriteAsync(path, inputs, inputs.EmbeddedMaterials));
            if (_disposed)
                return true;

            if (ReferenceEquals(liveProject, Project))
            {
                _currentProjectPath = path;
                MarkSaved(fingerprint);
            }

            FileStatusText = AddRecentFile(path, $"Proje kaydedildi · {path}");
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            FileStatusText = $"Proje kaydedilemedi. {ex.Message}";
            return false;
        }
    }

    [RelayCommand]
    private Task LoadProjectAsync() => WithDocumentOperationAsync(async () =>
    {
        if (FilePicker is not { } picker)
            return;
        try
        {
            var files = await picker.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Ses bariyeri projesini aç",
                FileTypeFilter = [ProjectReadFileType]
            });
            if (files.Count > 0)
                await OpenProjectCoreAsync(GetLocalPath(files[0]));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            FileStatusText = $"Proje açılamadı. {ex.Message}";
        }
    });

    [RelayCommand]
    private Task OpenRecentAsync(string? path) => WithDocumentOperationAsync(async () =>
    {
        if (!string.IsNullOrWhiteSpace(path))
            await OpenProjectCoreAsync(path);
    });

    private async Task OpenProjectCoreAsync(string path)
    {
        try
        {
            var staged = await NoiseBarrierProjectStorage.ReadAsync(path);
            if (!await ConfirmLeaveAsync() || _disposed)
                return;

            if (_catalogWriteInProgress)
                throw new InvalidDataException("Proje açılmadan önce kütüphane kaydının tamamlanması gerekiyor.");
            var catalog = NoiseBarrierLibraryService.LoadLibrary();
            var scoped = NoiseBarrierProjectStorage.ResolveMaterials(staged.Project, catalog);
            var isBackup = path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase);
            _catalogMaterials = catalog;
            CommitLoadedProject(staged.Project, scoped, isBackup ? null : path);
            var status = isBackup ? $"Proje yedekten açıldı · {path}" : $"Proje açıldı · {path}";
            if (staged.Notice is { } notice)
                status = $"{status} · {notice}";
            FileStatusText = AddRecentFile(path, status);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            var backup = File.Exists(path + ".bak") ? " Önceki kayıt .bak dosyasında bulunuyor." : "";
            FileStatusText = $"Proje açılamadı. {ex.Message}{backup}";
        }
    }

    private async Task WithDocumentOperationAsync(Func<Task> action)
    {
        if (_documentOperation || _disposed)
            return;
        _documentOperation = true;
        try { await action(); }
        finally { _documentOperation = false; }
    }

    [RelayCommand]
    private Task ExportPdfAsync() => ExportResultsAsync(pdf: true);

    [RelayCommand]
    private Task ExportResultsCsvAsync() => ExportResultsAsync(pdf: false);

    private async Task ExportResultsAsync(bool pdf)
    {
        try
        {
            var exportProject = Project;
            var result = await EnsureFullResultAsync();
            if (_disposed)
                return;
            if (!ReferenceEquals(exportProject, Project) || result is null ||
                !result.Receivers.Any(receiver => receiver.HasResult))
            {
                FileStatusText = "Rapor için geçerli bir tam hesap gerekir.";
                return;
            }

            var path = await PickSavePathAsync(pdf ? "PDF raporunu kaydet" : "Alıcı sonuçlarını kaydet",
                pdf ? "Ses_Bariyeri_Raporu.pdf" : "Ses_Bariyeri_Alicilar.csv", pdf ? "pdf" : "csv",
                pdf ? PdfFileType : CsvFileType);
            if (path is null || _disposed)
                return;

            if (!ReferenceEquals(exportProject, Project))
                return;
            var fingerprint = CaptureFileInputFingerprint();
            result = await EnsureFullResultAsync();
            bool IsCurrent() => !_disposed && ReferenceEquals(exportProject, Project) &&
                string.Equals(CaptureFileInputFingerprint(), fingerprint, StringComparison.Ordinal);

            if (result is null || !result.Receivers.Any(receiver => receiver.HasResult) || !IsCurrent())
            {
                if (!_disposed && ReferenceEquals(exportProject, Project))
                    FileStatusText = "Rapor için geçerli bir tam hesap gerekir.";
                return;
            }

            var bytes = await Task.Run(() => pdf
                ? NoiseBarrierPdfReport.Create(result)
                : Encoding.UTF8.GetBytes("\uFEFF" + NoiseBarrierPdfReport.CreateReceiverCsv(result)));
            var written = await WriteExportBytesAsync(path, bytes, IsCurrent);
            if (!_disposed && ReferenceEquals(exportProject, Project))
                FileStatusText = written ? $"Rapor kaydedildi · {path}" : "Girdiler değiştiği için rapor kaydedilmedi.";
        }
        catch (Exception ex) when (IsFileError(ex) || ex is InvalidOperationException)
        {
            FileStatusText = $"Rapor kaydedilemedi. {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task AddManualMaterialAsync()
    {
        var name = NewMaterialName?.Trim() ?? "";
        var material = new NoiseBarrierMaterial
        {
            Id = CreateCatalogMaterialId(name, Materials),
            Name = name,
            Category = string.IsNullOrWhiteSpace(ManualMaterialCategory) ? "Özel" : ManualMaterialCategory.Trim(),
            ThicknessMm = ManualMaterialThicknessMm,
            SurfaceMass = ManualMaterialSurfaceMass,
            Rw = NewMaterialRw,
            Nrc = NewMaterialNrc,
            Source = "Manuel",
            Confidence = 80
        };

        if (ManualUseBandValues)
        {
            material.TransmissionLoss = new()
            {
                [63] = NewMaterialTl63, [125] = NewMaterialTl125, [250] = NewMaterialTl250,
                [500] = NewMaterialTl500, [1000] = NewMaterialTl1k, [2000] = NewMaterialTl2k,
                [4000] = NewMaterialTl4k, [8000] = NewMaterialTl8k
            };
            material.AbsorptionCoefficients = new()
            {
                [63] = NewMaterialAlpha63, [125] = NewMaterialAlpha125, [250] = NewMaterialAlpha250,
                [500] = NewMaterialAlpha500, [1000] = NewMaterialAlpha1k, [2000] = NewMaterialAlpha2k,
                [4000] = NewMaterialAlpha4k, [8000] = NewMaterialAlpha8k
            };
        }

        try
        {
            await SaveCatalogAsync([.. _catalogMaterials, material], material.Id);
            MaterialStatusText = $"{material.Name} eklendi.";
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            MaterialStatusText = $"Malzeme kaydedilemedi. {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportBarrierMaterialsFromExcelAsync()
    {
        if (FilePicker is not { } picker)
            return;
        try
        {
            var files = await picker.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Ses bariyeri malzemelerini Excel’den aktar",
                FileTypeFilter = [ExcelFileType]
            });
            if (files.Count == 0)
                return;

            var path = GetLocalPath(files[0]);
            if (!string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Malzeme aktarımı için bir .xlsx dosyası seçin.");

            var result = await Task.Run(() => NoiseBarrierLibraryService.ImportFromExcelDetailed(path));
            if (_disposed)
                return;

            var proposed = _catalogMaterials.Select(material => material.Copy()).ToList();
            var occupied = Materials.Select(material => material.Id)
                .Concat(proposed.Select(material => material.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var messages = result.Errors.Concat(result.Warnings).ToList();
            var added = new List<NoiseBarrierMaterial>();
            foreach (var material in result.Materials)
            {
                if (!occupied.Add(material.Id))
                {
                    messages.Add($"Satır {result.RowNumbers[material.Id]}: '{material.Id}' kimliği zaten var. Excel’de benzersiz bir kimlik verin.");
                    continue;
                }

                added.Add(material);
                proposed.Add(material);
            }

            if (added.Count > 0)
                await SaveCatalogAsync(proposed, added[0].Id);
            MaterialStatusText = $"{added.Count} malzeme aktarıldı." +
                (messages.Count == 0 ? "" : Environment.NewLine + string.Join(Environment.NewLine, messages));
        }
        catch (Exception ex) when (IsFileError(ex) ||
            ex is InvalidOperationException or FormatException or System.IO.FileFormatException or DocumentFormat.OpenXml.Packaging.OpenXmlPackageException)
        {
            MaterialStatusText = $"Excel aktarılmadı. {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportBarrierMaterialTemplateAsync()
    {
        try
        {
            var path = await PickSavePathAsync("Excel malzeme şablonunu kaydet", "Ses_Bariyeri_Malzemeleri.xlsx", "xlsx", ExcelFileType);
            if (path is null || _disposed)
                return;
            await Task.Run(() => NoiseBarrierLibraryService.GenerateExcelTemplate(path));
            MaterialStatusText = $"Excel şablonu kaydedildi · {path}";
        }
        catch (Exception ex) when (IsFileError(ex) || ex is InvalidOperationException)
        {
            MaterialStatusText = $"Excel şablonu kaydedilemedi. {ex.Message}";
        }
    }

    internal IReadOnlyList<NoiseBarrierMaterial> BeginMaterialLibraryEdit() =>
        _catalogMaterials.Select(material => material.Copy()).ToArray();

    internal Task CommitMaterialLibraryEditAsync(IReadOnlyList<NoiseBarrierMaterial> draft, string? selectedId) =>
        SaveCatalogAsync(draft, selectedId);

    private async Task SaveCatalogAsync(IReadOnlyList<NoiseBarrierMaterial> proposed, string? selectedId)
    {
        if (_catalogWriteInProgress)
            throw new InvalidDataException("Kütüphane kaydı sürüyor.");
        _catalogWriteInProgress = true;
        try
        {
            var staged = NoiseBarrierLibraryService.GetBuiltInMaterials();
            staged.AddRange(proposed.Where(material => !NoiseBarrierLibraryService.IsBuiltIn(material.Id))
                .Select(material => material.Copy()));
            await Task.Run(() => NoiseBarrierLibraryService.SaveUserCatalog(staged));
            if (_disposed)
                return;
            _catalogMaterials = staged;
            var scoped = NoiseBarrierProjectStorage.ResolveMaterials(Project, staged);
            ApplyLibraryCatalogChange(scoped, selectedId);
        }
        finally { _catalogWriteInProgress = false; }
    }

    internal static string CreateCatalogMaterialId(string name, IEnumerable<NoiseBarrierMaterial> materials)
    {
        var slug = string.Join('_', new string(name.ToLowerInvariant()
            .Select(character => char.IsLetterOrDigit(character) ? character : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var baseId = slug.Length == 0 ? "manual_bariyer" : "manual_" + slug;
        var occupied = materials.Select(material => material.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = baseId;
        for (int suffix = 2; occupied.Contains(candidate); suffix++)
            candidate = $"{baseId}_{suffix}";
        return candidate;
    }

    private async Task<string?> PickSavePathAsync(string title, string name, string extension, FilePickerFileType type)
    {
        if (FilePicker is not { } picker)
            return null;
        var file = await picker.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = extension,
            FileTypeChoices = [type],
            ShowOverwritePrompt = true
        });
        if (file is null)
            return null;

        var path = GetLocalPath(file);
        var actualExtension = Path.GetExtension(path);
        if (actualExtension.Length == 0)
            return $"{path}.{extension}";
        if (!string.Equals(actualExtension, "." + extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Bu işlem için .{extension} uzantısını kullanın.");
        return path;
    }

    private static string GetLocalPath(IStorageItem item) =>
        item.TryGetLocalPath() ?? throw new InvalidDataException("Yerel bir dosya seçin.");

    private static async Task<bool> WriteExportBytesAsync(string path, byte[] bytes, Func<bool> isCurrent)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".m04-{Guid.NewGuid():N}.tmp");
        try
        {
            if (!isCurrent())
                return false;
            await File.WriteAllBytesAsync(temporary, bytes);
            if (!isCurrent())
                return false;
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string[] ReadRecentFiles()
    {
        try
        {
            if (!File.Exists(RecentFile))
                return [];
            var paths = JsonSerializer.Deserialize<string[]>(File.ReadAllText(RecentFile)) ?? [];
            return paths.Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
        }
        catch (Exception ex) when (IsFileError(ex)) { return []; }
    }

    private string AddRecentFile(string path, string status)
    {
        var recent = new[] { path }.Concat(RecentProjects)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
        RecentProjects = recent;
        try
        {
            GuvenliDosyaYazmaServisi.Yaz(RecentFile, JsonSerializer.Serialize(recent));
            return status;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return $"{status} · Son projeler listesi kaydedilemedi.";
        }
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException;
}
