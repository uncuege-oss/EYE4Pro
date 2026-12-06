using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using System.Runtime.CompilerServices;
using ClosedXML.Excel;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.SoundInsulation;

public static class SoundInsulationLibraryService
{
    private const int CatalogVersion = 1;
    private static readonly object CatalogLock = new();
    private static readonly ConditionalWeakTable<List<SoundInsulationMaterial>, List<SoundInsulationMaterial>> EditBaselines = new();
    private static readonly string LibraryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EYE4PRO", "Acoustics", "materials_insulation.json");

    private static readonly JsonSerializerOptions CatalogOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly string[] ExcelHeaders = SoundInsulationMaterialExchange.UnitHeaders;

    public static List<SoundInsulationMaterial> LoadLibrary()
    {
        var materials = ReadLibrary().Materials;
        EditBaselines.Add(materials, materials.Select(m => m.Copy()).ToList());
        return materials;
    }

    public static string? GetMaterialValidationError(SoundInsulationMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        var fields = SoundInsulationMaterialExchange.Values(material);
        try
        {
            _ = SoundInsulationMaterialExchange.Parse(
                field => Convert.ToString(fields[field], CultureInfo.InvariantCulture) ?? "", "User");
            return null;
        }
        catch (InvalidDataException ex)
        {
            return ex.Message;
        }
    }

    public static SoundInsulationLibraryReadResult ReadLibrary(string? path = null)
    {
        path = Path.GetFullPath(path ?? LibraryPath);
        lock (CatalogLock)
        {
            bool primaryExists = File.Exists(path);
            if (TryReadCatalog(path, out var primaryError) is { } catalog)
                return new SoundInsulationLibraryReadResult(MergeCatalog(catalog), null);

            if (TryReadCatalog(path + ".bak", out _) is { } backup)
                return new SoundInsulationLibraryReadResult(MergeCatalog(backup), $"Malzeme kütüphanesi yedekten açıldı. {primaryError}");

            string? warning = primaryExists || File.Exists(path + ".bak")
                ? $"Malzeme kütüphanesi ve yedeği doğrulanamadı. {primaryError}"
                : null;
            if (primaryExists && TryReadCatalog(path, out _, checkValues: false) is { } partial)
            {
                var usable = partial.Materials!.Where(m => GetMaterialValidationError(m) is null).ToList();
                return new(MergeCatalog(partial with { Materials = usable }), warning);
            }
            return new SoundInsulationLibraryReadResult(SoundInsulationLibrary.GetBuiltInMaterials(), warning);
        }
    }

    public static void SaveLibrary(List<SoundInsulationMaterial> materials)
    {
        lock (CatalogLock)
        {
            if (EditBaselines.TryGetValue(materials, out var original))
            {
                SaveCatalogChanges(original, materials);
                EditBaselines.Remove(materials);
                EditBaselines.Add(materials, materials.Select(m => m.Copy()).ToList());
                return;
            }
            var favoriteOverrides = materials.Where(material => material.IsBuiltIn)
                .Concat(ReadLibrary().Materials.Where(material => material.IsBuiltIn))
                .DistinctBy(material => material.Id, StringComparer.OrdinalIgnoreCase);
            SaveCatalog([..favoriteOverrides, ..materials.Where(material => !material.IsBuiltIn)]);
        }
    }

    public static void SaveCatalog(IReadOnlyList<SoundInsulationMaterial> materials, string? path = null)
        => SaveCatalogChanges([], materials, path);

