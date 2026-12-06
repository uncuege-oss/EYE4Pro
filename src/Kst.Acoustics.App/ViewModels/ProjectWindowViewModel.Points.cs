using System.Collections.ObjectModel;
using Kst.Acoustics.App.Controls;
using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.ViewModels;

public sealed partial class ProjectWindowViewModel
{
    public ObservableCollection<AcousticPointViewModel> Sources { get; } = [];
    public ObservableCollection<AcousticPointViewModel> Receivers { get; } = [];

    public AcousticPointViewModel? SelectedSource
    {
        get => _selectedSource;
        set => SetProperty(ref _selectedSource, value);
    }
    private AcousticPointViewModel? _selectedSource;

    public AcousticPointViewModel? SelectedReceiver
    {
        get => _selectedReceiver;
        set => SetProperty(ref _selectedReceiver, value);
    }
    private AcousticPointViewModel? _selectedReceiver;

    public string NewSourceLabel { get => _newSourceLabel; set => SetProperty(ref _newSourceLabel, value); }
    private string _newSourceLabel = string.Empty;
    public string NewSourceX { get => _newSourceX; set => SetProperty(ref _newSourceX, value); }
    private string _newSourceX = "0";
    public string NewSourceY { get => _newSourceY; set => SetProperty(ref _newSourceY, value); }
    private string _newSourceY = "0";
    public string NewSourceZ { get => _newSourceZ; set => SetProperty(ref _newSourceZ, value); }
    private string _newSourceZ = "0";

    public string NewReceiverLabel { get => _newReceiverLabel; set => SetProperty(ref _newReceiverLabel, value); }
    private string _newReceiverLabel = string.Empty;
    public string NewReceiverX { get => _newReceiverX; set => SetProperty(ref _newReceiverX, value); }
    private string _newReceiverX = "0";
    public string NewReceiverY { get => _newReceiverY; set => SetProperty(ref _newReceiverY, value); }
    private string _newReceiverY = "0";
    public string NewReceiverZ { get => _newReceiverZ; set => SetProperty(ref _newReceiverZ, value); }
    private string _newReceiverZ = "0";

    public PointPlacementMode PlacementMode
    {
        get => _placementMode;
        private set
        {
            if (SetProperty(ref _placementMode, value))
            {
                OnPropertyChanged(nameof(IsPlacementActive));
                OnPropertyChanged(nameof(PlacementStatusText));
            }
        }
    }
    private PointPlacementMode _placementMode = PointPlacementMode.None;

    public bool IsPlacementActive => PlacementMode != PointPlacementMode.None;

    public string PlacementStatusText => PlacementMode switch
    {
        PointPlacementMode.PlacingSource => "Kaynak yerleştirme aktif: Top2D veya Ön 2B görünümde tıklayın.",
        PointPlacementMode.PlacingReceiver => "Alıcı yerleştirme aktif: Top2D veya Ön 2B görünümde tıklayın.",
        _ => "Viewport yerleştirme kapalı."
    };

    internal void LoadPoints(IReadOnlyList<AcousticPoint> sources, IReadOnlyList<AcousticPoint> receivers)
    {
        Sources.Clear();
        foreach (var source in sources)
            Sources.Add(AcousticPointViewModel.FromModel(source));

        Receivers.Clear();
        foreach (var receiver in receivers)
            Receivers.Add(AcousticPointViewModel.FromModel(receiver));

        RefreshPointSnapshots(markDirty: false);
    }

