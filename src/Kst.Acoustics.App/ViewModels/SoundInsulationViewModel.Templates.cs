using System.Globalization;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Kst.Acoustics.App.Views;
using Kst.Acoustics.Core.SoundInsulation;

namespace Kst.Acoustics.App.ViewModels;

public sealed record SoundInsulationTemplate(string Name, WallAssembly Wall,
    SoundInsulationComponentFile[]? Components = null);
public sealed record SoundInsulationComponentTemplate(string Name, WallAssembly Wall, string Role);

public partial class SoundInsulationViewModel
{
    private static readonly FilePickerFileType MeasuredBandFileType = new("Ölçüm bantları") { Patterns = ["*.csv", "*.txt", "*.tsv"] };

    public IReadOnlyList<SoundInsulationTemplate> TemplateOptions { get; } = CreateTemplates();
    public IReadOnlyList<SoundInsulationComponentTemplate> CompositeTemplateOptions { get; } = CreateComponentTemplates();

    private static IReadOnlyList<SoundInsulationTemplate> CreateTemplates()
    {
        var samples = SoundInsulationLibrary.GetSampleAssemblies();
        var baseWall = samples.First(sample => sample.Id == "ISO_01");
        var openings = CreateComponentTemplates();
        var composite = new SoundInsulationTemplate("Beton duvar + kapı + pencere", baseWall,
        [
            new(baseWall, 10, CompositeElementViewModel.Wall),
            new(openings[0].Wall, 2, CompositeElementViewModel.Door),
            new(openings[1].Wall, 1.5, CompositeElementViewModel.Window)
        ]);
        return [.. samples.Select(sample => new SoundInsulationTemplate(sample.Name, sample)), composite];
    }

    private static IReadOnlyList<SoundInsulationComponentTemplate> CreateComponentTemplates()
    {
        var wood = SoundInsulationLibrary.GetBuiltInMaterials().First(material => material.Id == "PLYWOOD");
        var door = new WallAssembly("M03_DOOR", "Kontrplak kapı kanadı", [new(wood, .042)],
            "42 mm homojen kanat için hesap şablonu. Kasa, conta ve çevre boşlukları modele dahil edilmez.");
        var window = SoundInsulationLibrary.GetSampleAssemblies().First(sample => sample.Id == "TMM_01");
        return
        [
            new("Kapı kanadı · 42 mm", door, CompositeElementViewModel.Door),
            new("Çift cam · 4–12–4", window, CompositeElementViewModel.Window)
        ];
    }

    [RelayCommand]
    private void ApplyTemplate(SoundInsulationTemplate? template)
    {
        if (template is null || _disposed) return;
        _restoring = true;
        try
        {
            ReplaceLayers(template.Wall with { Id = _designId, Name = template.Name, Description = "",
                TemplateName = template.Name, TemplateDescription = template.Wall.Description });
            if (template.Components is not null)
            {
                foreach (var row in CompositeElements) row.PropertyChanged -= OnCompositeChanged;
                CompositeElements.Clear();
                UseGrossWallArea = true;
                GrossWallAreaM2 = template.Components.First(component => component.Role == CompositeElementViewModel.Wall).AreaM2;
                foreach (var component in template.Components)
                    AddCompositeRow(new CompositeElementViewModel(component.Wall, component.AreaM2, component.Role));
            }
        }
        finally { _restoring = false; }

        DesignEdited();
        CalculateComposite();
        RefreshSavedResults();
        StatusMessage = $"Şablon uygulandı · {template.Name}";
    }

    [RelayCommand]
    private void AddCompositeTemplate(SoundInsulationComponentTemplate? template)
    {
        if (template is null || _disposed) return;
        AddCompositeRow(new CompositeElementViewModel(template.Wall, 1, template.Role));
        TrackDocumentEdit();
        RefreshSavedResults();
    }

