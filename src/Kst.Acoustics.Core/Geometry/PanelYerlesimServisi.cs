using System;
using System.Collections.Generic;
using System.Linq;
using Kst.Acoustics.Core.Importing;
using Kst.Acoustics.Core.Common.Geometry;
using Kst.Acoustics.Core.Projects;

namespace Kst.Acoustics.Core.Geometry;

public static class PanelYerlesimServisi
{
    // Üretilebilecek maksimum panel sayısı (güvenlik valfi — birim hatasında kilitlenmeyi önler)
    public const int MaksimumPanelSayisi = 2000;

    public class SalonBoyutlari
    {
        public double MinX { get; set; }
        public double MaxX { get; set; }
        public double MinY { get; set; }
        public double MaxY { get; set; }
        public double MinZ { get; set; }
        public double MaxZ { get; set; }

        public double Derinlik => MaxY - MinY;
        public double Genislik => MaxX - MinX;
        public double Yukseklik => MaxZ - MinZ;

        // Sahne önünün MinY mi MaxY mi olduğunu belirler
        public bool SahneOnuMinY { get; set; } = true;

        // "1 metre kaç proje birimi" (mm→1000, cm→100, m→1, inch→1/0.0254). UI'dan gelen metre
        // değerlerinin (PanelEniM, SarkmaCikmaM) proje birimine çevrilmesinde kullanılır.
        public double MetreCarpan { get; set; } = 1.0;
    }

    public static double GetMetreCarpan(SurfaceImportUnit unit) => unit switch
    {
        SurfaceImportUnit.Millimeters => 1000.0,
        SurfaceImportUnit.Centimeters => 100.0,
        SurfaceImportUnit.Inches => 1.0 / 0.0254,
        SurfaceImportUnit.Feet => 1.0 / 0.3048,
        _ => 1.0
    };

    public static SalonBoyutlari BoyutlariHesapla(
        IReadOnlyList<ProjectSurface> surfaces,
        string? sahneOnuYuzeyId,
        SurfaceImportUnit unit)
    {
        var bounds = BoyutlariHesapla(surfaces, sahneOnuYuzeyId);
        bounds.MetreCarpan = GetMetreCarpan(unit);
        return bounds;
    }

    public static SalonBoyutlari BoyutlariHesapla(IReadOnlyList<ProjectSurface> surfaces, string? sahneOnuYuzeyId)
    {
        if (surfaces == null || surfaces.Count == 0)
            return new SalonBoyutlari();

        var allPoints = surfaces.SelectMany(s => s.Vertices).ToList();
        var bounds = new SalonBoyutlari
        {
            MinX = allPoints.Min(p => p.X),
            MaxX = allPoints.Max(p => p.X),
            MinY = allPoints.Min(p => p.Y),
            MaxY = allPoints.Max(p => p.Y),
            MinZ = allPoints.Min(p => p.Z),
            MaxZ = allPoints.Max(p => p.Z)
        };

        if (!string.IsNullOrEmpty(sahneOnuYuzeyId))
        {
            var frontSurface = surfaces.FirstOrDefault(s => s.Name == sahneOnuYuzeyId || s.Id.ToString() == sahneOnuYuzeyId);
            if (frontSurface != null)
            {
                var centroid = SurfaceTransformService.ComputeCentroid(frontSurface.Vertices);
                var distToMinY = Math.Abs(centroid.Y - bounds.MinY);
                var distToMaxY = Math.Abs(centroid.Y - bounds.MaxY);
                bounds.SahneOnuMinY = distToMinY < distToMaxY;
            }
        }

        return bounds;
    }

    public static List<AcousticPanel> PanelleriUret(AcousticPanelKonfigurasyon konfig, SalonBoyutlari boyutlar)
        => PanelleriUret(konfig, Array.Empty<ProjectSurface>(), boyutlar);

