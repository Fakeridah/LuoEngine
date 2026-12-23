using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game.Weapons;

/// <summary>Runtime pair for Unity <c>PortalPlacement</c> (two reciprocal apertures).</summary>
public sealed class PlayerPortalPlacement
{
    public const uint BluePortalId = 90_001;
    public const uint OrangePortalId = 90_002;
    public static readonly Vector2 DefaultHalfSize = new(0.7f, 1.2f);

    private PortalFrame? blue;
    private PortalFrame? orange;
    private uint blueSurface;
    private uint orangeSurface;

    public bool TryPlace(int portalIndex, in PhysicsHit hit, Quaternion viewRotation, out string? error)
    {
        if (portalIndex is not (0 or 1))
        {
            error = "invalid portal index";
            return false;
        }
        if (!PortalFrameMath.TryCreate(hit, viewRotation, DefaultHalfSize, out var frame))
        {
            error = "view direction parallel to surface";
            return false;
        }
        if (portalIndex == 0)
        {
            blue = frame;
            blueSurface = hit.Entity;
        }
        else
        {
            orange = frame;
            orangeSurface = hit.Entity;
        }
        error = null;
        return true;
    }

    public PortalPassage? BuildPassage()
    {
        if (blue is not { } entry || orange is not { } exit) return null;
        var sideBlue = new PortalSide(BluePortalId, blueSurface, entry);
        var sideOrange = new PortalSide(OrangePortalId, orangeSurface, exit);
        return new PortalPassage(sideBlue, sideOrange, new PortalLink(entry, exit));
    }
}

internal static class PortalFrameMath
{
    internal static bool TryCreate(in PhysicsHit hit, Quaternion viewRotation, Vector2 halfSize, out PortalFrame frame)
    {
        var normal = hit.Normal;
        if (normal.LengthSquared() < 1e-12f) normal = Vector3.UnitY;
        else normal = Vector3.Normalize(normal);

        var portalForward = -normal;
        var viewRight = Vector3.Transform(Vector3.UnitX, viewRotation);
        var portalRight = viewRight - normal * Vector3.Dot(viewRight, normal);
        if (portalRight.LengthSquared() < 1e-8f)
        {
            var viewUp = Vector3.Transform(Vector3.UnitY, viewRotation);
            portalRight = viewUp - normal * Vector3.Dot(viewUp, normal);
        }
        if (portalRight.LengthSquared() < 1e-8f)
        {
            frame = default;
            return false;
        }
        portalRight = Vector3.Normalize(portalRight);
        var portalUp = Vector3.Normalize(Vector3.Cross(portalForward, portalRight));
        var rotation = LookRotation(portalForward, portalUp);
        frame = new PortalFrame(hit.Point, rotation, halfSize);
        return true;
    }

    private static Quaternion LookRotation(Vector3 forward, Vector3 up)
    {
        forward = Vector3.Normalize(forward);
        var right = Vector3.Normalize(Vector3.Cross(up, forward));
        up = Vector3.Cross(forward, right);
        var m = new Matrix4x4(
            right.X, right.Y, right.Z, 0,
            up.X, up.Y, up.Z, 0,
            forward.X, forward.Y, forward.Z, 0,
            0, 0, 0, 1);
        return Quaternion.CreateFromRotationMatrix(m);
    }
}