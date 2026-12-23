using Luo.Engine;

namespace Luo.ProcMesh.Compat;

/// <summary>Maps legacy <c>mesh</c> names and <c>proc:</c> prefixes to <see cref="ProcMeshSpec"/>.</summary>
public static class LegacyPrimitiveMap
{
    public static bool TryCreateRequest(string? mesh, ProcMeshSpec? proc, string objectName, out ProcMeshRequest request)
    {
        request = null!;
        if (string.IsNullOrWhiteSpace(mesh))
            return false;

        string? generator = null;
        if (mesh.StartsWith("proc:", StringComparison.OrdinalIgnoreCase))
            generator = mesh[5..].Trim();
        else
            generator = mesh.ToLowerInvariant() switch
            {
                "cube" => "box",
                "plane" => "plane",
                "cylinder" => "cylinder",
                "sphere" => "sphere",
                _ => null
            };

        if (string.IsNullOrWhiteSpace(generator))
            return false;

        var spec = proc is null ? new ProcMeshSpec() : CloneSpec(proc);
        if (!string.IsNullOrWhiteSpace(spec.Generator) &&
            !spec.Generator.Equals(generator, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(
                $"Proc generator '{spec.Generator}' does not match mesh '{mesh}' on object '{objectName}'.");

        spec.Generator = generator;
        request = new ProcMeshRequest { Spec = spec, ObjectName = objectName };
        return true;
    }

    private static ProcMeshSpec CloneSpec(ProcMeshSpec source) => new()
    {
        Generator = source.Generator,
        Version = source.Version,
        Seed = source.Seed,
        Params = new Dictionary<string, System.Text.Json.JsonElement>(source.Params, StringComparer.Ordinal),
        Collision = source.Collision,
        Budget = source.Budget is null ? null : new ProcMeshBudgetSpec
        {
            MaxVisualTriangles = source.Budget.MaxVisualTriangles,
            MaxCollisionMeshTriangles = source.Budget.MaxCollisionMeshTriangles,
            SdfResolution = source.Budget.SdfResolution
        },
        MaterialId = source.MaterialId
    };
}