    public void AddSource()
    {
        if (!TryParseCoords(NewSourceX, NewSourceY, NewSourceZ, out var pos))
        {
            StatusMessage = "Kaynak koordinatları geçerli sayı değil.";
            return;
        }

        var id = Sources.Count > 0 ? Sources.Max(s => s.Id) + 1 : 1;
        var label = string.IsNullOrWhiteSpace(NewSourceLabel) ? $"S{id}" : NewSourceLabel.Trim();
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Sources.Add(new AcousticPointViewModel
        {
            Id = id,
            Label = label,
            Type = AcousticPointType.Source,
            XText = pos.X.ToString("R", culture),
            YText = pos.Y.ToString("R", culture),
            ZText = pos.Z.ToString("R", culture)
        });

        NewSourceLabel = string.Empty;
        RefreshPointSnapshots();
        StatusMessage = $"Kaynak '{label}' eklendi.";
    }

    public void AddReceiver()
    {
        if (!TryParseCoords(NewReceiverX, NewReceiverY, NewReceiverZ, out var pos))
        {
            StatusMessage = "Alıcı koordinatları geçerli sayı değil.";
            return;
        }

        var id = Receivers.Count > 0 ? Receivers.Max(r => r.Id) + 1 : 1;
        var label = string.IsNullOrWhiteSpace(NewReceiverLabel) ? $"R{id}" : NewReceiverLabel.Trim();
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Receivers.Add(new AcousticPointViewModel
        {
            Id = id,
            Label = label,
            Type = AcousticPointType.Receiver,
            XText = pos.X.ToString("R", culture),
            YText = pos.Y.ToString("R", culture),
            ZText = pos.Z.ToString("R", culture)
        });

        NewReceiverLabel = string.Empty;
        RefreshPointSnapshots();
        StatusMessage = $"Alıcı '{label}' eklendi.";
    }

    public void RemoveSelectedSource()
    {
        if (SelectedSource is null)
        {
            StatusMessage = "Silmek için önce bir kaynak seçin.";
            return;
        }

        var label = SelectedSource.Label;
        Sources.Remove(SelectedSource);
        SelectedSource = null;
        RefreshPointSnapshots();
        StatusMessage = $"Kaynak '{label}' silindi.";
    }

    public void RemoveSelectedReceiver()
    {
        if (SelectedReceiver is null)
        {
            StatusMessage = "Silmek için önce bir alıcı seçin.";
            return;
        }

        var label = SelectedReceiver.Label;
        Receivers.Remove(SelectedReceiver);
        SelectedReceiver = null;
        RefreshPointSnapshots();
        StatusMessage = $"Alıcı '{label}' silindi.";
    }

    public void OnPointEdited()
    {
        RefreshPointSnapshots();
        StatusMessage = "Kaynak/alıcı konumları güncellendi.";
    }

    public void BeginPlaceSource() =>
        PlacementMode = PlacementMode == PointPlacementMode.PlacingSource
            ? PointPlacementMode.None
            : PointPlacementMode.PlacingSource;

    public void BeginPlaceReceiver() =>
        PlacementMode = PlacementMode == PointPlacementMode.PlacingReceiver
            ? PointPlacementMode.None
            : PointPlacementMode.PlacingReceiver;

    public void CancelPlacement() => PlacementMode = PointPlacementMode.None;

    public void OnViewportPlacementPicked(double projX, double projY, GeometryProjectionMode projection)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        string F(double v) => v.ToString("R", culture);

