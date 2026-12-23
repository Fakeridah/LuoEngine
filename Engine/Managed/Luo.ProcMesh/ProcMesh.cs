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
        return generator.ToLowerInvariant() switch
        {
            "box" => Generators.BoxGenerator.Generate(cacheKey, request.Spec),
            "plane" => Generators.PlaneGenerator.Generate(cacheKey, request.Spec),
            "cylinder" => Generators.CylinderGenerator.Generate(cacheKey, request.Spec),
            "sphere" => Generators.SphereGenerator.Generate(cacheKey, request.Spec),
            "roundedbox" => Generators.RoundedBoxGenerator.Generate(cacheKey, request.Spec),
            "ramp" => Generators.RampGenerator.Generate(cacheKey, request.Spec),
            "wedge" => Generators.WedgeGenerator.Generate(cacheKey, request.Spec),
            "stairs" => Generators.StairsGenerator.Generate(cacheKey, request.Spec),
            "frame" => Generators.FrameGenerator.Generate(cacheKey, request.Spec),
            "pillar" => Generators.PillarGenerator.Generate(cacheKey, request.Spec),
            _ => throw new NotSupportedException(
                $"Proc mesh generator '{generator}' is not supported yet" +
                (string.IsNullOrEmpty(request.ObjectName) ? "." : $" (object '{request.ObjectName}')."))
        };
    }
}