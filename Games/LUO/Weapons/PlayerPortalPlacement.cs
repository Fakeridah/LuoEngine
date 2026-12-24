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
    // Unity RecursivePortalPair.prefab:377 raycastMask=4523, :617,749 Portal.placementMask=256 (layer 8).
    public const uint RaycastMask = 4523u;
    public const uint PlacementMask = 1u << 8; // 256
    public const uint QueryMask = RaycastMask | PlacementMask;

    private static readonly Vector4 BlueTint = new(.2f, .5f, 1f, 1f);
    private static readonly Vector4 OrangeTint = new(1f, .55f, .12f, 1f);

    private PortalFrame? blue;
    private PortalFrame? orange;
    private uint blueSurface;
    private uint orangeSurface;
    private bool bluePlaceEnabled = true;
    private bool orangePlaceEnabled = true;
    private float blueVfxScale = 1.25f;
    private float orangeVfxScale = 1.25f;
    private long nextPlacementSequence;
    private long bluePlacementSequence;
    private long orangePlacementSequence;

    public bool BluePlaced => blue != null;
    public bool OrangePlaced => orange != null;
    // Unity Portal.cs:375-377 — aperture waits until both vfx scales exceed 1.2 (vfx null => always open).
    public bool ArePortalRenderersReady =>
        BluePlaced && OrangePlaced && blueVfxScale > 1.2f && orangeVfxScale > 1.2f;
    public bool PairActive { get; set; } = true;
    public bool GunActive { get; set; } = true;
    // Unity Portal.PlacementSequence / RecursivePortalCamera.GetCoincidentFrontPortalIndex (tie-break = 1).
    public int LastPlacedPortalIndex =>
        bluePlacementSequence != orangePlacementSequence
            ? (bluePlacementSequence > orangePlacementSequence ? 0 : 1)
            : 1;
    public long GetPlacementSequence(int portalIndex) => portalIndex == 0 ? bluePlacementSequence : orangePlacementSequence;

    // Unity Portal.cs:381 Mathf.Lerp(vfx.localScale.x, 1.25f, Time.deltaTime * 10f).
    // Exponential form is identical for small dt and does not snap to 1.25 on a slow frame
    // (Unity's Mathf.Lerp clamps t to 1, so dt >= 0.1 would skip the entire grow animation).
    public void TickVfx(float dt)
    {
        float t = 1f - MathF.Exp(-dt * 10f);
        if (BluePlaced) blueVfxScale += (1.25f - blueVfxScale) * t;
        if (OrangePlaced) orangeVfxScale += (1.25f - orangeVfxScale) * t;
    }

    // Unity PortalPlacement.cs:132-133: reset vfx scale on the click itself, before the raycast.
    public void ResetVfxScale(int portalIndex)
    {
        if (portalIndex == 0) blueVfxScale = 0.01f;
        else if (portalIndex == 1) orangeVfxScale = 0.01f;
    }

    public Vector4 GetColour(int portalIndex) => portalIndex == 0 ? BlueTint : OrangeTint;

    // Unity Player.prefab portalWhite / portalBlack under Portal.vfx, scaled by Portal.cs FixedUpdate.
    public float VfxScale(uint portalId) =>
        portalId is BluePortalId or 11 ? blueVfxScale : orangeVfxScale;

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
        Vector3 shotPosition = hit.Point;
        // Unity Portal.BeginPlacementProbe: entire validation chain probes uncarved authored walls.
        IHullQuery validationWorld = world is SourceBrushWorld sbw ? sbw.AsUncarvedQuery() : world;
        if (!PortalPlacementValidation.TryAdjustAndValidate(validationWorld, ref frame, hit.Entity, PlacementMask,
                shotPosition, out error))
            return false;
        if (portalIndex == 0)
        {
            blue = frame;
            blueSurface = hit.Entity;
            blueVfxScale = 0.01f; // Unity PortalPlacement.cs:132-133
            bluePlacementSequence = ++nextPlacementSequence; // Unity Portal.cs:986
        }
        else
        {
            orange = frame;
            orangeSurface = hit.Entity;
            orangeVfxScale = 0.01f; // Unity PortalPlacement.cs:132-133
            orangePlacementSequence = ++nextPlacementSequence; // Unity Portal.cs:986
        }
        error = null;
        return true;
    }

    public IReadOnlyList<PortalPassage> BuildPassages()
    {
        if (blue is not { } entry || orange is not { } exit) return Array.Empty<PortalPassage>();
        var sideBlue = new PortalSide(BluePortalId, blueSurface, entry);
        var sideOrange = new PortalSide(OrangePortalId, orangeSurface, exit);
        return
        [
            new PortalPassage(sideBlue, sideOrange, new PortalLink(entry, exit)),
            new PortalPassage(sideOrange, sideBlue, new PortalLink(exit, entry)),
        ];
    }

    public IReadOnlyList<PortalSide> GetUnpairedSides()
    {
        if (blue is not null && orange is not null) return Array.Empty<PortalSide>();
        if (blue is { } b) return [new PortalSide(BluePortalId, blueSurface, b)];
        if (orange is { } o) return [new PortalSide(OrangePortalId, orangeSurface, o)];
        return Array.Empty<PortalSide>();
    }
}

internal static class PortalFrameMath
{
    internal static bool TryCreate(in PhysicsHit hit, Quaternion viewRotation, Vector2 halfSize, out PortalFrame frame)
    {
        var normal = hit.Normal;
        if (normal.LengthSquared() < 1e-12f) normal = Vector3.UnitY;
        else normal = Vector3.Normalize(normal);

        // Match Unity PortalPlacement.cs:185-201: project camera right (fallback up) onto hit.Normal.
        // SpatialPortal.PortalFrame uses local +Z = outward normal (+hit.Normal), so portalUp = Cross(portalRight, normal).
        var viewRight = Vector3.Transform(Vector3.UnitX, viewRotation);
        var portalRight = viewRight - normal * Vector3.Dot(viewRight, normal);
        if (portalRight.LengthSquared() < 1e-4f)
        {
            var viewUp = Vector3.Transform(Vector3.UnitY, viewRotation);
            portalRight = viewUp - normal * Vector3.Dot(viewUp, normal);
        }
        if (portalRight.LengthSquared() < 1e-4f)
        {
            frame = default;
            return false;
        }
        portalRight = Vector3.Normalize(portalRight);
        var portalUp = Vector3.Normalize(Vector3.Cross(portalRight, normal));
        var rotation = LookRotation(normal, portalUp);
        var position = hit.Point + normal * 0.001f;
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