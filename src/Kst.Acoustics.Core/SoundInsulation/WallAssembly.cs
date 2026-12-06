using System.Collections.Generic;
using System.Linq;

namespace Kst.Acoustics.Core.SoundInsulation;

/// <summary>
/// Represents a complete wall or panel system composed of multiple layers.
/// </summary>
public sealed record WallAssembly(
    string Id,
    string Name,
    IReadOnlyList<SoundInsulationLayer> Layers,
    string Description = "",
    double StudSpacing = 0,          // meters (0 = no mechanical bridge)
    string ConnectionType = "None",  // None, Direct, ResilientChannel, Clips
    CalculationMethod Method = CalculationMethod.Empirical
)
{
    public string? TemplateName { get; init; }
    public string? TemplateDescription { get; init; }
    public double TotalThickness => Layers.Sum(l => l.Thickness);
    
    public double TotalSurfaceMass => Layers.Sum(l => l.SurfaceMass);

    public bool IsDoubleWall
    {
        get
        {
            var interior = Layers.SkipWhile(layer => layer.IsAirGap);
            return interior.SkipWhile(layer => !layer.IsAirGap).Any(layer => !layer.IsAirGap);
        }
    }

    public WallAssembly Snapshot() => this with
    {
        Layers = Layers.Select(layer => layer.Material is null ? layer :
            layer with { Material = layer.Material.Copy() }).ToArray()
    };
}
