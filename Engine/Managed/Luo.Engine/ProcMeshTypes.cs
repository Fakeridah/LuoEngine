using System.Numerics;
using System.Text.Json;

namespace Luo.Engine;

/// <summary>How proc collision proxies are built for brush/Jolt (see CollisionBuilder in M3).</summary>
public enum ProcMeshCollisionKind
{
    Auto,
    Brush,
    Compound,
    Convex,
    Mesh,
    None
}

/// <summary>Per-object proc generation spec from level JSON (<c>SceneObject.Proc</c>).</summary>
public sealed class ProcMeshSpec
{
    public string Generator { get; set; } = "";
    public int Version { get; set; } = 1;
    public int Seed { get; set; }
    public Dictionary<string, JsonElement> Params { get; set; } = new(StringComparer.Ordinal);
    public ProcMeshCollisionKind Collision { get; set; } = ProcMeshCollisionKind.Auto;
    public ProcMeshBudgetSpec? Budget { get; set; }
    public string? MaterialId { get; set; }
}

/// <summary>Optional per-object budget overrides; unset fields inherit <see cref="ProcMeshBudgetLimits.Default"/>.</summary>
public sealed class ProcMeshBudgetSpec
{
    public int? MaxVisualTriangles { get; set; }
    public int? MaxCollisionMeshTriangles { get; set; }
    public int? SdfResolution { get; set; }
}

/// <summary>Resolved budget caps used for generation and cache keys.</summary>
public readonly record struct ProcMeshBudgetLimits(
    int MaxVisualTriangles,
    int MaxCollisionMeshTriangles,
    int SdfResolution)
{
    public static ProcMeshBudgetLimits Default { get; } = new(8000, 256, 64);

    public static ProcMeshBudgetLimits Resolve(ProcMeshBudgetSpec? overrides)
    {
        if (overrides is null)
            return Default;
        return new ProcMeshBudgetLimits(
            overrides.MaxVisualTriangles ?? Default.MaxVisualTriangles,
            overrides.MaxCollisionMeshTriangles ?? Default.MaxCollisionMeshTriangles,
            overrides.SdfResolution ?? Default.SdfResolution);
    }

    public string ToCacheFragment() =>
        $"{MaxVisualTriangles}:{MaxCollisionMeshTriangles}:{SdfResolution}";
}

public readonly record struct ProcMeshBounds(Vector3 Min, Vector3 Max);

/// <summary>Local-space visual mesh payload (unit proc space; instance <c>Scale</c> is applied later).</summary>
public sealed class ProcMeshVisualMesh
{
    public float[] Positions { get; set; } = Array.Empty<float>();
    public float[] Normals { get; set; } = Array.Empty<float>();
    public float[] Uvs { get; set; } = Array.Empty<float>();
    public uint[] Indices { get; set; } = Array.Empty<uint>();
    public ProcMeshBounds LocalBounds { get; set; }
}

public readonly record struct ProcMeshCollisionBox(Vector3 Center, Vector3 HalfExtents);

public readonly record struct ProcMeshCollisionPlane(Vector3 Normal, float Distance);

/// <summary>Collision proxy payload in local proc space.</summary>
public sealed class ProcMeshCollisionMesh
{
    public ProcMeshCollisionKind Kind { get; set; } = ProcMeshCollisionKind.Auto;
    public List<ProcMeshCollisionBox> Boxes { get; } = new();
    public List<ProcMeshCollisionPlane> Planes { get; } = new();
    public Vector3[] ConvexHull { get; set; } = Array.Empty<Vector3>();
    public float[] LowMeshPositions { get; set; } = Array.Empty<float>();
    public uint[] LowMeshIndices { get; set; } = Array.Empty<uint>();
}