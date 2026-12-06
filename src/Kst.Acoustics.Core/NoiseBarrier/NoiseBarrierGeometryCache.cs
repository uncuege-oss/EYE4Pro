using System.Collections.Concurrent;
using Kst.Acoustics.Core.Geometry;

namespace Kst.Acoustics.Core.NoiseBarrier;

/// <summary>
/// Bir düzenleyicinin birbirini izleyen hesaplarında banttan bağımsız yolları yeniden kullanır.
/// Bir hesap önbelleğe bütünüyle sığdığında paylaşım etkindir.
/// Geometri değişince önceki hesaplar kendi planlarını güvenle tamamlayabilir.
/// </summary>
public sealed class NoiseBarrierGeometryCache
{
    public const int Capacity = 8_192;
    private readonly object _gate = new();
    private PathPlan? _current;
    private long _hits;

    public long Hits => Interlocked.Read(ref _hits);

    public int Count
    {
        get
        {
            lock (_gate)
                return _current?.Count ?? 0;
        }
    }

    internal PathPlan? ForGeometry(NoiseBarrierProject project, NoiseBarrierPropagation.PathSettings settings,
        NoiseBarrierPropagation.Screen[] screens, long pathCount)
    {
        int capacity = Capacity / Math.Max(1, (screens.Length + 1) / 2);
        if (screens.Length == 0 || pathCount <= 0 || pathCount > capacity || project.Sources.Count > Capacity)
            return null;
        var sources = project.Sources.Where(source => source.IsEnabled)
            .Select(source => new SourceGeometry(new Point3D(source.X, source.Y, source.Z),
                source.IsLineLike ? new Point3D(source.XEnd, source.YEnd, source.Z) : null)).ToArray();
        var receivers = project.Receivers.Where(receiver => receiver.IsEnabled)
            .Select(receiver => new Point3D(receiver.X, receiver.Y, receiver.Z)).ToArray();
        lock (_gate)
        {
            if (_current is { } current && current.Matches(settings, screens, sources, receivers))
                return current;
            return _current = new PathPlan(this, settings, screens, sources, receivers, capacity);
        }
    }

    internal readonly record struct SourceGeometry(Point3D Start, Point3D? End);

    internal sealed class PathPlan(NoiseBarrierGeometryCache owner, NoiseBarrierPropagation.PathSettings settings,
        NoiseBarrierPropagation.Screen[] screens, SourceGeometry[] sources, Point3D[] receivers, int capacity)
    {
        private readonly ConcurrentDictionary<(Point3D Source, Point3D Receiver), NoiseBarrierPropagation.PreparedPath> _paths = new();
        private int _reserved;

        internal int Count => _paths.Count;

        internal bool Matches(NoiseBarrierPropagation.PathSettings otherSettings, NoiseBarrierPropagation.Screen[] otherScreens,
            SourceGeometry[] otherSources, Point3D[] otherReceivers) =>
            settings == otherSettings && screens.AsSpan().SequenceEqual(otherScreens) &&
            sources.AsSpan().SequenceEqual(otherSources) && receivers.AsSpan().SequenceEqual(otherReceivers);

        internal bool TryReuse(Point3D source, Point3D receiver, out NoiseBarrierPropagation.PreparedPath path)
        {
            if (!_paths.TryGetValue((source, receiver), out path))
                return false;
            Interlocked.Increment(ref owner._hits);
            return true;
        }

        internal void Remember(Point3D source, Point3D receiver, in NoiseBarrierPropagation.PreparedPath path)
        {
            if (Volatile.Read(ref _reserved) >= capacity)
                return;
            if (Interlocked.Increment(ref _reserved) > capacity || !_paths.TryAdd((source, receiver), path))
                Interlocked.Decrement(ref _reserved);
        }
    }
}