    public static List<AcousticPanel> PanelleriUret(
        AcousticPanelKonfigurasyon konfig,
        IReadOnlyList<ProjectSurface> surfaces,
        SalonBoyutlari boyutlar)
    {
        var paneller = new List<AcousticPanel>();
        var dilimler = PanelDilimleriniHesapla(konfig, boyutlar).ToList();
        if (dilimler.Count == 0) return paneller;

        bool tavanAktif = konfig.AktifTipler.Contains(PanelTipi.Tavan);
        bool solAktif = konfig.AktifTipler.Contains(PanelTipi.DuvarSol);
        bool sagAktif = konfig.AktifTipler.Contains(PanelTipi.DuvarSag);

        var hedefler = surfaces.Count > 0
            ? PanelHedefDetector.Bul(surfaces, konfig)
            : new PanelHedefSec(null, null, null);

        var odaMerkezi = new Point3D(
            0.5 * (boyutlar.MinX + boyutlar.MaxX),
            0.5 * (boyutlar.MinY + boyutlar.MaxY),
            0.5 * (boyutlar.MinZ + boyutlar.MaxZ));

        // Sarkma metre → proje birimi
        var sarkma = konfig.SarkmaCikmaM * boyutlar.MetreCarpan;

        var targets = new[] { (Tip: PanelTipi.Tavan, Active: tavanAktif, Face: hedefler.Tavan),
            (Tip: PanelTipi.DuvarSol, Active: solAktif, Face: hedefler.SolDuvar),
            (Tip: PanelTipi.DuvarSag, Active: sagAktif, Face: hedefler.SagDuvar) };
        foreach (var target in targets.Where(t => t.Active))
        {
            var ceiling = target.Tip == PanelTipi.Tavan;
            var face = target.Face;
            var anchor = face?.Centroid ?? new Point3D(boyutlar.MinX, boyutlar.MinY, boyutlar.MinZ);
            var scale = boyutlar.MetreCarpan;
            var y0 = anchor.Y;
            var other0 = ceiling ? anchor.X : anchor.Z;
            // Work in local metres for consistent Clipper precision and a real 1 cm edge clearance.
            double U(Point3D p) => ((ceiling ? p.X : p.Z) - other0) / scale;
            double Y(double y) => (y - y0) / scale;
            var min = ((ceiling ? boyutlar.MinX : boyutlar.MinZ) - other0) / scale;
            var max = ((ceiling ? boyutlar.MaxX : boyutlar.MaxZ) - other0) / scale;
            var contour = face?.Surface.Vertices.Select(p => new Point2D(U(p), Y(p.Y))).ToList();
            var inset = contour is null ? null : ClipperAdaptor.Tampon(contour, -0.01);
            var offset = face is null ? default : OdaIciOffset(face.Normal, anchor, odaMerkezi, sarkma);

            Point3D ToPanel(Point2D v)
            {
                var u = other0 + v.X * scale;
                var y = y0 + v.Y * scale;
                if (face is null)
                    return ceiling ? new Point3D(u, y, boyutlar.MaxZ - sarkma)
                        : new Point3D(target.Tip == PanelTipi.DuvarSol ? boyutlar.MinX + sarkma : boyutlar.MaxX - sarkma, y, u);
                var n = face.Normal;
                var p = ceiling
                    ? new Point3D(u, y, anchor.Z - (n.X*(u-anchor.X) + n.Y*(y-anchor.Y)) / n.Z)
                    : new Point3D(anchor.X - (n.Y*(y-anchor.Y) + n.Z*(u-anchor.Z)) / n.X, y, u);
                return GeometryMath.Add(p, offset);
            }

            if (face is not null && Math.Abs(ceiling ? face.Normal.Z : face.Normal.X) < 1e-9) continue;
            foreach (var dilim in dilimler)
            {
                double lo = Y(Math.Min(dilim.BasY, dilim.BitY)), hi = Y(Math.Max(dilim.BasY, dilim.BitY));
                List<Point2D> strip = [new(min,lo), new(max,lo), new(max,hi), new(min,hi)];
                List<List<Point2D>> pieces = inset is null ? [strip] : ClipperAdaptor.Kesisim(inset, [strip]);
                foreach (var loop in pieces)
                {
                    if (loop.Count < 3) continue;
                    paneller.Add(new AcousticPanel
                    {
                        Tip = target.Tip, DilimNo = dilim.DilimNo, PanelEniM = dilim.PanelEniM,
                        SarkmaCikmaM = konfig.SarkmaCikmaM, Vertices = loop.Select(ToPanel).ToList()
                    });
                    if (paneller.Count >= MaksimumPanelSayisi) return paneller;
                }
            }
        }
        return paneller;
    }

    private static Vector3D OdaIciOffset(Vector3D normal, Point3D yuzeyCentroid, Point3D odaMerkezi, double sarkma)
    {
        // İçeri yönünü oda merkezine bakarak belirle: normal "dışa" bakıyorsa -normal, "içe" bakıyorsa +normal kullan
        var icSart = (odaMerkezi.X - yuzeyCentroid.X) * (-normal.X)
                     + (odaMerkezi.Y - yuzeyCentroid.Y) * (-normal.Y)
                     + (odaMerkezi.Z - yuzeyCentroid.Z) * (-normal.Z);
        var dir = icSart >= 0 ? new Vector3D(-normal.X, -normal.Y, -normal.Z) : normal;
        return new Vector3D(dir.X * sarkma, dir.Y * sarkma, dir.Z * sarkma);
    }

