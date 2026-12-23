using Luo.Engine;
using System.Numerics;

namespace Luo.ProcMesh.Generators;

internal static class PlaneGenerator
{
    private const float ThinHalfY = 0.01f;

    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec) =>
        ProcMeshBuildUtil.FromCaptured(cacheKey, UnityCapturedGeometry.PlaneInterleaved, UnityCapturedGeometry.PlaneIndices,
            spec.Collision, c =>
            {
                c.Kind = ProcMeshCollisionKind.Brush;
                c.Boxes.Clear();
                ProcMeshBuildUtil.AddUnitBox(c, Vector3.Zero, new Vector3(5f, ThinHalfY, 5f));
            });
}