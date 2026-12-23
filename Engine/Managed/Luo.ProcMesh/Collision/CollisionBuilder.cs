using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Collision;

public static class CollisionBuilder
{
    public static ProcMeshCollisionKind ResolveKind(ProcMeshSpec spec, ProcMeshCollisionMesh mesh) =>
        spec.Collision == ProcMeshCollisionKind.Auto ? mesh.Kind : spec.Collision;

    public static IReadOnlyList<ProcMeshCollisionBox> BoxesForBrush(ProcMeshCollisionMesh mesh, ProcMeshCollisionKind kind)
    {
        kind = kind == ProcMeshCollisionKind.Auto ? mesh.Kind : kind;
        return kind is ProcMeshCollisionKind.Brush or ProcMeshCollisionKind.Compound or ProcMeshCollisionKind.Auto
            ? mesh.Boxes
            : Array.Empty<ProcMeshCollisionBox>();
    }

    public static SourceBrushPlanes? ToSourcePlanes(ProcMeshCollisionMesh mesh, Matrix4x4 world, ProcMeshCollisionKind kind)
    {
        kind = ResolveKind(new ProcMeshSpec { Collision = kind }, mesh);
        if (kind == ProcMeshCollisionKind.None) return null;
        if (mesh.Boxes.Count == 1)
            return SourceBrushPlanes.FromOrientedBox(mesh.Boxes[0], world);
        if (mesh.Boxes.Count > 1)
            return SourceBrushPlanes.FromBoxes(mesh.Boxes, world);
        if (mesh.ConvexHull.Length > 0)
            return SourceBrushPlanes.FromConvex(mesh.ConvexHull, world);
        return null;
    }
}

public sealed class SourceBrushPlanes
{
    public required Vector3[] Normals { get; init; }
    public required float[] Distances { get; init; }

    public static SourceBrushPlanes FromOrientedBox(ProcMeshCollisionBox box, Matrix4x4 world)
    {
        var center = Vector3.Transform(box.Center, world);
        var hx = Vector3.TransformNormal(new Vector3(box.HalfExtents.X, 0, 0), world);
        var hy = Vector3.TransformNormal(new Vector3(0, box.HalfExtents.Y, 0), world);
        var hz = Vector3.TransformNormal(new Vector3(0, 0, box.HalfExtents.Z), world);
        var planes = new List<Vector3>();
        var dist = new List<float>();
        void Add(Vector3 n, float d) { planes.Add(n); dist.Add(d); }
        foreach (var axis in new[] { hx, hy, hz })
        {
            if (axis.LengthSquared() < 1e-12f) continue;
            var n = Vector3.Normalize(axis);
            var extent = axis.Length();
            Add(n, Vector3.Dot(center + n * extent, n));
            Add(-n, Vector3.Dot(center - n * extent, -n));
        }
        return new SourceBrushPlanes { Normals = planes.ToArray(), Distances = dist.ToArray() };
    }

    public static SourceBrushPlanes FromBoxes(IReadOnlyList<ProcMeshCollisionBox> boxes, Matrix4x4 world)
    {
        var all = new List<Vector3>();
        var dist = new List<float>();
        foreach (var box in boxes)
        {
            var p = FromOrientedBox(box, world);
            all.AddRange(p.Normals);
            dist.AddRange(p.Distances);
        }
        return new SourceBrushPlanes { Normals = all.ToArray(), Distances = dist.ToArray() };
    }

    public static SourceBrushPlanes FromConvex(ReadOnlySpan<Vector3> hull, Matrix4x4 world)
    {
        var pts = hull.ToArray().Select(p => Vector3.Transform(p, world)).ToArray();
        if (pts.Length == 0) return new SourceBrushPlanes { Normals = Array.Empty<Vector3>(), Distances = Array.Empty<float>() };
        var min = pts[0]; var max = pts[0];
        foreach (var p in pts) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        var center = (min + max) * 0.5f;
        var half = (max - min) * 0.5f;
        return FromOrientedBox(new ProcMeshCollisionBox(center, half), Matrix4x4.Identity);
    }
}