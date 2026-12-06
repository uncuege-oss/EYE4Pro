using System;
using System.Collections.Generic;
using Kst.Acoustics.Core.Geometry;

namespace Kst.Acoustics.Core.Simulation;

internal struct BvhNode
{
    public BoundingBox Bounds;
    public int LeftIndex;   // If < 0, then -(index + 1) is index into leaf triangles
    public int RightIndex;
    public int TriangleCount;
}

internal struct BoundingBox
{
    public Point3D Min;
    public Point3D Max;

    public static BoundingBox FromPoints(params Point3D[] points)
    {
        double xmin = double.MaxValue, xmax = double.MinValue;
        double ymin = double.MaxValue, ymax = double.MinValue;
        double zmin = double.MaxValue, zmax = double.MinValue;
        foreach (var p in points)
        {
            if (p.X < xmin) xmin = p.X; if (p.X > xmax) xmax = p.X;
            if (p.Y < ymin) ymin = p.Y; if (p.Y > ymax) ymax = p.Y;
            if (p.Z < zmin) zmin = p.Z; if (p.Z > zmax) zmax = p.Z;
        }
        return new BoundingBox { Min = new Point3D(xmin, ymin, zmin), Max = new Point3D(xmax, ymax, zmax) };
    }

    public void Encapsulate(BoundingBox other)
    {
        Min = new Point3D(Math.Min(Min.X, other.Min.X), Math.Min(Min.Y, other.Min.Y), Math.Min(Min.Z, other.Min.Z));
        Max = new Point3D(Math.Max(Max.X, other.Max.X), Math.Max(Max.Y, other.Max.Y), Math.Max(Max.Z, other.Max.Z));
    }

    public readonly bool Intersect(Point3D origin, Vector3D dir, out double tMin, out double tMax)
    {
        tMin = 0; tMax = double.MaxValue;
        
        // A ray parallel to a slab and on its boundary has a valid overlap.
        // Handling it explicitly avoids 0 * infinity becoming NaN.
        return Clip(Min.X, Max.X, origin.X, dir.X, ref tMin, ref tMax) &&
               Clip(Min.Y, Max.Y, origin.Y, dir.Y, ref tMin, ref tMax) &&
               Clip(Min.Z, Max.Z, origin.Z, dir.Z, ref tMin, ref tMax);
    }

    private static bool Clip(double min, double max, double p, double d, ref double tMin, ref double tMax)
    {
        if (d == 0) return p >= min && p <= max;
        var inv = 1 / d;
        var a = (min - p) * inv;
        var b = (max - p) * inv;
        tMin = Math.Max(tMin, Math.Min(a, b));
        tMax = Math.Min(tMax, Math.Max(a, b));
        return tMax >= tMin;
    }
}
