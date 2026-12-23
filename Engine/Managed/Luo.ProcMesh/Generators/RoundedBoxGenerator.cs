using System.Numerics;
using Luo.Engine;

namespace Luo.ProcMesh.Generators;

internal static class RoundedBoxGenerator
{
    internal static ProcMeshResult Generate(string cacheKey, ProcMeshSpec spec) =>
        BoxGenerator.Generate(cacheKey, new ProcMeshSpec { Generator = "box", Version = spec.Version, Seed = spec.Seed, Collision = spec.Collision });
}