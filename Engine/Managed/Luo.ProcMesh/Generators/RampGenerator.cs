using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class RampGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec)
    {
        // Unit ramp: right triangle prism in XZ, rises along +X, base on Y=0.
        var positions = new[]
        {
            new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f),
            new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0, 0.5f)
        };
        var normals = new[]
        {
            Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY,
            new Vector3(-0.447f, 0.894f, 0f), new Vector3(-0.447f, 0.894f, 0f), new Vector3(-0.447f, 0.894f, 0f), new Vector3(-0.447f, 0.894f, 0f)
        };
        var uvs = Enumerable.Repeat(Vector2.Zero, 8).ToArray();
        uint[] indices = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7];
        return ProcMeshBuildUtil.Finish(cacheKey, positions, normals, uvs, indices, ProcMeshCollisionKind.Brush,
            c => ProcMeshBuildUtil.AddUnitBox(c, new Vector3(0, 0.25f, 0), new Vector3(0.5f, 0.25f, 0.5f)));
    }
}