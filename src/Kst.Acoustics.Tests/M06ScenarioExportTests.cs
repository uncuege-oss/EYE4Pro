using System.Globalization;
using System.Text.Json.Nodes;
using Kst.Acoustics.Core.RoomModes;
using Kst.Acoustics.Core.RoomModes.Diffusers;
using netDxf;
using netDxf.Units;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M06ScenarioExportTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("eye4-m06-output-");
    private string FileInDirectory(string name) => Path.Combine(_directory.FullName, name);
    public void Dispose() => _directory.Delete(true);

    private static RoomModesScenario Scenario => new("Ölçüm 1", 5, 4, 3, 20, 500, 0.65,
        257.5, 7, 70, 900, 400, 4, false, false, DiffuserType.Qrd1D, new(1, 0, 1));

    [Theory]
    [InlineData(DiffuserType.Qrd1D)]
    [InlineData(DiffuserType.Skyline2D)]
    public void ScenarioRoundTripsWithoutRoundingAndKeepsPreviousFile(DiffuserType type)
    {
        var path = FileInDirectory("oda.e4p06");
        var scenario = Scenario with { PanelType = type, MaxFrequency = 0.01, TargetFrequencyHz = 0.005 };
        RoomModesScenarioStorage.Save(path, scenario);
        var revised = scenario with { Name = "İkinci çalışma", MaxFrequency = 490.123456789, Rt60 = null };
        RoomModesScenarioStorage.Save(path, revised);
        Assert.Equal(revised, RoomModesScenarioStorage.Load(path));
        var recovered = FileInDirectory("kurtarılan.e4p06");
        File.Copy(path + ".bak", recovered);
        Assert.Equal(scenario, RoomModesScenarioStorage.Load(recovered));
    }

    [Fact]
    public void IndependentSkylineCanKeepUnenteredRoomAndQrdOnlyFields()
    {
        var panel = Scenario with { IndependentPanel = true, PanelType = DiffuserType.Skyline2D,
            LengthY = null, MaxFrequency = null, PanelHeightMm = null, DividerThicknessMm = null, SelectedMode = null };
        var path = FileInDirectory("skyline.e4p06");
        RoomModesScenarioStorage.Save(path, panel);
        Assert.Equal(panel, RoomModesScenarioStorage.Load(path));
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Save(path, panel with { IndependentPanel = false }));
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Save(path, panel with { PanelType = DiffuserType.Qrd1D }));
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Save(path, panel with { Temperature = double.NaN }));
        Assert.Equal(panel, RoomModesScenarioStorage.Load(path));
    }

    [Fact]
    public void BadVersionMissingInputsAndWrongExtensionAreRejected()
    {
        var path = FileInDirectory("oda.e4p06");
        RoomModesScenarioStorage.Save(path, Scenario);
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        json["SchemaVersion"] = 2;
        File.WriteAllText(path, json.ToJsonString());
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Load(path));
        json["SchemaVersion"] = 1;
        json["Scenario"]!.AsObject().Remove("PrimeOrder");
        File.WriteAllText(path, json.ToJsonString());
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Load(path));
        Assert.Throws<InvalidDataException>(() => RoomModesScenarioStorage.Save(FileInDirectory("oda.csv"), Scenario));
    }

    [Fact]
    public void ModesCsvRetainsEveryIndexAndExactFrequencyAndRollsBackOnCancellation()
    {
        var path = FileInDirectory("modlar.csv");
        var modes = RoomModeCalculator.Calculate(new RoomModeInput { LengthX = 5, LengthY = 4, LengthZ = 3,
            Temperature = 20, MaxFrequency = 500 }).Modes;
        RoomModesExport.WriteModesCsv(path, modes);
        var rows = File.ReadAllLines(path);
        Assert.Contains("[Hz]", rows[0]);
        Assert.Equal(943, rows.Length);
        for (int i = 0; i < modes.Count; i++)
        {
            var fields = rows[i + 1].Split(';');
            Assert.Equal(modes[i].Frequency, double.Parse(fields[0], CultureInfo.GetCultureInfo("tr-TR")));
            Assert.Equal(new[] { modes[i].Nx, modes[i].Ny, modes[i].Nz }, fields.Skip(1).Take(3).Select(int.Parse));
        }
        Assert.Throws<OperationCanceledException>(() => RoomModesExport.WriteModesCsv(path, modes, new CancellationToken(true)));
        Assert.Equal(rows, File.ReadAllLines(path));
        Assert.Empty(Directory.EnumerateFiles(_directory.FullName, "*.tmp"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void QrdDxfReopensAtPhysicalSizeWithTheSpecifiedDivider(double thickness)
    {
        var path = FileInDirectory("qrd.dxf");
        var input = new DiffuserDesignInput { TargetFrequencyHz = 500, WellWidthMm = 150,
            PanelHeightMm = 900, DividerThicknessMm = thickness, MaxDepthLimitMm = 400 };
        var panel = QrdDiffuserCalculator.Calculate(input);
        RoomModesExport.WritePanelDxf(path, panel);
        var doc = DxfDocument.Load(path);
        Assert.Equal(DrawingUnits.Millimeters, doc.DrawingVariables.InsUnits);
        Assert.Contains(doc.Entities.Texts, t => t.Layer.Name == "M06_NOTLAR");
        var floors = doc.Entities.Faces3D.Where(f => f.Layer.Name == "QRD_KUYU").OrderBy(f => f.FirstVertex.X).ToArray();
        Assert.Equal(panel.Wells.Count, floors.Length);
        for (int i = 0; i < floors.Length; i++)
        {
            double left = thickness / 2 + i * (150 + thickness);
            Assert.Equal(left, floors[i].FirstVertex.X);
            Assert.Equal(left + 150, floors[i].ThirdVertex.X);
            Assert.Equal(900, floors[i].ThirdVertex.Y);
            Assert.Equal(-panel.Wells[i].DepthMm, floors[i].FirstVertex.Z);
        }
        var vertices = doc.Entities.Faces3D.SelectMany(f => new[] { f.FirstVertex, f.SecondVertex, f.ThirdVertex, f.FourthVertex });
        Assert.Equal(0, vertices.Min(v => v.X));
        Assert.Equal(7 * (150 + thickness), vertices.Max(v => v.X));
    }

    [Fact]
    public void ClippedSkylineDxfAndCsvAgreeOnAllPhysicalDimensionsAndDecision()
    {
        var panel = SkylineDiffuserCalculator.Calculate(new DiffuserDesignInput { TargetFrequencyHz = 250, MaxDepthLimitMm = 40 });
        var csv = FileInDirectory("bloklar.csv");
        var dxf = FileInDirectory("bloklar.dxf");
        RoomModesExport.WritePanelCsv(csv, panel);
        RoomModesExport.WritePanelDxf(dxf, panel);
        var rows = File.ReadAllLines(csv);
        Assert.Equal(50, rows.Length);
        var doc = DxfDocument.Load(dxf);
        var tops = doc.Entities.Faces3D.Where(f => f.Layer.Name == "SKYLINE_YUZEY").ToDictionary(f => (f.FirstVertex.X, f.FirstVertex.Y));
        Assert.Equal(49, tops.Count);
        foreach (var row in rows.Skip(1))
        {
            var fields = row.Split(';');
            double size = double.Parse(fields[3], CultureInfo.GetCultureInfo("tr-TR"));
            var face = tops[((int.Parse(fields[1]) - 1) * size, (int.Parse(fields[0]) - 1) * size)];
            Assert.Equal(size, face.ThirdVertex.X - face.FirstVertex.X);
            Assert.Equal(size, face.ThirdVertex.Y - face.FirstVertex.Y);
            Assert.Equal(double.Parse(fields[4], CultureInfo.GetCultureInfo("tr-TR")), face.ThirdVertex.Z);
            Assert.Equal("Önerilmez", fields[6]);
            Assert.Equal("48", fields[7]);
        }
        var invalid = QrdDiffuserCalculator.Calculate(new DiffuserDesignInput { PrimeOrder = 4 });
        Assert.Throws<InvalidDataException>(() => RoomModesExport.WritePanelCsv(csv, invalid));
        Assert.Equal(rows, File.ReadAllLines(csv));
    }
}
