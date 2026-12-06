using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kst.Acoustics.Core.PanelDesign;

public record DxfPair(string Code, string Value);
public record DxfEntity { public string Type { get; set; } = ""; public List<DxfPair> Pairs { get; set; } = new(); }

public record DxfOpening(
    double Area,
    double Perimeter,
    double HydraulicDiameter,
    double Circularity,
    double AspectRatio,
    string ShapeType,
    double AreaSquareMeters = 0.0,
    double PerimeterMeters = 0.0,
    double HydraulicDiameterMeters = 0.0)
{
    public DxfOpening WithUnitScale(double unitScaleToMeters)
    {
        if (unitScaleToMeters <= 0 || double.IsNaN(unitScaleToMeters)) return this;
        return this with
        {
            AreaSquareMeters = Area * unitScaleToMeters * unitScaleToMeters,
            PerimeterMeters = Perimeter * unitScaleToMeters,
            HydraulicDiameterMeters = HydraulicDiameter * unitScaleToMeters
        };
    }
}

public record DxfQualityMetrics(
    int ConfidenceScore,
    string ConfidenceLabel,
    double MinHydraulicDiameterMeters,
    double MaxHydraulicDiameterMeters,
    double MeanHydraulicDiameterMeters,
    double MinCircularity,
    double MaxAspectRatio,
    int SlotLikeOpeningCount,
    int FreeShapeOpeningCount,
    int OpenGuideEntityCount,
    IReadOnlyList<string> Warnings);

