using System.Collections.ObjectModel;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.RoomModes;
using Kst.Acoustics.Core.RoomModes.Diffusers;

namespace Kst.Acoustics.App.ViewModels;

public sealed record RoomModesComparison(RoomModesScenario Scenario, string Summary)
{
    public string Name => Scenario.Name;
}

public partial class RoomModesViewModel
{
    [ObservableProperty] private string _scenarioName = "Oda 1";
    [ObservableProperty] private string _fileStatus = "";
    public ObservableCollection<RoomModesComparison> ComparisonScenarios { get; } = [];

    private RoomModesScenario SnapshotScenario()
    {
        if ((!IndependentPanel && !HasValidRoomInputs) || !HasValidPanelInputs)
            throw new InvalidDataException("Kaydetmeden önce oda ve panel girişlerini tamamlayın.");
        var mode = SelectedIndices is { } i ? new ScenarioMode(i.X, i.Y, i.Z) : null;
        var scenario = new RoomModesScenario(ScenarioName?.Trim() ?? "", LengthXInput, LengthYInput, LengthZInput, Temperature,
            MaxFrequencyInput, Rt60, DiffuserTargetFrequency, DiffuserPrimeOrder, DiffuserWellWidthMm,
            PanelHeightInput, DiffuserMaxDepthMm, DividerThicknessInput, FollowSelectedMode,
            IndependentPanel, ActiveDiffuserType, mode);
        RoomModesScenarioStorage.Validate(scenario);
        return scenario;
    }

    private void UseScenario(RoomModesScenario s)
    {
        ApplyInputChanges(() =>
        {
            ScenarioName = s.Name;
            LengthXInput = s.LengthX;
            LengthYInput = s.LengthY;
            LengthZInput = s.LengthZ;
            Temperature = s.Temperature;
            MaxFrequencyInput = s.MaxFrequency;
            Rt60 = s.Rt60;
            IndependentPanel = s.IndependentPanel;
            DiffuserPrimeOrder = s.PrimeOrder;
            DiffuserWellWidthMm = s.WellWidthMm;
            PanelHeightInput = s.PanelHeightMm;
            DiffuserMaxDepthMm = s.MaxDepthMm;
            DividerThicknessInput = s.DividerThicknessMm;
            DiffuserTargetFrequency = s.TargetFrequencyHz;
            ActiveDiffuserIndex = s.PanelType == DiffuserType.Skyline2D ? 1 : 0;
            FollowSelectedMode = s.FollowSelectedMode;
        }, s.SelectedMode is { } m ? (m.X, m.Y, m.Z) : null);
    }

    [RelayCommand]
    private async Task CaptureScenarioAsync()
    {
        try
        {
            bool solved = await EnsureCurrentResultAsync();
            if (IsDisposed) return;
            var snapshot = SnapshotScenario();
            if (!solved && !IndependentPanel)
                throw new InvalidDataException("Karşılaştırma için geçerli oda hesabı gerekli.");
            var panel = ActivePanelResult;
            string room = solved ? $"{Result!.Modes.Count:N0} mod · Schroeder {Result.SchroederFrequency:0.#} Hz" : "Bağımsız panel";
            string type = ActiveDiffuserType == DiffuserType.Qrd1D ? "QRD" : "Skyline";
            var context = IndependentPanel ? "Bağımsız panel" : $"{LengthX:0.##} × {LengthY:0.##} × {LengthZ:0.##} m · {room}";
            var summary = $"{context} · {type} {DiffuserTargetFrequency:0.##} Hz · {panel?.PanelSizeText} · {panel?.SuitabilityText}";
            ComparisonScenarios.Add(new(snapshot, summary));
            FileStatus = $"Karşılaştırmaya eklendi · {snapshot.Name}";
        }
        catch (InvalidDataException ex) { FileStatus = ex.Message; }
    }

    [RelayCommand]
    private void RestoreScenario(RoomModesComparison? row)
    {
        if (row is null || !ComparisonScenarios.Contains(row)) return;
        UseScenario(row.Scenario);
        FileStatus = $"Senaryo uygulandı · {row.Name}";
    }

