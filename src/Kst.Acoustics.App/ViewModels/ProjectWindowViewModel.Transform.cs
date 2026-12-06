using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.App.ViewModels;

public sealed partial class ProjectWindowViewModel
{
    private sealed record TransformTarget(int SurfaceId);

    private sealed record GeometryChange(
        IReadOnlyList<ProjectSurface> Surfaces, AcousticPanelKonfigurasyon? Panels,
        IReadOnlyList<CategoryMaterialViewModel> Materials, Dictionary<string, string> Overrides,
        IReadOnlyList<int> Selection, int? Highlight);

    private GeometryChange? _geometryUndo;
    private IReadOnlyList<ProjectSurface>? _geometryPreview;

    private void RememberGeometryChange()
    {
        CancelGeometryPreview();
        var active = PanelKonfigurasyon?.Paneller.Select(p => p.Id).ToHashSet();
        foreach (var key in _initialPanelVertices.Keys.Where(k => active?.Contains(k) != true).ToArray())
            _initialPanelVertices.Remove(key);
        _geometryUndo = new GeometryChange(_workingSurfaces.ToArray(), ClonePanelConfiguration(PanelKonfigurasyon),
            CategoryMaterialRows.ToArray(), new(_surfaceMaterialOverrides), SelectedSurfaceIds.ToArray(), HighlightedSurfaceId);
        CanUndo = true;
    }

    public void CancelGeometryPreview()
    {
        if (_geometryPreview is null) return;
        _geometryPreview = null;
        OnPropertyChanged(nameof(VisibleSurfaces));
        StatusMessage = "Önizleme kapatıldı.";
    }

    private void ShowGeometryPreview(IReadOnlyList<ProjectSurface> preview)
    {
        _geometryPreview = preview;
        OnPropertyChanged(nameof(VisibleSurfaces));
        StatusMessage = "Önizleme. Değişikliği kayda almak için ilgili işlemi uygulayın.";
    }

    // ── Seçili yüzey bilgisi ──────────────────────────────────────────────────

    public string SelectedSurfaceName
    {
        get => _selectedSurfaceName;
        private set => SetProperty(ref _selectedSurfaceName, value);
    }
    private string _selectedSurfaceName = string.Empty;

    public string SelectedSurfaceCentroid
    {
        get => _selectedSurfaceCentroid;
        private set => SetProperty(ref _selectedSurfaceCentroid, value);
    }
    private string _selectedSurfaceCentroid = string.Empty;

    public bool HasSelectedSurface
    {
        get => _hasSelectedSurface;
        private set
        {
            if (SetProperty(ref _hasSelectedSurface, value))
                OnPropertyChanged(nameof(CanApplyTransform));
        }
    }
    private bool _hasSelectedSurface;

    public bool CanApplyTransform => HasSelectedSurface || SelectedSurfaceIds.Count > 0;

    public bool CanDeleteSelectedSurface => SelectedSurfaceIds.Count > 0 || HighlightedSurfaceId is not null;

    public bool CanUndo
    {
        get => _canUndo;
        private set => SetProperty(ref _canUndo, value);
    }
    private bool _canUndo;

    // ── Öteleme parametreleri ─────────────────────────────────────────────────

    public double? TranslateDX
    {
        get => _translateDX;
        set => SetProperty(ref _translateDX, value);
    }
    private double? _translateDX = 0.0;

    public double? TranslateDY
    {
        get => _translateDY;
        set => SetProperty(ref _translateDY, value);
    }
    private double? _translateDY = 0.0;

    public double? TranslateDZ
    {
        get => _translateDZ;
        set => SetProperty(ref _translateDZ, value);
    }
    private double? _translateDZ = 0.0;

    // ── Rotasyon parametreleri ────────────────────────────────────────────────

    public IReadOnlyList<string> RotationAxisOptions { get; } = ["X ekseni", "Y ekseni", "Z ekseni"];

    public int RotationAxisIndex
    {
        get => _rotationAxisIndex;
        set => SetProperty(ref _rotationAxisIndex, value);
    }
    private int _rotationAxisIndex = 2; // Z varsayılan

    public double? RotationAngleDeg
    {
        get => _rotationAngleDeg;
        set => SetProperty(ref _rotationAngleDeg, value);
    }
    private double? _rotationAngleDeg = 5.0;

    // ── HighlightedSurfaceId değiştiğinde çağrılır ────────────────────────────

    internal void RefreshSelectedSurface(int? id)
    {
        if (id is null)
        {
            RefreshSelectedSurfaces();
            return;
        }

        var surf = _workingSurfaces.FirstOrDefault(s => s.Id == id.Value);
        if (surf is null)
        {
            RefreshSelectedSurfaces();
            return;
        }

        var c = SurfaceTransformService.ComputeCentroid(surf.Vertices);
        HasSelectedSurface      = true;
        SelectedSurfaceName     = $"{surf.Name}  [{surf.Category}]";
        SelectedSurfaceCentroid = $"({c.X:F2}, {c.Y:F2}, {c.Z:F2})";
    }

