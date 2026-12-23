using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Portal.BeginPlacementProbe</c> — skip portal aperture surfaces when re-aiming at a wall.</summary>
internal static class PortalPlacementProbe
{
    private static readonly HashSet<uint> IgnoredEntities = [];
    private const int MaxPasses = 12;

    public static void SetIgnoredEntities(IEnumerable<uint> entityIds)
    {
        IgnoredEntities.Clear();
        foreach (uint id in entityIds)
            if (id != 0) IgnoredEntities.Add(id);
    }

    public static PhysicsHit? Raycast(SourceBrushWorld world, Vector3 origin, Vector3 displacement, uint mask)
    {
        if (IgnoredEntities.Count == 0)
            return world.Raycast(origin, displacement, mask, ignore: 0);
        Vector3 dir = displacement;
        float total = dir.Length();
        if (total < 1e-8f) return null;
        dir /= total;
        Vector3 start = origin;
        float remaining = total;
        for (int pass = 0; pass < MaxPasses && remaining > 1e-5f; pass++)
        {
            var hit = world.Raycast(start, dir * remaining, mask, ignore: 0);
            if (hit is null) return null;
            var h = hit.Value;
            if (!IgnoredEntities.Contains(h.Entity)) return h;
            float advance = MathF.Max(remaining * h.Fraction, 0.001f * SourcePlayer.UnitPerHu);
            start = h.Point + dir * (0.02f * SourcePlayer.UnitPerHu);
            remaining = MathF.Max(0, remaining - advance);
        }
        return null;
    }
}