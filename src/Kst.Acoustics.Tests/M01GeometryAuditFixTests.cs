using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.Exporting;
using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Importing;
using Kst.Acoustics.Core.Projects;
using Kst.Acoustics.Core.Salon.Models;
using Kst.Acoustics.Core.Salon.Services;
using Kst.Acoustics.Core.Validation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M01GeometryAuditFixTests
{
    [Fact]
    public void NetAirVolumeDistinguishesNestedAndSeparateShells()
    {
        var outer = Prism([(0,0), (10,0), (10,10), (0,10)], 0, 10);
        var inner = Prism([(3,3), (5,3), (5,5), (3,5)], 3, 5, 20);
        Assert.Equal(992, RoomVolumeCalculator.Estimate([..outer, ..inner], SurfaceImportUnit.Meters).VolumeM3, 8);
        var separate = inner.Select(s => SurfaceTransformService.Translate(s, 20, 0, 0));
        Assert.Equal(1008, RoomVolumeCalculator.Estimate([..outer, ..separate], SurfaceImportUnit.Meters).VolumeM3, 8);
        var translated = outer.Select(s => SurfaceTransformService.Translate(s, 4e6, 4e6, 4e6)).ToArray();
        Assert.Equal(1000, RoomVolumeCalculator.Estimate(translated, SurfaceImportUnit.Meters).VolumeM3, 8);
        var square = Prism([(0,0), (.1,0), (.1,.1), (0,.1)], 0, 1)[0];
        Assert.Equal(.01, SurfaceTransformService.ComputeArea(SurfaceTransformService.Translate(square, 4e6, 4e6, 0).Vertices), 9);
    }

    [Fact]
    public async Task ConcaveRoomLeakAndBothSnapToolsStartInside()
    {
        var room = LRoom();
        var project = ProjectFactory.CreateEmpty("L") with { Surfaces = room, Unit = SurfaceImportUnit.Meters };
        var result = await new LeakTestService().RunAsync(project, maxBounces: 50);
        Assert.True(result.Passed, result.Message);
        Assert.True(RoomPointLocator.IsInside(result.StartPoint, room));
        var editor = new MainWindowViewModel();
        editor.UpdateProject(project);
        editor.SelectedSurface = editor.SurfacePreviews[0];
        editor.SnapSourceToSurface();
        Assert.True(RoomPointLocator.IsInside(editor.SourcePoints.Single().Position, room));
        using var vm = new ProjectWindowViewModel(project);
        vm.HighlightedSurfaceId = room[0].Id;
        vm.SnapReceiverToSelectedSurface();
        Assert.True(RoomPointLocator.IsInside(vm.ReceiverPoints.Single().Position, room));
    }

    [Fact]
    public void PanelClipsToTriangularCeilingRegardlessOfWinding()
    {
        var room = Prism([(0,0), (4,0), (0,4)], 0, 10);
        var config = new AcousticPanelKonfigurasyon { AktifTipler = [PanelTipi.Tavan], PanelEniM = 2, SarkmaCikmaM = .5 };
        var panels = PanelYerlesimServisi.PanelleriUret(config, room, PanelYerlesimServisi.BoyutlariHesapla(room,null));
        Assert.Equal(2, panels.Count);
        Assert.InRange(panels.Sum(p => SurfaceTransformService.ComputeArea(p.Vertices)), 7, 8);
        Assert.All(panels.SelectMany(p => p.Vertices), p =>
        {
            Assert.Equal(9.5, p.Z, 8);
            Assert.True(p.X >= 0 && p.Y >= 0 && p.X+p.Y <= 4.00001);
        });
    }

    [Fact]
    public void LegacyRecognitionRequiresMatchingGeometryAndConfiguredPanel()
    {
        var room = LRoom();
        var bounds = PanelYerlesimServisi.BoyutlariHesapla(room,null);
        var config = new AcousticPanelKonfigurasyon { AktifTipler = [PanelTipi.Tavan], PanelEniM = 2, SarkmaCikmaM = .5 };
        config.Paneller = PanelYerlesimServisi.PanelleriUret(config, room, bounds);
        var old = PanelYerlesimServisi.PanelleriYuzeyeAktar(config.Paneller, 100, bounds)
            .Select(s => s with { GeneratedPanelId = null }).ToArray();
        var original = room[0] with { Category = old[0].Category, Name = old[0].Name };
        var project = ProjectFactory.CreateEmpty("Önceki sürüm") with
            { Unit = SurfaceImportUnit.Meters, PanelKonfigurasyon = config, Surfaces = [original, ..room.Skip(1), ..old] };
        using var vm = new ProjectWindowViewModel(project);
        Assert.Equal(old.Length, vm.ProjectSurfaces.Count(s => s.GeneratedPanelId.HasValue));
        vm.PanelleriTemizle();
        Assert.Equal(original, vm.ProjectSurfaces.Single(s => s.Id == original.Id));
        Assert.Equal(room.Count, vm.ProjectSurfaces.Count);
        vm.UndoLastTransform();
        Assert.Equal(old.Length, vm.PanelListesi.Count);
        Assert.Equal(room.Count + old.Length, vm.SurfaceMaterialRows.Count);
    }

    [Fact]
    public async Task PanelEditPreviewUndoAndReopenRetainIdentityAndPlacement()
    {
        var room = LRoom();
        var pr = ProjectFactory.CreateEmpty("Paneller") with { Surfaces = room, Unit = SurfaceImportUnit.Meters,
            Sources = [new(1,"Dış nokta", AcousticPointType.Source, new(5,5,1))],
            Receivers = [new(2,"İç nokta", AcousticPointType.Receiver, new(.5,.5,1))] };
        using var vm = new ProjectWindowViewModel(pr);
        vm.SolDuvarPanelAktif = vm.SagDuvarPanelAktif = false;
        vm.PanelEniM = 1;
        vm.PanelOlustur();
        var original = vm.ProjectSurfaces.First(s => s.GeneratedPanelId.HasValue);
        Assert.Equal(33, vm.RoomVolume, 6);
        Assert.False(vm.CanRunSimulation);
        var category = vm.CategoryMaterialRows.Single(r => r.Category == original.Category);
        category.SelectedMaterial = MaterialLibrary.FindById("glass")!;
        Assert.All(vm.SurfaceMaterialRows.Where(r => r.Category == original.Category),
            row => Assert.Equal("glass", row.AssignedMaterial.Id));

        vm.HighlightedSurfaceId = original.Id;
        vm.TranslateDX = .3;
        vm.PreviewTranslation();
        double X(ProjectSurface s) => s.Vertices.Average(p => p.X);
        Assert.Equal(X(original) + .3, X(vm.VisibleSurfaces.Single(s => s.Id == original.Id)), 8);
        Assert.Equal(original, vm.ProjectSurfaces.Single(s => s.Id == original.Id));
        vm.ApplyTranslation();
        vm.PanelListesi.First(r => r.Panel.Id == original.GeneratedPanelId).IsSelected = true;
        vm.SeciliPanellerAciDegeri = 5;
        vm.SeciliPanelleriGuncelle();
        Assert.Equal(X(original) + .3, X(vm.ProjectSurfaces.Single(s => s.Id == original.Id)), 8);
        var path = Path.Combine(Path.GetTempPath(), $"m01-audit-{Guid.NewGuid():N}.e4p01");
        try
        {
            var io = new ProjectFileService();
            await io.SaveAsync(path, vm.BuildCurrentProject());
            using var reopened = new ProjectWindowViewModel(await io.LoadAsync(path));
            var samePanel = reopened.ProjectSurfaces.Single(s => s.GeneratedPanelId == original.GeneratedPanelId);
            Assert.Equal(original.Id, samePanel.Id);
            Assert.Equal(X(original)+.3, X(samePanel), 8);
            Assert.All(reopened.ProjectSurfaces, s => Assert.Contains(reopened.SurfaceMaterialRows, r => r.Id == s.Id));
        }
        finally { File.Delete(path); }
        vm.PanelleriTemizle();
        Assert.DoesNotContain(vm.SurfaceMaterialRows, s => s.Id == original.Id);
        vm.UndoLastTransform();
        Assert.Contains(vm.ProjectSurfaces, s => s.Id == original.Id && s.GeneratedPanelId == original.GeneratedPanelId);
    }

    [Fact]
    public void DxfVerticalOcsAndUnitsRoundTrip()
    {
        const string text = "0|SECTION|2|ENTITIES|0|LWPOLYLINE|8|Wall|90|4|70|1|10|0|20|0|10|4|20|0|10|4|20|3|10|0|20|3|38|2|210|0|220|1|230|0|0|ENDSEC|0|EOF";
        var parser = new DxfSurfaceParser();
        Assert.True(parser.TryParse(text.Replace('|','\n'), out var doc));
        var wall = Assert.Single(doc!.Surfaces);
        Assert.Equal(3, wall.Vertices.Max(p => p.Z) - wall.Vertices.Min(p => p.Z), 8);
        Assert.All(wall.Vertices, p => Assert.Equal(2, p.Y, 8));
        var path = Path.Combine(Path.GetTempPath(), $"m01-audit-{Guid.NewGuid():N}.dxf");
        try
        {
            foreach (var unit in new[] { SurfaceImportUnit.Meters, SurfaceImportUnit.Centimeters, SurfaceImportUnit.Millimeters,
                SurfaceImportUnit.Inches, SurfaceImportUnit.Feet })
            {
                new DxfExportService().Export(path, [new(1,"wall","wall",wall.Vertices)], unit);
                Assert.True(parser.TryParse(File.ReadAllText(path), out var reopened));
                Assert.True(reopened!.UnitDetected);
                Assert.Equal(unit, reopened.Unit);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CompleteSolidFillPreventsSalonImport()
    {
        var hall = new SalonGeometri { SalonYuksekligiM = 3, Sahne = new() { Konum = SahneKonum.SalonIci,
            GenislikM = 10, DerinlikM = 10, MerkezX = 5, MerkezY = 5, YukseklikM = 3 } };
        hall.CizimOgeleri.Add(new() { Tip = SalonCizimTipi.Dikdortgen, Noktalar = [new(0,0),new(10,0),new(10,10),new(0,10)] });
        Assert.Throws<InvalidDataException>(() => SalonImporter.Cevir(hall,null));
    }

    [Fact]
    public async Task ChangingProjectDuringLeakTestDoesNotPublishPreviousGeometry()
    {
        var a = ProjectFactory.CreateEmpty("A") with { Unit = SurfaceImportUnit.Meters,
            Surfaces = Prism([(0,0),(10,0),(10,10),(0,10)], 0, 10) };
        var b = a with { Name = "B", Surfaces = LRoom() };
        var editor = new MainWindowViewModel();
        editor.UpdateProject(a);
        var pending = editor.RunLeakTestAsync();
        editor.UpdateProject(b);
        var expectedSummary = editor.LeakTestSummary;
        await pending;
        Assert.Equal("B", Assert.IsType<AcousticsProject>(editor.BuildCurrentProject()).Name);
        Assert.Equal(expectedSummary, editor.LeakTestSummary);
        Assert.Empty(editor.LeakTestPath);
    }

    [Theory]
    [InlineData("1,5", 9.0)]
    [InlineData("1.5", 9.0)]
    [InlineData("1.000,5", 6.0)]
    public void TurkishScaleInputHandlesBothDecimalSeparatorsAndRejectsGrouping(string input, double expectedWidth)
    {
        var oldCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            var editor = new MainWindowViewModel();
            editor.UpdateProject(ProjectFactory.CreateEmpty("Ölçek") with
                { Unit = SurfaceImportUnit.Meters, Surfaces = LRoom() });
            editor.CustomScaleFactor = input;
            editor.ApplyCustomScale();
            var points = editor.ProjectSurfaces.SelectMany(s => s.Vertices).ToArray();
            Assert.Equal(expectedWidth, points.Max(v => v.X) - points.Min(v => v.X), 8);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = oldCulture; }
    }

    private static List<ProjectSurface> LRoom() => Prism([(0,0),(6,0),(6,1),(1,1),(1,6),(0,6)],0,3);

    private static List<ProjectSurface> Prism((double X,double Y)[] ring, double bottom, double top, int startId=1)
    {
        var floor = ring.Select(p => new Point3D(p.X,p.Y,bottom)).ToArray();
        var ceiling = ring.Select(p => new Point3D(p.X,p.Y,top)).ToArray();
        var faces = new List<ProjectSurface> { new(startId++,"floor","floor",floor), new(startId++,"ceiling","ceiling",ceiling.Reverse().ToArray()) };
        for (int i=0; i<ring.Length; i++)
        {
            var j = (i+1)%ring.Length;
            faces.Add(new(startId++, $"wall{i}", "wall", [floor[i],floor[j],ceiling[j],ceiling[i]]));
        }
        return faces;
    }
}
