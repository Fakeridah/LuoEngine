using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class SphereGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec)
    {
        const int slices = 32, rings = 16;
        var vertCount = (rings + 1) * (slices + 1);
        var positions = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var indexList = new List<uint>();
        var idx = 0;
        for (var y = 0; y <= rings; ++y)
        for (var x = 0; x <= slices; ++x)
        {
            var phi = MathF.PI * y / rings;
            var theta = MathF.Tau * x / slices;
            var n = new Vector3(MathF.Sin(phi) * MathF.Cos(theta), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(theta));
            positions[idx] = n * 0.5f;
            normals[idx] = n;
            uvs[idx] = new((float)x / slices, (float)y / rings);
            idx++;
        }
        for (var y = 0; y < rings; ++y)
        for (var x = 0; x < slices; ++x)
        {
            var a = (uint)(y * (slices + 1) + x);
            var b = a + 1;
            var c = b + (uint)(slices + 1);
            var d = a + (uint)(slices + 1);
            if (y != 0)
                indexList.AddRange(new[] { a, b, c });
            if (y != rings - 1)
                indexList.AddRange(new[] { a, c, d });
        }
        var sphereHull = new[]
        {
            new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 0f),
            new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f),
            new Vector3(0f, 0f, 0.5f), new Vector3(0f, 0f, -0.5f),
        };
        return ProcMeshBuildUtil.Finish(cacheKey, positions, normals, uvs, indexList.ToArray(),
            spec.Collision, c =>
            {
                c.Kind = ProcMeshCollisionKind.Convex;
                c.ConvexHull = sphereHull;
            });
    }
}