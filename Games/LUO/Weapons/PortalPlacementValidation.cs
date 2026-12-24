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
    private const float SourcePlayerHalfWidthHu = 16f;
    private const float SourcePlayerHalfHeightHu = 36f;
    private const float SourcePlayerDuckHalfHeightHu = 27f;
    private const float SourceShallowSurfaceDot = 0.707f;

    public static bool TryAdjustAndValidate(IHullQuery world, ref PortalFrame frame, uint hostEntity, uint mask,
        Vector3 shotPosition, PortalFrame? otherPortal, out string? error)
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

        // Unity Portal.cs:905-910: reject if slide exceeded half-diagonal of portal rectangle.
        float maxBumpSq = (MathF.Pow(2f * frame.HalfSize.X, 2f) + MathF.Pow(2f * frame.HalfSize.Y, 2f)) * 0.5f;
        if (Vector3.DistanceSquared(frame.Position, shotPosition) > maxBumpSq)
        {
            error = "portal slid too far from shot position";
            return false;
        }

        // Unity Portal.cs:932-956: CheckOverlap + CheckBackClearance with TrySlideOutOfOverlap fallback (no otherPortal rejection).
        if ((!CheckOverlapClear(world, frame, hostEntity, mask) ||
             !CheckBackClearance(world, frame, hostEntity, mask) ||
             !CheckOtherPortalOverlap(frame, otherPortal)) &&
            !TrySlideOutOfOverlap(world, ref frame, hostEntity, mask, otherPortal))
        {
            error = "overlap or back clearance blocked";
            return false;
        }
        error = null;
        return true;
    }

    // Unity Portal.CheckOverlap's overlap query also sees the OTHER portal's
    // own trigger collider, so two apertures can never be placed overlapping.
    // The desktop portals have no colliders; test the aperture rectangles
    // directly (both may be yawed on the same host — project each frame's
    // extents onto the other's axes).
    private static bool CheckOtherPortalOverlap(PortalFrame frame, PortalFrame? otherPortal)
    {
        if (otherPortal is not { } other) return false;
        if ((other.Position - frame.Position).LengthSquared() > 25f) return false;
        return !AreAperturesOverlapping(frame, other);
    }

    internal static bool AreAperturesOverlapping(PortalFrame a, PortalFrame b)
    {
        Vector3 delta = b.Position - a.Position;
        Vector3 aRight = Vector3.Transform(Vector3.UnitX, a.Rotation);
        Vector3 aUp = Vector3.Transform(Vector3.UnitY, a.Rotation);
        Vector3 bRight = Vector3.Transform(Vector3.UnitX, b.Rotation);
        Vector3 bUp = Vector3.Transform(Vector3.UnitY, b.Rotation);
        float bExtentOnARight = MathF.Abs(Vector3.Dot(bRight, aRight)) * b.HalfSize.X +
            MathF.Abs(Vector3.Dot(bUp, aRight)) * b.HalfSize.Y;
        float bExtentOnAUp = MathF.Abs(Vector3.Dot(bRight, aUp)) * b.HalfSize.X +
            MathF.Abs(Vector3.Dot(bUp, aUp)) * b.HalfSize.Y;
        bool overlap = MathF.Abs(Vector3.Dot(delta, aRight)) < a.HalfSize.X + bExtentOnARight &&
            MathF.Abs(Vector3.Dot(delta, aUp)) < a.HalfSize.Y + bExtentOnAUp;
        if (!overlap) return false;
        // Confirm on B's axes too (a slanted overlap can pass A's box but miss B's).
        float aExtentOnBRight = MathF.Abs(Vector3.Dot(aRight, bRight)) * a.HalfSize.X +
            MathF.Abs(Vector3.Dot(aUp, bRight)) * a.HalfSize.Y;
        float aExtentOnBUp = MathF.Abs(Vector3.Dot(aRight, bUp)) * a.HalfSize.X +
            MathF.Abs(Vector3.Dot(aUp, bUp)) * a.HalfSize.Y;
        return MathF.Abs(Vector3.Dot(delta, bRight)) < b.HalfSize.X + aExtentOnBRight &&
            MathF.Abs(Vector3.Dot(delta, bUp)) < b.HalfSize.Y + aExtentOnBUp;
    }

    // Unity Portal.cs:1343-1426 CheckBackClearance (duck 27 HU on shallow surfaces >= 0.707, standing 36 HU otherwise).
    private static bool CheckBackClearance(IHullQuery world, PortalFrame frame, uint hostEntity, uint mask)
    {
        Vector3 normal = frame.Normal;
        if (normal.LengthSquared() < 1e-6f) return true;
        normal = Vector3.Normalize(normal);
        float halfHeightHu = MathF.Abs(normal.Y) >= SourceShallowSurfaceDot
            ? SourcePlayerDuckHalfHeightHu
            : SourcePlayerHalfHeightHu;
        float sinkHu = MathF.Abs(normal.X) * SourcePlayerHalfWidthHu +
            MathF.Abs(normal.Y) * halfHeightHu +
            MathF.Abs(normal.Z) * SourcePlayerHalfWidthHu;
        float recess = (sinkHu + PortalHalfDepthHu + BumpForgivenessHu) * SourcePlayer.UnitPerHu;
        var extents = new Vector3(
            SourcePlayerHalfWidthHu * SourcePlayer.UnitPerHu,
            halfHeightHu * SourcePlayer.UnitPerHu,
            recess * 0.5f);
        Vector3 center = frame.Position - normal * (recess * 0.5f);
        // Unity Portal.cs:1383 uses Physics.AllLayers (uint.MaxValue) so non-portalable walls behind the host still block.
        return world.OverlapBox(center, extents, frame.Rotation, uint.MaxValue)
            .All(h => h.Entity == hostEntity || h.Penetration <= 0.0015f);
    }

    // Unity Portal.cs:1443-1493 TrySlideOutOfOverlap — 4 cardinal directions, 8 steps, stepSize = Max(halfX, halfY) / 8.
    private static bool TrySlideOutOfOverlap(IHullQuery world, ref PortalFrame frame, uint hostEntity, uint mask,
        PortalFrame? otherPortal)
    {
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        Vector3 originalPosition = frame.Position;
        ReadOnlySpan<Vector3> directions = [up, -up, right, -right];
        const int steps = 8;
        float stepSize = MathF.Max(frame.HalfSize.X, frame.HalfSize.Y) / steps;
        for (int step = 1; step <= steps; step++)
        {
            for (int d = 0; d < directions.Length; d++)
            {
                var trial = new PortalFrame(originalPosition + directions[d] * (stepSize * step), frame.Rotation, frame.HalfSize);
                if (!OverhangPointsOnSurface(world, trial, hostEntity, mask, out _)) continue;
                if (!CheckOverlapClear(world, trial, hostEntity, mask)) continue;
                if (!CheckBackClearance(world, trial, hostEntity, mask)) continue;
                if (CheckOtherPortalOverlap(trial, otherPortal)) continue;
                frame = trial;
                return true;
            }
        }
        return false;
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
        var normal = frame.Normal;
        var inward = -normal;
        foreach (var local in locals)
        {
            var point = frame.Position + Vector3.Transform(local, frame.Rotation);
            var origin = point + normal * forgiveness;
            var hit = world.Raycast(origin, inward * (forgiveness * 2f), mask, ignore: 0);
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
        Vector3 normal = frame.Normal;
        ReadOnlySpan<Vector3> dirs = [right, -right, up, -up];
        ReadOnlySpan<float> dists = [frame.HalfSize.X, frame.HalfSize.X, frame.HalfSize.Y, frame.HalfSize.Y];
        Vector3 position = frame.Position;
        for (int i = 0; i < dirs.Length; i++)
        {
            var origin = position + normal * 0.1f;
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
        var normal = frame.Normal;
        var origin = frame.Position + normal * smallForward;
        float probeDistance = halfHeight + FloorSnapHu * SourcePlayer.UnitPerHu;
        var floor = world.Raycast(origin, -up * probeDistance, mask, ignore: 0);
        if (floor is null) return;
        float verifyDistance = halfHeight - 0.1f * SourcePlayer.UnitPerHu;
        if (verifyDistance > 0 &&
            world.Raycast(origin, -up * verifyDistance, mask, ignore: 0) is not null)
            return;
        var snapped = floor.Value.Point + up * halfHeight - normal * smallForward;
        frame = new PortalFrame(snapped, frame.Rotation, frame.HalfSize);
    }

    // Unity Portal.cs:1265-1325: OverlapBox in front of the plate (skipping host) + 4 corner rays into the uncarved host wall.
    private static bool CheckOverlapClear(IHullQuery world, PortalFrame frame, uint hostEntity, uint mask)
    {
        float forgiveness = BumpForgivenessHu * SourcePlayer.UnitPerHu;
        float halfDepth = PortalHalfDepthHu * SourcePlayer.UnitPerHu;
        float halfX = MathF.Max(1e-4f, frame.HalfSize.X - forgiveness);
        float halfY = MathF.Max(1e-4f, frame.HalfSize.Y - forgiveness);
        var half = new Vector3(halfX, halfY, halfDepth);
        var normal = frame.Normal;
        var center = frame.Position + normal * (halfDepth * 2f);
        if (!world.OverlapBox(center, half, frame.Rotation, mask)
                .All(h => h.Entity == hostEntity || h.Penetration <= 0.0015f))
            return false;

        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        Vector3 portalFront = frame.Position + normal * halfDepth;
        Vector3 wallProbe = -normal * (halfDepth * 2f);
        ReadOnlySpan<Vector3> corners =
        [
            portalFront - right * frame.HalfSize.X - up * frame.HalfSize.Y,
            portalFront - right * frame.HalfSize.X + up * frame.HalfSize.Y,
            portalFront + right * frame.HalfSize.X - up * frame.HalfSize.Y,
            portalFront + right * frame.HalfSize.X + up * frame.HalfSize.Y,
        ];
        for (int i = 0; i < corners.Length; i++)
        {
            var hit = world.Raycast(corners[i], wallProbe, mask, ignore: 0);
            if (hit is null || hit.Value.Entity != hostEntity)
                return false;
        }
        return true;
    }
}