using System.Text.Json;
using ClosedXML.Excel;
using Kst.Acoustics.Core.SoundInsulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M03MaterialStorageTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("eye4-m03-materials-");

    [Fact]
    public void CatalogPersistsBuiltInFavoriteChangesWithoutChangingBuiltInProperties()
    {
        string path = InTemp("materials.json");
        var materials = SoundInsulationLibraryService.ReadLibrary(path).Materials;
        var concrete = materials.Single(material => material.Id == "CONC_NORMAL");
        concrete.IsFavorite = true;
        concrete.Density = 1000;
        var gypsum = materials.Single(material => material.Id == "GYP_STD");
        gypsum.IsFavorite = false;
        materials.Add(Sample());

        SoundInsulationLibraryService.SaveCatalog(materials, path);
        var restored = SoundInsulationLibraryService.ReadLibrary(path);

        Assert.Null(restored.Warning);
        Assert.Equal(2200, restored.Materials.Single(material => material.Id == "CONC_NORMAL").Density);
        Assert.True(restored.Materials.Single(material => material.Id == "CONC_NORMAL").IsFavorite);
        Assert.False(restored.Materials.Single(material => material.Id == "GYP_STD").IsFavorite);
        AssertMaterial(Sample(), restored.Materials.Single(material => material.Id == "user"));
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Single(json.RootElement.GetProperty("Materials").EnumerateArray());
    }

    [Fact]
    public void BrokenPrimaryRecoversBackupAndNextSavePreservesIt()
    {
        string path = InTemp("materials.json");
        var original = Sample();
        SoundInsulationLibraryService.SaveCatalog([original], path);
        var edited = original.Copy();
        edited.Density = 70;
        SoundInsulationLibraryService.SaveCatalog([edited], path);
        string backup = File.ReadAllText(path + ".bak");
        File.WriteAllText(path, "interrupted");

        var recovered = SoundInsulationLibraryService.ReadLibrary(path);

        Assert.Contains("yedekten", recovered.Warning);
        Assert.Equal(original.Density, recovered.Materials.Single(material => material.Id == "user").Density);
        SoundInsulationLibraryService.SaveCatalog([edited], path);
        Assert.Equal(backup, File.ReadAllText(path + ".bak"));
        Assert.Equal(70, SoundInsulationLibraryService.ReadLibrary(path).Materials.Single(material => material.Id == "user").Density);
        Assert.Empty(Directory.GetFiles(_directory.FullName, "*.recovery"));
    }

    [Fact]
    public void LegacyArrayLoadsAndMigratesOnTheNextSave()
    {
        string path = InTemp("materials.json");
        var material = Sample();
        File.WriteAllText(path, JsonSerializer.Serialize(new[] { material }));

        var legacy = SoundInsulationLibraryService.ReadLibrary(path);

        Assert.Null(legacy.Warning);
        AssertMaterial(material, legacy.Materials.Single(item => item.Id == material.Id));
        SoundInsulationLibraryService.SaveCatalog(legacy.Materials, path);
        using var saved = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(JsonValueKind.Object, saved.RootElement.ValueKind);
        using var backup = JsonDocument.Parse(File.ReadAllText(path + ".bak"));
        Assert.Equal(JsonValueKind.Array, backup.RootElement.ValueKind);
    }

    [Fact]
    public void FutureCatalogCannotBeOverwritten()
    {
        string path = InTemp("materials.json");
        const string future = """{"Version":999,"Data":"yeni biçim"}""";
        File.WriteAllText(path, future);

        Assert.Throws<NotSupportedException>(() => SoundInsulationLibraryService.SaveCatalog([Sample()], path));
        Assert.Equal(future, File.ReadAllText(path));
    }

    [Fact]
    public void BothExchangeFormatsRetainAcousticInputsAndMetadata()
    {
        var material = Sample();
        string csv = InTemp("materials.csv");
        string xlsx = InTemp("materials.xlsx");

        SoundInsulationStorageService.ExportMaterialsToCsv([material], csv);
        SoundInsulationLibraryService.ExportToExcel(xlsx, [material]);

        var csvResult = SoundInsulationStorageService.ImportMaterialsFromCsvDetailed(csv);
        var xlsxResult = SoundInsulationLibraryService.ImportFromExcelDetailed(xlsx);
        Assert.Empty(csvResult.Warnings);
        Assert.Empty(xlsxResult.Warnings);
        AssertMaterial(material, Assert.Single(csvResult.Rows).Material);
        var excelMaterial = material.Copy();
        excelMaterial.Note = excelMaterial.Note.ReplaceLineEndings("\n");
        AssertMaterial(excelMaterial, Assert.Single(xlsxResult.Rows).Material);
    }

    [Fact]
    public void SpreadsheetImportAcceptsBlankOptionalModulusAndIdentifiesInvalidRow()
    {
        string path = InTemp("materials.xlsx");
        var material = Sample();
        SoundInsulationLibraryService.ExportToExcel(path, [material, material.Copy()]);
        using (var workbook = new XLWorkbook(path))
        {
            var sheet = workbook.Worksheet(1);
            sheet.Cell(2, 6).Clear();
            sheet.Cell(3, 5).Value = "yoğunluk bilinmiyor";
            workbook.Save();
        }

        var result = SoundInsulationLibraryService.ImportFromExcelDetailed(path);

        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal(0, row.Material.YoungModulus);
        Assert.Contains("Satır 3", Assert.Single(result.Warnings));
    }

    [Fact]
    public void DraftValidationRejectsInvalidNumbersWithoutRewritingLegacyCatalogs()
    {
        var bad = Sample();
        bad.Porosity = 1.2;
        Assert.Contains("Porosity", SoundInsulationLibraryService.GetMaterialValidationError(bad));
        Assert.Null(SoundInsulationLibraryService.GetMaterialValidationError(Sample()));

        string path = InTemp("legacy.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new[] { bad }));
        var catalog = SoundInsulationLibraryService.ReadLibrary(path);

        Assert.Contains(bad.Id, catalog.Warning);
        Assert.DoesNotContain(catalog.Materials, material => material.Id == bad.Id);
        Assert.Equal(1.2, JsonSerializer.Deserialize<List<SoundInsulationMaterial>>(File.ReadAllText(path))![0].Porosity);
    }

    [Fact]
    public void InvalidPhysicalValuesRecoverTheGoodCopy()
    {
        string path = InTemp("recover.json");
        SoundInsulationLibraryService.SaveCatalog([Sample()], path);
        SoundInsulationLibraryService.SaveCatalog([Sample()], path);
        var invalid = Sample();
        invalid.Density = -800;
        File.WriteAllText(path, JsonSerializer.Serialize(new[] { invalid }));
        var recovered = SoundInsulationLibraryService.ReadLibrary(path);
        Assert.Contains("yedekten", recovered.Warning);
        Assert.Contains(invalid.Id, recovered.Warning);
        Assert.Equal(40, recovered.Materials.Single(m => m.Id == invalid.Id).Density);
    }

    [Fact]
    public void ConcurrentDraftsCombineIndependentChangesAndDescribeConflicts()
    {
        string path = InTemp("shared.json");
        SoundInsulationLibraryService.SaveCatalog([Sample()], path);
        var baseline = SoundInsulationLibraryService.ReadLibrary(path).Materials;
        var left = baseline.Select(m => m.Copy()).ToList();
        var right = baseline.Select(m => m.Copy()).ToList();
        var a = Sample(); a.Id = "A"; left.Add(a);
        var b = Sample(); b.Id = "B"; right.Add(b);
        SoundInsulationLibraryService.SaveCatalogChanges(baseline, left, path);
        var merged = SoundInsulationLibraryService.SaveCatalogChanges(baseline, right, path);
        Assert.Contains(merged, m => m.Id == "A");
        Assert.Contains(merged, m => m.Id == "B");

        left.Single(m => m.Id == "user").Density = 90;
        right.Single(m => m.Id == "user").Density = 42;
        SoundInsulationLibraryService.SaveCatalogChanges(baseline, left, path);
        var error = Assert.Throws<InvalidDataException>(() => SoundInsulationLibraryService.SaveCatalogChanges(baseline, right, path));
        Assert.Contains("90", error.Message);
        Assert.Contains("42", error.Message);
        Assert.Equal(90, SoundInsulationLibraryService.ReadLibrary(path).Materials.Single(m => m.Id == "user").Density);
    }

    [Fact]
    public void ReorderedColumnsMatchByNameAndUnsupportedUnitsAreFlagged()
    {
        string path = InTemp("column.csv");
        const string content = "Name;FlowResistivity;Id;YoungModulus;Category;Density;LossFactor\nTest;0;plate;2500000000;Levha;800;0.03";
        File.WriteAllText(path, content);
        var result = SoundInsulationStorageService.ImportMaterialsFromCsvDetailed(path);
        var plate = Assert.Single(result.Rows).Material;
        Assert.Equal(800, plate.Density);
        Assert.Equal(2.5e9, plate.YoungModulus);
        foreach (var bad in new[] { "Density (lb/ft3)", "YoungModulus" })
        {
            File.WriteAllText(path, content.Replace("Density", bad));
            var invalid = SoundInsulationStorageService.ImportMaterialsFromCsvDetailed(path);
            Assert.Empty(invalid.Rows);
            Assert.NotEmpty(invalid.Warnings);
        }
    }

    [Fact]
    public void ExcelSelectsMaterialSheetsAfterCoverAndMapsRearrangedColumns()
    {
        string path = InTemp("sheets.xlsx");
        SoundInsulationLibraryService.ExportToExcel(path, [Sample()]);
        using (var book = new XLWorkbook(path))
        {
            var sheet = book.Worksheet(1);
            for (int row = 1; row <= 2; row++)
            {
                var a = sheet.Cell(row, 5);
                var b = sheet.Cell(row, 6);
                (a.Value, b.Value) = (b.Value, a.Value);
            }
            var cover = book.AddWorksheet("Notlar");
            cover.Cell(1, 1).Value = "Kapak";
            cover.Position = 1;
            book.Save();
        }
        var imported = SoundInsulationLibraryService.ImportFromExcelDetailed(path);
        Assert.Equal(40, Assert.Single(imported.Rows).Material.Density);
        Assert.Equal("Materials", imported.Sheet);
        using (var book = new XLWorkbook(path))
        {
            book.Worksheet("Materials").CopyTo("Diğer");
            book.Save();
        }
        Assert.Equal(2, SoundInsulationLibraryService.InspectMaterialWorksheets(path).Count);
        Assert.Empty(SoundInsulationLibraryService.ImportFromExcelDetailed(path).Rows);
    }

    [Fact]
    public void LegacyCsvKeepsEmbeddedQuotesAndReportsPhysicalRowNumbers()
    {
        string path = InTemp("materials.csv");
        File.WriteAllText(path,
            "Id;Name;Category;SubCategory;Density;YoungModulus;LossFactor;FlowResistivity\r\n" +
            "m;\"İlk; \"\"katman\"\"\r\nİkinci satır\";Dolgu;;40;0;0.01;10000\r\n" +
            "x;Kırık;Levha;;NaN;0;0.01;0\r\n");

        var result = SoundInsulationStorageService.ImportMaterialsFromCsvDetailed(path);

        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("İlk; \"katman\"\r\nİkinci satır", row.Material.Name);
        Assert.Equal(0.99, row.Material.Porosity);
        Assert.Contains("Satır 4", Assert.Single(result.Warnings));
    }

    private static SoundInsulationMaterial Sample() => new(
        "user", "Deneme; \"yün\"", "Dolgu", "Mineral", 40, 0, 0.2, 0.015, 10_000, true)
    {
        Porosity = 0.85,
        Tortuosity = 1.8,
        ViscousLengthUm = 105,
        ThermalLengthUm = 360,
        DynamicStiffness = 53.5,
        Manufacturer = "Üretici",
        Source = "Deney",
        Reliability = "Yüksek",
        Reference = "Lab-01",
        Note = "İlk satır\r\nİkinci satır"
    };

    private static void AssertMaterial(SoundInsulationMaterial expected, SoundInsulationMaterial actual)
    {
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
    }

    private string InTemp(string name) => Path.Combine(_directory.FullName, name);

    public void Dispose() => _directory.Delete(recursive: true);
}
