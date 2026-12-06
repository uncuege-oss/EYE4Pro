using Kst.Acoustics.Core.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.Core.Simulation;

public sealed partial class RayTracingService
{
    // Grid and point receivers listen to the same rays, reflections and diffuse tail.
    // The flat-to-active map keeps exterior cells out of the ray-segment hot path.
    private sealed class GridCapture(ReceiverGrid grid, int[] activeIndex,
        AcousticPoint[] receivers, EchogramData[] echograms)
    {
        public int Cols { get; } = grid.Cols;
        private readonly int _rows = grid.Rows;
        public int[] ActiveIndex { get; } = activeIndex;
        public AcousticPoint[] Receivers { get; } = receivers;
        public EchogramData[] Echograms { get; } = echograms;

        public static GridCapture? Create(ReceiverGrid grid, PreparedGeometry geometry, bool mask, CancellationToken ct)
        {
            var cols = grid.Cols;
            var rows = grid.Rows;
            if (cols <= 0 || rows <= 0 || (long)cols * rows > 10_000) return null;
            var active = new int[cols * rows];
            Array.Fill(active, -1);
            var receivers = new List<AcousticPoint>();
            var echograms = new List<EchogramData>();
            var closed = mask && geometry.IsClosed.Value;
            for (var row = 0; row < rows; row++)
                for (var col = 0; col < cols; col++)
                {
                    ct.ThrowIfCancellationRequested();
                    var point = new Point3D(grid.XMin + col * grid.CellSize, grid.YMin + row * grid.CellSize, grid.PlaneZ);
                    if (closed && !InsideShell(point, geometry)) continue;
                    var flat = row * cols + col;
                    var id = 1_000_000 + flat;
                    var label = $"G{row}_{col}";
                    active[flat] = receivers.Count;
                    receivers.Add(new AcousticPoint(id, label, AcousticPointType.Receiver, point));
                    echograms.Add(new EchogramData(0, id, "Tüm Kaynaklar", label));
                }
            return new GridCapture(grid, active, receivers.ToArray(), echograms.ToArray());
        }

        public bool RowsForRay(Point3D origin, Vector3D d, double length, double radius,
            out int first, out int last, out double enter, out double exit)
        {
            first = 0; last = -1; enter = 0; exit = length;
            if (Receivers.Length == 0 ||
                !Clip(origin.Z, d.Z, grid.PlaneZ - radius, grid.PlaneZ + radius, ref enter, ref exit) ||
                !Clip(origin.X, d.X, grid.XMin - radius, grid.XMax + radius, ref enter, ref exit) ||
                !Clip(origin.Y, d.Y, grid.YMin - radius, grid.YMax + radius, ref enter, ref exit)) return false;
            CellRange(origin.Y, d.Y, enter, exit, radius, grid.YMin, _rows, out first, out last);
            return first <= last;
        }

        public bool ColumnsForRow(Point3D origin, Vector3D d, int row, double enter, double exit,
            double radius, out int first, out int last)
        {
            first = 0; last = -1;
            var y = grid.YMin + row * grid.CellSize;
            if (!Clip(origin.Y, d.Y, y - radius, y + radius, ref enter, ref exit)) return false;
            CellRange(origin.X, d.X, enter, exit, radius, grid.XMin, Cols, out first, out last);
            return first <= last;
        }

        private void CellRange(double p, double d, double enter, double exit, double radius,
            double min, int count, out int first, out int last)
        {
            var a = p + d * enter;
            var b = p + d * exit;
            var lo = (Math.Min(a, b) - radius - min) / grid.CellSize;
            var hi = (Math.Max(a, b) + radius - min) / grid.CellSize;
            first = (int)Math.Clamp(Math.Ceiling(Math.BitDecrement(lo)), 0, count);
            last = (int)Math.Clamp(Math.Floor(Math.BitIncrement(hi)), -1, count - 1);
        }

        private static bool Clip(double p, double d, double min, double max, ref double enter, ref double exit)
        {
            if (d == 0) return p >= min && p <= max;
            var a = (min - p) / d;
            var b = (max - p) / d;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return enter <= exit;
        }

        public GridMapResult BuildResult(SimulationParameters parameters, IProgress<int>? progress, CancellationToken ct)
        {
            var rt = new double[_rows, Cols];
            var c80 = new double[_rows, Cols];
            var c50 = new double[_rows, Cols];
            var sti = new double[_rows, Cols];
            var previousProgress = 76;
            for (var flat = 0; flat < ActiveIndex.Length; flat++)
            {
                ct.ThrowIfCancellationRequested();
                var active = ActiveIndex[flat];
                var row = flat / Cols; var col = flat % Cols;
                rt[row, col] = c80[row, col] = c50[row, col] = sti[row, col] = double.NaN;
                if (active >= 0)
                {
                    var echogram = Echograms[active];
                    echogram.SortArrivals();
                    var metrics = AcousticParameterCalculator.Compute(echogram, parameters);
                    var band = metrics.Bands.FirstOrDefault(b => b.FrequencyHz == 1000);
                    rt[row, col] = metrics.RT60_Mid;
                    c80[row, col] = band?.C80 ?? double.NaN;
                    c50[row, col] = band?.C50 ?? double.NaN;
                    sti[row, col] = metrics.STI;
                }
                var stage = 76 + (flat + 1) * 16 / ActiveIndex.Length;
                if (stage > previousProgress) { progress?.Report(stage); previousProgress = stage; }
            }
            return new GridMapResult(grid, Cols, _rows, rt, c80, c50, sti);
        }

        private static bool InsideShell(Point3D origin, PreparedGeometry mesh)
        {
            if (mesh.Bvh.Length == 0) return false;
            var direction = new Vector3D(1, 0.3713906763541037, 0.13750352374993502).Normalize();
            var distances = new List<double>();
            Visit(0);
            distances.Sort();
            var unique = 0;
            var last = double.NegativeInfinity;
            foreach (var t in distances)
            {
                if (t - last <= Math.Max(1e-7, Math.Abs(t) * 1e-9)) continue;
                last = t;
                unique++;
            }
            return (unique & 1) != 0;

            void Visit(int index)
            {
                ref readonly var node = ref mesh.Bvh[index];
                if (!node.Bounds.Intersect(origin, direction, out _, out _)) return;
                if (node.TriangleCount == 0)
                {
                    Visit(node.LeftIndex);
                    Visit(node.RightIndex);
                    return;
                }
                for (var i = 0; i < node.TriangleCount; i++)
                {
                    ref readonly var face = ref mesh.Triangles[node.LeftIndex + i];
                    if (!mesh.InteriorPanels.Contains(face.SurfaceId) &&
                        RayTriangleIntersect(origin, direction, in face, out var t)) distances.Add(t);
                }
            }
        }
    }
}