    internal void RefreshSelectedSurfaces()
    {
        var ids = SelectedSurfaceIds.Where(id => _workingSurfaces.Any(s => s.Id == id)).Distinct().ToList();
        if (ids.Count == 0)
        {
            HasSelectedSurface      = HighlightedSurfaceId is not null;
            if (!HasSelectedSurface)
            {
                SelectedSurfaceName     = string.Empty;
                SelectedSurfaceCentroid = string.Empty;
            }
            return;
        }

        HasSelectedSurface = true;
        if (ids.Count == 1)
        {
            RefreshSelectedSurface(ids[0]);
            return;
        }

        SelectedSurfaceName = $"{ids.Count} yüzey seçili";
        SelectedSurfaceCentroid = "Çoklu seçim";
    }

    // ── Komutlar ─────────────────────────────────────────────────────────────

    public void PreviewRotation() => TransformSelection(rotate: true, preview: true);
    public void PreviewTranslation() => TransformSelection(rotate: false, preview: true);
    public void ApplyRotation() => TransformSelection(rotate: true, preview: false);
    public void ApplyTranslation() => TransformSelection(rotate: false, preview: false);

    private void TransformSelection(bool rotate, bool preview)
    {
        var targets = GetTransformTargets(includeMirrorPanels: true);
        if (targets.Count == 0) return;
        var config = preview ? ClonePanelConfiguration(PanelKonfigurasyon) : PanelKonfigurasyon;
        var surfaces = preview ? _workingSurfaces.ToList() : _workingSurfaces;
        var panels = config?.Paneller.ToDictionary(p => p.Id);
        var bounds = PanelYerlesimServisi.BoyutlariHesapla(GetPanelHostSurfaces(), config?.SahneOnuYuzeyId, _project.Unit);
        if (!preview) RememberGeometryChange();
        foreach (var target in targets)
        {
            var index = surfaces.FindIndex(s => s.Id == target.SurfaceId);
            if (index < 0) continue;
            var surface = surfaces[index];
            var panel = surface.GeneratedPanelId is { } id ? panels?.GetValueOrDefault(id) : null;
            if (rotate)
            {
                var angle = RotationAngleDeg ?? 0;
                if (panel is null)
                    surfaces[index] = SurfaceTransformService.RotateAroundCentroid(surface, (RotationAxis)RotationAxisIndex, angle);
                else
                    panel.AciDerece += panel.Tip == PanelTipi.DuvarSol ? -angle : angle;
            }
            else
            {
                var dx = TranslateDX ?? 0;
                var dy = TranslateDY ?? 0;
                var dz = TranslateDZ ?? 0;
                if (panel?.Tip == PanelTipi.DuvarSag) dx = -dx;
                if (panel is null) surfaces[index] = SurfaceTransformService.Translate(surface, dx, dy, dz);
                else panel.Vertices = panel.Vertices.Select(v => new Point3D(v.X+dx, v.Y+dy, v.Z+dz)).ToList();
            }
            if (panel is not null)
            {
                surfaces[index] = PanelYerlesimServisi.PanelleriYuzeyeAktar([panel], surface.Id, bounds)[0];
                if (!preview) PanelListesi.FirstOrDefault(r => r.Panel.Id == panel.Id)?.UpdateDisplay();
            }
        }
        if (preview) { ShowGeometryPreview(surfaces); return; }
        NotifySurfacesChanged();
        RefreshSelectedSurfaces();
        StatusMessage = rotate ? $"{targets.Count} yüzey döndürüldü." : $"{targets.Count} yüzey taşındı.";
    }

    public void UndoLastTransform()
    {
        if (_geometryUndo is not { } change) return;
        CancelGeometryPreview();
        _geometryUndo = null;
        CanUndo = false;
        _workingSurfaces = change.Surfaces.ToList();
        PanelKonfigurasyon = change.Panels;
        PanelListesi.Clear();
        if (PanelKonfigurasyon is { } config)
            foreach (var panel in config.Paneller) AddPanelRow(panel);
        CategoryMaterialRows.Clear();
        foreach (var row in change.Materials) CategoryMaterialRows.Add(row);
        _surfaceMaterialOverrides.Clear();
        foreach (var (key, value) in change.Overrides) _surfaceMaterialOverrides[key] = value;
        RebuildCategoryNodes();
        RebuildSurfaceMaterialRows();
        RefreshLightTracingOptions();
        SelectedSurfaceIds = change.Selection;
        HighlightedSurfaceId = change.Highlight;
        NotifySurfacesChanged();
        RefreshSelectedSurfaces();
        StatusMessage = "Son geometri işlemi geri alındı.";
    }

