using System.Text.Json.Serialization;
using Kst.Acoustics.Core.PanelDesign;

namespace Kst.Acoustics.App.ViewModels;

public sealed record PanelLayerState(
    string Kind, string Name, bool Included, double Thickness,
    double Resistivity = 0, PorousModel PorousModel = PorousModel.Miki,
    double Resistance = 0, double Density = 0, FabricMounting Mounting = FabricMounting.Fixed,
    double Diameter = 0, double Pitch = 0, double Porosity = 0, HolePattern Pattern = HolePattern.Square,
    string? DxfText = null, double UnitScale = 1, string FabricPreset = "Özel", string FabricSource = "")
{
    [JsonIgnore] public DxfAnalysisResult? Analysis { get; init; }
    [JsonIgnore] public IReadOnlyList<PerforationOpening>? Openings { get; init; }

    public static PanelLayerState Capture(LayerViewModel row)
    {
        var state = new PanelLayerState("", row.Name, row.IsIncludedInCalculation, row.Model.Thickness);
        return row.Model switch
        {
            AirLayer => state with { Kind = "air" },
            PorousLayer p => state with { Kind = "porous", Resistivity = p.FlowResistivity, PorousModel = p.Model },
            FabricLayer f => state with { Kind = "fabric", Resistance = f.SpecificFlowResistance, Density = f.SurfaceDensity,
                Mounting = f.Mounting, FabricPreset = row.SelectedFabricPreset, FabricSource = row.FabricMeasurementSource },
            PerforatedLayer p => state with { Kind = "panel", Diameter = p.HoleDiameter, Pitch = p.HoleSpacing,
                Pattern = p.HolePattern, Porosity = p.OpenAreaRatio, DxfText = row.DxfSource, UnitScale = row.Analysis?.UnitScaleToMeters ?? 1,
                Analysis = row.Analysis, Openings = p.CustomOpenings },
            _ => throw new InvalidDataException("Tanınmayan katman türü.")
        };
    }

    public PanelLayerState Prepare(CancellationToken token)
    {
        if (Name is null || Thickness < 0 || Thickness > 5 || Kind is not ("air" or "porous" or "fabric" or "panel")
            || !Enum.IsDefined(PorousModel) || !Enum.IsDefined(Mounting) || !Enum.IsDefined(Pattern)
            || Resistivity < 0 || Resistance < 0 || Density < 0 || Diameter < 0 || Pitch < 0 || Porosity < 0 || Porosity > 1)
            throw new InvalidDataException("Katman türü veya ölçüleri geçersiz.");
        if (DxfText is null || Analysis is not null) return this;
        if (Kind != "panel" || !double.IsFinite(UnitScale) || UnitScale <= 0)
            throw new InvalidDataException("DXF katmanı veya birimi geçersiz.");
        var parsed = new DxfPanelParser().Parse(DxfText, token).WithUnitScale(UnitScale);
        if (parsed.HasGeometryErrors || parsed.HoleCount == 0)
            throw new InvalidDataException("Kaydedilmiş DXF deseni okunamadı. " + string.Join(" ", parsed.DiagnosticMessages));
        return this with { Analysis = parsed, Openings = LayerViewModel.GetOpenings(parsed) };
    }

    public AcousticLayer CreateModel() => Kind switch
    {
        "air" => new AirLayer { Thickness = Thickness },
        "porous" => new PorousLayer { Thickness = Thickness, FlowResistivity = Resistivity, Model = PorousModel },
        "fabric" => new FabricLayer { Thickness = Thickness, SpecificFlowResistance = Resistance, SurfaceDensity = Density, Mounting = Mounting },
        "panel" => new PerforatedLayer { Thickness = Thickness, HoleDiameter = Diameter, HoleSpacing = Pitch,
            OpenAreaRatio = Porosity, HolePattern = Pattern, CustomOpenings = Openings },
        _ => throw new InvalidDataException("Tanınmayan katman türü.")
    };

    public LayerViewModel CreateRow()
    {
        var row = new LayerViewModel(CreateModel(), Name) { IsIncludedInCalculation = Included };
        row.RestoreMetadata(this);
        return row;
    }
}
