using System.Runtime.CompilerServices;
using Kst.Acoustics.Core.Geometry;

namespace Kst.Acoustics.Core.NoiseBarrier;

public static class NoiseBarrierGeometry
{
    public static double BarrierY(NoiseBarrierProject project, BarrierModel barrier) =>
        project.Building.CenterY - barrier.DistanceFromBuilding;

    public static IReadOnlyList<Point3D>? TraceDiffractionPath(
        NoiseBarrierProject project, Point3D source, ReceiverPoint receiver)
    {
        var propagation = new NoiseBarrierPropagation(project, []);
        var path = propagation.Prepare(source.X, source.Y, source.Z, receiver);
        return propagation.GetDiffractionPath(path);
    }
}

internal sealed class NoiseBarrierPropagation
{
    private const double GeometryTolerance = 1e-8;
    private static readonly double[] Frequencies = [63, 125, 250, 500, 1000, 2000, 4000, 8000];
    private readonly DiffractionMethod _method;
    private readonly PathSettings _settings;
    private readonly Screen[] _screens;
    private readonly ScreenAcoustics[] _acoustics;
    private readonly NoiseBarrierGeometryCache.PathPlan? _cachePlan;
    private readonly List<string> _warnings = [];
    private readonly double _groundZ;
    private readonly double _groundFactor;
    private readonly double _facadeCoefficient;
    private readonly double _barrierCoefficient;
    private readonly int _reflectionOrder;

    internal IReadOnlyList<string> Warnings => _warnings;
    internal bool HasScreens => _screens.Length != 0;

