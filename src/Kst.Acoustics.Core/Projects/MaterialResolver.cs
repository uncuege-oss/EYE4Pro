using System.Collections.Generic;
using System.Globalization;

namespace Kst.Acoustics.Core.Projects;

/// <summary>
/// Bir yüzey için kullanılacak materyal ID'sini öncelik sırasıyla çözer:
///   1) SurfaceMaterials[surface.Id] varsa (yüzey-bazlı override)
///   2) CategoryMaterials[surface.Category] varsa (kategori varsayılanı)
///   3) Hiçbiri yoksa null (caller library default'una düşer).
/// </summary>
public static class MaterialResolver
{
    private static IReadOnlyDictionary<string, AcousticMaterial> _catalog = BuildCatalog();

    static MaterialResolver() =>
        MaterialDatabase.Instance.Changed += () => Volatile.Write(ref _catalog, BuildCatalog());

    private static IReadOnlyDictionary<string, AcousticMaterial> BuildCatalog() =>
        MaterialDatabase.Instance.All.GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    public static AcousticMaterial? Find(string? id) =>
        id is null ? null : Volatile.Read(ref _catalog).GetValueOrDefault(id);

    public static EffectiveSurfaceMaterial Resolve(ProjectSurface surface,
        IReadOnlyDictionary<string, string>? surfaceMaterials,
        IReadOnlyDictionary<string, string>? categoryMaterials)
    {
        var key = surface.Id.ToString(CultureInfo.InvariantCulture);
        var surfaceId = surfaceMaterials?.GetValueOrDefault(key);
        var categoryId = categoryMaterials?.GetValueOrDefault(surface.Category);
        return Resolve(surfaceId, categoryId);
    }

    public static EffectiveSurfaceMaterial Resolve(string? surfaceId, string? categoryId)
    {
        if (Find(surfaceId) is { } specific)
            return new(specific, true, true, null);
        var missing = string.IsNullOrWhiteSpace(surfaceId) ? null : surfaceId;
        if (Find(categoryId) is { } category)
            return new(category, false, true, missing);
        return new(MaterialLibrary.Default, false, false,
            missing ?? (string.IsNullOrWhiteSpace(categoryId) ? null : categoryId));
    }
    public static string? ResolveMaterialId(
        ProjectSurface surface,
        IReadOnlyDictionary<string, string>? surfaceMaterials,
        IReadOnlyDictionary<string, string>? categoryMaterials)
    {
        if (surfaceMaterials is not null &&
            surfaceMaterials.TryGetValue(surface.Id.ToString(CultureInfo.InvariantCulture), out var perSurfaceId) &&
            !string.IsNullOrEmpty(perSurfaceId))
        {
            return perSurfaceId;
        }

        if (categoryMaterials is not null &&
            categoryMaterials.TryGetValue(surface.Category, out var categoryId) &&
            !string.IsNullOrEmpty(categoryId))
        {
            return categoryId;
        }

        return null;
    }

    public static string? ResolveMaterialId(ProjectSurface surface, AcousticsProject project) =>
        ResolveMaterialId(surface, project.SurfaceMaterials, project.CategoryMaterials);
}

public readonly record struct EffectiveSurfaceMaterial(
    AcousticMaterial Material, bool IsOverride, bool IsAssigned, string? MissingMaterialId);
