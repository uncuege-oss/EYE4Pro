namespace Kst.Acoustics.Core.RoomModes.Diffusers;

public class SkylineDiffuserResult : DiffuserPanelResult
{
    public double CellSizeMm { get; set; }
    public List<SkylineCell> Cells { get; set; } = new();
    public int CellCount => Cells.Count;
    public override int ElementCount => Cells.Count;
    public override double AverageDepthMm => Cells.Count == 0 ? 0 : Cells.Average(cell => cell.DepthMm);
}
