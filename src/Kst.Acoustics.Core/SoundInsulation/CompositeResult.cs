using System.Collections.Generic;

namespace Kst.Acoustics.Core.SoundInsulation;

public sealed record CompositeElement(WallAssembly Assembly, double Area)
{
    public IReadOnlyDictionary<int, double>? MeasuredSpectrum { get; init; }
    public SoundInsulationResult? ComputedResult { get; init; }
}

public sealed record CompositeResult(
    List<CompositeElement> Elements,
    Dictionary<int, double> TransmissionLossValues,
    RwRatingResult RwRating,
    double TotalArea
)
{
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public IReadOnlyDictionary<int, double[]> ContributionShares { get; init; } =
        new Dictionary<int, double[]>();
}
