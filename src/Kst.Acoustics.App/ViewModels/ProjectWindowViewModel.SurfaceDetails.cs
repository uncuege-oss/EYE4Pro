using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.ViewModels;

public sealed partial class ProjectWindowViewModel
{
    internal void ConfirmReviewVolume(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return;
        if (RoomVolume != value) { RoomVolume = value; return; }
        if (_roomVolumeOrigin == RoomVolumeOrigin.UserProvided) return;
        _roomVolumeOrigin = RoomVolumeOrigin.UserProvided;
        RoomVolumeSourceText = BuildRoomVolumeSourceText(_roomVolumeOrigin);
        MarkDirty();
    }

    public string SelectedMaterialDetail
    {
        get
        {
            if (SelectedSurfaceIds.Count > 1) return $"{SelectedSurfaceIds.Count} yüzeye birlikte malzeme atayabilirsiniz.";
            var id = SelectedSurfaceIds.Count == 1 ? SelectedSurfaceIds[0] : HighlightedSurfaceId;
            if (id is null || _workingSurfaces.FirstOrDefault(s => s.Id == id) is not { } surface)
                return string.Empty;
            var row = _allSurfaceMaterialRows.FirstOrDefault(r => r.Id == id);
            var scale = ProjectScalingService.GetMetersPerUnit(_project.Unit);
            var area = SurfaceTransformService.ComputeArea(surface.Vertices) * scale * scale;
            var origin = surface.GeneratedPanelId.HasValue ? "M01 paneli" : _project.ImportFormat.ToString();
            var source = row?.IsOverride == true ? "yüzeye özel" : "kategori";
            return $"{area:N2} m² · {origin} · {row?.MaterialDisplay ?? "—"} ({source})";
        }
    }
}
