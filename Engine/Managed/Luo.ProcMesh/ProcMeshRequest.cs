using Luo.Engine;

namespace Luo.ProcMesh;

/// <summary>Input for <see cref="ProcMesh.Generate"/>; does not carry instance scale (scale is applied after cache lookup).</summary>
public sealed class ProcMeshRequest
{
    public required ProcMeshSpec Spec { get; init; }
    public string ObjectName { get; init; } = "";
}