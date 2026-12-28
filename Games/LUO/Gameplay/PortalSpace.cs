using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Character hulls are world-axis aligned. Project their extents into the portal plane.
public static class PortalSpace
{
    // Unity Portal.ApplySourcePortalSize sets the trigger BoxCollider to
    // 64 x 112 x 4 HU. This tests the player hull against that oriented box;
    // placement is gated by any trigger overlap, not by the hull fitting
    // completely inside the visible aperture.
    public static bool OverlapsPlacementTrigger(PortalFrame frame, Vector3 center, Vector3 hullHalf,
        float triggerHalfDepth)
    {
        if (!float.IsFinite(hullHalf.LengthSquared()) ||
            hullHalf.X < 0 || hullHalf.Y < 0 || hullHalf.Z < 0)
            throw new ArgumentOutOfRangeException(nameof(hullHalf));
        if (!float.IsFinite(triggerHalfDepth) || triggerHalfDepth < 0f)
            throw new ArgumentOutOfRangeException(nameof(triggerHalfDepth));

        Span<Vector3> hullAxes = stackalloc Vector3[3]
        {
            Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ
        };
        Span<float> hullExtents = stackalloc float[3]
        {
            hullHalf.X, hullHalf.Y, hullHalf.Z
        };
        Span<Vector3> triggerAxes = stackalloc Vector3[3]
        {
            Vector3.Transform(Vector3.UnitX, frame.Rotation),
            Vector3.Transform(Vector3.UnitY, frame.Rotation),
            frame.Normal
        };
        Span<float> triggerExtents = stackalloc float[3]
        {
            frame.HalfSize.X, frame.HalfSize.Y, triggerHalfDepth
        };
        Vector3 centerDelta = center - frame.Position;

        for (int i = 0; i < 3; i++)
            if (Separates(centerDelta, hullAxes[i], hullAxes, hullExtents, triggerAxes, triggerExtents))
                return false;
        for (int i = 0; i < 3; i++)
            if (Separates(centerDelta, triggerAxes[i], hullAxes, hullExtents, triggerAxes, triggerExtents))
                return false;
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
            if (Separates(centerDelta, Vector3.Cross(hullAxes[i], triggerAxes[j]),
                    hullAxes, hullExtents, triggerAxes, triggerExtents))
                return false;
        return true;
    }

    public static bool Fits(PortalFrame frame, Vector3 center, Vector3 hullHalf)
    {
        if (!float.IsFinite(hullHalf.LengthSquared()) ||
            hullHalf.X < 0 || hullHalf.Y < 0 || hullHalf.Z < 0)
            throw new ArgumentOutOfRangeException(nameof(hullHalf));
        Vector3 local = frame.ToLocal(center);
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float width = Vector3.Dot(Vector3.Abs(right), hullHalf);
        float height = Vector3.Dot(Vector3.Abs(up), hullHalf);
        return MathF.Abs(local.X) + width <= frame.HalfSize.X &&
            MathF.Abs(local.Y) + height <= frame.HalfSize.Y;
    }

    public static bool FitsOriented(PortalFrame frame, Vector3 center, Vector3 half, Quaternion rotation)
    {
        Vector3 local = frame.ToLocal(center);
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        Vector3 x = Vector3.Transform(Vector3.UnitX, rotation);
        Vector3 y = Vector3.Transform(Vector3.UnitY, rotation);
        Vector3 z = Vector3.Transform(Vector3.UnitZ, rotation);
        float Width(Vector3 axis) => MathF.Abs(Vector3.Dot(axis, x)) * half.X +
            MathF.Abs(Vector3.Dot(axis, y)) * half.Y + MathF.Abs(Vector3.Dot(axis, z)) * half.Z;
        return MathF.Abs(local.X) + Width(right) <= frame.HalfSize.X &&
            MathF.Abs(local.Y) + Width(up) <= frame.HalfSize.Y;
    }

    private static bool Separates(Vector3 centerDelta, Vector3 axis,
        ReadOnlySpan<Vector3> hullAxes, ReadOnlySpan<float> hullExtents,
        ReadOnlySpan<Vector3> triggerAxes, ReadOnlySpan<float> triggerExtents)
    {
        float axisLengthSquared = axis.LengthSquared();
        if (axisLengthSquared < 1e-12f) return false;

        float hullRadius = 0f;
        for (int i = 0; i < 3; i++)
            hullRadius += hullExtents[i] * MathF.Abs(Vector3.Dot(axis, hullAxes[i]));
        float triggerRadius = 0f;
        for (int i = 0; i < 3; i++)
            triggerRadius += triggerExtents[i] * MathF.Abs(Vector3.Dot(axis, triggerAxes[i]));

        return MathF.Abs(Vector3.Dot(centerDelta, axis)) > hullRadius + triggerRadius;
    }

    public static bool TryCross(PortalLink link, Vector3 fromCenter, Vector3 toCenter,
        Vector3 hullHalf, out PortalCrossing crossing)
    {
        crossing = default;
        float a = link.Entry.SignedDistance(fromCenter), b = link.Entry.SignedDistance(toCenter);
        if (a < -1e-6f || b > 0 || a - b <= 1e-8f) return false;
        float fraction = Math.Clamp(a / (a - b), 0, 1);
        Vector3 point = Vector3.Lerp(fromCenter, toCenter, fraction);
        Vector3 exit = link.MapPoint(point);
        if (!Fits(link.Entry, point, hullHalf) || !Fits(link.Exit, exit, hullHalf)) return false;
        crossing = new(fraction, point, exit, link.MapDirection(toCenter - point));
        return true;
    }
}
