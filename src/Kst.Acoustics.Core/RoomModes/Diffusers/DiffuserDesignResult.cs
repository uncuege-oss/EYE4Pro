namespace Kst.Acoustics.Core.RoomModes.Diffusers;

public class DiffuserDesignResult : DiffuserPanelResult
{
    public double DividerThicknessMm { get; internal set; }
    public List<DiffuserWell> Wells { get; set; } = new();
    public int WellCount => Wells.Count;
    public override int ElementCount => Wells.Count;
    public override double AverageDepthMm => Wells.Count == 0 ? 0 : Wells.Average(well => well.DepthMm);
}
