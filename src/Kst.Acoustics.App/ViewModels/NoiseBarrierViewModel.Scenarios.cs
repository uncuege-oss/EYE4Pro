using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.NoiseBarrier;

namespace Kst.Acoustics.App.ViewModels;

public sealed record NoiseBarrierTemplate(string Name, string Description, string Id);

public sealed class NoiseBarrierComparisonRow
{
    internal NoiseBarrierProject Snapshot { get; }

    internal NoiseBarrierComparisonRow(string name, NoiseBarrierProject snapshot, string before, string after, string improvement,
        string highestReceiverText, int receiverCount)
    {
        Name = name;
        Snapshot = snapshot;
        WithoutBarrierText = before;
        WithBarrierText = after;
        ImprovementText = improvement;
        HighestReceiverText = highestReceiverText;
        ReceiverCount = receiverCount;
    }

    public string Name { get; }
    public string WithoutBarrierText { get; }
    public string BeforeText => WithoutBarrierText;
    public string WithBarrierText { get; }
    public string ImprovementText { get; }
    public string HighestReceiverText { get; }
    public int ReceiverCount { get; }
    public int BarrierCount => Snapshot.Barriers.Count;
    public string Summary => $"{BarrierCount} bariyer · {ReceiverCount} alıcı · {WithoutBarrierText} → {WithBarrierText} · Δ {ImprovementText}";
}

public partial class NoiseBarrierViewModel
{
    private static readonly FilePickerFileType SpectrumFileType = new("Oktav spektrumu")
    {
        Patterns = ["*.csv", "*.tsv", "*.txt"]
    };

    public IReadOnlyList<NoiseBarrierTemplate> TemplateOptions { get; } =
    [
        new("Tek nokta", "Bir noktasal kaynak ve tek bariyer.", "point"),
        new("Çift yönlü yol", "İki trafik hattı ve cephe önünde bariyer.", "road"),
        new("Hassas cephe", "Kısa cephede sık alıcı örneklemesi.", "facade"),
        new("Seri bariyer", "Aynı güzergahta iki ardışık bariyer.", "series"),
        new("Alt açıklıklı bariyer", "Yerden 0,75 m yükseltilmiş bariyer.", "gap")
    ];

    public ObservableCollection<NoiseBarrierComparisonRow> ComparisonRows { get; } = [];
    [ObservableProperty] private string _comparisonName = "";

    [RelayCommand]
    private void ApplyTemplate(NoiseBarrierTemplate? template)
    {
        if (template is null || _disposed) return;
        var design = CreateDefaultProject();
        design.Name = template.Name;
        design.CreatedAt = Project.CreatedAt;
        switch (template.Id)
        {
            case "road":
                design.Sources =
                [
                    new NoiseSource { Name = "1. yön", Type = SourceType.Traffic, X = -40, XEnd = 40, Y = -23, YEnd = -23 },
                    new NoiseSource { Name = "2. yön", Type = SourceType.Traffic, X = 40, XEnd = -40, Y = -27, YEnd = -27 }
                ];
                design.Barriers[0].Length = 46;
                break;
            case "facade":
                design.Building.Width = 12;
                design.Building.Height = 9;
                design.Building.FacadeGridColumns = 13;
                design.Building.FacadeGridRows = 7;
                design.Sources[0].X = -6;
                break;
            case "series":
                var second = CloneBarrier(design.Barriers[0]);
                second.Name = "Bariyer 2";
                second.DistanceFromBuilding = 12;
                second.Height = 5;
                design.Barriers.Add(second);
                break;
            case "gap":
                design.Barriers[0].BaseZ = .75;
                break;
            case "point":
                break;
            default:
                return;
        }

        Project = design;
        FileStatusText = $"Şablon uygulandı · {template.Name}";
    }

    [RelayCommand]
    private void CopyBarrier(BarrierModel? barrier)
    {
        barrier ??= SelectedBarrier;
        if (barrier is null || !BarrierRows.Contains(barrier)) return;
        var copy = CloneBarrier(barrier);
        copy.Name = $"{barrier.Name} · Kopya";
        AttachBarrier(copy);
    }

    [RelayCommand]
    private void CopySource(NoiseSource? source)
    {
        source ??= SelectedSource;
        if (source is null || !SourceRows.Contains(source)) return;
        var copy = CloneSource(source);
        copy.Name = $"{source.Name} · Kopya";
        AttachSource(copy);
    }

    [RelayCommand]
    private async Task CaptureComparisonAsync()
    {
        if (await EnsureFullResultAsync() is not { } result || _disposed) return;
        var receivers = result.Receivers.Where(receiver => receiver.HasResult).ToArray();
        if (receivers.Length == 0)
        {
            FileStatusText = "Karşılaştırma için geçerli alıcı sonucu gerekli.";
            return;
        }

        var name = string.IsNullOrWhiteSpace(ComparisonName) ? $"Alternatif {ComparisonRows.Count + 1}" : ComparisonName.Trim();
        var highest = receivers.MaxBy(receiver => receiver.TotalDbAWithBarrier)!;
        double before = EnergyAverage(receivers.Select(receiver => receiver.TotalDbANoBarrier));
        double after = EnergyAverage(receivers.Select(receiver => receiver.TotalDbAWithBarrier));
        ComparisonRows.Add(new NoiseBarrierComparisonRow(name, CloneProjectInputs(result, result.EmbeddedMaterials),
            $"{before:F1} dB(A)", $"{after:F1} dB(A)", $"{before - after:F1} dB",
            $"R{highest.Id} · {highest.TotalDbAWithBarrier:F1} dB(A)", receivers.Length));
        ComparisonName = "";
        FileStatusText = $"Karşılaştırma eklendi · {name}";
    }

