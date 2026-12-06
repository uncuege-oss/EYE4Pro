namespace Kst.Acoustics.Core.RoomModes.Diffusers;

/// <summary>Nominal geometry evaluated at normal incidence for one repeated design period.</summary>
public abstract class DiffuserPanelResult
{
    public DiffuserType Type { get; set; }
    public DiffuserSuitability Suitability { get; set; } = DiffuserSuitability.NotRecommended;
    public string Recommendation { get; set; } = string.Empty;
    public double TargetFrequencyHz { get; set; }
    public double LowerFrequencyHz { get; set; }
    public double UpperFrequencyHz { get; set; }
    public double PeriodThresholdHz { get; internal set; }
    public double UpperPlaneWaveLimitHz { get; internal set; }
    public bool HasEstimatedBand { get; internal set; }
    public bool HasRoomContext { get; internal set; }
    public int PrimeOrder { get; set; }
    public double PanelWidthMm { get; set; }
    public double PanelHeightMm { get; set; }
    public double MaxDepthMm { get; set; }
    public double RequiredMaxDepthMm { get; internal set; }
    public int ClippedElementCount { get; internal set; }
    public List<string> Warnings { get; set; } = new();

    public abstract int ElementCount { get; }
    public abstract double AverageDepthMm { get; }
    public bool HasGeometry => ElementCount > 0;
    public bool IsClipped => ClippedElementCount > 0;
    public string ElementCountText => HasGeometry ? ElementCount.ToString() : "—";
    public string AverageDepthText => HasGeometry ? $"{AverageDepthMm:0.##} mm" : "—";
    public string RequiredDepthText => HasGeometry ? $"{RequiredMaxDepthMm:0.##} mm" : "—";
    public string DesignFrequencyText => HasGeometry ? $"{TargetFrequencyHz:0.##} Hz" : "—";
    public string WorkingBandText => HasEstimatedBand ? $"{LowerFrequencyHz:0.#} – {UpperFrequencyHz:0.#} Hz" : "—";
    public string PanelSizeText => HasGeometry ? $"{PanelWidthMm:0.##} × {PanelHeightMm:0.##} × {MaxDepthMm:0.#} mm" : "—";
    public string GeometryLimitsText => HasGeometry
        ? $"İdeal periyot, dik geliş: ilk yan mertebe {PeriodThresholdHz:0.#} Hz · hücre genişliği sınırı {UpperPlaneWaveLimitHz:0.#} Hz"
        : "—";
    public string RoomContextText => !HasGeometry ? "—" : HasRoomContext
        ? "Odanın Schroeder geçişi değerlendirmeye katıldı."
        : "Bağımsız panel geometrisi · oda değerlendirmesi için Schroeder geçişi gerekir.";

    public string SuitabilityText => Suitability switch
    {
        DiffuserSuitability.Suitable => "Geometri uygun",
        DiffuserSuitability.Conditional => "Koşullu",
        _ => "Önerilmez"
    };

    public string WarningText => Warnings.Count == 0 ? "Uyarı yok." : string.Join(" ", Warnings);
}
