using Luo.Engine;

namespace Luo.ProcMesh;

public static class ProcMesh
{
    public static ProcMeshResult Generate(ProcMeshRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Spec);

        var spec = request.Spec;
        if (string.IsNullOrWhiteSpace(spec.Generator))
            throw new ArgumentException("ProcMeshSpec.Generator is required.", nameof(request));

        var budget = ProcMeshBudget.Resolve(spec);
        var cacheKey = ProcMeshCache.BuildCacheKey(spec, budget);
        return ProcMeshCache.GetOrAdd(cacheKey, () => GenerateUncached(request, cacheKey));
    }

    private static ProcMeshResult GenerateUncached(ProcMeshRequest request, string cacheKey)
    {
        var generator = request.Spec.Generator.Trim();
        // M1 adds box/plane/cylinder/sphere; unknown generators fail fast until then.
        throw new NotSupportedException(
            $"Proc mesh generator '{generator}' is not supported yet" +
            (string.IsNullOrEmpty(request.ObjectName) ? "." : $" (object '{request.ObjectName}')."));
    }
}