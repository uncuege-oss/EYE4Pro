using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.NoiseBarrier;
using Xunit;

namespace Kst.Acoustics.Tests;

public sealed class M04PropagationTests
{
    [Fact]
    public void ObliqueTopPathUsesTheShortestPointOnTheFiniteEdge()
    {
        var source = new Point3D(-20, -21, 1);
        var receiver = Receiver(70, -0.05, 1);
        var project = Project(source, receiver, Barrier(20, 8, 300));
        var path = NoiseBarrierGeometry.TraceDiffractionPath(project, source, receiver);

        Assert.NotNull(path);
        Assert.Equal(3, path.Count);
        Assert.Equal(2.556438, path[1].X, 5);
        Assert.Equal(8, path[1].Z);
        Assert.InRange(Loss(Run(project), 63), 11.61, 11.63);
    }

    [Fact]
    public void ObliqueSidePathUsesTheShortestPointOnTheFiniteEdge()
    {
        var source = new Point3D(-15, -26, 1);
        var receiver = Receiver(-15, -0.05, 40);
        var barrier = Barrier(25, 60, 150);
        barrier.CenterX = 54;
        var project = Project(source, receiver, barrier);
        var path = NoiseBarrierGeometry.TraceDiffractionPath(project, source, receiver);

        Assert.NotNull(path);
        Assert.Equal(-21, path[1].X);
        Assert.Equal(8.473136, path[1].Z, 5);
        Assert.InRange(Loss(Run(project), 63), 13.66, 13.69);
    }

    [Fact]
    public void UnderBarrierOpeningAddsALowerDiffractionPath()
    {
        var source = new Point3D(0, -20, 1);
        var receiver = Receiver(0, 0, 1);
        var closed = Project(source, receiver, Barrier(10, 5, 150));
        double closedLoss = Loss(Run(closed), 1000);
        var raised = Project(source, receiver, Barrier(10, 4.01, 150, .99));
        var path = NoiseBarrierGeometry.TraceDiffractionPath(raised, source, receiver);

        Assert.NotNull(path);
        Assert.Equal(.99, path[1].Z, 6);
        Assert.InRange(Loss(Run(raised), 1000), 4.90, 4.95);
        Assert.InRange(closedLoss, 22.40, 22.43);
    }