    [RelayCommand]
    private void RestoreComparison(NoiseBarrierComparisonRow? row)
    {
        if (row is null || !ComparisonRows.Contains(row)) return;
        _restoring = true;
        try
        {
            Project.Barriers = row.Snapshot.Barriers.Select(CloneBarrier).ToList();
            PopulateRows();
            var alternatives = row.Snapshot.EmbeddedMaterials;
            var archivedIds = alternatives.Select(material => material.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            ApplyLibraryCatalogChange(Materials.Where(material => !archivedIds.Contains(material.Id))
                .Concat(alternatives).ToArray(), SelectedMaterial?.Id);
        }
        finally { _restoring = false; }

        NoticePlanEdit();
        FileStatusText = $"Bariyer düzeni uygulandı · {row.Name}";
    }

    [RelayCommand]
    private void RemoveComparison(NoiseBarrierComparisonRow? row)
    {
        if (row is not null) ComparisonRows.Remove(row);
    }

    partial void OnDocumentReplaced() => ComparisonRows.Clear();

    [RelayCommand]
    private async Task ImportSourceSpectrumAsync(NoiseSource? source)
    {
        source ??= SelectedSource;
        if (source is not { IsTraffic: false } || !SourceRows.Contains(source) || DialogOwner is not { } owner) return;

        try
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Kaynak oktav spektrumunu aç",
                FileTypeFilter = [SpectrumFileType]
            });
            if (files.Count == 0) return;
            var path = files[0].TryGetLocalPath() ?? throw new IOException("Yerel bir spektrum dosyası seçin.");
            var spectrum = ReadSourceSpectrum(await File.ReadAllLinesAsync(path));
            if (_disposed || !SourceRows.Contains(source) || source.IsTraffic) return;

            double maximum = spectrum.Values.Max();
            double overall = maximum + 10 * Math.Log10(spectrum.Values.Sum(level => Math.Pow(10, (level - maximum) / 10)));
            BeginPlanEdit();
            try
            {
                source.Lw = spectrum;
                source.OverallLw = overall;
            }
            finally { CommitPlanEdit(); }
            FileStatusText = $"{spectrum.Count} oktav bandı aktarıldı · Lw {overall:F1} dB";
        }
        catch (Exception ex) { FileStatusText = $"Kaynak spektrumu açılamadı. {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ExportSourceSpectrumTemplateAsync()
    {
        if (DialogOwner is not { } owner) return;
        try
        {
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Kaynak spektrumu Excel/CSV örneğini kaydet",
                DefaultExtension = "csv",
                SuggestedFileName = "Kaynak_Oktav_Ornegi.csv",
                FileTypeChoices = [new FilePickerFileType("Oktav spektrumu CSV") { Patterns = ["*.csv"] }]
            });
            if (file is null) return;
            var path = file.TryGetLocalPath() ?? throw new IOException("Yerel bir çıktı yolu seçin.");
            if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Spektrum örneği .csv uzantılı olmalıdır.");

            // The sample contains octave-band sound power levels, before propagation.
            int[] example = [82, 88, 92, 96, 98, 95, 90, 82];
            var lines = NoiseBarrierEngine.OctaveBands.Select((frequency, index) => $"{frequency:F0};{example[index]}");
            string contents = "Frekans (Hz);Lw (dB)" + Environment.NewLine + string.Join(Environment.NewLine, lines);
            await GuvenliDosyaYazmaServisi.YazAsync(path, contents + Environment.NewLine);
            FileStatusText = $"Spektrum örneği kaydedildi · {path}";
        }
        catch (Exception ex) { FileStatusText = $"Spektrum örneği kaydedilemedi. {ex.Message}"; }
    }

    public static Dictionary<double, double> ReadSourceSpectrum(IEnumerable<string> lines)
    {
        var spectrum = new Dictionary<double, double>();
        int rowNumber = 0;
        bool mayBeHeader = true;
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        foreach (var line in lines)
        {
            rowNumber++;
            var text = line.Trim().TrimStart('\uFEFF');
            if (text.Length == 0 || text.StartsWith('#')) continue;

            char separator = text.Contains(';') ? ';' : text.Contains('\t') ? '\t' : ',';
            var values = text.Split(separator, StringSplitOptions.TrimEntries);
            if (mayBeHeader && values.Length == 2 &&
                (values[0].StartsWith("Frekans", StringComparison.OrdinalIgnoreCase)
                 || values[0].StartsWith("Frequency", StringComparison.OrdinalIgnoreCase)
                 || values[0].Equals("Hz", StringComparison.OrdinalIgnoreCase)))
            {
                mayBeHeader = false;
                continue;
            }
            mayBeHeader = false;

            if (values.Length != 2 || !int.TryParse(values[0], CultureInfo.InvariantCulture, out int frequency)
                || !NoiseBarrierEngine.OctaveBands.Contains(frequency)
                || (!double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double level)
                    && !double.TryParse(values[1], NumberStyles.Float, turkish, out level))
                || !double.IsFinite(level) || !spectrum.TryAdd(frequency, level))
                throw new InvalidDataException($"Satır {rowNumber} · Bir oktav merkezi ve sonlu Lw (dB) değeri girin. Her bant bir kez yazılmalıdır.");
        }

        if (spectrum.Count == 0) throw new InvalidDataException("Dosyada kullanılabilir oktav bandı bulunamadı.");
        return spectrum;
    }
}