        if (PlacementMode == PointPlacementMode.PlacingSource)
        {
            if (projection == GeometryProjectionMode.Top2D)
            {
                NewSourceX = F(projX);
                NewSourceY = F(projY);
            }
            else
            {
                NewSourceX = F(projX);
                NewSourceZ = F(projY);
            }
            AddSource();
        }
        else if (PlacementMode == PointPlacementMode.PlacingReceiver)
        {
            if (projection == GeometryProjectionMode.Top2D)
            {
                NewReceiverX = F(projX);
                NewReceiverY = F(projY);
            }
            else
            {
                NewReceiverX = F(projX);
                NewReceiverZ = F(projY);
            }
            AddReceiver();
        }
    }

    public void SnapSourceToSelectedSurface()
    {
        if (GetSelectedSurfaceSnapPoint("Kaynak") is not { } p) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        NewSourceX = p.X.ToString("R", culture);
        NewSourceY = p.Y.ToString("R", culture);
        NewSourceZ = p.Z.ToString("R", culture);
        AddSource();
    }

    public void SnapReceiverToSelectedSurface()
    {
        if (GetSelectedSurfaceSnapPoint("Alıcı") is not { } p) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        NewReceiverX = p.X.ToString("R", culture);
        NewReceiverY = p.Y.ToString("R", culture);
        NewReceiverZ = p.Z.ToString("R", culture);
        AddReceiver();
    }

    private Point3D? GetSelectedSurfaceSnapPoint(string role)
    {
        if (HighlightedSurfaceId is not { } id)
        {
            StatusMessage = $"{role} snap: Önce viewport veya geometri ağacından bir yüzey seçin.";
            return null;
        }

        var surface = _workingSurfaces.FirstOrDefault(s => s.Id == id);
        if (surface is null || surface.Vertices.Count < 3)
        {
            StatusMessage = $"{role} snap: Seçili yüzey geçerli değil.";
            return null;
        }

        var closed = RoomVolumeCalculator.Estimate(_workingSurfaces, _project.Unit).Origin == RoomVolumeOrigin.ClosedMesh;
        var point = RoomPointLocator.NearSurface(surface, _workingSurfaces, _project.Unit, closed);
        if (point is null) StatusMessage = $"{role} için yüzeyin iç tarafında geçerli konum bulunamadı.";
        return point;
    }

    public bool HasInvalidPoints
    {
        get => _hasInvalidPoints;
        private set => SetProperty(ref _hasInvalidPoints, value);
    }
    private bool _hasInvalidPoints;

    public string PointValidationMessage
    {
        get => _pointValidationMessage;
        private set => SetProperty(ref _pointValidationMessage, value);
    }
    private string _pointValidationMessage = string.Empty;

    private void RefreshPointSnapshots(bool markDirty = true)
    {
        var sourcePoints = Sources.Select(s => s.TryBuildPoint()).ToArray();
        var receiverPoints = Receivers.Select(r => r.TryBuildPoint()).ToArray();
        var invalidSourceCount = sourcePoints.Count(p => p is null);
        var invalidReceiverCount = receiverPoints.Count(p => p is null);

        HasInvalidPoints = invalidSourceCount + invalidReceiverCount > 0;
        PointValidationMessage = HasInvalidPoints
            ? $"{invalidSourceCount} kaynak ve {invalidReceiverCount} alıcı satırında geçersiz/sonlu olmayan koordinat var. Düzeltmeden kaydetme ve simülasyon yapılamaz."
            : string.Empty;

        // Geçersiz bir satır varken önceki geçerli snapshot'ı koru. Böylece hatalı
        // düzenleme bir noktayı sessizce projeden veya simülasyon girdisinden düşürmez.
        if (!HasInvalidPoints)
        {
            SourcePoints = sourcePoints.Select(p => p!).ToArray();
            ReceiverPoints = receiverPoints.Select(p => p!).ToArray();
        }

        if (SelectedLightSource is not null && SourcePoints.All(s => s.Id != SelectedLightSource.Id))
            SelectedLightSource = SourcePoints.FirstOrDefault();

        OnPropertyChanged(nameof(CanRunSimulation));
        OnPropertyChanged(nameof(CanRunLight));

        if (markDirty)
        {
            MarkDirty();
            InvalidateSimulationResult("Kaynak veya alıcı noktaları değiştirildi.");
        }
    }

    private static bool TryParseCoords(string xText, string yText, string zText, out Point3D result)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.Float;
        if (double.TryParse(xText, style, culture, out var x) &&
            double.TryParse(yText, style, culture, out var y) &&
            double.TryParse(zText, style, culture, out var z) &&
            double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z))
        {
            result = new Point3D(x, y, z);
            return true;
        }

        result = default;
        return false;
    }
}
