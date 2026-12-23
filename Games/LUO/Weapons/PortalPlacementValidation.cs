using System.Linq;
using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

internal static class PortalPlacementValidation
{
    private const float BumpForgivenessHu = 2f;
    private const float PortalHalfDepthHu = 2f;
    private const float FloorSnapHu = 1.5f;

    public static bool TryAdjustAndValidate(IHullQuery world, ref PortalFrame frame, uint hostEntity, uint mask,
        out string? error)
    {
        if (!OverhangPointsOnSurface(world, frame, hostEntity, mask, out error))
        {
            if (!TrySlideOnSurface(world, ref frame, hostEntity, mask))
            {
                error ??= "no surface under the whole rectangle";
                return false;
            }
            if (!OverhangPointsOnSurface(world, frame, hostEntity, mask, out error))
                return false;
        }
        FixIntersects(world, ref frame, mask);
        ApplySourceFloorSnap(world, ref frame, mask);
        if (!CheckOverlapClear(world, frame, mask))
        {
            error = "portal volume intersects solid geometry";
            return false;
        }
        error = null;
        return true;
    }

    private static bool OverhangPointsOnSurface(IHullQuery world, PortalFrame frame, uint hostEntity, uint mask,
        out string? error)
    {
        error = null;
        float forgiveness = BumpForgivenessHu * SourcePlayer.UnitPerHu;
        float inset = forgiveness * 1.1f;
        float x = MathF.Max(1e-4f, frame.HalfSize.X - inset);
        float y = MathF.Max(1e-4f, frame.HalfSize.Y - inset);
        ReadOnlySpan<Vector3> locals =
        [
            Vector3.Zero,
            new(-x, y, 0),
            new(x, y, 0),
            new(-x, -y, 0),
            new(x, -y, 0),
        ];
        var forward = Vector3.Transform(Vector3.UnitZ, frame.Rotation);
        foreach (var local in locals)
        {
            var point = frame.Position + Vector3.Transform(local, frame.Rotation);
            var origin = point - forward * forgiveness;
            var hit = world.Raycast(origin, forward * (forgiveness * 2f), mask, ignore: 0);
            if (hit is null || hit.Value.Entity != hostEntity)
            {
                error = "surface does not support the portal rectangle";
                return false;
            }
        }
        return true;
    }

    private static bool TrySlideOnSurface(IHullQuery world, ref PortalFrame frame, uint hostEntity, uint mask)
    {
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        Vector3 original = frame.Position;
        float best = float.PositiveInfinity;
        Vector3 bestPos = original;
        ReadOnlySpan<Vector3> dirs = [up, -up, right, -right];
        ReadOnlySpan<float> limits = [frame.HalfSize.Y, frame.HalfSize.Y, frame.HalfSize.X, frame.HalfSize.X];
        for (int d = 0; d < dirs.Length; d++)
        {
            for (int step = 1; step <= 16; step++)
            {
                float distance = limits[d] * step / 16f;
                if (distance >= best) break;
                var candidate = original + dirs[d] * distance;
                var trial = new PortalFrame(candidate, frame.Rotation, frame.HalfSize);
                if (!OverhangPointsOnSurface(world, trial, hostEntity, mask, out _))
                    continue;
                best = distance;
                bestPos = candidate;
                break;
            }
        }
        if (best >= float.PositiveInfinity) return false;
        frame = new PortalFrame(bestPos, frame.Rotation, frame.HalfSize);
        return true;
    }

    private static void FixIntersects(IHullQuery world, ref PortalFrame frame, uint mask)
    {
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, frame.Rotation);
        ReadOnlySpan<Vector3> dirs = [right, -right, up, -up];
        ReadOnlySpan<float> dists = [frame.HalfSize.X, frame.HalfSize.X, frame.HalfSize.Y, frame.HalfSize.Y];
        Vector3 position = frame.Position;
        for (int i = 0; i < dirs.Length; i++)
        {
            var origin = position - forward * 0.1f;
            var hit = world.Raycast(origin, dirs[i] * dists[i], mask, ignore: 0);
            if (hit is null) continue;
            float traveled = hit.Value.Fraction * dists[i];
            position += dirs[i] * (traveled - dists[i]);
        }
        frame = new PortalFrame(position, frame.Rotation, frame.HalfSize);
    }

    private static void ApplySourceFloorSnap(IHullQuery world, ref PortalFrame frame, uint mask)
    {
        var up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        if (Vector3.Dot(up, Vector3.UnitY) <= 0.7f) return;
        float smallForward = 0.05f * SourcePlayer.UnitPerHu;
        float halfHeight = frame.HalfSize.Y;
        var forward = Vector3.Transform(Vector3.UnitZ, frame.Rotation);
        var origin = frame.Position - forward * smallForward;
        float probeDistance = halfHeight + FloorSnapHu * SourcePlayer.UnitPerHu;
        var floor = world.Raycast(origin, -up * probeDistance, mask, ignore: 0);
        if (floor is null) return;
        float verifyDistance = halfHeight - 0.1f * SourcePlayer.UnitPerHu;
        if (verifyDistance > 0 &&
            world.Raycast(origin, -up * verifyDistance, mask, ignore: 0) is not null)
            return;
        var snapped = floor.Value.Point + up * halfHeight + forward * smallForward;
        frame = new PortalFrame(snapped, frame.Rotation, frame.HalfSize);
    }

    private static bool CheckOverlapClear(IHullQuery world, PortalFrame frame, uint mask)
    {
        float forgiveness = BumpForgivenessHu * SourcePlayer.UnitPerHu;
        float halfDepth = PortalHalfDepthHu * SourcePlayer.UnitPerHu;
        var half = new Vector3(
            MathF.Max(1e-4f, frame.HalfSize.X - forgiveness),
            MathF.Max(1e-4f, frame.HalfSize.Y - forgiveness),
            halfDepth);
        var forward = Vector3.Transform(Vector3.UnitZ, frame.Rotation);
        var center = frame.Position - forward * (halfDepth * 2f);
        return world.OverlapBox(center, half, frame.Rotation, mask)
            .All(h => h.Penetration <= 0.0015f);
    }
}