    internal NoiseBarrierPropagation(NoiseBarrierProject project, IReadOnlyList<NoiseBarrierMaterial> materials,
        NoiseBarrierGeometryCache? geometryCache = null, long pathCount = 0)
    {
        _method = project.Method;
        var building = project.Building;
        _groundZ = building.BaseZ;
        _groundFactor = UnitCoefficient(project.GroundAbsorption);
        _facadeCoefficient = project.EnableFacadeReflections ? UnitCoefficient(project.FacadeReflectionCoefficient) : 0;
        _barrierCoefficient = UnitCoefficient(project.BarrierReflectionCoefficient);
        _reflectionOrder = Math.Clamp(project.MaxReflectionOrder, 0, 6);
        _settings = new PathSettings(building.CenterX, building.CenterY, building.BaseZ, building.Width, building.Height,
            _groundFactor, _facadeCoefficient, _barrierCoefficient, _reflectionOrder);

        var lookup = new Dictionary<string, NoiseBarrierMaterial>(StringComparer.OrdinalIgnoreCase);
        foreach (var material in materials)
            if (material is not null && !string.IsNullOrWhiteSpace(material.Id))
                lookup.TryAdd(material.Id, material);

        var screens = new List<(Screen Shape, BarrierModel Barrier, ScreenAcoustics Acoustics)>();
        foreach (var barrier in project.Barriers)
        {
            if (barrier is not { IsEnabled: true })
                continue;
            double y = NoiseBarrierGeometry.BarrierY(project, barrier);
            double left = barrier.CenterX - barrier.Length / 2;
            double right = barrier.CenterX + barrier.Length / 2;
            double top = barrier.BaseZ + barrier.Height;
            if (!double.IsFinite(y) || !double.IsFinite(left) || !double.IsFinite(right) ||
                !double.IsFinite(top) || !(right > left) || !(top > barrier.BaseZ) ||
                !(barrier.DistanceFromBuilding > 0))
            {
                _warnings.Add($"'{barrier.Name}' geçersiz bariyer boyutları veya cephe mesafesi nedeniyle hesap dışında.");
                continue;
            }

            var shape = new Screen(0, y, left, right, top, barrier.BaseZ, barrier.BaseZ > _groundZ + GeometryTolerance);
            int absorptiveFaces = (barrier.HasAbsorptiveSourceSide ? 1 : 0) + (barrier.HasAbsorptiveReceiverSide ? 1 : 0);
            screens.Add((shape, barrier, new ScreenAcoustics(absorptiveFaces, ReadSurface(barrier, lookup))));
        }

        var ordered = screens.OrderBy(screen => screen.Shape.Y)
            .ThenBy(screen => screen.Shape.Left)
            .ThenBy(screen => screen.Shape.Right)
            .ThenBy(screen => screen.Shape.Top)
            .ThenBy(screen => screen.Shape.Bottom)
            .ThenBy(screen => screen.Barrier.MaterialId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(screen => screen.Barrier.HasAbsorptiveSourceSide)
            .ThenBy(screen => screen.Barrier.HasAbsorptiveReceiverSide)
            .ThenBy(screen => screen.Barrier.Name, StringComparer.Ordinal)
            .ToArray();
        _screens = ordered.Select((entry, index) => entry.Shape with { Index = index }).ToArray();
        _acoustics = ordered.Select(entry => entry.Acoustics).ToArray();
        _cachePlan = geometryCache?.ForGeometry(project, _settings, _screens, pathCount);

        if (_screens.Length > 1)
            _warnings.Add("Seri bariyerlerde üst yol çoklu kenarla çözülür. Yan ve alt kaçaklar etkili tek perdeyle temsil edilir.");
    }

    internal PreparedPath Prepare(double sx, double sy, double sz, ReceiverPoint receiver)
    {
        var source = new Point3D(sx, sy, sz);
        var target = new Point3D(receiver.X, receiver.Y, receiver.Z);
        if (_cachePlan is { } cachePlan && cachePlan.TryReuse(source, target, out var cached))
            return cached;
        double distance = Distance(source, target);
        double groundDistance = HorizontalDistance(source, target);
        double loss = GroundFromHeight(groundDistance, (source.Z + target.Z) / 2 - _groundZ);
        double facadeFactor = FacadeFactor(source, target, distance);
        ScreenRay? first = null;
        ScreenRay? second = null;
        List<ScreenRay>? remaining = null;
        ScreenRay? cavityScreen = null;
        double dy = target.Y - source.Y;
        if (Math.Abs(dy) > GeometryTolerance)
        {
            foreach (var screen in _screens)
            {
                double t = (screen.Y - source.Y) / dy;
                if (t <= 0 || t >= 1)
                    continue;
                var crossing = Interpolate(source, target, t);
                var ray = PrepareScreen(screen, crossing, source, target, distance, groundDistance, loss);
                if (first is null)
                    first = ray;
                else if (second is null)
                    second = ray;
                else
                    (remaining ??= []).Add(ray);

                if (ray.Blocks && (cavityScreen is null || screen.Y > cavityScreen.Value.Screen.Y))
                    cavityScreen = ray;
            }
        }

        var others = remaining?.ToArray();
        var series = PrepareSeries(first, second, others, source, target, distance, groundDistance, loss);
        var cavity = cavityScreen is { } near && _facadeCoefficient > 0 && _barrierCoefficient > 0 && _reflectionOrder > 0
            ? PrepareCavity(near, source, target)
            : null;
        var prepared = new PreparedPath(source, target, distance, loss, facadeFactor, first, second, others, series, cavity);
        _cachePlan?.Remember(source, target, prepared);
        return prepared;
    }

    internal double GroundAttenuation(in PreparedPath path) => path.Ground;

    internal (double Attenuation, double WithoutReflectionFactor, double WithReflectionFactor) Evaluate(
        in PreparedPath path, double frequency)
    {
        int band = Array.IndexOf(Frequencies, frequency);
        if (band < 0)
            return (0, path.FacadeFactor, path.FacadeFactor);
        return EvaluateBand(path, band);
    }

    internal (double Attenuation, double WithoutReflectionFactor, double WithReflectionFactor) EvaluateBand(
        in PreparedPath path, int band)
    {
        if (path.First is not { } first)
            return (0, path.FacadeFactor, path.FacadeFactor);

        ScreenRay governing = first;
        double directLength = path.DirectLength;
        double loss = ScreenLoss(first, band, directLength);
        if (path.Second is { } second)
            PreferScreen(second, band, directLength, ref loss, ref governing);
        if (path.Remaining is { } others)
        {
            foreach (var ray in others)
                PreferScreen(ray, band, directLength, ref loss, ref governing);
        }

        if (path.Series is { } series && path.Second is { } next && governing.Blocks)
        {
            double throughPower = BlockedTransmission(first, band) * BlockedTransmission(next, band);
            if (path.Remaining is { } remaining)
                foreach (var ray in remaining)
                    throughPower *= BlockedTransmission(ray, band);
            double seriesLoss = ScreenLoss(governing with { Top = series.Top }, band, directLength, throughPower);
            loss = Math.Max(loss, seriesLoss);
        }

        double withFactor = path.FacadeFactor;
        if (loss > 0 && path.Cavity is { } cavity)
            withFactor += CavityFactor(cavity, band) * (1 - ToPower(loss));
        return (loss, path.FacadeFactor, withFactor);
    }

    private void PreferScreen(in ScreenRay ray, int band, double directLength, ref double loss, ref ScreenRay governing)
    {
        double other = ScreenLoss(ray, band, directLength);
        if (other > loss)
        {
            loss = other;
            governing = ray;
        }
    }

    private double BlockedTransmission(in ScreenRay ray, int band) =>
        ray.Blocks ? _acoustics[ray.Screen.Index].Bands[band].TransmissionPower : 1;

    internal IReadOnlyList<Point3D>? GetDiffractionPath(in PreparedPath path)
    {
        if (path.First is not { } first)
            return null;

        ScreenRay? selected = first.Blocks ? first : null;
        if (path.Second is { Blocks: true } second)
            selected = PreferDiffractionPath(selected, second);
        if (path.Remaining is { } others)
        {
            foreach (var ray in others)
            {
                if (ray.Blocks)
                    selected = PreferDiffractionPath(selected, ray);
            }
        }

        if (selected is not { } blocker)
            return null;
        var edge = ShortestEdge(blocker);
        if (path.Series is { } series && edge.Point == blocker.Top.Point)
            return series.ExpandedPoints?.ToArray() ?? [path.Source, series.Top.Point, series.LastEdge, path.Receiver];
        return [path.Source, edge.Point, path.Receiver];
    }

    private static ScreenRay PreferDiffractionPath(ScreenRay? selected, in ScreenRay next) =>
        selected is null || ShortestEdge(next).Delta > ShortestEdge(selected.Value).Delta ? next : selected.Value;

    private BandSurface[] ReadSurface(BarrierModel barrier, Dictionary<string, NoiseBarrierMaterial> materials)
    {
        var bands = new BandSurface[Frequencies.Length];
        if (string.IsNullOrWhiteSpace(barrier.MaterialId))
        {
            _warnings.Add($"'{barrier.Name}' için malzeme seçili değil. Kırınım, geçirimsiz perde varsayımıyla hesaplanıyor.");
            return bands;
        }

        if (!materials.TryGetValue(barrier.MaterialId, out var material))
        {
            _warnings.Add($"'{barrier.Name}' için atanan malzeme bulunamadı. İletim kaybı 0 dB alındı.");
            Array.Fill(bands, new BandSurface(1, 0));
            return bands;
        }

        List<double> estimatedTl = [];
        List<double> invalidTl = [];
        List<double> invalidAlpha = [];
        bool fallbackTlValid = double.IsFinite(material.Rw) && material.Rw >= 0;
        bool fallbackAlphaValid = double.IsFinite(material.Nrc) && material.Nrc is >= 0 and <= 1;
        for (int i = 0; i < Frequencies.Length; i++)
        {
            double frequency = Frequencies[i];
            double tl = 0;
            bool hasTl = material.TransmissionLoss?.TryGetValue(frequency, out tl) == true;
            if (!hasTl || !double.IsFinite(tl) || tl < 0)
            {
                if (hasTl || !fallbackTlValid)
                    invalidTl.Add(frequency);
                else
                    estimatedTl.Add(frequency);
                tl = fallbackTlValid ? material.Rw : 0;
            }

            double alpha = 0;
            bool hasAlpha = material.AbsorptionCoefficients?.TryGetValue(frequency, out alpha) == true;
            if (!hasAlpha || !double.IsFinite(alpha) || alpha is < 0 or > 1)
            {
                if (hasAlpha || !fallbackAlphaValid)
                    invalidAlpha.Add(frequency);
                alpha = fallbackAlphaValid ? material.Nrc : 0;
            }
            bands[i] = new BandSurface(ToPower(tl), alpha);
        }

        string label = $"'{barrier.Name}' / {material.Name}";
        if (estimatedTl.Count > 0)
            _warnings.Add($"{label}: eksik TL bantlarında ({string.Join(", ", estimatedTl)} Hz) Rw yaklaşık bant değeri olarak kullanıldı.");
        if (invalidTl.Count > 0)
            _warnings.Add($"{label}: geçersiz TL bantlarında ({string.Join(", ", invalidTl)} Hz) " +
                (fallbackTlValid ? "sonlu Rw yedeği kullanıldı." : "iletim kaybı 0 dB alındı."));
        if (invalidAlpha.Count > 0)
            _warnings.Add($"{label}: geçersiz soğurma bantlarında ({string.Join(", ", invalidAlpha)} Hz) " +
                (fallbackAlphaValid ? "NRC yedeği kullanıldı." : "soğurma sıfır alındı."));
        return bands;
    }

    private ScreenRay PrepareScreen(Screen screen, Point3D cross, Point3D source, Point3D target,
        double distance, double groundDistance, double baselineGround)
    {
        var top = MakeEdge(HorizontalEdge(source, target, screen.Y, screen.Top, screen.Left, screen.Right),
            source, target, distance, groundDistance, baselineGround, verticalRoute: true);
        var left = MakeEdge(VerticalEdge(source, target, screen.Y, screen.Left, screen.Bottom, screen.Top),
            source, target, distance, groundDistance, baselineGround, verticalRoute: false);
        var right = MakeEdge(VerticalEdge(source, target, screen.Y, screen.Right, screen.Bottom, screen.Top),
            source, target, distance, groundDistance, baselineGround, verticalRoute: false);
        EdgePath? bottom = screen.OpenBelow
            ? MakeEdge(HorizontalEdge(source, target, screen.Y, screen.Bottom, screen.Left, screen.Right),
                source, target, distance, groundDistance, baselineGround, verticalRoute: true)
            : null;
        bool below = cross.Z < screen.Bottom;
        bool blocks = cross.X >= screen.Left && cross.X <= screen.Right && cross.Z <= screen.Top && !below;
        EdgePath? brightEdge = null;
        if (!blocks)
        {
            if (cross.Z > screen.Top) brightEdge = top;
            if (cross.X < screen.Left) brightEdge = Closer(brightEdge, left);
            if (cross.X > screen.Right) brightEdge = Closer(brightEdge, right);
            if (below && bottom is { } lower) brightEdge = Closer(brightEdge, lower);
        }
        return new ScreenRay(screen, cross, top, left, right, bottom, blocks, brightEdge);
    }

    private SeriesPath? PrepareSeries(ScreenRay? first, ScreenRay? second, ScreenRay[]? remaining,
        Point3D source, Point3D target, double distance, double groundDistance, double baselineGround)
    {
        if (first is not { } firstScreen || second is not { } secondScreen ||
            remaining is null && (!firstScreen.Blocks || !secondScreen.Blocks))
            return null;

        // Üst zarf, alçak ara perdeleri daha yüksek komşu kenarların oluşturduğu yolun altında bırakır.
        int capacity = 4 + (remaining?.Length ?? 0);
        Span<Point3D> chain = capacity <= 64 ? stackalloc Point3D[capacity] : new Point3D[capacity];
        chain[0] = source;
        int count = 1;
        bool positiveY = target.Y > source.Y;
        if (positiveY)
        {
            AddScreenHullPoint(chain, ref count, firstScreen, true);
            AddScreenHullPoint(chain, ref count, secondScreen, true);
            if (remaining is not null)
                foreach (var ray in remaining)
                    AddScreenHullPoint(chain, ref count, ray, true);
        }
        else
        {
            if (remaining is not null)
                for (int i = remaining.Length - 1; i >= 0; i--)
                    AddScreenHullPoint(chain, ref count, remaining[i], false);
            AddScreenHullPoint(chain, ref count, secondScreen, false);
            AddScreenHullPoint(chain, ref count, firstScreen, false);
        }
        AddHullPoint(chain, ref count, target, positiveY);
        if (count < 4)
            return null;

        chain = chain[..count];
        double firstLeg = Distance(chain[0], chain[1]);
        double lastLeg = Distance(chain[^2], chain[^1]);
        double total = firstLeg + lastLeg;
        double weightedHeight = firstLeg * (chain[0].Z + chain[1].Z) / 2
            + lastLeg * (chain[^2].Z + chain[^1].Z) / 2;
        double between = 0;
        for (int i = 1; i + 1 < count - 1; i++)
        {
            double leg = Distance(chain[i], chain[i + 1]);
            between += leg;
            weightedHeight += leg * (chain[i].Z + chain[i + 1].Z) / 2;
        }
        total += between;
        double alternateGround = GroundFromHeight(groundDistance, weightedHeight / total - _groundZ);
        var top = new EdgePath(chain[1], Math.Max(0, total - distance), firstLeg, lastLeg, between,
            baselineGround - alternateGround, true);
        return new SeriesPath(top, chain[^2], count > 4 ? chain.ToArray() : null);
    }

    private static void AddScreenHullPoint(Span<Point3D> chain, ref int count, in ScreenRay ray, bool positiveY)
    {
        if (!ray.Blocks)
            return;
        var edge = new Point3D(ray.Crossing.X, ray.Crossing.Y, ray.Screen.Top);
        if (count > 1 && Math.Abs(edge.Y - chain[count - 1].Y) < GeometryTolerance)
        {
            if (edge.Z <= chain[count - 1].Z)
                return;
            count--;
        }
        AddHullPoint(chain, ref count, edge, positiveY);
    }

    private static void AddHullPoint(Span<Point3D> chain, ref int count, Point3D next, bool positiveY)
    {
        while (count >= 2)
        {
            var a = chain[count - 2];
            var b = chain[count - 1];
            double cross = (b.Y - a.Y) * (next.Z - a.Z) - (b.Z - a.Z) * (next.Y - a.Y);
            if (positiveY ? cross < 0 : cross > 0)
                break;
            count--;
        }
        chain[count++] = next;
    }

    private CavityPath? PrepareCavity(ScreenRay ray, Point3D source, Point3D receiver)
    {
        double facadeY = _settings.Y;
        double gap = facadeY - ray.Screen.Y;
        if (gap <= GeometryTolerance || receiver.Y <= ray.Screen.Y || receiver.Y > facadeY ||
            source.Y >= ray.Screen.Y)
            return null;

        var edge = ShortestEdge(ray).Point;
        double directPathLength = Distance(source, edge) + Distance(edge, receiver);
        double baseY = receiver.Y - ray.Screen.Y;
        CavityWeights weights = default;
        for (int order = 1; order <= _reflectionOrder; order++)
        {
            double unfolded = baseY + 2 * gap * order;
            bool valid = true;
            for (int bounce = 0; bounce < order; bounce++)
            {
                double facadeT = (2 * bounce + 1) * gap / unfolded;
                double screenT = (2 * bounce + 2) * gap / unfolded;
                var face = Interpolate(edge, receiver, facadeT);
                var barrier = Interpolate(edge, receiver, screenT);
                if (!OnFacade(face) || barrier.X < ray.Screen.Left || barrier.X > ray.Screen.Right ||
                    barrier.Z < ray.Screen.Bottom || barrier.Z > ray.Screen.Top + GeometryTolerance)
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
                continue;

            var image = new Point3D(receiver.X, ray.Screen.Y + unfolded, receiver.Z);
            double reflectedPathLength = Distance(source, edge) + Distance(edge, image);
            double ratio = directPathLength / reflectedPathLength;
            weights[order - 1] = ratio * ratio;
        }
        return new CavityPath(ray.Screen, weights);
    }

    private double CavityFactor(in CavityPath cavity, int band)
    {
        var screen = _acoustics[cavity.Screen.Index];
        double alpha = screen.Bands[band].Absorption;
        double selectedFaces = screen.AbsorptiveFaces;
        double pair = Math.Min(0.95, _facadeCoefficient * _barrierCoefficient * (1 - 0.4 * selectedFaces * alpha));
        double power = pair;
        double result = 0;
        var weights = cavity.Weights;
        for (int i = 0; i < _reflectionOrder; i++)
        {
            result += power * weights[i];
            power *= pair;
        }
        return result;
    }

    private double FacadeFactor(Point3D source, Point3D target, double distance)
    {
        if (_facadeCoefficient == 0)
            return 1;
        double facadeY = _settings.Y;
        if (source.Y >= facadeY || target.Y > facadeY)
            return 1;
        var image = new Point3D(target.X, 2 * facadeY - target.Y, target.Z);
        double denominator = image.Y - source.Y;
        if (!(denominator > GeometryTolerance))
            return 1;
        var hit = Interpolate(source, image, (facadeY - source.Y) / denominator);
        if (!OnFacade(hit))
            return 1;
        double reflected = Distance(source, image);
        double ratio = reflected > GeometryTolerance ? Math.Clamp(distance / reflected, 0, 1) : 0;
        return 1 + _facadeCoefficient * ratio * ratio;
    }

    private bool OnFacade(Point3D point)
    {
        double half = _settings.Width / 2;
        return Math.Abs(point.X - _settings.X) <= half + GeometryTolerance &&
            point.Z >= _settings.Z - GeometryTolerance &&
            point.Z <= _settings.Z + _settings.Height + GeometryTolerance;
    }

    private double ScreenLoss(in ScreenRay ray, int band, double distance, double? seriesThroughPower = null)
    {
        if (!ray.Blocks && ray.BrightEdge is not { })
            return 0;

        double frequency = Frequencies[band];
        double edgePower;
        if (ray.Blocks)
        {
            edgePower = ToPower(EdgeLoss(ray.Top, frequency, distance, illuminated: false)) +
                ToPower(EdgeLoss(ray.Left, frequency, distance, illuminated: false)) +
                ToPower(EdgeLoss(ray.Right, frequency, distance, illuminated: false));
            if (ray.Bottom is { } bottom)
                edgePower += ToPower(EdgeLoss(bottom, frequency, distance, illuminated: false));
        }
        else
        {
            var edge = ray.BrightEdge!.Value;
            double brightLoss = EdgeLoss(edge, frequency, distance, illuminated: true);
            if (brightLoss <= 0)
                return 0;
            double brightPower = ToPower(brightLoss);
            // Teğetin iki yanında diğer sonlu kenarların güç katkısı aynı kalır.
            edgePower = PowerNearBrightEdge(ray.Top, edge, frequency, distance, brightPower) +
                PowerNearBrightEdge(ray.Left, edge, frequency, distance, brightPower) +
                PowerNearBrightEdge(ray.Right, edge, frequency, distance, brightPower);
            if (ray.Bottom is { } bottom)
                edgePower += PowerNearBrightEdge(bottom, edge, frequency, distance, brightPower);
        }

        double combined = -10 * Math.Log10(Math.Clamp(edgePower, 1e-12, 1));
        var acoustics = _acoustics[ray.Screen.Index];
        var surface = acoustics.Bands[band];
        double bonus = Math.Min(3, 2 * acoustics.AbsorptiveFaces * surface.Absorption);
        combined += bonus * Math.Clamp(combined / 5, 0, 1);
        double cap = _method == DiffractionMethod.Iso9613_2 && ray.Top.BetweenEdges <= GeometryTolerance ? 20 : 25;
        combined = Math.Min(cap, combined);

        // Kırınımdan kalan güç, doğrudan perde yüzeyine ulaşan iletim yolunu sınırlar.
        double tauEdge = ToPower(combined);
        double tauThrough = seriesThroughPower ?? surface.TransmissionPower;
        return -10 * Math.Log10(Math.Clamp(tauEdge + (1 - tauEdge) * tauThrough, 1e-12, 1));
    }

    private double PowerNearBrightEdge(in EdgePath candidate, in EdgePath bright,
        double frequency, double distance, double brightPower) =>
        candidate == bright ? brightPower : ToPower(EdgeLoss(candidate, frequency, distance, candidate.Point == bright.Point));

    private double EdgeLoss(in EdgePath edge, double frequency, double distance, bool illuminated)
    {
        double delta = illuminated ? -edge.Delta : edge.Delta;
        double loss = NoiseBarrierDiffraction.CalculateScreenEdge(_method, delta, frequency,
            distance, edge.FirstLeg, edge.LastLeg, edge.BetweenEdges, edge.VerticalRoute);
        return Math.Max(0, loss - edge.GroundRecovery * Math.Clamp(loss / 5, 0, 1));
    }

    private EdgePath MakeEdge(Point3D point, Point3D source, Point3D target, double distance,
        double groundDistance, double baselineGround, bool verticalRoute)
    {
        double one = Distance(source, point);
        double two = Distance(point, target);
        double meanHeight = (one * (source.Z + point.Z) + two * (point.Z + target.Z)) / (2 * (one + two));
        double alternateGround = GroundFromHeight(groundDistance, meanHeight - _groundZ);
        return new EdgePath(point, Math.Max(0, one + two - distance), one, two, 0,
            baselineGround - alternateGround, verticalRoute);
    }

    private double GroundFromHeight(double projectedDistance, double averageHeight) =>
        3 * _groundFactor * Math.Clamp(projectedDistance / 100, 0, 1) *
        (1 - Math.Clamp(averageHeight / 4, 0, 1));

    private static Point3D HorizontalEdge(Point3D source, Point3D target, double y, double z, double left, double right)
    {
        double sourceOffset = double.Hypot(source.Y - y, source.Z - z);
        double targetOffset = double.Hypot(target.Y - y, target.Z - z);
        double x = (source.X * targetOffset + target.X * sourceOffset) / (sourceOffset + targetOffset);
        return new Point3D(Math.Clamp(x, left, right), y, z);
    }

    private static Point3D VerticalEdge(Point3D source, Point3D target, double y, double x, double bottom, double top)
    {
        double sourceOffset = double.Hypot(source.Y - y, source.X - x);
        double targetOffset = double.Hypot(target.Y - y, target.X - x);
        double z = (source.Z * targetOffset + target.Z * sourceOffset) / (sourceOffset + targetOffset);
        return new Point3D(x, y, Math.Clamp(z, bottom, top));
    }

    private static EdgePath ShortestEdge(in ScreenRay ray)
    {
        var edge = Closer(ray.Top, ray.Left);
        edge = Closer(edge, ray.Right);
        return ray.Bottom is { } bottom ? Closer(edge, bottom) : edge;
    }

    private static EdgePath Closer(EdgePath? first, EdgePath next) => first is { } present && present.Delta <= next.Delta
        ? present : next;

    private static Point3D Interpolate(Point3D a, Point3D b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    private static double HorizontalDistance(Point3D a, Point3D b) => double.Hypot(a.X - b.X, a.Y - b.Y);
    private static double Distance(Point3D a, Point3D b) => double.Hypot(HorizontalDistance(a, b), a.Z - b.Z);
    private static double ToPower(double attenuation) => Math.Pow(10, -attenuation / 10);
    private static double UnitCoefficient(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
    internal readonly record struct PreparedPath(Point3D Source, Point3D Receiver, double DirectLength,
        double Ground, double FacadeFactor, ScreenRay? First, ScreenRay? Second, ScreenRay[]? Remaining,
        SeriesPath? Series, CavityPath? Cavity);
    internal readonly record struct ScreenRay(Screen Screen, Point3D Crossing, EdgePath Top, EdgePath Left, EdgePath Right,
        EdgePath? Bottom, bool Blocks, EdgePath? BrightEdge);
    internal readonly record struct EdgePath(Point3D Point, double Delta, double FirstLeg, double LastLeg, double BetweenEdges,
        double GroundRecovery, bool VerticalRoute);
    internal readonly record struct BandSurface(double TransmissionPower, double Absorption);
    private readonly record struct ScreenAcoustics(int AbsorptiveFaces, BandSurface[] Bands);
    internal readonly record struct Screen(int Index, double Y, double Left, double Right, double Top, double Bottom, bool OpenBelow);
    internal readonly record struct PathSettings(double X, double Y, double Z, double Width, double Height,
        double GroundCoefficient, double FacadeCoefficient, double BarrierCoefficient, int ReflectionOrder);
    internal readonly record struct SeriesPath(EdgePath Top, Point3D LastEdge, Point3D[]? ExpandedPoints);
    internal readonly record struct CavityPath(Screen Screen, CavityWeights Weights);

    [InlineArray(6)]
    internal struct CavityWeights
    {
        private double _first;
    }
}
