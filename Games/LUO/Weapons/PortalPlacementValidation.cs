using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

internal static class PortalPlacementValidation
{
    private const float BumpForgivenessHu = 2f;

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
        if (!IsGroundedPlacement(frame))
        {
            error = "portal cannot hang in open air";
            return false;
        }
        error = null;
        return true;
    }

    private static bool IsGroundedPlacement(PortalFrame frame)
    {
        var normal = frame.Normal;
        if (normal.LengthSquared() < 1e-12f) return true;
        normal = Vector3.Normalize(normal);
        if (MathF.Abs(normal.Y) < 0.35f) return true;
        return normal.Y > 0.5f;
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
}