    [Fact]
    public void MissingTransmissionBandsUseTheReportedRwFallback()
    {
        var panel = Barrier(10, 5, 150);
        panel.MaterialId = "test";
        var material = new NoiseBarrierMaterial { Id = "test", Rw = 10 };
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), panel);
        var missing = Loss(Run(project, material), 1000);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("Rw", StringComparison.Ordinal));

        material.TransmissionLoss[1000] = 10;
        var explicitBand = Loss(Run(project, material), 1000);
        Assert.Equal(explicitBand, missing, 9);
        Assert.InRange(missing, 9.7, 10);
    }

    [Fact]
    public void SingleThinIsoScreenCannotExceedTwentyDecibels()
    {
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), Barrier(10, 7, 240));
        project.Method = DiffractionMethod.Iso9613_2;
        Assert.InRange(Loss(Run(project), 8000), 19.9, 20);
    }

    [Fact]
    public void ChangingTheListOrderDoesNotChangeReflectionsOrInsertionLoss()
    {
        var near = Barrier(10, 10, 160);
        near.HasAbsorptiveSourceSide = true;
        var far = Barrier(20, 10, 160);
        far.HasAbsorptiveSourceSide = false;
        far.HasAbsorptiveReceiverSide = true;
        near.MaterialId = far.MaterialId = "test";
        var material = new NoiseBarrierMaterial { Id = "test", Rw = 70, Nrc = 1 };
        var project = Project(new Point3D(0, -30, 1), Receiver(0, 0, 1), near, far);
        project.EnableFacadeReflections = true;
        project.BarrierReflectionCoefficient = 1;
        project.FacadeReflectionCoefficient = 1;
        var initial = Loss(Run(project, material), 1000);
        project.Barriers.Reverse();

        Assert.Equal(initial, Loss(Run(project, material), 1000), 9);
    }

    [Fact]
    public void FacadeAndBarriersUseTheSameWorldYOrigin()
    {
        var barrier = Barrier(5, 6, 80);
        var project = Project(new Point3D(0, -30, 1), Receiver(0, 0, 1), barrier);
        project.Building.CenterY = -12;
        project.Building.FacadeGridColumns = 1;
        project.Building.FacadeGridRows = 1;
        new NoiseBarrierEngine(project, []).GenerateReceivers();
        Assert.Equal(-12.05, Assert.Single(project.Receivers).Y, 8);
        Assert.Equal(-17, NoiseBarrierGeometry.BarrierY(project, barrier), 8);
    }

    [Fact]
    public void FiniteFacadeRejectsAnImagePathOutsideItsWall()
    {
        var receiver = Receiver(10, -.05, 1.5);
        var project = Project(new Point3D(200, -10, 1.5), receiver);
        var off = Run(project).LevelNoBarrier[1000];
        project.EnableFacadeReflections = true;
        project.FacadeReflectionCoefficient = 1;
        Assert.Equal(off, Run(project).LevelNoBarrier[1000], 9);

        project.Sources[0].X = 0;
        var insideOn = Run(project).LevelNoBarrier[1000];
        project.EnableFacadeReflections = false;
        var insideOff = Run(project).LevelNoBarrier[1000];
        Assert.InRange(insideOn - insideOff, 2.9, 3.02);
    }

    [Fact]
    public void RaisedDiffractedPathRetainsLessGroundAttenuation()
    {
        var project = Project(new Point3D(0, -100, 1), Receiver(0, 0, 1), Barrier(10, 4, 100));
        var hard = Loss(Run(project), 1000);
        project.GroundAbsorption = 1;
        var soft = Loss(Run(project), 1000);
        Assert.True(hard - soft > 0.5);
    }

    [Theory]
    [InlineData(DiffractionMethod.Maekawa)]
    [InlineData(DiffractionMethod.KurzeAnderson)]
    [InlineData(DiffractionMethod.Iso9613_2)]
    public void TransitionAroundGrazingIncidenceIsContinuous(DiffractionMethod method)
    {
        var barrier = Barrier(10, .999, 240);
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), barrier);
        project.Method = method;
        var justBelow = Loss(Run(project), 1000);
        barrier.Height = 1;
        var tangent = Loss(Run(project), 1000);
        barrier.Height = 1.001;
        var justAbove = Loss(Run(project), 1000);

        Assert.InRange(tangent, 4, 5.1);
        Assert.InRange(Math.Abs(justBelow - tangent), 0, .05);
        Assert.InRange(Math.Abs(justAbove - tangent), 0, .05);
    }

    [Fact]
    public void SerialTopEdgesFollowTheUpperEnvelopeAndIncreaseScreening()
    {
        var source = new Point3D(0, -30, 1);
        var receiver = Receiver(0, 0, 1);
        var near = Barrier(10, 3, 150);
        var far = Barrier(20, 3, 150);
        var project = Project(source, receiver, near);
        var single = Loss(Run(project), 125);
        project.Barriers.Add(far);

        var series = Loss(Run(project), 125);
        Assert.InRange(series - single, .65, .80);
        var path = NoiseBarrierGeometry.TraceDiffractionPath(project, source, receiver);
        Assert.NotNull(path);
        Assert.Equal(new[] { -30d, -20, -10, 0 }, path.Select(point => point.Y));
    }

    [Fact]
    public void FlippingAnAbsorptiveFacePreservesTheSymmetricDiffractionCase()
    {
        var barrier = Barrier(10, 4, 100);
        barrier.MaterialId = "test";
        barrier.HasAbsorptiveSourceSide = true;
        var material = new NoiseBarrierMaterial { Id = "test", Rw = 70, Nrc = 1 };
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), barrier);
        var sourceSide = Loss(Run(project, material), 500);
        barrier.HasAbsorptiveSourceSide = false;
        barrier.HasAbsorptiveReceiverSide = true;

        Assert.Equal(sourceSide, Loss(Run(project, material), 500), 9);
    }

    [Fact]
    public void InvalidTlOrAbsorptionBandUsesAValidatedFallbackAndWarns()
    {
        var panel = Barrier(10, 5, 150);
        panel.HasAbsorptiveSourceSide = false;
        panel.MaterialId = "test";
        var material = new NoiseBarrierMaterial { Id = "test", Rw = 50, Nrc = 0 };
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), panel);
        material.TransmissionLoss[1000] = 50;
        material.AbsorptionCoefficients[1000] = 0;
        var initial = Loss(Run(project, material), 1000);
        material.TransmissionLoss[1000] = double.NaN;
        material.AbsorptionCoefficients[1000] = double.NaN;

        Assert.Equal(initial, Loss(Run(project, material), 1000), 9);
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("geçersiz TL", StringComparison.Ordinal));
        Assert.Contains(project.ValidationWarnings, warning => warning.Contains("geçersiz soğurma", StringComparison.Ordinal));
    }

    [Fact]
    public void MaterialIdMatchesRegardlessOfCase()
    {
        var barrier = Barrier(10, 5, 150);
        barrier.MaterialId = "Panel-A";
        var material = new NoiseBarrierMaterial { Id = "Panel-A", Rw = 35 };
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), barrier);
        double original = Loss(Run(project, material), 1000);
        barrier.MaterialId = "pAnEl-a";

        Assert.True(original > 0);
        Assert.Equal(original, Loss(Run(project, material), 1000));
        Assert.DoesNotContain(project.ValidationWarnings, warning => warning.Contains("malzeme bulunamadı", StringComparison.Ordinal));
    }

    [Fact]
    public void GeometryCacheReusesPathsWhileReadingCurrentSourceAndMaterialData()
    {
        var barrier = Barrier(10, 5, 150);
        barrier.MaterialId = "test";
        var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), barrier);
        var material = new NoiseBarrierMaterial { Id = "test", Rw = 50 };
        var cache = new NoiseBarrierGeometryCache();
        new NoiseBarrierEngine(project, [material], cache).RunSimulation();
        var receiver = Assert.Single(project.Receivers);
        double original = receiver.LevelWithBarrier[1000];
        Assert.Equal(1, cache.Count);
        Assert.Equal(0, cache.Hits);

        material.Rw = 8;
        project.Sources[0].OverallLw += 6;
        new NoiseBarrierEngine(project, [material], cache).RunSimulation();
        Assert.Equal(1, cache.Hits);
        double afterMaterialAndSourceEdit = receiver.LevelWithBarrier[1000];
        Assert.True(afterMaterialAndSourceEdit > original + 6);
        Assert.Equal(afterMaterialAndSourceEdit, Run(project, material).LevelWithBarrier[1000], 9);

        barrier.Height = 2;
        new NoiseBarrierEngine(project, [material], cache).RunSimulation();
        Assert.Equal(1, cache.Hits);
        Assert.Equal(1, cache.Count);
        double afterHeightEdit = receiver.LevelWithBarrier[1000];
        Assert.NotEqual(afterMaterialAndSourceEdit, afterHeightEdit);
        Assert.Equal(afterHeightEdit, Run(project, material).LevelWithBarrier[1000], 9);

        project.Sources[0].X += 5;
        receiver.Z += 1;
        new NoiseBarrierEngine(project, [material], cache).RunSimulation();
        Assert.Equal(1, cache.Hits);
        Assert.Equal(1, cache.Count);
        double afterPositionEdit = receiver.LevelWithBarrier[1000];
        Assert.NotEqual(afterHeightEdit, afterPositionEdit);
        Assert.Equal(afterPositionEdit, Run(project, material).LevelWithBarrier[1000], 9);
        new NoiseBarrierEngine(project, [material], cache).RunSimulation();
        Assert.Equal(2, cache.Hits);
    }

    [Fact]
    public async Task GeometryCacheKeepsOverlappingSceneSnapshotsSeparate()
    {
        var cache = new NoiseBarrierGeometryCache();

        static NoiseBarrierProject Scene(double height)
        {
            var project = Project(new Point3D(0, -20, 1), Receiver(0, 0, 1), Barrier(10, height, 150));
            project.Building.FacadeGridRows = 16;
            project.Building.FacadeGridColumns = 16;
            return project;
        }

        static double[] Calculate(double height, NoiseBarrierGeometryCache? cache = null)
        {
            var project = Scene(height);
            var engine = new NoiseBarrierEngine(project, [], cache);
            engine.GenerateReceivers();
            engine.RunSimulation();
            return project.Receivers.Select(r => r.TotalDbAWithBarrier).ToArray();
        }

        var results = await Task.WhenAll(Task.Run(() => Calculate(3, cache)), Task.Run(() => Calculate(7, cache)));
        Assert.Equal(Calculate(3), results[0]);
        Assert.Equal(Calculate(7), results[1]);
        Assert.False(results[0].SequenceEqual(results[1]));
    }

    [Fact]
    public void GeometryCacheSkipsScenesOverItsBound()
    {
        var project = Project(new Point3D(-100, -20, 1), Receiver(0, 0, 1), Barrier(10, 4, 150));
        project.Sources[0].Type = SourceType.Traffic;
        project.Sources[0].XEnd = 100;
        project.Sources[0].YEnd = -20;
        project.Building.FacadeGridRows = 10;
        project.Building.FacadeGridColumns = 10;

        var cache = new NoiseBarrierGeometryCache();
        var engine = new NoiseBarrierEngine(project, [], cache);
        engine.GenerateReceivers();
        engine.RunSimulation();

        Assert.Equal(0, cache.Count);
        Assert.Contains(project.Receivers, receiver => receiver.LevelWithBarrier.Count > 0);
    }

    [Fact]
    public void ThreeSerialEdgesRemainOnTheSolvedUpperEnvelope()
    {
        var project = Project(new Point3D(0, -40, 1), Receiver(0, 0, 1),
            Barrier(30, 3, 150), Barrier(20, 3.8, 150), Barrier(10, 3, 150));
        var receiver = Run(project);
        Assert.NotNull(receiver.DiffractionPath);
        Assert.Equal(new[] { -40d, -30, -20, -10, 0 }, receiver.DiffractionPath.Select(point => point.Y));
    }

    private static BarrierModel Barrier(double distance, double height, double length, double lower = 0) =>
        new() { DistanceFromBuilding = distance, Height = height, Length = length, BaseZ = lower };

    private static ReceiverPoint Receiver(double x, double y, double z) => new() { X = x, Y = y, Z = z };

    private static NoiseBarrierProject Project(Point3D source, ReceiverPoint receiver, params BarrierModel[] barriers) =>
        new()
        {
            GroundAbsorption = 0,
            EnableFacadeReflections = false,
            Barriers = [.. barriers],
            Receivers = [receiver],
            Sources = [new NoiseSource { X = source.X, Y = source.Y, Z = source.Z }]
        };

    private static ReceiverPoint Run(NoiseBarrierProject project, params NoiseBarrierMaterial[] materials)
    {
        new NoiseBarrierEngine(project, [.. materials]).RunSimulation();
        return Assert.Single(project.Receivers);
    }

    private static double Loss(ReceiverPoint receiver, double frequency) =>
        receiver.LevelNoBarrier[frequency] - receiver.LevelWithBarrier[frequency];
}