public record DxfAnalysisResult(
    double TotalArea,
    double OpenArea,
    double OpenAreaRatio,
    int HoleCount,
    double AverageHoleArea,
    double EquivalentRadius,
    IReadOnlyList<DxfEntity> Entities,
    double UnitScaleToMeters = 1.0,
    double TotalAreaSquareMeters = 0.0,
    double OpenAreaSquareMeters = 0.0,
    double EquivalentRadiusMeters = 0.0,
    bool UnitDetected = false,
    int DetectedInsUnitsCode = 0,
    IReadOnlyList<DxfOpening>? Openings = null,
    DxfQualityMetrics? Quality = null,
    int InvalidNumericValueCount = 0)
{
    public IReadOnlyList<DxfPreviewContour> PreviewContours { get; init; } = [];
    public DxfBounds? PanelBounds { get; init; }
    public IReadOnlyList<string> DiagnosticMessages { get; init; } = [];
    public bool HasGeometryErrors { get; init; }

    public DxfAnalysisResult WithUnitScale(double newUnitScaleToMeters)
    {
        if (!double.IsFinite(newUnitScaleToMeters) || newUnitScaleToMeters <= 0) return this;
        var scaled = (Openings ?? []).Select(o => o.WithUnitScale(newUnitScaleToMeters)).ToArray();
        var quality = BuildQualityMetrics(scaled, OpenAreaRatio, newUnitScaleToMeters, UnitDetected,
            InvalidNumericValueCount, PreviewContours.Count(c => c.Kind == DxfContourKind.Guide && !c.Closed),
            DiagnosticMessages, HasGeometryErrors);
        return this with
        {
            UnitScaleToMeters = newUnitScaleToMeters,
            TotalAreaSquareMeters = TotalArea * newUnitScaleToMeters * newUnitScaleToMeters,
            OpenAreaSquareMeters = OpenArea * newUnitScaleToMeters * newUnitScaleToMeters,
            EquivalentRadiusMeters = EquivalentRadius * newUnitScaleToMeters,
            Openings = scaled,
            Quality = quality
        };
    }

    internal static DxfQualityMetrics BuildQualityMetrics(
        IReadOnlyList<DxfOpening> openings, double openAreaRatio, double unitScaleToMeters, bool unitDetected,
        int invalidNumericValueCount, int openGuideCount, IReadOnlyList<string> diagnostics, bool hasErrors)
    {
        var warnings = new List<string>(diagnostics);
        int score = diagnostics.Count > 0 ? 90 : 100;
        int slotLikeCount = openings.Count(o => o.AspectRatio >= 4.0 || o.Circularity < 0.35);
        int freeShapeCount = openings.Count(o => o.ShapeType.Contains("Serbest", StringComparison.OrdinalIgnoreCase));

        if (!unitDetected)
        {
            score -= 10;
            warnings.Add("DXF birimi dosyadan kesin okunamadı; kullanıcı seçimiyle hesaplandı.");
        }
        if (invalidNumericValueCount > 0)
        {
            score -= 10;
            warnings.Add("Bazı sayısal DXF değerleri okunamadı; ilgili geometri atlandı veya 0 kabul edildi.");
        }
        if (openAreaRatio > 0.45)
        {
            score -= 20;
            warnings.Add("Açık alan oranı %45 üzerinde; delikli levha yaklaşımının doğruluğu azalabilir.");
        }
        if (openAreaRatio < 0.005 && openings.Count > 0)
        {
            score -= 10;
            warnings.Add("Açık alan oranı çok düşük; üretim toleransı ve tıkanma etkileri sonucu belirgin etkileyebilir.");
        }
        if (slotLikeCount > 0)
        {
            score -= Math.Min(20, 5 + slotLikeCount * 2);
            warnings.Add($"{slotLikeCount} açıklık slot/serbest forma yakın; hidrolik çap yaklaşımı kullanıldı.");
        }
        if (freeShapeCount > 0)
        {
            score -= Math.Min(15, freeShapeCount * 2);
            warnings.Add($"{freeShapeCount} serbest biçimli açıklık var; sonuç mühendislik yaklaşımıdır.");
        }
        if (openGuideCount > 0)
        {
            score -= 5;
            warnings.Add($"{openGuideCount} açık rehber çizgi/arc hesap alanına katılmadı.");
        }

        double minDh = openings.Count > 0 ? openings.Min(o => o.HydraulicDiameterMeters) : 0.0;
        double maxDh = openings.Count > 0 ? openings.Max(o => o.HydraulicDiameterMeters) : 0.0;
        double meanDh = openings.Count > 0 ? openings.Average(o => o.HydraulicDiameterMeters) : 0.0;
        double minCircularity = openings.Count > 0 ? openings.Min(o => o.Circularity) : 0.0;
        double maxAspectRatio = openings.Count > 0 ? openings.Max(o => o.AspectRatio) : 0.0;

        if (openings.Count > 0 && minDh < 0.001)
        {
            score -= 15;
            warnings.Add("Minimum hidrolik çap 1 mm altında; viskoz kayıplar ve üretim toleransı çok baskın olabilir.");
        }
        if (openings.Count > 1 && maxDh > 0 && minDh > 0 && maxDh / minDh > 6.0)
        {
            score -= 10;
            warnings.Add("Açıklık boyutları arasında 6x üzeri dağılım var; tek panel davranışı daha heterojen olabilir.");
        }
        if (openings.Count > 0 && minCircularity < 0.20)
        {
            score -= 10;
            warnings.Add("Çok düşük dairesellikli açıklık var; tam dalga/FEA doğrulaması önerilir.");
        }
        if (unitScaleToMeters <= 0)
        {
            score = 0;
            warnings.Add("Geçersiz birim ölçeği.");
        }

        score = hasErrors ? 0 : Math.Clamp(score, 0, 100);
        string label = score >= 85 ? "Yüksek" : score >= 65 ? "Orta-Yüksek" : score >= 45 ? "Orta" : "Düşük";
        return new DxfQualityMetrics(
            score,
            label,
            minDh,
            maxDh,
            meanDh,
            minCircularity,
            maxAspectRatio,
            slotLikeCount,
            freeShapeCount,
            openGuideCount,
            warnings);
    }

}

public class DxfPanelParser
{
    public DxfAnalysisResult Parse(string dxfContent) => Parse(dxfContent, CancellationToken.None);

    public DxfAnalysisResult Parse(string dxfContent, CancellationToken cancellationToken, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(dxfContent);
        var reader = new DxfPanelReader(cancellationToken, progress);
        return reader.Read(dxfContent);
    }
}
