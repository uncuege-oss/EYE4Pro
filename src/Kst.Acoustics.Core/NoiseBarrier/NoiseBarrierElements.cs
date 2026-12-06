using System.Collections.Generic;
using System.Text.Json.Serialization;
using Kst.Acoustics.Core.Geometry;

namespace Kst.Acoustics.Core.NoiseBarrier;

public enum SourceType
{
    Point,
    Line,
    Traffic
}

public enum TrafficEmissionModel
{
    EngineeringPreview,
    CnossosEuPreview,
    FhwaTnmPreview,
    NmpbRoutesPreview
}

public class NoiseSource : ObservableNoiseBarrierInput
{
    private string _name = "Yeni Kaynak";
    private SourceType _type = SourceType.Point;
    private Dictionary<double, double> _lw = new()
    {
        [63] = 100, [125] = 100, [250] = 100, [500] = 100,
        [1000] = 100, [2000] = 100, [4000] = 100, [8000] = 100
    };

    public string Name { get => _name; set => SetField(ref _name, value ?? string.Empty); }

    public SourceType Type
    {
        get => _type;
        set
        {
            if (!SetField(ref _type, value)) return;
            Notify(nameof(IsLineLike));
            Notify(nameof(IsTraffic));
            Notify(nameof(ShowManualLw));
        }
    }

    public Dictionary<double, double> Lw { get => _lw; set => SetField(ref _lw, value); }

    private double _x;
    public double X { get => _x; set => SetField(ref _x, value); }

    private double _y;
    public double Y { get => _y; set => SetField(ref _y, value); }

    private double _z = 0.5;
    public double Z { get => _z; set => SetField(ref _z, value); }

    private double _xEnd;
    public double XEnd { get => _xEnd; set => SetField(ref _xEnd, value); }

    private double _yEnd;
    public double YEnd { get => _yEnd; set => SetField(ref _yEnd, value); }

    private double _overallLw = 100;
    public double OverallLw { get => _overallLw; set => SetField(ref _overallLw, value); }

    private double _trafficFlowVehiclesPerHour = 1200;
    public double TrafficFlowVehiclesPerHour { get => _trafficFlowVehiclesPerHour; set => SetField(ref _trafficFlowVehiclesPerHour, value); }

    private double _averageSpeedKmh = 70;
    public double AverageSpeedKmh { get => _averageSpeedKmh; set => SetField(ref _averageSpeedKmh, value); }

    private double _heavyVehiclePercent = 10;
    public double HeavyVehiclePercent { get => _heavyVehiclePercent; set => SetField(ref _heavyVehiclePercent, value); }

    private TrafficEmissionModel _trafficModel = TrafficEmissionModel.EngineeringPreview;
    public TrafficEmissionModel TrafficModel { get => _trafficModel; set => SetField(ref _trafficModel, value); }

    private bool _isEnabled = true;
    public bool IsEnabled { get => _isEnabled; set => SetField(ref _isEnabled, value); }

    [JsonIgnore] public bool IsLineLike => Type is SourceType.Line or SourceType.Traffic;
    [JsonIgnore] public bool IsTraffic => Type == SourceType.Traffic;
    [JsonIgnore] public bool ShowManualLw => !IsTraffic;
}

public class ReceiverPoint
{
    public int Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; } // Usually very close to facade (e.g. -0.05)
    public double Z { get; set; }
    
    public int FloorIndex { get; set; }
    public bool IsEnabled { get; set; } = true;
    
    // Results
    public Dictionary<double, double> LevelNoBarrier { get; set; } = new();
    public Dictionary<double, double> LevelWithBarrier { get; set; } = new();
    public double TotalDbANoBarrier { get; set; }
    public double TotalDbAWithBarrier { get; set; }
    public double InsertionLoss { get; set; }

    [JsonIgnore] public bool HasResult => IsEnabled && LevelNoBarrier.Count > 0 && LevelWithBarrier.Count > 0;
    [JsonIgnore] public int FloorNumber => FloorIndex + 1;
    [JsonIgnore] public double? NoBarrierDisplay => HasResult ? TotalDbANoBarrier : null;
    [JsonIgnore] public double? WithBarrierDisplay => HasResult ? TotalDbAWithBarrier : null;
    [JsonIgnore] public double? InsertionLossDisplay => HasResult ? InsertionLoss : null;
    [JsonIgnore] public IReadOnlyList<Point3D>? DiffractionPath { get; internal set; }
}