    private static IEnumerable<PanelDilimi> PanelDilimleriniHesapla(
        AcousticPanelKonfigurasyon konfig,
        SalonBoyutlari boyutlar)
    {
        var derinlik = boyutlar.Derinlik;
        if (derinlik <= 0) yield break;

        double yBaslangic = boyutlar.SahneOnuMinY ? boyutlar.MinY : boyutlar.MaxY;
        int yon = boyutlar.SahneOnuMinY ? 1 : -1;
        var k = boyutlar.MetreCarpan;

        if (konfig.PanelEniModu == PanelEniModu.Sirali)
        {
            var enler = konfig.PanelEnleriM.Where(e => e > 0).Select(e => e * k).ToArray();
            if (enler.Length == 0) yield break;

            double ilerleme = 0;
            int dilimNo = 1;
            while (ilerleme < derinlik - 0.001 * k)
            {
                var panelEni = enler[Math.Min(dilimNo - 1, enler.Length - 1)];
                if (ilerleme + panelEni > derinlik + 0.001 * k)
                    yield break;

                var basY = yBaslangic + (ilerleme * yon);
                var bitY = basY + (panelEni * yon);
                // dilim.PanelEniM metre cinsinden saklanır (panel objesi UI ile uyumlu kalsın)
                yield return new PanelDilimi(dilimNo, panelEni / k, basY, bitY);

                ilerleme += panelEni;
                dilimNo++;

                if (dilimNo > MaksimumPanelSayisi) yield break;
            }

            yield break;
        }

        if (konfig.PanelEniM <= 0) yield break;

        var panelEniBirim = konfig.PanelEniM * k;
        int tamDilimSayisi = (int)Math.Ceiling(derinlik / panelEniBirim);
        if (tamDilimSayisi > MaksimumPanelSayisi) yield break; // birim hatası ya da çok küçük panel

        for (int i = 0; i < tamDilimSayisi; i++)
        {
            double basY = yBaslangic + (i * panelEniBirim * yon);
            double bitY = basY + (panelEniBirim * yon);

            if (boyutlar.SahneOnuMinY && bitY > boyutlar.MaxY) bitY = boyutlar.MaxY;
            if (!boyutlar.SahneOnuMinY && bitY < boyutlar.MinY) bitY = boyutlar.MinY;

            var gercekEnBirim = Math.Abs(bitY - basY);
            if (gercekEnBirim < 0.001 * k) continue;

            yield return new PanelDilimi(i + 1, gercekEnBirim / k, basY, bitY);
        }
    }

    private readonly record struct PanelDilimi(int DilimNo, double PanelEniM, double BasY, double BitY);

    public static AcousticPanel PanelDondur(AcousticPanel panel, SalonBoyutlari? boyutlar = null)
    {
        if (Math.Abs(panel.AciDerece) < 0.001)
        {
            if (boyutlar is not null)
                panel.Vertices = PaneliSinirlarIcindeTut(panel.Tip, panel.Vertices, boyutlar);
            return panel;
        }

        var centroid = SurfaceTransformService.ComputeCentroid(panel.Vertices);
        var rad = panel.AciDerece * Math.PI / 180.0;
        
        // Tavan paneli -> X ekseni etrafında döner
        // Duvar paneli -> Z ekseni etrafında döner
        var k = panel.Tip == PanelTipi.Tavan 
            ? new Vector3D(1, 0, 0) 
            : new Vector3D(0, 0, 1);

        var newVertices = panel.Vertices
            .Select(v => RotatePoint(v, centroid, k, rad))
            .ToList();

        panel.Vertices = boyutlar is null
            ? newVertices
            : PaneliSinirlarIcindeTut(panel.Tip, newVertices, boyutlar);
        return panel;
    }

