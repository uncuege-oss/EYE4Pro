using System.Collections.Generic;

namespace Kst.Acoustics.Core.SoundInsulation;

/// <summary>
/// Result of a sound insulation calculation.
/// </summary>
public sealed record SoundInsulationResult(
    WallAssembly Assembly,
    Dictionary<int, double> TransmissionLossValues, // Frequency -> dB
    List<string> Warnings,
    double MassAirMassResonance = 0,
    Dictionary<string, double>? CriticalFrequencies = null, // Layer index/name -> Hz
    RwRatingResult? RwRating = null,
    double ReliabilityScore = 100 // 0 to 100
)
{
    public bool IsPreview { get; init; }
    public IReadOnlyList<int> CappedBands { get; init; } = [];
    public IReadOnlyList<string> QualityFactors { get; init; } = [];
    public GlazingReference? GlazingReference { get; init; }
    public bool IsGlazing { get; init; }
    public string GlazingValidity { get; init; } = "";
    public bool HasGlazingReferenceMismatch { get; init; }
    public IReadOnlyList<double> ResonanceFrequencies { get; init; } = [];
    public bool HasMassAirMassResonance => MassAirMassResonance > 0;
}
