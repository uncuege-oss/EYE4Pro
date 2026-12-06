namespace Kst.Acoustics.Core.NoiseBarrier;

public class BuildingModel : ObservableNoiseBarrierInput
{
    private double _width = 20;
    public double Width { get => _width; set => SetField(ref _width, value); }

    private double _depth = 10;
    public double Depth { get => _depth; set => SetField(ref _depth, value); }

    private double _height = 12;
    public double Height { get => _height; set => SetField(ref _height, value); }

    private double _floorHeight = 3;
    public double FloorHeight { get => _floorHeight; set => SetField(ref _floorHeight, value); }

    private int _facadeGridColumns = 10;
    public int FacadeGridColumns { get => _facadeGridColumns; set => SetField(ref _facadeGridColumns, value); }

    private int _facadeGridRows = 4;
    public int FacadeGridRows { get => _facadeGridRows; set => SetField(ref _facadeGridRows, value); }

    private double _facadeReceiverOffset = 0.05;
    public double FacadeReceiverOffset { get => _facadeReceiverOffset; set => SetField(ref _facadeReceiverOffset, value); }

    private double _centerX;
    public double CenterX { get => _centerX; set => SetField(ref _centerX, value); }

    private double _centerY;
    public double CenterY { get => _centerY; set => SetField(ref _centerY, value); }

    private double _baseZ;
    public double BaseZ { get => _baseZ; set => SetField(ref _baseZ, value); }
}
