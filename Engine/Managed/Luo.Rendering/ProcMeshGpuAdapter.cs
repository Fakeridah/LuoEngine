using System.Numerics;
using Luo.Engine;

namespace Luo.Rendering;

internal static class ProcMeshGpuAdapter
{
    internal static Geometry ToGeometry(ProcMeshVisualMesh mesh)
    {
        var count = mesh.Positions.Length / 3;
        if (count * 3 != mesh.Positions.Length || count * 3 != mesh.Normals.Length ||
            count * 2 != mesh.Uvs.Length)
            throw new InvalidDataException("Proc visual mesh attribute counts do not match.");

        var vertices = new Vertex[count];
        for (var i = 0; i < count; i++)
        {
            var p = i * 3;
            var u = i * 2;
            vertices[i] = new(
                new Vector3(mesh.Positions[p], mesh.Positions[p + 1], mesh.Positions[p + 2]),
                new Vector3(mesh.Normals[p], mesh.Normals[p + 1], mesh.Normals[p + 2]),
                mesh.Uvs[u], mesh.Uvs[u + 1]);
        }
        return new Geometry(vertices, mesh.Indices);
    }
}