using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class FrameGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec) =>
        ProcMeshBuildUtil.FromCaptured(cacheKey, UnityCapturedGeometry.CubeInterleaved, UnityCapturedGeometry.CubeIndices,
            ProcMeshCollisionKind.Compound, c =>
            {
                c.Kind = ProcMeshCollisionKind.Compound;
                c.Boxes.Clear();
                float t = 0.1f;
                ProcMeshBuildUtil.AddUnitBox(c, new Vector3(0, 0.5f, 0), new Vector3(0.5f, 0.5f, t));
                ProcMeshBuildUtil.AddUnitBox(c, new Vector3(0, -0.5f, 0), new Vector3(0.5f, 0.5f, t));
                ProcMeshBuildUtil.AddUnitBox(c, new Vector3(0.5f, 0, 0), new Vector3(t, 0.5f, 0.5f));
                ProcMeshBuildUtil.AddUnitBox(c, new Vector3(-0.5f, 0, 0), new Vector3(t, 0.5f, 0.5f));
            });
}