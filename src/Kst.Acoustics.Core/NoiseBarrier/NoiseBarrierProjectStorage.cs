using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.NoiseBarrier;

public sealed record NoiseBarrierProjectReadResult(NoiseBarrierProject Project, string? Notice);

public static class NoiseBarrierProjectStorage
{
    public const string Extension = ".kstnb";
    public const int CurrentSchemaVersion = 1;

    internal static JsonSerializerOptions ReadOptions { get; } = new() { PropertyNameCaseInsensitive = true };
    internal static JsonSerializerOptions WriteOptions { get; } = new() { WriteIndented = true };

    public static async Task<NoiseBarrierProjectReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) &&
            !path.EndsWith(Extension + ".bak", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ses bariyeri projeleri .kstnb uzantılıdır.");

        return Deserialize(await File.ReadAllTextAsync(path, cancellationToken));
    }

    public static NoiseBarrierProjectReadResult Deserialize(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Ses bariyeri proje nesnesi bulunamadı.");

            var isVersioned = TryGetProperty(root, "SchemaVersion", out var version);
            if (isVersioned && (version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out var versionNumber) || versionNumber != CurrentSchemaVersion))
                throw new InvalidDataException($"Desteklenmeyen M04 proje sürümü. Desteklenen sürüm {CurrentSchemaVersion}.");

            var hasBarriers = TryGetProperty(root, "Barriers", out _);
            var hasLegacyBarrier = TryGetProperty(root, "Barrier", out var legacyBarrier);
            var hasBuilding = TryGetProperty(root, "Building", out _);
            var hasSources = TryGetProperty(root, "Sources", out _);
            if (!(hasBarriers || hasLegacyBarrier) ||
                (isVersioned && (!hasBuilding || !hasSources || !hasBarriers)))
                throw new InvalidDataException("Dosyada M04 proje girdileri bulunamadı.");

            var project = root.Deserialize<NoiseBarrierProject>(ReadOptions)
                ?? throw new InvalidDataException("Ses bariyeri projesi okunamadı.");
            string? notice = null;
            if (!hasBarriers && hasLegacyBarrier)
            {
                if (legacyBarrier.ValueKind != JsonValueKind.Object ||
                    legacyBarrier.Deserialize<BarrierModel>(ReadOptions) is not { } barrier)
                    throw new InvalidDataException("Eski dosyanın tekil bariyeri okunamadı.");

                project.Barriers = [barrier];
                notice = "Eski tek bariyerli proje güncel düzene aktarıldı.";
            }

            if (TryGetProperty(root, "EmbeddedMaterials", out var materials))
            {
                if (materials.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException("Gömülü malzeme dizisi geçersiz.");

                project.EmbeddedMaterials = materials.EnumerateArray()
                    .Select(NoiseBarrierLibraryService.ReadMaterialJson).ToList();
            }

            Validate(project);
            project.ValidationWarnings = [];
            foreach (var receiver in project.Receivers)
            {
                receiver.LevelNoBarrier = [];
                receiver.LevelWithBarrier = [];
                receiver.TotalDbANoBarrier = 0;
                receiver.TotalDbAWithBarrier = 0;
                receiver.InsertionLoss = 0;
            }

            return new(project, notice);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("M04 proje JSON içeriği okunamadı.", ex);
        }
    }

    public static async Task WriteAsync(string path, NoiseBarrierProject input, IEnumerable<NoiseBarrierMaterial> available,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Proje kaydı için .kstnb uzantısını kullanın.");

        var json = Serialize(input, available);
        await GuvenliDosyaYazmaServisi.YazAsync(path, json, cancellationToken);
    }

    public static string Serialize(NoiseBarrierProject input, IEnumerable<NoiseBarrierMaterial> available)
    {
        Validate(input);
        var assignedIds = input.Barriers.Select(barrier => barrier.MaterialId)
            .Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var embedded = available.Where(material => assignedIds.Contains(material.Id))
            .DistinctBy(material => material.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var material in embedded)
            ValidateMaterial(material);

        var snapshot = new
        {
            SchemaVersion = CurrentSchemaVersion,
            input.Name,
            input.CreatedAt,
            input.Building,
            input.Barriers,
            input.Sources,
            Receivers = input.Receivers.Select(receiver => new
            {
                receiver.Id, receiver.X, receiver.Y, receiver.Z, receiver.FloorIndex, receiver.IsEnabled
            }),
            EmbeddedMaterials = embedded,
            input.Method,
            input.AirTemperature,
            input.RelativeHumidity,
            input.GroundAbsorption,
            input.EnableFacadeReflections,
            input.FacadeReflectionCoefficient,
            input.BarrierReflectionCoefficient,
            input.MaxReflectionOrder
        };
        return JsonSerializer.Serialize(snapshot, WriteOptions);
    }

    public static List<NoiseBarrierMaterial> ResolveMaterials(NoiseBarrierProject project,
        IEnumerable<NoiseBarrierMaterial> catalog)
    {
        var resolved = new Dictionary<string, NoiseBarrierMaterial>(StringComparer.OrdinalIgnoreCase);
        foreach (var material in NoiseBarrierLibraryService.GetBuiltInMaterials().Concat(catalog))
            resolved[material.Id] = material.Copy();
        foreach (var material in project.EmbeddedMaterials)
            resolved[material.Id] = material.Copy();
        return resolved.Values.ToList();
    }

    internal static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static void Validate(NoiseBarrierProject project)
    {
        if (project.Building is null || project.Barriers is null || project.Sources is null ||
            project.Receivers is null || project.EmbeddedMaterials is null)
            throw new InvalidDataException("Bina, bariyer, kaynak, alıcı veya malzeme kaydı eksik.");
        if (string.IsNullOrWhiteSpace(project.Name))
            throw new InvalidDataException("Proje adı boş olamaz.");

        if (!NoiseBarrierEngine.ValidBuilding(project.Building))
            throw new InvalidDataException("Bina boyutları, kotu veya alıcı ızgarası geçersiz.");

        if (!NoiseBarrierEngine.ValidSettings(project))
            throw new InvalidDataException("Hesap ayarları geçersiz.");

        foreach (var barrier in project.Barriers)
        {
            if (barrier is null || !AllFinite(barrier.Height, barrier.Length, barrier.DistanceFromBuilding,
                barrier.CenterX, barrier.BaseZ, NoiseBarrierGeometry.BarrierY(project, barrier),
                barrier.CenterX - barrier.Length / 2, barrier.CenterX + barrier.Length / 2, barrier.BaseZ + barrier.Height) ||
                barrier.Height <= 0 || barrier.Length <= 0 || barrier.DistanceFromBuilding <= 0)
                throw new InvalidDataException("Bariyer boyutu, mesafesi veya kotu geçersiz.");
        }

        foreach (var source in project.Sources)
        {
            if (source is null || source.Lw is null || !Enum.IsDefined(source.Type) || !Enum.IsDefined(source.TrafficModel) ||
                !AllFinite(source.X, source.Y, source.Z, source.XEnd, source.YEnd, source.OverallLw,
                    source.TrafficFlowVehiclesPerHour, source.AverageSpeedKmh, source.HeavyVehiclePercent) ||
                source.Lw.Any(band => !double.IsFinite(band.Key) || !double.IsFinite(band.Value)))
                throw new InvalidDataException("Kaynak geometrisi veya spektrumu geçersiz.");
        }

        foreach (var receiver in project.Receivers)
        {
            if (receiver is null || !AllFinite(receiver.X, receiver.Y, receiver.Z))
                throw new InvalidDataException("Alıcı koordinatları geçersiz.");
        }

        foreach (var material in project.EmbeddedMaterials)
            ValidateMaterial(material);
        if (project.EmbeddedMaterials.Select(material => material.Id).Distinct(StringComparer.OrdinalIgnoreCase)
            .Count() != project.EmbeddedMaterials.Count)
            throw new InvalidDataException("Gömülü malzeme kimliği birden fazla kez kullanılmış.");
    }

    private static void ValidateMaterial(NoiseBarrierMaterial material)
    {
        if (material is null)
            throw new InvalidDataException("Gömülü malzeme kaydı boş.");
        if (NoiseBarrierLibraryService.GetMaterialValidationError(material) is { } error)
            throw new InvalidDataException($"Gömülü malzeme '{material.Id}': {error}");
    }

    private static bool AllFinite(params double[] values) => values.All(double.IsFinite);
}
