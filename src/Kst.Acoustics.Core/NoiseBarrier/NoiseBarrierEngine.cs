namespace Kst.Acoustics.Core.NoiseBarrier;

public partial class NoiseBarrierEngine
{
    public static IReadOnlyList<double> OctaveBands { get; } = Array.AsReadOnly<double>([63, 125, 250, 500, 1000, 2000, 4000, 8000]);
    private static readonly double[] AWeighting = [-26.2, -16.1, -8.6, -3.2, 0, 1.2, 1, -1.1];
    private const double MinimumDistance = 0.1;
    private const int MaximumReceivers = 20_000;
    private readonly NoiseBarrierProject _project;
    private readonly IReadOnlyList<NoiseBarrierMaterial> _materials;

    private readonly NoiseBarrierGeometryCache? _geometryCache;

    public NoiseBarrierEngine(NoiseBarrierProject project, List<NoiseBarrierMaterial> materials)
        : this(project, materials, null) { }

    public NoiseBarrierEngine(NoiseBarrierProject project, IReadOnlyList<NoiseBarrierMaterial> materials,
        NoiseBarrierGeometryCache? geometryCache = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(materials);
        _project = project;
        _materials = materials;
        _geometryCache = geometryCache;
    }

    public void GenerateReceivers()
    {
        var building = _project.Building;
        if (!ValidBuilding(building))
        {
            _project.Receivers.Clear();
            return;
        }

        var existing = _project.Receivers.GroupBy(receiver => ReceiverPosition(receiver.X, receiver.Y, receiver.Z))
            .ToDictionary(group => group.Key, group => group.First());
        int nextId = 1;
        var usedIds = _project.Receivers.Select(receiver => receiver.Id).ToHashSet();
        if (usedIds.Count > 0 && usedIds.Max() < int.MaxValue - MaximumReceivers)
            nextId = Math.Max(1, usedIds.Max() + 1);
        var grid = new List<ReceiverPoint>(building.FacadeGridRows * building.FacadeGridColumns);
        double y = building.CenterY - building.FacadeReceiverOffset;
        for (int row = 0; row < building.FacadeGridRows; row++)
        {
            double height = building.Height * (row + 1) / (building.FacadeGridRows + 1);
            double z = building.BaseZ + height;
            int floor = (int)Math.Clamp(Math.Floor(height / building.FloorHeight), 0, 999);
            for (int column = 0; column < building.FacadeGridColumns; column++)
            {
                double x = building.FacadeGridColumns == 1 ? building.CenterX :
                    building.CenterX - building.Width / 2 + building.Width * column / (building.FacadeGridColumns - 1);
                if (existing.Remove(ReceiverPosition(x, y, z), out var receiver))
                {
                    grid.Add(new ReceiverPoint { Id = receiver.Id, X = x, Y = y, Z = z, FloorIndex = floor, IsEnabled = receiver.IsEnabled });
                    continue;
                }
                while (!usedIds.Add(nextId)) nextId++;
                grid.Add(new ReceiverPoint { Id = nextId++, X = x, Y = y, Z = z, FloorIndex = floor });
            }
        }
        _project.Receivers.Clear();
        _project.Receivers.AddRange(grid);
    }

    private static (double X, double Y, double Z) ReceiverPosition(double x, double y, double z) =>
        (Math.Round(x, 7), Math.Round(y, 7), Math.Round(z, 7));

    public void RunSimulation() => RunSimulation(CancellationToken.None);

    public void RunSimulation(CancellationToken cancellationToken) =>
        RunSimulation(DefaultSegmentLength, cancellationToken);

