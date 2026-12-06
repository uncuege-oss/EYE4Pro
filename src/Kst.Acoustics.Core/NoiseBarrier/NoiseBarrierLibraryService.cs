using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.NoiseBarrier;

public sealed record NoiseBarrierMaterialImportResult(
    IReadOnlyList<NoiseBarrierMaterial> Materials, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings,
    IReadOnlyDictionary<string, int> RowNumbers);

public static class NoiseBarrierLibraryService
{
    private static readonly string LibraryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "KstAcoustics", "noise_barrier_library.json");

    private static readonly double[] Bands = [63, 125, 250, 500, 1000, 2000, 4000, 8000];
    private static readonly string[] BandLabels = ["63", "125", "250", "500", "1k", "2k", "4k", "8k"];
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] MetadataHeaders =
        ["Id", "Ad", "Kategori", "Rw (dB)", "NRC", "Kalınlık mm", "Yüzey Kütlesi kg/m2", "Kaynak", "Güven %"];
    private static readonly string[] Headers =
        [.. MetadataHeaders, .. BandLabels.Select(band => $"TL {band}Hz"), .. BandLabels.Select(band => $"Alpha {band}Hz")];

    public static string? LastError { get; private set; }

    public static List<NoiseBarrierMaterial> GetBuiltInMaterials()
    {
        List<NoiseBarrierMaterial> materials =
        [
            new() { Id = "concrete_std", Name = "Standart Beton Panel", Category = "Beton", ThicknessMm = 150, SurfaceMass = 350, Rw = 52, Nrc = 0.05, Source = "Yerleşik", Confidence = 95 },
            new() { Id = "metal_absorptive", Name = "Absorptif Metal Panel", Category = "Metal", ThicknessMm = 100, SurfaceMass = 25, Rw = 32, Nrc = 0.85, Source = "Yerleşik", Confidence = 90 },
            new() { Id = "acrylic_transparent", Name = "Akrilik Şeffaf Bariyer", Category = "Cam/Plastik", ThicknessMm = 20, SurfaceMass = 24, Rw = 30, Nrc = 0.05, Source = "Yerleşik", Confidence = 90 }
        ];
        foreach (var material in materials)
        {
            foreach (var band in Bands)
            {
                material.TransmissionLoss[band] = material.Rw;
                material.AbsorptionCoefficients[band] = material.Nrc;
            }
        }

        return materials;
    }

    public static bool IsBuiltIn(string id) =>
        string.Equals(id, "concrete_std", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "metal_absorptive", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "acrylic_transparent", StringComparison.OrdinalIgnoreCase);

    public static List<NoiseBarrierMaterial> LoadLibrary() => LoadLibrary(null);

    public static List<NoiseBarrierMaterial> LoadLibrary(string? path)
    {
        path ??= LibraryPath;
        LastError = null;
        var builtIn = GetBuiltInMaterials();
        if (!File.Exists(path))
            return builtIn;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Kütüphane malzeme dizisi okunamadı.");

            var users = new Dictionary<string, NoiseBarrierMaterial>(StringComparer.OrdinalIgnoreCase);
            var invalidIds = new List<string>();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                var material = ReadMaterialJson(entry);
                if (GetMaterialValidationError(material) is not null)
                {
                    invalidIds.Add(material.Id);
                    continue;
                }
                if (!IsBuiltIn(material.Id))
                    users[material.Id] = material;
            }

            if (invalidIds.Count > 0)
                LastError = $"Geçersiz malzeme kayıtları atlandı: {string.Join(", ", invalidIds)}.";
            return [.. builtIn, .. users.Values];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            LastError = $"Kütüphane okunamadı. {ex.Message}" +
                (File.Exists(path + ".bak") ? " Önceki kayıt .bak dosyasında bulunuyor." : "");
            return builtIn;
        }
    }

    public static void SaveLibrary(List<NoiseBarrierMaterial> materials)
    {
        LastError = null;
        try
        {
            SaveUserCatalog(materials);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            LastError = ex.Message;
        }
    }

    public static void SaveUserCatalog(IEnumerable<NoiseBarrierMaterial> materials, string? path = null)
    {
        var users = materials.Where(material => !IsBuiltIn(material.Id)).ToArray();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var material in users)
        {
            if (GetMaterialValidationError(material) is { } error)
                throw new InvalidDataException($"{material.Name}: {error}");
            if (!ids.Add(material.Id))
                throw new InvalidDataException($"'{material.Id}' malzeme kimliği tekrarlanıyor.");
        }

        GuvenliDosyaYazmaServisi.Yaz(path ?? LibraryPath, JsonSerializer.Serialize(users, NoiseBarrierProjectStorage.WriteOptions));
        LastError = null;
    }

    internal static NoiseBarrierMaterial ReadMaterialJson(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object ||
            json.Deserialize<NoiseBarrierMaterial>(NoiseBarrierProjectStorage.ReadOptions) is not { } material)
            throw new InvalidDataException("Malzeme kaydı okunamadı.");

        if (!NoiseBarrierProjectStorage.TryGetProperty(json, nameof(material.TransmissionLoss), out _))
            ReadLegacyBands(json, "Tl", material.TransmissionLoss);
        if (!NoiseBarrierProjectStorage.TryGetProperty(json, nameof(material.AbsorptionCoefficients), out _))
            ReadLegacyBands(json, "Alpha", material.AbsorptionCoefficients);
        return material;
    }

    private static void ReadLegacyBands(JsonElement json, string prefix, Dictionary<double, double> values)
    {
        for (var i = 0; i < Bands.Length; i++)
        {
            var name = prefix + BandLabels[i];
            if (!NoiseBarrierProjectStorage.TryGetProperty(json, name, out var band))
                continue;
            if (band.ValueKind != JsonValueKind.Number || !band.TryGetDouble(out var value) || !double.IsFinite(value))
                throw new InvalidDataException($"{name} bandı geçersiz.");
            values[Bands[i]] = value;
        }
    }

    public static string? GetMaterialValidationError(NoiseBarrierMaterial material)
    {
        if (string.IsNullOrWhiteSpace(material.Id) || string.IsNullOrWhiteSpace(material.Name))
            return "Kimlik ve ad boş olamaz.";
        if (!NonNegative(material.Rw) || !NonNegative(material.ThicknessMm) || !NonNegative(material.SurfaceMass))
            return "Rw, kalınlık ve yüzey kütlesi sonlu ve sıfır veya daha büyük olmalıdır.";
        if (!UnitInterval(material.Nrc) || material.Confidence is < 0 or > 100)
            return "NRC 0–1, güven yüzdesi 0–100 aralığında olmalıdır.";
        if (material.TransmissionLoss is null || material.AbsorptionCoefficients is null)
            return "TL ve soğurma bantları eksik.";
        if (material.TransmissionLoss.Any(band => !Bands.Contains(band.Key) || !NonNegative(band.Value)))
            return "TL bantları geçerli oktav frekansları ve sonlu, negatif olmayan değerler içermelidir.";
        if (material.AbsorptionCoefficients.Any(band => !Bands.Contains(band.Key) || !UnitInterval(band.Value)))
            return "Soğurma bantları geçerli oktav frekansları ve 0–1 aralığında değerler içermelidir.";
        return null;
    }

    private static bool NonNegative(double value) => double.IsFinite(value) && value >= 0;
    private static bool UnitInterval(double value) => value >= 0 && value <= 1;

    public static void ExportToExcel(string filePath, List<NoiseBarrierMaterial> materials)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Bariyer Malzemeleri");

        for (var i = 0; i < Headers.Length; i++)
            worksheet.Cell(1, i + 1).Value = Headers[i];
        var header = worksheet.Range(1, 1, 1, Headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightBlue;

        for (var i = 0; i < materials.Count; i++)
        {
            var row = i + 2;
            var material = materials[i];
            worksheet.Cell(row, 1).Value = material.Id;
            worksheet.Cell(row, 2).Value = material.Name;
            worksheet.Cell(row, 3).Value = material.Category;
            worksheet.Cell(row, 4).Value = material.Rw;
            worksheet.Cell(row, 5).Value = material.Nrc;
            worksheet.Cell(row, 6).Value = material.ThicknessMm;
            worksheet.Cell(row, 7).Value = material.SurfaceMass;
            worksheet.Cell(row, 8).Value = material.Source;
            worksheet.Cell(row, 9).Value = material.Confidence;
            for (var j = 0; j < Bands.Length; j++)
            {
                var frequency = Bands[j];
                if (material.TransmissionLoss.TryGetValue(frequency, out var loss))
                    worksheet.Cell(row, 10 + j).Value = loss;
                if (material.AbsorptionCoefficients.TryGetValue(frequency, out var alpha))
                    worksheet.Cell(row, 18 + j).Value = alpha;
            }
        }

        worksheet.Columns().AdjustToContents();
        workbook.SaveAs(filePath);
    }

    public static List<NoiseBarrierMaterial> ImportFromExcel(string filePath)
    {
        var result = ImportFromExcelDetailed(filePath);
        if (result.Errors.Count > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, result.Errors));
        return result.Materials.ToList();
    }

    public static NoiseBarrierMaterialImportResult ImportFromExcelDetailed(string filePath)
    {
        using var workbook = new XLWorkbook(filePath);
        var worksheet = workbook.Worksheet(1);
        var header = worksheet.FirstRowUsed()
            ?? throw new InvalidDataException("Excel çalışma sayfası boş.");

        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var cell in header.CellsUsed())
        {
            var key = NormalizeHeader(cell.GetString());
            if (key.Length > 0 && !columns.TryAdd(key, cell.Address.ColumnNumber))
                throw new InvalidDataException($"'{cell.GetString()}' sütun başlığı tekrarlanıyor.");
        }

        int Find(params string[] aliases)
        {
            foreach (var alias in aliases)
                if (columns.TryGetValue(NormalizeHeader(alias), out var index))
                    return index;
            return 0;
        }

        int Require(params string[] aliases)
        {
            var index = Find(aliases);
            return index > 0 ? index : throw new InvalidDataException($"'{aliases[0]}' sütunu bulunamadı.");
        }

        var idColumn = Require("Id", "Kimlik");
        var nameColumn = Require("Ad", "Name", "Malzeme");
        var rwColumn = Require("Rw (dB)", "Rw");
        var nrcColumn = Require("NRC");
        var tlColumns = Bands.Select((frequency, i) =>
            Require(Headers[9 + i], $"TL {frequency}Hz", $"TL {BandLabels[i]}")).ToArray();
        var alphaColumns = Bands.Select((frequency, i) =>
            Require(Headers[17 + i], $"Alpha {frequency}Hz", $"Alpha {BandLabels[i]}", $"α {BandLabels[i]}Hz")).ToArray();
        var categoryColumn = Find("Kategori", "Category");
        var thicknessColumn = Find("Kalınlık mm", "Thickness mm", "Kalınlık");
        var massColumn = Find("Yüzey Kütlesi kg/m2", "Yüzey Kütlesi kg/m²", "Surface Mass kg/m2");
        var sourceColumn = Find("Kaynak", "Source");
        var confidenceColumn = Find("Güven %", "Confidence %", "Güven");
        List<NoiseBarrierMaterial> materials = [];
        List<string> errors = [];
        List<string> warnings = [];
        var rowNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in worksheet.RowsUsed().Where(row => row.RowNumber() > header.RowNumber()))
        {
            try
            {
                var id = row.Cell(idColumn).GetString().Trim();
                var name = row.Cell(nameColumn).GetString().Trim();
                var confidence = ReadNumber(row, confidenceColumn) ?? 100;
                if (confidence is < 0 or > 100 || confidence != Math.Truncate(confidence))
                    throw new InvalidDataException("Güven yüzdesi 0–100 aralığında tam sayı olmalıdır.");
                var material = new NoiseBarrierMaterial
                {
                    Id = id,
                    Name = name,
                    Category = ReadText(row, categoryColumn),
                    Rw = ReadNumber(row, rwColumn, required: true)!.Value,
                    Nrc = ReadNumber(row, nrcColumn, required: true)!.Value,
                    ThicknessMm = ReadNumber(row, thicknessColumn) ?? 0,
                    SurfaceMass = ReadNumber(row, massColumn) ?? 0,
                    Source = ReadText(row, sourceColumn),
                    Confidence = (int)confidence
                };

                for (var i = 0; i < Bands.Length; i++)
                {
                    if (ReadNumber(row, tlColumns[i]) is { } loss)
                        material.TransmissionLoss[Bands[i]] = loss;
                    if (ReadNumber(row, alphaColumns[i]) is { } alpha)
                        material.AbsorptionCoefficients[Bands[i]] = alpha;
                }
                if (GetMaterialValidationError(material) is { } error)
                    throw new InvalidDataException(error);
                if (!rowNumbers.TryAdd(id, row.RowNumber()))
                    throw new InvalidDataException($"'{id}' kimliği bu çalışma kitabında tekrarlanıyor.");

                materials.Add(material);
                var missingTl = Bands.Where(band => !material.TransmissionLoss.ContainsKey(band)).ToArray();
                var missingAlpha = Bands.Where(band => !material.AbsorptionCoefficients.ContainsKey(band)).ToArray();
                if (missingTl.Length > 0 || missingAlpha.Length > 0)
                {
                    var missing = new List<string>();
                    if (missingTl.Length > 0) missing.Add($"Rw ile TL {string.Join(", ", missingTl)} Hz");
                    if (missingAlpha.Length > 0) missing.Add($"NRC ile α {string.Join(", ", missingAlpha)} Hz");
                    warnings.Add($"Satır {row.RowNumber()}: Boş bantlar korunuyor. Hesapta yaklaşık değer: {string.Join(" · ", missing)}.");
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidCastException or FormatException)
            {
                errors.Add($"Satır {row.RowNumber()}: {ex.Message}");
            }
        }

        return new(materials, errors, warnings, rowNumbers);
    }

    public static void GenerateExcelTemplate(string filePath) => ExportToExcel(filePath,
    [
        new()
        {
            Id = "custom_barrier_001",
            Name = "Örnek Bariyer Paneli",
            Category = "Özel",
            ThicknessMm = 100,
            SurfaceMass = 35,
            Rw = 32,
            Nrc = 0.65,
            Tl63 = 18, Tl125 = 22, Tl250 = 27, Tl500 = 32, Tl1k = 36, Tl2k = 40, Tl4k = 43, Tl8k = 45,
            Alpha63 = 0.15, Alpha125 = 0.30, Alpha250 = 0.55, Alpha500 = 0.75,
            Alpha1k = 0.85, Alpha2k = 0.80, Alpha4k = 0.70, Alpha8k = 0.60,
            Source = "Şablon",
            Confidence = 80
        }
    ]);

    private static string NormalizeHeader(string value) =>
        new(value.Normalize(NormalizationForm.FormKD).Where(char.IsLetterOrDigit)
            .Select(character => character == 'ı' ? 'i' : char.ToLowerInvariant(character)).ToArray());

    private static string ReadText(IXLRow row, int column) => column == 0 ? "" : row.Cell(column).GetString().Trim();

    private static double? ReadNumber(IXLRow row, int column, bool required = false)
    {
        if (column == 0)
            return null;
        var cell = row.Cell(column);
        if (cell.IsEmpty() && !required)
            return null;

        double value;
        if (cell.DataType == XLDataType.Number && cell.TryGetValue(out value) && double.IsFinite(value))
            return value;
        if (cell.DataType == XLDataType.Text &&
            (double.TryParse(cell.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
             double.TryParse(cell.GetString(), NumberStyles.Float, Turkish, out value)) && double.IsFinite(value))
            return value;
        throw new InvalidDataException($"{cell.Address} hücresine sonlu bir sayı girin.");
    }
}
