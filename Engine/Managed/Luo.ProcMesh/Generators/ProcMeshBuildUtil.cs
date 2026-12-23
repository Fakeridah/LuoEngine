using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class ProcMeshBuildUtil
{
    internal static ProcMeshResult Finish(
        string cacheKey,
        ReadOnlySpan<Vector3> positions,
        ReadOnlySpan<Vector3> normals,
        ReadOnlySpan<Vector2> uvs,
        ReadOnlySpan<uint> indices,
        ProcMeshCollisionKind collisionKind,
        Action<ProcMeshCollisionMesh>? configureCollision = null)
    {
        if (positions.Length != normals.Length || positions.Length != uvs.Length)
            throw new ArgumentException("Position/normal/uv counts must match.");

        var visual = new ProcMeshVisualMesh
        {
            Positions = Flatten(positions),
            Normals = Flatten(normals),
            Uvs = FlattenUv(uvs),
            Indices = indices.ToArray(),
            LocalBounds = ComputeBounds(positions)
        };

        var collision = new ProcMeshCollisionMesh { Kind = collisionKind };
        configureCollision?.Invoke(collision);
        ApplyDefaultCollision(collisionKind, visual.LocalBounds, collision);

        var triCount = indices.Length / 3;
        if (triCount > ProcMeshBudget.DefaultMaxVisualTriangles)
            throw new InvalidOperationException($"Proc mesh exceeds visual triangle budget ({triCount}>{ProcMeshBudget.DefaultMaxVisualTriangles}).");
        return new ProcMeshResult
        {
            Visual = visual,
            Collision = collision,
            CacheKey = cacheKey,
            TriangleCount = triCount
        };
    }

    private static void ApplyDefaultCollision(ProcMeshCollisionKind kind, ProcMeshBounds bounds, ProcMeshCollisionMesh collision)
    {
        if (kind is ProcMeshCollisionKind.None or ProcMeshCollisionKind.Mesh or ProcMeshCollisionKind.Convex)
            return;
        if (collision.Boxes.Count > 0 || collision.Planes.Count > 0)
            return;

        var center = (bounds.Min + bounds.Max) * 0.5f;
        var half = (bounds.Max - bounds.Min) * 0.5f;
        if (kind is ProcMeshCollisionKind.Brush or ProcMeshCollisionKind.Auto or ProcMeshCollisionKind.Compound)
            collision.Boxes.Add(new ProcMeshCollisionBox(center, half));
    }

    internal static void AddUnitBox(ProcMeshCollisionMesh collision, Vector3 center, Vector3 halfExtents) =>
        collision.Boxes.Add(new ProcMeshCollisionBox(center, halfExtents));

    internal static void UnpackInterleaved(
        ReadOnlySpan<float> interleaved,
        out Vector3[] positions,
        out Vector3[] normals,
        out Vector2[] uvs)
    {
        var count = interleaved.Length / 8;
        positions = new Vector3[count];
        normals = new Vector3[count];
        uvs = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var o = i * 8;
            positions[i] = new(interleaved[o], interleaved[o + 1], interleaved[o + 2]);
            normals[i] = new(interleaved[o + 3], interleaved[o + 4], interleaved[o + 5]);
            uvs[i] = new(interleaved[o + 6], interleaved[o + 7]);
        }
    }

    internal static ProcMeshResult FromCaptured(string cacheKey, float[] interleaved, uint[] indices, ProcMeshCollisionKind kind,
        Action<ProcMeshCollisionMesh>? configureCollision = null)
    {
        UnpackInterleaved(interleaved, out var positions, out var normals, out var uvs);
        return Finish(cacheKey, positions, normals, uvs, indices, kind, configureCollision);
    }

    private static float[] Flatten(ReadOnlySpan<Vector3> v)
    {
        var a = new float[v.Length * 3];
        for (var i = 0; i < v.Length; i++)
        {
            a[i * 3] = v[i].X;
            a[i * 3 + 1] = v[i].Y;
            a[i * 3 + 2] = v[i].Z;
        }
        return a;
    }

    private static float[] FlattenUv(ReadOnlySpan<Vector2> v)
    {
        var a = new float[v.Length * 2];
        for (var i = 0; i < v.Length; i++)
        {
            a[i * 2] = v[i].X;
            a[i * 2 + 1] = v[i].Y;
        }
        return a;
    }

    private static ProcMeshBounds ComputeBounds(ReadOnlySpan<Vector3> positions)
    {
        if (positions.Length == 0)
            return new ProcMeshBounds(Vector3.Zero, Vector3.Zero);
        var min = positions[0];
        var max = positions[0];
        for (var i = 1; i < positions.Length; i++)
        {
            min = Vector3.Min(min, positions[i]);
            max = Vector3.Max(max, positions[i]);
        }
        return new ProcMeshBounds(min, max);
    }
}