using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class PillarGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec) =>
        ProcMeshBuildUtil.FromCaptured(cacheKey, UnityCapturedGeometry.CylinderInterleaved, UnityCapturedGeometry.CylinderIndices,
            spec.Collision, c =>
            {
                c.Kind = ProcMeshCollisionKind.Brush;
                c.Boxes.Clear();
                ProcMeshBuildUtil.AddUnitBox(c, Vector3.Zero, new Vector3(0.5f, 1f, 0.5f));
            });
}