    [RelayCommand]
    private void RemoveScenario(RoomModesComparison? row)
    {
        if (row is not null) ComparisonScenarios.Remove(row);
    }

    [RelayCommand]
    private Task SaveScenarioAsync() => WriteFileAsync(".e4p06", "M06 senaryosu", async path =>
    {
        var current = SnapshotScenario();
        await Task.Run(() => RoomModesScenarioStorage.Save(path, current));
    });

    [RelayCommand]
    private async Task OpenScenarioAsync()
    {
        try
        {
            if (DialogOwner?.StorageProvider is not { } storage) return;
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "M06 senaryosu aç", AllowMultiple = false,
                FileTypeFilter = [FileType(".e4p06", "M06 senaryosu")]
            });
            if (files.Count == 0 || IsDisposed) return;
            using var file = files[0];
            var path = file.TryGetLocalPath() ?? throw new InvalidDataException("Yerel bir dosya seçin.");
            var scenario = await Task.Run(() => RoomModesScenarioStorage.Load(path));
            if (IsDisposed) return;
            UseScenario(scenario);
            FileStatus = $"Senaryo açıldı · {path}";
        }
        catch (Exception ex) when (IsFileProblem(ex)) { FileStatus = $"Senaryo açılamadı. {ex.Message}"; }
    }

    [RelayCommand]
    private Task ExportModesCsvAsync() => WriteFileAsync(".csv", "Tüm oda modları", async path =>
    {
        if (!await EnsureCurrentResultAsync() || IsDisposed || !HasCurrentResult || Result is not { } result)
            throw new InvalidDataException("Güncel ve geçerli bir oda hesabı gerekli.");
        await Task.Run(() => RoomModesExport.WriteModesCsv(path, result.Modes));
    });

    [RelayCommand]
    private Task ExportDiffuserCsvAsync() => ExportPanelAsync(false);

    [RelayCommand]
    private Task ExportDiffuserDxfAsync() => ExportPanelAsync(true);

    private Task ExportPanelAsync(bool dxf) => WriteFileAsync(dxf ? ".dxf" : ".csv", "Difüzör", async path =>
    {
        if (!IndependentPanel && !await EnsureCurrentResultAsync())
            throw new InvalidDataException("Oda hesabını tamamlayın veya bağımsız panel tasarımını seçin.");
        if (IsDisposed || !HasValidPanelInputs || ActivePanelResult is not { HasGeometry: true } panel)
            throw new InvalidDataException("Geçerli panel ölçülerini girin.");
        await Task.Run(() =>
        {
            if (dxf) RoomModesExport.WritePanelDxf(path, panel);
            else RoomModesExport.WritePanelCsv(path, panel);
        });
    });

    private async Task WriteFileAsync(string extension, string description, Func<string, Task> save)
    {
        try
        {
            if (DialogOwner?.StorageProvider is not { } storage) return;
            var name = Path.GetInvalidFileNameChars().Aggregate(ScenarioName ?? "", (value, c) => value.Replace(c, '_'));
            if (string.IsNullOrWhiteSpace(name)) name = "M06";
            using var selected = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = description, DefaultExtension = extension.TrimStart('.'),
                SuggestedFileName = $"{name} - {description}{extension}", FileTypeChoices = [FileType(extension, description)],
                ShowOverwritePrompt = true
            });
            if (selected is null || IsDisposed) return;
            var path = selected.TryGetLocalPath() ?? throw new InvalidDataException("Yerel bir dosya seçin.");
            if (Path.GetExtension(path).Length == 0) path += extension;
            await save(path);
            if (!IsDisposed) FileStatus = $"Kaydedildi · {path}";
        }
        catch (Exception ex) when (IsFileProblem(ex)) { FileStatus = $"Kayıt tamamlanamadı. {ex.Message}"; }
    }

    private static FilePickerFileType FileType(string extension, string name) => new(name) { Patterns = ["*" + extension] };
    private static bool IsFileProblem(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException;
}
