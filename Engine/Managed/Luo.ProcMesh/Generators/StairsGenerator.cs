using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class StairsGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec)
    {
        const int steps = 4;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        for (var s = 0; s < steps; s++)
        {
            float y0 = s / (float)steps - 0.5f;
            float y1 = (s + 1) / (float)steps - 0.5f;
            float z0 = s / (float)steps - 0.5f;
            float z1 = (s + 1) / (float)steps - 0.5f;
            uint b = (uint)positions.Count;
            positions.AddRange([
                new(-0.5f, y0, z0), new(0.5f, y0, z0), new(0.5f, y0, z1), new(-0.5f, y0, z1),
                new(-0.5f, y1, z0), new(0.5f, y1, z0), new(0.5f, y1, z1), new(-0.5f, y1, z1)
            ]);
            normals.AddRange(Enumerable.Repeat(Vector3.UnitY, 8));
            uvs.AddRange(Enumerable.Repeat(Vector2.Zero, 8));
            indices.AddRange([b, b + 2, b + 1, b, b + 3, b + 2, b + 4, b + 5, b + 6, b + 4, b + 6, b + 7]);
        }
        return ProcMeshBuildUtil.Finish(cacheKey, positions.ToArray(), normals.ToArray(), uvs.ToArray(), indices.ToArray(),
            ProcMeshCollisionKind.Compound, c =>
            {
                c.Kind = ProcMeshCollisionKind.Compound;
                c.Boxes.Clear();
                for (var s = 0; s < steps; s++)
                {
                    float y0 = s / (float)steps - 0.5f;
                    float y1 = (s + 1) / (float)steps - 0.5f;
                    float z0 = s / (float)steps - 0.5f;
                    float z1 = (s + 1) / (float)steps - 0.5f;
                    ProcMeshBuildUtil.AddUnitBox(c, new Vector3(0, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.5f, (y1 - y0) * 0.5f, (z1 - z0) * 0.5f));
                }
            });
    }
}