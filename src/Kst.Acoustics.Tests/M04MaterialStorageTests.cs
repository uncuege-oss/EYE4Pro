using ClosedXML.Excel;
using Kst.Acoustics.Core.NoiseBarrier;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M04MaterialStorageTests
{
    [Theory]
    [InlineData("N2", "NaN")]
    [InlineData("N2", "1e400")]
    [InlineData("V2", "NaN")]
    [InlineData("D2", "Infinity")]
    [InlineData("E2", "-Infinity")]
    public void ExcelRejectsNonFiniteMaterialNumbers(string address, string value)
    {
        var path = Path.Combine(Path.GetTempPath(), $"m04-nonfinite-{Guid.NewGuid():N}.xlsx");
        try
        {
            NoiseBarrierLibraryService.GenerateExcelTemplate(path);
            using (var workbook = new XLWorkbook(path))
            {
                workbook.Worksheet(1).Cell(address).Value = value;
                workbook.Save();
            }

            var error = Assert.Throws<InvalidDataException>(() => NoiseBarrierLibraryService.ImportFromExcel(path));
            Assert.Contains(address, error.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExcelUsesHeadersWhenColumnsAreMovedAndRejectsAnIncompleteSchema()
    {
        var path = Path.Combine(Path.GetTempPath(), $"m04-headers-{Guid.NewGuid():N}.xlsx");
        try
        {
            NoiseBarrierLibraryService.GenerateExcelTemplate(path);
            using (var workbook = new XLWorkbook(path))
            {
                var sheet = workbook.Worksheet(1);
                sheet.Cell("F1").Value = "KALINLIK MM";
                sheet.Cell("E2").Value = "0,65";
                (sheet.Cell("F1").Value, sheet.Cell("J1").Value) = (sheet.Cell("J1").Value, sheet.Cell("F1").Value);
                (sheet.Cell("F2").Value, sheet.Cell("J2").Value) = (sheet.Cell("J2").Value, sheet.Cell("F2").Value);
                workbook.Save();
            }

            var material = Assert.Single(NoiseBarrierLibraryService.ImportFromExcel(path));
            Assert.Equal(100, material.ThicknessMm);
            Assert.Equal(18, material.Tl63);
            Assert.Equal(.65, material.Nrc);

            using (var workbook = new XLWorkbook(path))
            {
                workbook.Worksheet(1).Column(25).Delete();
                workbook.Save();
            }
            var error = Assert.Throws<InvalidDataException>(() => NoiseBarrierLibraryService.ImportFromExcelDetailed(path));
            Assert.Contains("Alpha 8kHz", error.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ExcelPreservesBlankBandsAndCanRecoverValidRows()
    {
        var path = Path.Combine(Path.GetTempPath(), $"m04-mixed-{Guid.NewGuid():N}.xlsx");
        try
        {
            NoiseBarrierLibraryService.GenerateExcelTemplate(path);
            using (var workbook = new XLWorkbook(path))
            {
                var worksheet = workbook.Worksheet(1);
                worksheet.Cell("J2").Clear();
                worksheet.Cell("R2").Value = 0;
                worksheet.Range("A2:Y2").CopyTo(worksheet.Cell("A3"));
                worksheet.Cell("A3").Value = "invalid_panel";
                worksheet.Cell("D3").Value = "bad value";
                workbook.Save();
            }

            var result = NoiseBarrierLibraryService.ImportFromExcelDetailed(path);
            var material = Assert.Single(result.Materials);
            Assert.False(material.TransmissionLoss.ContainsKey(63));
            Assert.Equal(0, material.AbsorptionCoefficients[63]);
            Assert.Contains("D3", Assert.Single(result.Errors));
            Assert.Contains("Boş bantlar", Assert.Single(result.Warnings));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CatalogSavesOnlyUserRecordsAndKeepsBackupAndMissingBands()
    {
        var path = Path.Combine(Path.GetTempPath(), $"m04-catalog-{Guid.NewGuid():N}.json");
        try
        {
            var concrete = NoiseBarrierLibraryService.GetBuiltInMaterials().First();
            concrete.Rw = 1;
            var material = new NoiseBarrierMaterial { Id = "local", Name = "Çığ kalkanı", Rw = 31, Nrc = .4, Tl500 = 5 };
            NoiseBarrierLibraryService.SaveUserCatalog([concrete, material], path);
            material.Rw = 37;
            NoiseBarrierLibraryService.SaveUserCatalog([material], path);

            var current = NoiseBarrierLibraryService.LoadLibrary(path);
            Assert.Equal(52, current.Single(item => item.Id == "concrete_std").Rw);
            var restored = current.Single(item => item.Id == "local");
            Assert.Equal(37, restored.Rw);
            Assert.Equal("Çığ kalkanı", restored.Name);
            Assert.False(restored.TransmissionLoss.ContainsKey(63));
            Assert.Equal(5, restored.TransmissionLoss[500]);
            Assert.Equal(31, NoiseBarrierLibraryService.LoadLibrary(path + ".bak").Single(item => item.Id == "local").Rw);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void LegacySingularBarrierUsesTheSavedDimensionsAndMaterial()
    {
        const string json = """
            {"Name":"Çığ Şöleni","Barrier":{"Height":9,"Length":111,"DistanceFromBuilding":17,"MaterialId":"metal_absorptive"},
             "EmbeddedMaterials":[{"Id":"local","Name":"Özel","Rw":25,"Nrc":0.7,"Tl500":0,"Alpha500":0.3}]}
            """;
        var result = NoiseBarrierProjectStorage.Deserialize(json);
        var barrier = Assert.Single(result.Project.Barriers);
        Assert.Equal("Çığ Şöleni", result.Project.Name);
        Assert.Equal(9, barrier.Height);
        Assert.Equal(111, barrier.Length);
        Assert.Equal(17, barrier.DistanceFromBuilding);
        Assert.Equal("metal_absorptive", barrier.MaterialId);
        Assert.NotNull(result.Notice);
        var material = Assert.Single(result.Project.EmbeddedMaterials);
        Assert.Equal(0, material.TransmissionLoss[500]);
        Assert.Equal(.3, material.AbsorptionCoefficients[500]);
        Assert.DoesNotContain(63, material.TransmissionLoss.Keys);
    }

    [Theory]
    [InlineData("""{"SchemaVersion":999,"Building":{},"Barriers":[],"Sources":[]}""", "sürüm")]
    [InlineData("""{"SchemaVersion":1,"Building":{},"Barriers":null,"Sources":[]}""", "eksik")]
    [InlineData("""{"SchemaVersion":1,"Building":{},"Barriers":[],"Sources":[{"Lw":{"500":1e400}}]}""", "geçersiz")]
    [InlineData("""{"SchemaVersion":1,"Building":{"FacadeGridColumns":100000,"FacadeGridRows":100000},"Barriers":[],"Sources":[]}""", "alıcı ızgarası")]
    [InlineData("""{"SchemaVersion":1,"Building":{},"Barriers":[],"Sources":[],"AirTemperature":500}""", "Hesap ayarları")]
    [InlineData("""{"SchemaVersion":1,"Building":{},"Barriers":[],"Sources":[],"MaxReflectionOrder":7}""", "Hesap ayarları")]
    [InlineData("""{"SchemaVersion":1,"Building":{},"Barriers":[{"DistanceFromBuilding":0}],"Sources":[]}""", "Bariyer")]
    public void StagedLoadRejectsUnsupportedOrInvalidProject(string json, string explanation)
    {
        var error = Assert.Throws<InvalidDataException>(() => NoiseBarrierProjectStorage.Deserialize(json));
        Assert.Contains(explanation, error.Message);
    }

    [Fact]
    public void StagedLoadAllowsZeroFlowAndSupportedSettingsAtTheLimits()
    {
        const string json = """
            {"SchemaVersion":1,"Building":{"FacadeGridColumns":200,"FacadeGridRows":100},
             "Barriers":[{"DistanceFromBuilding":0.1}],
             "Sources":[{"Type":2,"X":-10,"XEnd":10,"Y":-20,"YEnd":-20,"TrafficFlowVehiclesPerHour":0}],
             "AirTemperature":-20,"MaxReflectionOrder":6}
            """;
        var project = NoiseBarrierProjectStorage.Deserialize(json).Project;
        Assert.Equal(20_000, project.Building.FacadeGridColumns * project.Building.FacadeGridRows);
        Assert.Equal(0, Assert.Single(project.Sources).TrafficFlowVehiclesPerHour);
        Assert.Equal(-20, project.AirTemperature);
        Assert.Equal(6, project.MaxReflectionOrder);
    }

    [Fact]
    public void ProjectEmbeddedMaterialsAreIndependentAndOverrideOnlyTheirProject()
    {
        var embedded = new NoiseBarrierMaterial { Id = "concrete_std", Name = "Özel beton", Rw = 1, Nrc = .04 };
        var projectA = new NoiseBarrierProject { EmbeddedMaterials = [embedded] };
        var projectB = new NoiseBarrierProject();
        var catalog = NoiseBarrierLibraryService.GetBuiltInMaterials();
        var a = NoiseBarrierProjectStorage.ResolveMaterials(projectA, catalog).Single(row => row.Id == "concrete_std");
        var b = NoiseBarrierProjectStorage.ResolveMaterials(projectB, catalog).Single(row => row.Id == "concrete_std");
        Assert.Equal(1, a.Rw);
        Assert.Equal(52, b.Rw);
        a.Rw = 2;
        Assert.Equal(1, embedded.Rw);
        Assert.Equal(52, catalog.Single(row => row.Id == "concrete_std").Rw);
    }

    [Fact]
    public async Task ProjectStoresAssignedMaterialsAndDisabledReceiversAndKeepsPreviousFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"m04-project-{Guid.NewGuid():N}.kstnb");
        try
        {
            var material = new NoiseBarrierMaterial { Id = "local", Name = "Özel", Rw = 35, Nrc = .7, Tl500 = 0 };
            var unrelated = new NoiseBarrierMaterial { Id = "unassigned", Name = "Atanmamış", Rw = 40 };
            var receiver = new ReceiverPoint { Id = 4, X = 1, Y = -0.1, Z = 2, FloorIndex = 1, IsEnabled = false, TotalDbAWithBarrier = 80 };
            var project = new NoiseBarrierProject
            {
                Name = "Önceki",
                Barriers = [new() { MaterialId = material.Id }],
                Receivers = [receiver],
                ValidationWarnings = ["Önceki hesabın uyarısı"]
            };
            await NoiseBarrierProjectStorage.WriteAsync(path, project, [material, unrelated]);
            project.Name = "Güncel";
            await NoiseBarrierProjectStorage.WriteAsync(path, project, [material, unrelated]);

            var current = (await NoiseBarrierProjectStorage.ReadAsync(path)).Project;
            var backup = (await NoiseBarrierProjectStorage.ReadAsync(path + ".bak")).Project;
            Assert.Equal("Güncel", current.Name);
            Assert.Equal("Önceki", backup.Name);
            var copy = Assert.Single(current.Receivers);
            Assert.False(copy.IsEnabled);
            Assert.Equal(2, copy.FloorNumber);
            Assert.False(copy.HasResult);
            Assert.Empty(current.ValidationWarnings);
            var saved = Assert.Single(current.EmbeddedMaterials);
            Assert.Equal(material.Id, saved.Id);
            Assert.Equal(0, saved.TransmissionLoss[500]);
            Assert.DoesNotContain(63, saved.TransmissionLoss.Keys);
            Assert.Empty(project.EmbeddedMaterials);
            Assert.Equal(80, receiver.TotalDbAWithBarrier);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                NoiseBarrierProjectStorage.WriteAsync(Path.ChangeExtension(path, ".dwg"), project, []));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }
}