    public void ResetAllTransforms()
    {
        RememberGeometryChange();
        for (var i = 0; i < _workingSurfaces.Count; i++)
        {
            var orig = _originalSurfaces.FirstOrDefault(s => s.Id == _workingSurfaces[i].Id);
            if (orig is not null) _workingSurfaces[i] = orig;
        }

        if (PanelKonfigurasyon is not null)
        {
            foreach (var panel in PanelKonfigurasyon.Paneller)
            {
                panel.AciDerece = 0;
                if (_initialPanelVertices.TryGetValue(panel.Id, out var initial))
                {
                    panel.Vertices = initial.Vertices.ToList();
                    panel.SarkmaCikmaM = initial.DropMeters;
                }
                ApplyPanelSarkmaDelta(panel, PanelKonfigurasyon.SarkmaCikmaM - panel.SarkmaCikmaM);
                panel.SarkmaCikmaM = PanelKonfigurasyon.SarkmaCikmaM;
                PanelListesi.FirstOrDefault(r => r.Panel == panel)?.UpdateDisplay();
            }

            SelectedSurfaceIds = [];
            HighlightedSurfaceId = null;
            SenkronizeYuzeyler();
            StatusMessage = "Tüm dönüşümler sıfırlandı.";
            return;
        }

        NotifySurfacesChanged();
        RefreshSelectedSurface(HighlightedSurfaceId);
        StatusMessage = "Tüm dönüşümler sıfırlandı.";
    }

    public void DeleteSelectedSurfaces()
    {
        var ids = SelectedSurfaceIds.Count > 0
            ? SelectedSurfaceIds.Distinct().ToList()
            : HighlightedSurfaceId is { } id ? [id] : new List<int>();

        if (ids.Count == 0)
            return;

        RememberGeometryChange();
        var panelIdsToRemove = ids
            .Select(GetPanelForSurfaceId)
            .Where(p => p is not null)
            .Select(p => p!.Id)
            .Distinct()
            .ToHashSet();

        var removedPanelCount = 0;
        if (PanelKonfigurasyon is not null && panelIdsToRemove.Count > 0)
        {
            removedPanelCount = PanelKonfigurasyon.Paneller.RemoveAll(p => panelIdsToRemove.Contains(p.Id));

            foreach (var row in PanelListesi.Where(r => panelIdsToRemove.Contains(r.Panel.Id)).ToList())
                PanelListesi.Remove(row);
        }

        var nonPanelIds = ids
            .Where(id => _workingSurfaces.Any(s => s.Id == id && s.GeneratedPanelId is null))
            .ToHashSet();
        var removedSurfaceCount = nonPanelIds.Count > 0
            ? _workingSurfaces.RemoveAll(s => nonPanelIds.Contains(s.Id))
            : 0;

        SelectedSurfaceIds = [];
        HighlightedSurfaceId = null;


        if (removedPanelCount > 0)
            SenkronizeYuzeyler();
        else
        {
            RebuildCategoryNodes();
            RebuildSurfaceMaterialRows();
            RefreshLightTracingOptions();
            MarkDirty();
            NotifySurfacesChanged();
        }

        RefreshSelectedSurfaces();
        StatusMessage = $"{removedPanelCount + removedSurfaceCount} yüzey silindi.";
    }

    public void PreviewSelectedDeletion()
    {
        var ids = GetTransformTargets(includeMirrorPanels: false).Select(t => t.SurfaceId).ToHashSet();
        if (ids.Count > 0) ShowGeometryPreview(_workingSurfaces.Where(s => !ids.Contains(s.Id)).ToArray());
    }

    public void PreviewPanelClear() => ShowGeometryPreview(GetPanelHostSurfaces());

    private IReadOnlyList<TransformTarget> GetTransformTargets(bool includeMirrorPanels)
    {
        var selectedIds = SelectedSurfaceIds.Count > 0
            ? SelectedSurfaceIds.ToList()
            : HighlightedSurfaceId is { } id ? [id] : new List<int>();

        var targets = selectedIds
            .Distinct()
            .Select(id => new TransformTarget(id))
            .ToList();

        if (includeMirrorPanels)
        {
            foreach (var selectedId in selectedIds.ToArray())
            {
                var mirror = FindMirrorPanelSurfaceId(selectedId);
                if (mirror is { } mirrorId && targets.All(t => t.SurfaceId != mirrorId))
                    targets.Add(new TransformTarget(mirrorId));
            }
        }

        return targets;
    }

    private int? FindMirrorPanelSurfaceId(int surfaceId)
    {
        var panel = GetPanelForSurfaceId(surfaceId);
        if (panel is null || panel.Tip == PanelTipi.Tavan) return null;
        var otherSide = panel.Tip == PanelTipi.DuvarSol ? PanelTipi.DuvarSag : PanelTipi.DuvarSol;
        var peer = PanelKonfigurasyon?.Paneller.FirstOrDefault(p => p.Tip == otherSide && p.DilimNo == panel.DilimNo);
        return peer is null ? null : _workingSurfaces.FirstOrDefault(s => s.GeneratedPanelId == peer.Id)?.Id;
    }

    private AcousticPanel? GetPanelForSurfaceId(int surfaceId)
    {
        var id = _workingSurfaces.FirstOrDefault(s => s.Id == surfaceId)?.GeneratedPanelId;
        return id is null ? null : PanelKonfigurasyon?.Paneller.FirstOrDefault(p => p.Id == id);
    }

    private static bool IsGeneratedPanelSurface(ProjectSurface surface) => surface.GeneratedPanelId.HasValue;
}
