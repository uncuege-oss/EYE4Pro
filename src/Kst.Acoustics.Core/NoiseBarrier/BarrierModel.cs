namespace Kst.Acoustics.Core.NoiseBarrier;

public class BarrierModel : ObservableNoiseBarrierInput
{
    private string _name = "Bariyer";
    public string Name { get => _name; set => SetField(ref _name, value ?? string.Empty); }

    private double _length = 30;
    public double Length { get => _length; set => SetField(ref _length, value); }

    private double _height = 4;
    public double Height { get => _height; set => SetField(ref _height, value); }

    private double _distanceFromBuilding = 5;
    public double DistanceFromBuilding { get => _distanceFromBuilding; set => SetField(ref _distanceFromBuilding, value); }

    private double _centerX;
    public double CenterX { get => _centerX; set => SetField(ref _centerX, value); }

    private double _baseZ;
    public double BaseZ { get => _baseZ; set => SetField(ref _baseZ, value); }

    private string _materialId = string.Empty;
    public string MaterialId { get => _materialId; set => SetField(ref _materialId, value ?? string.Empty); }

    private bool _hasAbsorptiveSourceSide = true;
    public bool HasAbsorptiveSourceSide { get => _hasAbsorptiveSourceSide; set => SetField(ref _hasAbsorptiveSourceSide, value); }

    private bool _hasAbsorptiveReceiverSide;
    public bool HasAbsorptiveReceiverSide { get => _hasAbsorptiveReceiverSide; set => SetField(ref _hasAbsorptiveReceiverSide, value); }

    private bool _isEnabled = true;
    public bool IsEnabled { get => _isEnabled; set => SetField(ref _isEnabled, value); }

    public void RefreshMaterialSelection() => Notify(nameof(MaterialId));

    [System.Text.Json.Serialization.JsonIgnore]
    public double PositionY => -DistanceFromBuilding;
}
