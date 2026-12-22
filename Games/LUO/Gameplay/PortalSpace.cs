using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Character hulls are world-axis aligned. Project their extents into the portal plane.
public static class PortalSpace
{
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
