using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class CylinderGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec)
    {
        ProcMeshBuildUtil.UnpackInterleaved(UnityCapturedGeometry.CylinderInterleaved,
            out var positions, out var normals, out var uvs);
        var hull = new HashSet<Vector3>(new Vec3Comparer());
        foreach (var p in positions)
        {
            if (MathF.Abs(p.Y) >= 0.99f)
                hull.Add(p);
        }
        var hullArray = hull.ToArray();
        return ProcMeshBuildUtil.Finish(cacheKey, positions, normals, uvs, UnityCapturedGeometry.CylinderIndices,
            ProcMeshCollisionKind.Convex, c =>
            {
                c.Kind = ProcMeshCollisionKind.Convex;
                c.ConvexHull = hullArray;
            });
    }

    private sealed class Vec3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y) => (x - y).LengthSquared() < 1e-8f;
        public int GetHashCode(Vector3 obj) =>
            HashCode.Combine(MathF.Round(obj.X, 5), MathF.Round(obj.Y, 5), MathF.Round(obj.Z, 5));
    }
}