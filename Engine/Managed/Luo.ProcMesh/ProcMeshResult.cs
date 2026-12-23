using Luo.Engine;

namespace Luo.ProcMesh;

public sealed class ProcMeshResult
{
    public required ProcMeshVisualMesh Visual { get; init; }
    public required ProcMeshCollisionMesh Collision { get; init; }
    public required string CacheKey { get; init; }
    public int TriangleCount { get; init; }
    public List<string> Warnings { get; } = new();
}