    private static List<Point3D> PaneliSinirlarIcindeTut(
        PanelTipi tip,
        IReadOnlyList<Point3D> vertices,
        SalonBoyutlari boyutlar)
    {
        if (vertices.Count == 0)
            return vertices.ToList();

        double dx = 0;
        double dz = 0;

        if (tip == PanelTipi.Tavan)
        {
            var maxZ = vertices.Max(v => v.Z);
            if (maxZ > boyutlar.MaxZ)
                dz -= maxZ - boyutlar.MaxZ;
        }
        else if (tip == PanelTipi.DuvarSol)
        {
            var minX = vertices.Min(v => v.X);
            if (minX < boyutlar.MinX)
                dx += boyutlar.MinX - minX;
        }
        else if (tip == PanelTipi.DuvarSag)
        {
            var maxX = vertices.Max(v => v.X);
            if (maxX > boyutlar.MaxX)
                dx -= maxX - boyutlar.MaxX;
        }

        if (Math.Abs(dx) < 1e-9 && Math.Abs(dz) < 1e-9)
            return vertices.ToList();

        return vertices
            .Select(v => new Point3D(v.X + dx, v.Y, v.Z + dz))
            .ToList();
    }

    private static Point3D RotatePoint(Point3D p, Point3D origin, Vector3D k, double rad)
    {
        var vx = p.X - origin.X;
        var vy = p.Y - origin.Y;
        var vz = p.Z - origin.Z;

        var cos = Math.Cos(rad);
        var sin = Math.Sin(rad);
        var dot = k.X*vx + k.Y*vy + k.Z*vz;

        var crossX = k.Y*vz - k.Z*vy;
        var crossY = k.Z*vx - k.X*vz;
        var crossZ = k.X*vy - k.Y*vx;

        var rx = vx*cos + crossX*sin + k.X*dot*(1-cos);
        var ry = vy*cos + crossY*sin + k.Y*dot*(1-cos);
        var rz = vz*cos + crossZ*sin + k.Z*dot*(1-cos);

        return new Point3D(origin.X + rx, origin.Y + ry, origin.Z + rz);
    }

    public static AcousticsProject RecoverPanelOwnership(AcousticsProject project)
    {
        if (project.PanelKonfigurasyon?.Paneller is not { Count: > 0 } panels) return project;
        var known = project.Surfaces.Where(s => s.GeneratedPanelId.HasValue)
            .Select(s => s.GeneratedPanelId!.Value).ToHashSet();
        var missing = panels.Where(p => !known.Contains(p.Id)).ToArray();
        if (missing.Length == 0) return project;
        var bounds = BoyutlariHesapla(project.Surfaces, project.PanelKonfigurasyon.SahneOnuYuzeyId, project.Unit);
        var legacy = project.Surfaces.Where(s => !s.GeneratedPanelId.HasValue && s.OwnerId is null)
            .ToLookup(s => (s.Category, s.Name));
        var owners = new Dictionary<int, Guid>();
        foreach (var expected in PanelleriYuzeyeAktar(missing, 1, bounds))
        {
            // A CAD layer name alone is never evidence of ownership. Ambiguous matches remain untouched.
            var matches = legacy[(expected.Category, expected.Name)]
                .Where(s => s.Vertices.SequenceEqual(expected.Vertices)).Take(2).ToArray();
            if (matches.Length == 1) owners[matches[0].Id] = expected.GeneratedPanelId!.Value;
        }
        return owners.Count == 0 ? project : project with
        {
            Surfaces = project.Surfaces.Select(s => owners.TryGetValue(s.Id, out var owner)
                ? s with { GeneratedPanelId = owner } : s).ToArray()
        };
    }

    public static List<ProjectSurface> PanelleriYuzeyeAktar(
        IEnumerable<AcousticPanel> paneller,
        int baslangicId,
        SalonBoyutlari? boyutlar = null)
    {
        var result = new List<ProjectSurface>();
        int id = baslangicId;

        foreach (var p in paneller)
        {
            var surfacePanel = new AcousticPanel
            {
                Id = p.Id,
                Tip = p.Tip,
                DilimNo = p.DilimNo,
                PanelEniM = p.PanelEniM,
                SarkmaCikmaM = p.SarkmaCikmaM,
                AciDerece = p.AciDerece,
                MaterialId = p.MaterialId,
                Vertices = p.Vertices.ToList()
            };
            var rotPanel = PanelDondur(surfacePanel, boyutlar);
            
            string layerName = p.Tip switch
            {
                PanelTipi.Tavan => "TAVAN-PANEL",
                PanelTipi.DuvarSol => "DUVAR-PANEL-SOL",
                PanelTipi.DuvarSag => "DUVAR-PANEL-SAG",
                _ => "PANEL"
            };

            string name = $"{layerName}-{p.DilimNo}";
            
            result.Add(new ProjectSurface(id++, name, layerName, rotPanel.Vertices) { GeneratedPanelId = p.Id });
        }

        return result;
    }
}