    private PreparedEmissions? RunSimulation(double maximumSegmentLength, CancellationToken cancellationToken,
        PreparedEmissions? emissions = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var warnings = _project.ValidationWarnings;
        warnings.Clear();
        foreach (var r in _project.Receivers)
        {
            r.LevelNoBarrier.Clear();
            r.LevelWithBarrier.Clear();
            r.TotalDbANoBarrier = r.TotalDbAWithBarrier = r.InsertionLoss = 0;
            r.DiffractionPath = null;
        }

        if (!_project.Sources.Any(source => source.IsEnabled))
        {
            warnings.Add("Etkin kaynak bulunmuyor.");
            return null;
        }
        if (!ValidBuilding(_project.Building) || !ValidSettings(_project))
        {
            warnings.Add("Bina, alıcı ızgarası veya çevre ayarları geçersiz. Hesap durduruldu.");
            return null;
        }
        if (!_project.Barriers.Any(barrier => barrier.IsEnabled))
            warnings.Add("Etkin bariyer bulunmuyor; hesap bariyersizle özdeş olacaktır.");

        emissions ??= PrepareSourceEmissions(cancellationToken);
        warnings.AddRange(emissions.Warnings);
        if (emissions.Sources.Count == 0)
        {
            warnings.Add("Hesaplanabilir kaynak katkısı bulunmuyor.");
            return null;
        }
        var sources = SegmentSources(emissions.Sources, maximumSegmentLength, cancellationToken);
        var atmosphere = OctaveBands.Select(f => AtmosphericAbsorption(f, _project.AirTemperature, _project.RelativeHumidity)).ToArray();
        long pathCount = _geometryCache is null ? 0 : (long)_project.Receivers.Count(r => r.IsEnabled) * sources.Sum(s => (long)s.Segments.Length);
        var propagation = new NoiseBarrierPropagation(_project, _materials, _geometryCache, pathCount);
        warnings.AddRange(propagation.Warnings);
        var no = new DecibelSum[OctaveBands.Count];
        var with = new DecibelSum[OctaveBands.Count];
        bool reportedNearField = false;
        foreach (var receiver in _project.Receivers.Where(r => r.IsEnabled))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Finite(receiver.X, receiver.Y, receiver.Z))
            {
                warnings.Add($"R{receiver.Id} alıcısının koordinatları geçersiz.");
                continue;
            }
            Array.Clear(no);
            Array.Clear(with);
            double bestPathLevel = double.NegativeInfinity;
            int workCount = 0;
            foreach (var source in sources)
                foreach (var segment in source.Segments)
                {
                    if ((++workCount & 127) == 0) cancellationToken.ThrowIfCancellationRequested();
                    var distance = IntegrateDistance(segment, receiver, out var spreading);
                    if (distance < MinimumDistance)
                    {
                        if (!reportedNearField)
                        {
                            warnings.Add("Kaynak ile alıcı 0,1 m yakın alan sınırının altında. İlgili kaynak katkısı dışarıda bırakıldı.");
                            reportedNearField = true;
                        }
                        continue;
                    }

                    var path = propagation.Prepare(segment.X, segment.Y, segment.Z, receiver);
                    var commonLoss = spreading + 11 + propagation.GroundAttenuation(path);
                    double facadeGain = 10 * Math.Log10(path.FacadeFactor);
                    double candidate = double.NegativeInfinity;
                    for (int i = 0; i < OctaveBands.Count; i++)
                    {
                        if (!double.IsFinite(source.OctavePower[i])) continue;
                        double level = source.OctavePower[i] + segment.PowerOffset - commonLoss - atmosphere[i] * distance;
                        var effect = propagation.EvaluateBand(path, i);
                        double without = level + facadeGain;
                        double screened = level - effect.Attenuation + (effect.WithReflectionFactor == path.FacadeFactor ? facadeGain : 10 * Math.Log10(effect.WithReflectionFactor));
                        no[i].Add(without);
                        with[i].Add(screened);
                        if (double.IsFinite(screened)) candidate = Math.Max(candidate, screened + AWeighting[i]);
                    }
                    if (candidate > bestPathLevel && propagation.GetDiffractionPath(path) is { Count: > 1 } route)
                    {
                        receiver.DiffractionPath = route;
                        bestPathLevel = candidate;
                    }
                }

            var totalNo = new DecibelSum();
            var totalWith = new DecibelSum();
            for (int i = 0; i < OctaveBands.Count; i++)
            {
                if (!no[i].HasValue || !with[i].HasValue) continue;
                receiver.LevelNoBarrier.Add(OctaveBands[i], no[i].Value);
                receiver.LevelWithBarrier.Add(OctaveBands[i], with[i].Value);
                totalNo.Add(no[i].Value + AWeighting[i]);
                totalWith.Add(with[i].Value + AWeighting[i]);
            }
            if (!totalNo.HasValue || !totalWith.HasValue) continue;
            receiver.TotalDbANoBarrier = totalNo.Value;
            receiver.TotalDbAWithBarrier = totalWith.Value;
            receiver.InsertionLoss = totalNo.Value - totalWith.Value;
        }
        return emissions;
    }

    internal static bool ValidBuilding(BuildingModel? b) =>
        b is not null && Finite(b.Width, b.Depth, b.Height, b.CenterX, b.CenterY, b.BaseZ, b.FloorHeight, b.FacadeReceiverOffset) &&
        b.Width > 0 && b.Height > 0 && b.Depth > 0 && b.FloorHeight > 0 && b.FacadeReceiverOffset >= 0 &&
        b.FacadeGridRows > 0 && b.FacadeGridColumns > 0 && (long)b.FacadeGridRows * b.FacadeGridColumns <= MaximumReceivers;

    internal static bool ValidSettings(NoiseBarrierProject project) =>
        Enum.IsDefined(project.Method) && project.AirTemperature is >= -20 and <= 50 &&
        project.RelativeHumidity is >= 0 and <= 100 && project.GroundAbsorption is >= 0 and <= 1 &&
        project.FacadeReflectionCoefficient is >= 0 and <= 1 && project.BarrierReflectionCoefficient is >= 0 and <= 1 &&
        project.MaxReflectionOrder is >= 0 and <= 6;

    private static bool Finite(params double[] values) => values.All(double.IsFinite);

    private struct DecibelSum
    {
        private double _max;
        private double _scaled;
        public readonly bool HasValue => _scaled > 0;
        public readonly double Value => _max + 10 * Math.Log10(_scaled);
        public void Add(double level)
        {
            if (!double.IsFinite(level)) return;
            if (_scaled == 0)
            {
                _max = level;
                _scaled = 1;
            }
            else if (level > _max)
            {
                _scaled = 1 + _scaled * Math.Pow(10, (_max - level) / 10);
                _max = level;
            }
            else
                _scaled += Math.Pow(10, (level - _max) / 10);
        }
    }
}