    // Only an explicit change from the editor's baseline can remove a material.
    // Independent changes are combined under the same inter-process lock as the write.
    public static List<SoundInsulationMaterial> SaveCatalogChanges(IReadOnlyList<SoundInsulationMaterial> baseline,
        IReadOnlyList<SoundInsulationMaterial> edited, string? path = null)
    {
        path = Path.GetFullPath(path ?? LibraryPath);
        string key = OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path;
        using var mutex = new Mutex(false, "EYE4PRO_M03_Catalog_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
        // All in-process operations take the local lock first.
        lock (CatalogLock)
        {
            bool held;
            try { held = mutex.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { held = true; }
            if (!held) throw new IOException("Malzeme kütüphanesi başka bir pencerede kaydediliyor.");
            try
            {
                var current = ReadLibrary(path).Materials.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                var before = baseline.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                var after = edited.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                foreach (var id in before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase))
                {
                    before.TryGetValue(id, out var original);
                    after.TryGetValue(id, out var requested);
                    current.TryGetValue(id, out var latest);
                    if (Equivalent(original, requested)) continue;
                    if (baseline.Count > 0 && !Equivalent(latest, original) && !Equivalent(latest, requested))
                        throw new InvalidDataException($"Malzeme değişikliği çakışıyor · {id}. {DescribeConflict(latest, requested)} " +
                            "İptal ile çıkıp güncel kütüphaneyi açarak seçiminizi kaydedin.");
                    if (requested is null) current.Remove(id);
                    else if (requested.IsBuiltIn && latest is { IsBuiltIn: true }) latest.IsFavorite = requested.IsFavorite;
                    else current[id] = requested;
                }
                var result = current.Values.ToList();
                WriteCatalog(result, path);
                return result;
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    private static bool Equivalent(SoundInsulationMaterial? a, SoundInsulationMaterial? b) =>
        a?.IsBuiltIn == true && b?.IsBuiltIn == true ? a.IsFavorite == b.IsFavorite :
        JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    private static string DescribeConflict(SoundInsulationMaterial? disk, SoundInsulationMaterial? draft)
    {
        if (disk is null || draft is null) return $"Diskte: {disk?.Name ?? "(silindi)"}. Düzenlemede: {draft?.Name ?? "(silindi)"}.";
        var left = SoundInsulationMaterialExchange.Values(disk);
        var right = SoundInsulationMaterialExchange.Values(draft);
        return string.Join(" · ", Enumerable.Range(0, left.Length).Where(i => !Equals(left[i], right[i]))
            .Select(i => $"{SoundInsulationMaterialExchange.FieldNames[i]} (diskte {left[i]}, düzenlemede {right[i]})"));
    }

    private static void WriteCatalog(IReadOnlyList<SoundInsulationMaterial> materials, string path)
    {
        foreach (var material in materials.Where(m => !m.IsBuiltIn))
            if (GetMaterialValidationError(material) is { } error)
                throw new InvalidDataException($"{material.Id} · {error}");
        var catalog = new StoredCatalog(
            CatalogVersion,
            materials.Where(material => !material.IsBuiltIn).ToList(),
            materials.Where(material => material.IsBuiltIn)
                .ToDictionary(material => material.Id, material => material.IsFavorite, StringComparer.OrdinalIgnoreCase));
        string json = JsonSerializer.Serialize(catalog, CatalogOptions);
        if (File.Exists(path))
        {
            try
            {
                _ = ReadCatalog(path);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                // Keep the recovery copy when replacing an unreadable primary.
                if (File.Exists(path + ".bak"))
                {
                    WritePreservingBackup(path, json);
                    return;
                }
            }
        }
        GuvenliDosyaYazmaServisi.Yaz(path, json);
    }

    private static void WritePreservingBackup(string path, string json)
    {
        string staging = path + $".{Guid.NewGuid():N}.recovery";
        try
        {
            GuvenliDosyaYazmaServisi.Yaz(staging, json);
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(staging); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static StoredCatalog? TryReadCatalog(string path, out string? error, bool checkValues = true)
    {
        error = null;
        if (!File.Exists(path))
            return null;

        try
        {
            return ReadCatalog(path, checkValues);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
            or InvalidDataException or NotSupportedException)
        {
            error = ex.Message;
            return null;
        }
    }

    private static StoredCatalog ReadCatalog(string path, bool checkValues = true)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var catalog = document.RootElement.ValueKind == JsonValueKind.Array
            ? new StoredCatalog(CatalogVersion,
                document.RootElement.Deserialize<List<SoundInsulationMaterial>>(CatalogOptions), null)
            : document.RootElement.Deserialize<StoredCatalog>(CatalogOptions);

        if (catalog?.Version > CatalogVersion)
            throw new NotSupportedException("Malzeme kütüphanesi daha yeni bir EYE4PRO sürümüyle kaydedilmiş.");

        if (catalog is null || catalog.Version <= 0 || catalog.Materials is null ||
            catalog.Materials.Any(material => material is null || material.Id is null))
        {
            throw new InvalidDataException("Malzeme kütüphanesi biçimi geçersiz.");
        }

        if (checkValues)
            foreach (var material in catalog.Materials)
                if (GetMaterialValidationError(material) is { } error)
                    throw new InvalidDataException($"{material.Id} · {error}");
        return catalog;
    }

    private static List<SoundInsulationMaterial> MergeCatalog(StoredCatalog catalog)
    {
        var materials = SoundInsulationLibrary.GetBuiltInMaterials()
            .ToDictionary(material => material.Id, StringComparer.OrdinalIgnoreCase);

        if (catalog.BuiltInFavorites is { } favorites)
        {
            foreach (var (id, favorite) in favorites)
            {
                if (materials.TryGetValue(id, out var material))
                    material.IsFavorite = favorite;
            }
        }

        // Legacy arrays could override a built-in ID with a user material.
        foreach (var material in catalog.Materials!)
        {
            material.IsBuiltIn = false;
            materials[material.Id] = material;
        }

        return materials.Values.ToList();
    }

    public static void ExportToExcel(string filePath, List<SoundInsulationMaterial> materials)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Materials");
        for (int column = 0; column < ExcelHeaders.Length; column++)
            worksheet.Cell(1, column + 1).Value = ExcelHeaders[column];

        var header = worksheet.Range(1, 1, 1, ExcelHeaders.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightBlue;

        for (int i = 0; i < materials.Count; i++)
        {
            var values = SoundInsulationMaterialExchange.Values(materials[i]);
            for (int column = 0; column < values.Length; column++)
            {
                worksheet.Cell(i + 2, column + 1).Value = values[column] switch
                {
                    double number => number,
                    bool flag => flag,
                    string text => text,
                    _ => string.Empty
                };
            }
        }

        workbook.SaveAs(filePath);
    }

    public static List<SoundInsulationMaterial> ImportFromExcel(string filePath) =>
        ImportFromExcelDetailed(filePath).Rows.Select(row => row.Material).ToList();

    public static SoundInsulationMaterialImportResult ImportFromExcelDetailed(string filePath)
    {
        var sheets = InspectMaterialWorksheets(filePath);
        return sheets.Count == 1 ? sheets[0] : new([], ["Birden çok malzeme sayfası var. Sayfa seçin: " +
            string.Join(", ", sheets.Select(sheet => sheet.Sheet))]);
    }

    public static IReadOnlyList<SoundInsulationMaterialImportResult> InspectMaterialWorksheets(string filePath)
    {
        using var workbook = new XLWorkbook(filePath);
        var candidates = new List<SoundInsulationMaterialImportResult>();
        var errors = new List<string>();
        foreach (var worksheet in workbook.Worksheets)
        {
            var header = worksheet.FirstRowUsed();
            if (header is null) continue;
            int lastColumn = header.LastCellUsed()!.Address.ColumnNumber;
            var names = Enumerable.Range(1, lastColumn).Select(c => header.Cell(c).GetString()).ToArray();
            try
            {
                var (columns, summary) = SoundInsulationMaterialExchange.MapHeaders(names);
                candidates.Add(ReadWorksheet(worksheet, header.RowNumber(), columns, summary));
            }
            catch (InvalidDataException ex) { errors.Add($"{worksheet.Name} · {ex.Message}"); }
        }
        return candidates.Count > 0 ? candidates : [new([], ["Malzeme sayfası bulunamadı.", ..errors]) { Sheet = "Excel" }];
    }

    private static SoundInsulationMaterialImportResult ReadWorksheet(IXLWorksheet worksheet, int headerRow, int[] columns, string summary)
    {
        var rows = new List<SoundInsulationMaterialImportRow>();
        var warnings = new List<string>();
        foreach (var row in worksheet.RowsUsed().Where(row => row.RowNumber() > headerRow))
        {
            int rowNumber = row.RowNumber();
            try
            {
                var material = SoundInsulationMaterialExchange.Parse(
                    field => columns[field] >= 0 ? ReadCell(row.Cell(columns[field] + 1)) : "", "User");
                rows.Add(new SoundInsulationMaterialImportRow(rowNumber, material));
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidCastException or FormatException)
            {
                warnings.Add($"Satır {rowNumber} · {ex.Message}");
            }
        }

        return new SoundInsulationMaterialImportResult(rows, warnings) { Sheet = worksheet.Name, ColumnSummary = summary };
    }

    private static string ReadCell(IXLCell cell) =>
        cell.DataType == XLDataType.Number
            ? cell.GetDouble().ToString("R", CultureInfo.InvariantCulture)
            : cell.GetString();

    public static void GenerateExcelTemplate(string filePath)
    {
        var sample = new SoundInsulationMaterial(
            "ID_001", "Örnek Levha", "Levha", "", 1000, 3e9, 0.2, 0.01);
        ExportToExcel(filePath, [sample]);
    }

    private sealed record StoredCatalog(
        int Version, List<SoundInsulationMaterial>? Materials, Dictionary<string, bool>? BuiltInFavorites);
}
