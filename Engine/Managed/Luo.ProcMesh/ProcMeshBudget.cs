using Luo.Engine;

namespace Luo.ProcMesh;

/// <summary>Plan-level defaults and per-request resolution (see MASTER_PLAN §2).</summary>
public static class ProcMeshBudget
{
    public const int DefaultMaxVisualTriangles = 8000;
    public const int DefaultMaxCollisionMeshTriangles = 256;
    public const int DefaultSdfResolution = 64;
    public const int MaxLevelVisualTriangles = 250_000;
    public const int ExplicitSdfResolutionThreshold = 96;

    public static ProcMeshBudgetLimits Resolve(ProcMeshSpec spec) =>
        ProcMeshBudgetLimits.Resolve(spec.Budget);

    public static ProcMeshBudgetLimits Merge(ProcMeshSpec spec, ProcMeshBudgetLimits? fallback = null)
    {
        var baseline = fallback ?? ProcMeshBudgetLimits.Default;
        if (spec.Budget is null)
            return baseline;
        return new ProcMeshBudgetLimits(
            spec.Budget.MaxVisualTriangles ?? baseline.MaxVisualTriangles,
            spec.Budget.MaxCollisionMeshTriangles ?? baseline.MaxCollisionMeshTriangles,
            spec.Budget.SdfResolution ?? baseline.SdfResolution);
    }
}