    [RelayCommand]
    private async Task AddMeasuredCompositeAsync()
    {
        if (DialogOwner is not { } owner) return;
        long project = DocumentGeneration;
        try
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Ölçülmüş frekans ve R değerlerini içe aktar",
                FileTypeFilter = [MeasuredBandFileType]
            });
            if (files.Count == 0 || _disposed || project != DocumentGeneration) return;
            var path = RequireLocalPath(files[0]);
            var (spectrum, columns) = await Task.Run(() => ParseMeasuredSpectrum(File.ReadLines(path)));
            if (_disposed || project != DocumentGeneration) return;
            var examples = spectrum.Take(3).Select(band => $"{band.Key} Hz    {band.Value:R} dB");
            var preview = $"Hedef proje · {Name}\nDosya · {Path.GetFileName(path)}\n{columns}\n"
                + $"{spectrum.Count} bant · Ölçülen ses azaltma indisi R (dB)\n\n"
                + string.Join(Environment.NewLine, examples);
            if (await PanelDecision.Ask(owner, "Ölçüm aktarımını doğrula", preview, "R (dB) olarak ekle", "Vazgeç") != 1
                || _disposed || project != DocumentGeneration) return;
            var component = new WallAssembly(Guid.NewGuid().ToString(), Path.GetFileNameWithoutExtension(path), [],
                $"Ölçüm dosyası · {Path.GetFileName(path)} · ses azaltma indisi R (dB).");
            AddCompositeRow(new CompositeElementViewModel(component, 1, CompositeElementViewModel.Window, spectrum));
            TrackDocumentEdit();
            StatusMessage = $"{spectrum.Count} ölçüm bandı eklendi · {path}";
        }
        catch (Exception ex)
        {
            if (!_disposed && project == DocumentGeneration)
                StatusMessage = $"Ölçüm bantları açılamadı. {ex.Message}";
        }
    }

    public static IReadOnlyDictionary<int, double> ReadMeasuredSpectrum(IEnumerable<string> lines) =>
        ParseMeasuredSpectrum(lines).Spectrum;

    private static (Dictionary<int, double> Spectrum, string Columns) ParseMeasuredSpectrum(IEnumerable<string> lines)
    {
        var spectrum = new Dictionary<int, double>();
        int rowNumber = 0;
        bool canSkipHeader = true;
        int frequencyColumn = 0;
        int lossColumn = 1;
        string columns = "Başlık yok · 1. sütun frekans (Hz), 2. sütun R (dB) olarak kullanılacak.";
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        foreach (var line in lines)
        {
            rowNumber++;
            var text = line.Trim().TrimStart('\uFEFF');
            if (text.Length == 0 || text.StartsWith('#')) continue;

            char separator = text.Contains(';') ? ';' : text.Contains('\t') ? '\t' : ',';
            var values = text.Split(separator).Select(cell => cell.Trim().Trim('"').Trim()).ToArray();
            if (canSkipHeader && !int.TryParse(values[0], CultureInfo.InvariantCulture, out _))
            {
                var headers = values.Select(cell => string.Concat(cell.Where(c => !char.IsWhiteSpace(c)))
                    .ToLowerInvariant().Replace('[', '(').Replace(']', ')')).ToArray();
                frequencyColumn = Array.FindIndex(headers, column => column is "frekans" or "frekans(hz)"
                    or "frequency" or "frequency(hz)" or "f(hz)" or "hz");
                lossColumn = Array.FindIndex(headers, column => column is "r" or "r(db)" or "r/db" or "tl" or "tl(db)"
                    or "transmissionloss(db)" or "soundreductionindex(db)" or "sesazaltmaindisi(db)");
                if (values.Length != 2 || frequencyColumn < 0 || lossColumn < 0)
                    throw new InvalidDataException($"Satır {rowNumber} · Başlık «{text}». Frekans (Hz) ve R (dB) sütunları gerekir. "
                        + "Dn,e küçük eleman düzey farkıdır, τ boyutsuz iletim katsayısıdır. Bu büyüklükler R olarak aktarılamaz.");
                columns = $"Sütun eşlemesi · {values[frequencyColumn]} → frekans (Hz), {values[lossColumn]} → R (dB)";
                canSkipHeader = false;
                continue;
            }
            canSkipHeader = false;

            if (values.Length != 2 || !int.TryParse(values[frequencyColumn], CultureInfo.InvariantCulture, out int frequency)
                || !SoundInsulationConstants.ThirdOctaveBands.Contains(frequency)
                || (!double.TryParse(values[lossColumn], NumberStyles.Float, CultureInfo.InvariantCulture, out var loss)
                    && !double.TryParse(values[lossColumn], NumberStyles.Float, turkish, out loss))
                || !double.IsFinite(loss) || loss < 0 || !spectrum.TryAdd(frequency, loss))
                throw new InvalidDataException($"Satır {rowNumber} · Beklenen değerler benzersiz bir üçte bir oktav merkezi ve dB cinsinden R değeridir.");
        }

        if (spectrum.Count == 0) throw new InvalidDataException("Dosyada ölçüm bandı bulunamadı.");
        return (spectrum, columns);
    }
}
