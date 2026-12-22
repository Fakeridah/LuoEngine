using System.Numerics;

namespace Luo.Engine;

public static class MeshTransform
{
    // Baking a reflection into vertices reverses winding. Preserve the original
    // oriented surface, as a scaled shape does by transforming its normals.
    public static uint[] IndicesForScale(uint[] indices, Vector3 scale)
    {
        ArgumentNullException.ThrowIfNull(indices);
        if (scale.X == 0 || scale.Y == 0 || scale.Z == 0 ||
            !((scale.X < 0) ^ (scale.Y < 0) ^ (scale.Z < 0))) return indices;
        var reversed = (uint[])indices.Clone();
        for (int i = 0; i + 2 < reversed.Length; i += 3)
            (reversed[i + 1], reversed[i + 2]) = (reversed[i + 2], reversed[i + 1]);
        return reversed;
    }
}
