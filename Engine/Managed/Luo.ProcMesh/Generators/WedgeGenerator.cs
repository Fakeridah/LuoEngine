using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class WedgeGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec) => RampGenerator.Generate(cacheKey, spec);
}