using System.Reflection;
using System.Text;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Importing;
using Kst.Acoustics.Core.Projects;
using Kst.Acoustics.Core.Simulation;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M01TransportRegressionTests
{
    private static ProjectSurface Wall(int id, double x) =>
        new(id, "Duvar", "W", [new(x,-30,-30), new(x,30,-30), new(x,30,30), new(x,-30,30)]);

    private static AcousticsProject Scene(IReadOnlyList<ProjectSurface> faces, Point3D source, Point3D receiver) =>
        ProjectFactory.CreateEmpty("Denetim") with { Unit = SurfaceImportUnit.Meters,
            Surfaces = faces, Sources = [new(1,"S",AcousticPointType.Source,source)],
            Receivers = [new(2,"R",AcousticPointType.Receiver,receiver)], RoomVolume = 1000 };

    private static readonly SimulationParameters DirectOnly = new(RayCount: 5000, MaxOrder: 0,
        ReceiverRadius: 0.2, IsmOrder: 1, Seed: 123);

    [Fact]
    public void OpenSegmentAndReflectionDoNotDependOnWallsBehindTheirEndpoints()
    {
        var initial = Scene([Wall(1, 0)], new(1,0,0), new(2,0,0));
        var engine = new RayTracingService();
        var directCounts = new List<int>();
        var collinear = Wall(1, 0) with { Vertices = [new(0,-30,-30), new(0,0,-30),
            new(0,30,-30), new(0,30,30), new(0,-30,30)] };
        foreach (var faces in new ProjectSurface[][] {
            [Wall(1,0)], [Wall(1,0),Wall(2,10)], [Wall(1,0),Wall(2,-0.5)], [collinear] })
        {
            var result = engine.Run(initial with {Surfaces = faces}, initial.CategoryMaterials, DirectOnly);
            var arrivals = result.Echograms.Single().Arrivals;
            directCounts.Add(arrivals.Count(a => a.TimeSeconds < 0.004));
            var reflection = Assert.Single(arrivals.Where(a => Math.Abs(a.TimeSeconds - 3.0 / 343) < 1e-9));
            var material = MaterialLibrary.Default;
            var reflectedShare = (1 - material.Alpha[7]) * (1 - material.Scattering[7]);
            var incident = DirectOnly.RayCount * Math.Pow(DirectOnly.ReceiverRadius, 2) / 36;
            // 20 °C / 50 % RH at 8 kHz, ISO 9613-1.
            Assert.Equal(incident * reflectedShare * Math.Pow(10, -0.105290925723607 * 3 / 10), reflection.E8k, 8);
        }
        Assert.True(directCounts[0] > 0);
        Assert.All(directCounts, count => Assert.Equal(directCounts[0], count));
    }

    private static ProjectSurface[] Box(double size)
    {
        Point3D P(int x, int y, int z) => new(x * size, y * size, z * size);
        ProjectSurface F(int id, params Point3D[] points) => new(id, "Yüzey", "W", points);
        return [
            F(1,P(0,0,0),P(1,0,0),P(1,1,0),P(0,1,0)), F(2,P(0,0,1),P(1,0,1),P(1,1,1),P(0,1,1)),
            F(3,P(0,0,0),P(1,0,0),P(1,0,1),P(0,0,1)), F(4,P(0,1,0),P(1,1,0),P(1,1,1),P(0,1,1)),
            F(5,P(0,0,0),P(0,1,0),P(0,1,1),P(0,0,1)), F(6,P(1,0,0),P(1,1,0),P(1,1,1),P(1,0,1))];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void GridCellsAndCoincidentReceiversShareTheCompleteSolution(int order)
    {
        var scene = Scene(Box(6), new(1,1,1), new(2,2,1));
        var coordinates = new[] { (2,2), (4,4), (2,4), (4,2) };
        scene = scene with { Receivers = coordinates.Select((p, i) =>
            new AcousticPoint(2+i,"R"+i,AcousticPointType.Receiver,new(p.Item1,p.Item2,1))).ToArray() };
        var par = new SimulationParameters(RayCount: 900, MaxOrder: 24, ReceiverRadius: 0.6, IsmOrder: order,
            Seed: 123, TransitionOrder: 10, ReceiverGrid: new(1,-2,6,-2,6,2));
        var result = new RayTracingService().Run(scene, scene.CategoryMaterials, par);
        for (var i = 0; i < coordinates.Length; i++)
        {
            var (x, y) = coordinates[i];
            var point = result.ComputedParameters![i].Bands.Single(b => b.FrequencyHz == 1000);
            Assert.True(double.IsFinite(point.C80));
            Assert.Equal(point.C80, result.GridMap!.C80[(y+2)/2][(x+2)/2], 8);
            Assert.Equal(point.C50, result.GridMap.C50[(y+2)/2][(x+2)/2], 8);
        }
        Assert.True(double.IsNaN(result.GridMap!.C80[0][0]));
    }

    [Fact]
    public void GeometryCacheHonorsMaterialEditsAndInPlaceVertexChanges()
    {
        var face = Wall(1,0) with { Vertices = Wall(1,0).Vertices.ToArray() };
        var scene = Scene([face], new(1,0,0), new(2,0,0));
        var engine = new RayTracingService();
        EchogramArrival Reflection(string material, double path) =>
            Assert.Single(engine.Run(scene,new Dictionary<string,string> {["W"] = material},DirectOnly)
                .Echograms[0].Arrivals.Where(a => Math.Abs(a.TimeSeconds-path/343) < 1e-9));
        var initial = Reflection("glass",3);
        Assert.NotEqual(initial.E1k, Reflection("brick",3).E1k);
        var vertices = (Point3D[])face.Vertices;
        for (var i = 0; i < vertices.Length; i++) vertices[i] = vertices[i] with { X = -2 };
        Assert.True(Reflection("glass",7).E1k < initial.E1k);
    }

    [Fact]
    public void TailIncludesTravelBeforeAndAfterItsHandoff()
    {
        var scene = Scene(Box(100), new(50,50,50), new(50,50,50)) with { RoomVolume = 1_000_000 };
        var engine = new RayTracingService();
        EchogramArrival[] Tail(double humidity) => engine.Run(scene,scene.CategoryMaterials,
            new SimulationParameters(RayCount: 1, MaxOrder: 0, IsmOrder: 0, TransitionOrder: 0, Seed: 123,
                RelativeHumidity: humidity)).Echograms.Single().Arrivals.Where(a => a.TimeSeconds > 0.1).ToArray();
        var dry = Tail(10);
        var humid = Tail(90);
        Assert.True(dry.Length > 3 && humid.Length > 3);
        // Independent ISO coefficients (dB/m, 20 °C at 8 kHz). Wall decay cancels in the ratio.
        const double excessLoss = 0.175835209854869 - 0.063438719294227;
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(dry[i].TimeSeconds,humid[i].TimeSeconds);
            var observedLoss = -10 * Math.Log10(dry[i].E8k / humid[i].E8k);
            // Each histogram center can differ from the underlying arrival by 1.25 ms.
            Assert.InRange(Math.Abs(observedLoss - 343 * dry[i].TimeSeconds * excessLoss),0,0.052);
        }
    }

    [Fact]
    public void LoudspeakerRollBasisIsContinuousAcrossElevationAndAtVertical()
    {
        var angles = typeof(RayTracingService).GetMethod("LocalAngles", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var elevation in new[] { 71.80,71.81,90 })
        {
            var a = elevation * Math.PI / 180;
            var (theta, phi) = ((double,double))angles.Invoke(null,
                [new Vector3D(0,1,0),new Vector3D(Math.Cos(a),0,Math.Sin(a)),0.0,0.0])!;
            Assert.Equal(90,theta,9);
            Assert.Equal(0,phi,9);
        }
    }

    [Fact]
    public void ConcaveDomainWithHoleConservesAreaAndLeavesHoleEmpty()
    {
        Point3D[] points = [new(0,0,0),new(10,0,0),new(10,10,0),new(0,10,0),
            new(double.NaN,double.NaN,double.NaN),new(3,3,0),new(3,7,0),new(7,7,0),new(7,3,0)];
        var mesh = RayTracingService.TriangulatePolygon(points).ToArray();
        static double Cross(Point3D a, Point3D b, Point3D p) => (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        Assert.Equal(84, mesh.Sum(t => Math.Abs(Cross(t.Item1,t.Item2,t.Item3)) / 2), 10);
        Assert.DoesNotContain(mesh, t => Cross(t.Item1,t.Item2,new(5,5,0)) >= 0 &&
            Cross(t.Item2,t.Item3,new(5,5,0)) >= 0 && Cross(t.Item3,t.Item1,new(5,5,0)) >= 0);
    }

    [Fact]
    public void MirrorDoesNotSteerRaysToAnImpossibleReceiver()
    {
        var mirror = Wall(1,0) with { Vertices = [new(0,-.05,-.05),new(0,.05,-.05),new(0,.05,.05),new(0,-.05,.05)] };
        var target = Wall(2,1) with { Vertices = [new(1,9.9,-.1),new(1,10.1,-.1),new(1,10.1,.1),new(1,9.9,.1)] };
        var result = LightTracingService.Run(new(1,0,0),new HashSet<int>{1},new HashSet<int>{2},
            [mirror,target], rayCount: 200, maxBounces: 1);
        Assert.Equal(0,result.TotalHits);
        Assert.Throws<OperationCanceledException>(() => LightTracingService.Run(new(1,0,0),
            new HashSet<int>{1},new HashSet<int>{2},[mirror,target],cancellationToken: new(true)));
    }

    [Fact]
    public async Task CancellingMirrorAnalysisReturnsTheScreenToReadyState()
    {
        var scene = Scene(Box(6),new(1,1,1),new(2,2,1));
        using var vm = new ProjectWindowViewModel(scene);
        vm.SelectedLightSource = scene.Sources.Single();
        vm.LightRayCount = 100_000;
        var running = vm.RunLightTracing();
        vm.CancelLightTracing();
        await running;
        Assert.False(vm.IsLightRunning);
        Assert.True(vm.CanRunLight);
        Assert.Null(vm.LightHitMap);
        Assert.Contains("iptal",vm.LightStatusText);
    }

    [Fact]
    public void UnsupportedOctaveHasZeroEnergyAndPcm32KeepsItsSignAndAmplitude()
    {
        float[] impulse = [0,0,1,0];
        new OctaveBandFilter(8000,8000).ProcessZeroPhaseInPlace(impulse);
        Assert.All(impulse,s => Assert.Equal(0f,s));
        var path = Path.GetTempFileName();
        try
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                void Tag(string name) => writer.Write(Encoding.ASCII.GetBytes(name));
                Tag("RIFF"); writer.Write(44); Tag("WAVE"); Tag("fmt "); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(44100); writer.Write(176400);
                writer.Write((short)4); writer.Write((short)32); Tag("data"); writer.Write(8);
                writer.Write(1 << 30); writer.Write(-(1 << 30));
            }
            var reader = typeof(AuralizationService).GetMethod("ReadWavFile", BindingFlags.NonPublic | BindingFlags.Static)!;
            var (samples, sampleRate) = ((float[],int))reader.Invoke(null,[path])!;
            Assert.Equal(44100,sampleRate);
            Assert.Equal(new[] {0.5f,-0.5f},samples);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SpeakerDataMustContainCompleteFiniteBands()
    {
        Assert.Throws<InvalidDataException>(() => ClfParser.ParseCf1Lines(["not a speaker file"], "test"));
        var text = new List<string> { "[General]", "Resolution=180", "Model=Test" };
        for (var i = 1; i <= 8; i++) text.AddRange(["[Band " + i + "]","0 -3 -6 -9"]);
        Assert.Equal(8,ClfParser.ParseCf1Lines(text.ToArray(),"test").Balloons.Length);
        text[^1] = "0 -3 -6";
        Assert.Throws<InvalidDataException>(() => ClfParser.ParseCf1Lines(text.ToArray(),"test"));
    }
}
