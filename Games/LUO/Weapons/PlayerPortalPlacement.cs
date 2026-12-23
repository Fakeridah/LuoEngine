using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Runtime pair for Unity <c>PortalPlacement</c> / <c>Portal.cs</c> HU aperture.</summary>
public sealed class PlayerPortalPlacement
{
    public const uint BluePortalId = 90_001;
    public const uint OrangePortalId = 90_002;
    public const uint PlacementMask = uint.MaxValue & ~(1u << 2);

    private static readonly Vector4 BlueTint = new(.2f, .5f, 1f, 1f);
    private static readonly Vector4 OrangeTint = new(1f, .55f, .12f, 1f);

    private PortalFrame? blue;
    private PortalFrame? orange;
    private uint blueSurface;
    private uint orangeSurface;
    private bool bluePlaceEnabled = true;
    private bool orangePlaceEnabled = true;

    public bool BluePlaced => blue != null;
    public bool OrangePlaced => orange != null;
    public bool PairActive { get; set; } = true;
    public bool GunActive { get; set; } = true;

    public Vector4 GetColour(int portalIndex) => portalIndex == 0 ? BlueTint : OrangeTint;

    public void SetPortalPlaced(int portalIndex, bool placed)
    {
        if (portalIndex == 0 && !placed) blue = null;
        if (portalIndex == 1 && !placed) orange = null;
    }

    public bool CanPlace(int portalIndex) => portalIndex switch
    {
        0 => bluePlaceEnabled,
        1 => orangePlaceEnabled,
        _ => false,
    };

    public void UpdatePlacementGates(SourcePlayer player)
    {
        var half = new Vector3(SourcePlayer.Radius, player.Height * 0.5f, SourcePlayer.Radius);
        var center = player.Feet + player.Up * half.Y;
        bluePlaceEnabled = blue is not { } b || !PortalSpace.Fits(b, center, half);
        orangePlaceEnabled = orange is not { } o || !PortalSpace.Fits(o, center, half);
    }

    public bool TryPlace(IHullQuery world, int portalIndex, in PhysicsHit hit, Quaternion viewRotation, out string? error)
    {
        if (portalIndex is not (0 or 1))
        {
            error = "invalid portal index";
            return false;
        }
        if (!PairActive)
        {
            error = "portal pair is inactive";
            return false;
        }
        if (!GunActive)
        {
            error = "portal gun is inactive";
            return false;
        }
        if (!CanPlace(portalIndex))
        {
            error = "player is inside this portal's trigger";
            return false;
        }
        if (!PortalFrameMath.TryCreate(hit, viewRotation, PortalDimensions.HalfSize, out var frame))
        {
            error = "view direction parallel to surface";
            return false;
        }
        if (!PortalPlacementValidation.TryAdjustAndValidate(world, ref frame, hit.Entity, PlacementMask, out error))
            return false;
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
        var position = hit.Point - portalForward * 0.001f;
        frame = new PortalFrame(position, rotation, halfSize);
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