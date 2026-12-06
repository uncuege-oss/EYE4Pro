using System.Text.Json;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.RoomModes.Diffusers;

namespace Kst.Acoustics.Core.RoomModes;

public sealed record ScenarioMode(int X, int Y, int Z);

public sealed record RoomModesScenario(
    string Name, double? LengthX, double? LengthY, double? LengthZ, double Temperature, double? MaxFrequency,
    double? Rt60, double TargetFrequencyHz, int PrimeOrder, double WellWidthMm, double? PanelHeightMm,
    double MaxDepthMm, double? DividerThicknessMm, bool FollowSelectedMode, bool IndependentPanel,
    DiffuserType PanelType, ScenarioMode? SelectedMode);

public static class RoomModesScenarioStorage
{
    public const string Extension = ".e4p06";
    private sealed record Document(int SchemaVersion, RoomModesScenario Scenario);
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        RespectRequiredConstructorParameters = true
    };

    public static void Save(string path, RoomModesScenario scenario)
    {
        CheckExtension(path);
        Validate(scenario);
        GuvenliDosyaYazmaServisi.Yaz(path, JsonSerializer.Serialize(new Document(1, scenario), Options));
    }

    public static RoomModesScenario Load(string path)
    {
        CheckExtension(path);
        try
        {
            using var stream = File.OpenRead(path);
            var document = JsonSerializer.Deserialize<Document>(stream, Options);
            if (document?.SchemaVersion != 1)
                throw new InvalidDataException("Desteklenmeyen M06 senaryo sürümü.");
            Validate(document.Scenario);
            return document.Scenario;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("M06 senaryosu eksik veya okunamıyor.", ex);
        }
    }

    private static void CheckExtension(string path)
    {
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("M06 senaryosu için .e4p06 uzantısını kullanın.");
    }

    public static void Validate(RoomModesScenario s)
    {
        if (s is null || string.IsNullOrWhiteSpace(s.Name) || !Between(s.LengthX, 0.1, 100, s.IndependentPanel) ||
            !Between(s.LengthY, 0.1, 100, s.IndependentPanel) || !Between(s.LengthZ, 0.1, 100, s.IndependentPanel) ||
            !Between(s.Temperature, -50, 100) || !Between(s.MaxFrequency, 0.01, 2000, s.IndependentPanel) ||
            !Between(s.Rt60, 0, 10, optional: true))
            throw new InvalidDataException("Senaryo adı veya oda girdileri geçersiz.");
        bool skyline = s.PanelType == DiffuserType.Skyline2D;
        if (!QrdDiffuserCalculator.IsSupportedPrime(s.PrimeOrder) || s.TargetFrequencyHz is not (> 0 and <= 4000) ||
            !Between(s.WellWidthMm, 20, 300) || !Between(s.PanelHeightMm, 200, 3000, skyline) ||
            !Between(s.MaxDepthMm, 40, 1000) || !Between(s.DividerThicknessMm, 0, 100, skyline) ||
            s.PanelType is not (DiffuserType.Qrd1D or DiffuserType.Skyline2D))
            throw new InvalidDataException("Senaryonun panel girdileri geçersiz.");
        if (s.SelectedMode is { } m && (m.X < 0 || m.Y < 0 || m.Z < 0 || (m.X == 0 && m.Y == 0 && m.Z == 0)))
            throw new InvalidDataException("Seçili mod indeksleri geçersiz.");
    }

    private static bool Between(double? value, double min, double max, bool optional = false) =>
        value is double v ? v >= min && v <= max : optional;
}
