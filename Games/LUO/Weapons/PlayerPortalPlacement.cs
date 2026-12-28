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
    // Player.prefab:12893 overrides RecursivePortalPair.raycastMask from 4523 to 401.
    // RecursivePortalPair:617,749 keeps Portal.placementMask=256 (layer 8).
    public const uint RaycastMask = 401u;
    public const uint PlacementMask = 1u << 8; // 256
    public const uint QueryMask = RaycastMask | PlacementMask;

    // Player.prefab overrides RecursivePortalPair portal colours: slot 0 is
    // white and slot 1 is black (Unity Portal.GetColour / Crosshair.Start).
    private static readonly Vector4 FirstPortalColour = Vector4.One;
    private static readonly Vector4 SecondPortalColour = new(0f, 0f, 0f, 1f);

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
    private Vector3 blueAttachmentLocalPosition;
    private Quaternion blueAttachmentLocalRotation = Quaternion.Identity;
    private Vector3 orangeAttachmentLocalPosition;
    private Quaternion orangeAttachmentLocalRotation = Quaternion.Identity;
    /// <summary>Set when the last successful place overwrote an already placed gun portal (Unity ClearPortalOccupants).</summary>
    public bool LastPlaceReplacedExisting { get; private set; }

    public bool BluePlaced => blue != null;
    public bool OrangePlaced => orange != null;
    public uint BlueSurfaceId => blueSurface;
    public uint OrangeSurfaceId => orangeSurface;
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
    public void TickVfx(float dt)
    {
        // Unity Portal.Update: Mathf.Lerp(vfx.localScale.x, 1.25f, Time.deltaTime * 10f) whenever vfx exists;
        // after a click reset the scale is 0.01 and must grow even if placement fails.
        float t = Math.Clamp(dt * 10f, 0f, 1f);
        if (BluePlaced || blueVfxScale < 1.25f)
            blueVfxScale += (1.25f - blueVfxScale) * t;
        if (OrangePlaced || orangeVfxScale < 1.25f)
            orangeVfxScale += (1.25f - orangeVfxScale) * t;
    }

    // Unity PortalPlacement.cs:132-133: reset vfx scale on the click itself, before the raycast.
    public void ResetVfxScale(int portalIndex)
    {
        if (portalIndex == 0) blueVfxScale = 0.01f;
        else if (portalIndex == 1) orangeVfxScale = 0.01f;
    }

    public Vector4 GetColour(int portalIndex) => portalIndex == 0 ? FirstPortalColour : SecondPortalColour;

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

    /// <summary>Unity Portal.UpdateAttachmentPose — follow moving host surfaces.</summary>
    public void UpdateAttachmentPoses(IReadOnlyList<SceneObject> objects)
    {
        if (blue is { } blueFrame && TryHost(objects, blueSurface, out var blueHost))
            blue = WorldFrame(blueAttachmentLocalPosition, blueAttachmentLocalRotation, blueHost, blueFrame);
        if (orange is { } orangeFrame && TryHost(objects, orangeSurface, out var orangeHost))
            orange = WorldFrame(orangeAttachmentLocalPosition, orangeAttachmentLocalRotation, orangeHost, orangeFrame);
    }

    public void UpdatePlacementGates(SourcePlayer player)
    {
        // Unity's trigger gate only exists while both linked portals are
        // placed and active (Portal.OnTriggerEnter:673-695). Its box is
        // 64 x 112 x 4 HU, so any player-hull overlap blocks moving that slot.
        if (!PairActive || !BluePlaced || !OrangePlaced)
        {
            bluePlaceEnabled = true;
            orangePlaceEnabled = true;
            return;
        }

        var half = new Vector3(SourcePlayer.Radius, player.Height * 0.5f, SourcePlayer.Radius);
        var center = player.Feet + player.Up * half.Y;
        float triggerHalfDepth = 2f * SourcePlayer.UnitPerHu;
        bluePlaceEnabled = blue is not { } b ||
            !PortalSpace.OverlapsPlacementTrigger(b, center, half, triggerHalfDepth);
        orangePlaceEnabled = orange is not { } o ||
            !PortalSpace.OverlapsPlacementTrigger(o, center, half, triggerHalfDepth);
    }

    public bool TryPlace(IHullQuery world, int portalIndex, in PhysicsHit hit, Quaternion viewRotation,
        IReadOnlyList<SceneObject> sceneObjects, out string? error)
    {
        LastPlaceReplacedExisting = false;
        if (portalIndex is not (0 or 1))
        {
            error = "invalid portal index";
            return false;
        }
        bool replacedExisting = portalIndex == 0 ? BluePlaced : OrangePlaced;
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
        LastPlaceReplacedExisting = replacedExisting;
        if (portalIndex == 0)
        {
            blue = frame;
            blueSurface = hit.Entity;
            blueVfxScale = 0.01f; // Unity PortalPlacement.cs:132-133
            bluePlacementSequence = ++nextPlacementSequence; // Unity Portal.cs:986
            if (TryHost(sceneObjects, hit.Entity, out var host))
                CaptureAttachment(frame, host, out blueAttachmentLocalPosition, out blueAttachmentLocalRotation);
        }
        else
        {
            orange = frame;
            orangeSurface = hit.Entity;
            orangeVfxScale = 0.01f; // Unity PortalPlacement.cs:132-133
            orangePlacementSequence = ++nextPlacementSequence; // Unity Portal.cs:986
            if (TryHost(sceneObjects, hit.Entity, out var host))
                CaptureAttachment(frame, host, out orangeAttachmentLocalPosition, out orangeAttachmentLocalRotation);
        }
        error = null;
        return true;
    }

    private static bool TryHost(IReadOnlyList<SceneObject> objects, uint surfaceId, out SceneObject host)
    {
        foreach (var obj in objects)
        {
            if (obj.Id == surfaceId)
            {
                host = obj;
                return true;
            }
        }
        host = default!;
        return false;
    }

    private static void CaptureAttachment(PortalFrame frame, SceneObject host, out Vector3 localPosition,
        out Quaternion localRotation)
    {
        Quaternion inv = Quaternion.Inverse(host.Rotation);
        Vector3 unrotated = Vector3.Transform(frame.Position - host.Position, inv);
        localPosition = DivideByScale(unrotated, host.Scale);
        localRotation = Quaternion.Normalize(inv * frame.Rotation);
    }

    private static PortalFrame WorldFrame(Vector3 localPosition, Quaternion localRotation, SceneObject host,
        PortalFrame current) =>
        new(host.Position + Vector3.Transform(localPosition * host.Scale, host.Rotation),
            Quaternion.Normalize(host.Rotation * localRotation), current.HalfSize);

    private static Vector3 DivideByScale(Vector3 value, Vector3 scale) => new(
        MathF.Abs(scale.X) > 1e-8f ? value.X / scale.X : 0f,
        MathF.Abs(scale.Y) > 1e-8f ? value.Y / scale.Y : 0f,
        MathF.Abs(scale.Z) > 1e-8f ? value.Z / scale.Z : 0f);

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

        // Unity GetPortalPlaneNormal = hit.normal (outward). Luo PortalFrame +Z matches that axis.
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
