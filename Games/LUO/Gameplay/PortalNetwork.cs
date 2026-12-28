using System.Globalization;
using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public sealed record PortalSide(uint Id, uint SurfaceId, PortalFrame Frame);
public sealed record PortalPassage(PortalSide Entry, PortalSide Exit, PortalLink Link)
{
    /// <summary>
    /// All paired portals (wall, floor, ceiling, ramp) support player and beam traversal, matching Unity <c>Portal.cs</c>.
    /// </summary>
    public bool SupportsPlayer => true;
}

// Portals are paired, scene-authored apertures on static collision surfaces.
public sealed class PortalNetwork
{
    public const uint WeaponBlueId = 90_001;
    public const uint WeaponOrangeId = 90_002;
    private const float RemoteStartSolidEpsilon = 0.0001f; // Unity Portal.cs:128

    public static bool IsWeaponPortal(uint portalId) =>
        portalId is WeaponBlueId or WeaponOrangeId;

    private readonly List<PortalPassage> passages = [];
    private readonly List<PortalCarvedHost> carvedHosts = [];
    private readonly HashSet<uint> carvedHostEntities = [];
    private readonly Dictionary<uint, PortalColorSources> portalColors = new();
    public IReadOnlyList<PortalPassage> Passages => passages;
    public bool Any => passages.Count != 0;
    internal LayerTagSettings? LayerTags { get; set; }

    // Unity Player.prefab:11624-11662 (portalColour overrides on RecursivePortalPair),
    // RecursivePortalPair.prefab:613/745 + BasicPortal/PortalOutline.mat:85 (white),
    // BasicPortal/PortalOutline 1.mat:85 (black).
    private static readonly PortalColorSources WeaponBlueColors = new()
    {
        PortalColour = new(1f, 1f, 1f, 1f),
        HasOutlineMaterialProperty = true,
        OutlineColour = new(1f, 1f, 1f, 1f),
    };
    private static readonly PortalColorSources WeaponOrangeColors = new()
    {
        PortalColour = new(0f, 0f, 0f, 1f),
        HasOutlineMaterialProperty = true,
        OutlineColour = new(0f, 0f, 0f, 1f),
    };

    /// <summary>Unity Portal.GetOverlapMaterialColor for the requested portal id.</summary>
    public Vector4 GetOverlapMaterialColor(uint portalId) =>
        (portalColors.TryGetValue(portalId, out var sources)
            ? sources
            : default).GetOverlapMaterialColor(PortalColorSources.UnityFallback);

    public void AttachCarvedHosts(IReadOnlyList<PortalCarvedHost> hosts)
    {
        carvedHosts.Clear();
        carvedHostEntities.Clear();
        if (hosts is not { Count: > 0 }) return;
        carvedHosts.AddRange(hosts);
        foreach (var host in hosts) carvedHostEntities.Add(host.HostEntityId);
    }

    public PortalNetwork(IEnumerable<SceneObject> objects, IReadOnlyList<PortalPassage>? additionalPassages = null,
        LayerTagSettings? layerTags = null)
    {
        LayerTags = layerTags;
        portalColors[WeaponBlueId] = WeaponBlueColors;
        portalColors[WeaponOrangeId] = WeaponOrangeColors;
        var all = objects.ToDictionary(o => o.Id);
        var markers = all.Values.Where(o => o.Role == "portal").OrderBy(o => o.Id).ToArray();
        if (markers.Length == 0)
        {
            if (additionalPassages is { Count: > 0 })
                passages.AddRange(additionalPassages);
            return;
        }
        var sides = new Dictionary<uint, PortalSide>();
        var targets = new Dictionary<uint, uint>();
        foreach (var marker in markers)
        {
            if (marker.Id == 0 || marker.Collider != null)
                throw new InvalidDataException($"Portal {marker.Id} must be a non-colliding marker.");
            uint Id(string key)
            {
                if (!uint.TryParse(marker.Properties.GetValueOrDefault(key), NumberStyles.None,
                    CultureInfo.InvariantCulture, out uint value) || value == 0)
                    throw new InvalidDataException($"Portal {marker.Id} needs a valid {key}.");
                return value;
            }
            float Size(string key)
            {
                if (!float.TryParse(marker.Properties.GetValueOrDefault(key), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value) || value <= 0)
                    throw new InvalidDataException($"Portal {marker.Id} needs a positive {key}.");
                return value;
            }
            uint surface = Id("surfaceId");
            if (!all.TryGetValue(surface, out var host) || host.Role == "portal" ||
                host.Collider is not { Sensor: false, Motion: MotionKind.Static, Kind: not ShapeKind.None })
                throw new InvalidDataException($"Portal {marker.Id} requires a static solid surface.");
            var frame = new PortalFrame(marker.Position, marker.Rotation, new(Size("halfWidth"), Size("halfHeight")));
            sides.Add(marker.Id, new(marker.Id, surface, frame));
            targets.Add(marker.Id, Id("targetId"));
            portalColors[marker.Id] = PortalColorSources.FromSceneObject(marker);
        }
        foreach (var side in sides.Values)
        {
            if (!sides.TryGetValue(targets[side.Id], out var exit) || exit.Id == side.Id ||
                targets[exit.Id] != side.Id)
                throw new InvalidDataException($"Portal {side.Id} requires a reciprocal target.");
            passages.Add(new(side, exit, new PortalLink(side.Frame, exit.Frame)));
        }
        if (additionalPassages is { Count: > 0 })
            passages.AddRange(additionalPassages);
    }

    /// <summary>Unity keeps level portals and mutates gun pair passages in place (no full scene re-scan).</summary>
    public void ReplaceWeaponPassages(IReadOnlyList<PortalPassage> weaponPassages)
    {
        passages.RemoveAll(p => IsWeaponPortal(p.Entry.Id) || IsWeaponPortal(p.Exit.Id));
        if (weaponPassages is { Count: > 0 })
            passages.AddRange(weaponPassages);
    }

    public bool HasWeaponPassages()
    {
        foreach (var passage in passages)
            if (IsWeaponPortal(passage.Entry.Id) || IsWeaponPortal(passage.Exit.Id))
                return true;
        return false;
    }

    /// <summary>Unity RecursivePortalCamera: portal RTs render only when both gun portals are placed.</summary>
    public bool WeaponGunPairReady()
    {
        bool hasBlue = false, hasOrange = false;
        foreach (var passage in passages)
        {
            if (passage.Entry.Id == WeaponBlueId) hasBlue = true;
            if (passage.Exit.Id == WeaponBlueId) hasBlue = true;
            if (passage.Entry.Id == WeaponOrangeId) hasOrange = true;
            if (passage.Exit.Id == WeaponOrangeId) hasOrange = true;
        }
        return hasBlue && hasOrange;
    }

    /// <summary>Blue/orange reciprocal weapon passages (Unity RecursivePortalPair), independent of level portals.</summary>
    public bool TryGetWeaponReciprocalPassages(
        out PortalPassage blueEntry,
        out PortalPassage orangeEntry)
    {
        var weapon = passages.Where(p => IsWeaponPortal(p.Entry.Id)).ToList();
        if (!TryGetReciprocalPair(weapon, out blueEntry, out orangeEntry)) return false;
        return blueEntry.Entry.Id == WeaponBlueId && orangeEntry.Entry.Id == WeaponOrangeId;
    }

    /// <summary>Two passages whose entries are each other's exits (Unity fixed pair / RecursivePortalPair).</summary>
    public static bool TryGetReciprocalPair(
        IReadOnlyList<PortalPassage> subset,
        out PortalPassage passageA,
        out PortalPassage passageB)
    {
        passageA = null!;
        passageB = null!;
        foreach (var a in subset)
        {
            foreach (var b in subset)
            {
                if (a.Entry.Id == b.Exit.Id && b.Entry.Id == a.Exit.Id && a.Entry.Id != b.Entry.Id)
                {
                    passageA = a;
                    passageB = b;
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Unity: one RecursivePortalCamera per reciprocal pair — not a multi-portal passage graph.</summary>
    public static List<(PortalPassage Slot0Entry, PortalPassage Slot1Entry)> EnumerateReciprocalPairs(
        IReadOnlyList<PortalPassage> subset)
    {
        var pairs = new List<(PortalPassage, PortalPassage)>();
        var consumed = new HashSet<uint>();
        foreach (var a in subset)
        {
            if (consumed.Contains(a.Entry.Id)) continue;
            foreach (var b in subset)
            {
                if (a.Entry.Id == b.Exit.Id && b.Entry.Id == a.Exit.Id && a.Entry.Id != b.Entry.Id)
                {
                    consumed.Add(a.Entry.Id);
                    consumed.Add(b.Entry.Id);
                    pairs.Add(a.Entry.Id < b.Entry.Id ? (a, b) : (b, a));
                    break;
                }
            }
        }
        return pairs;
    }

    private static (Vector3 Half, Quaternion Rotation) MapHull(PortalLink link, Vector3 half)
    {
        Vector3 x = link.MapDirection(Vector3.UnitX), y = link.MapDirection(Vector3.UnitY), z = link.MapDirection(Vector3.UnitZ);
        static bool Cardinal(Vector3 v) => MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z))) > .99999f;
        if (Cardinal(x) && Cardinal(y) && Cardinal(z))
            return (Vector3.Abs(x) * half.X + Vector3.Abs(y) * half.Y + Vector3.Abs(z) * half.Z, Quaternion.Identity);
        return (half, link.MapRotation(Quaternion.Identity));
    }

    private const float PlayerCutoutDepth = 0.05f;
    private const float PlayerCutoutMargin = 0.35f;
    private const float PlayerCutoutTolerance = 0.02f;
    private static float SourcePortalQuadMarginWorld =>
        Movement.SourcePlayer.UnitPerHu; // Unity Portal.cs SourcePortalQuadMargin (1 HU)
    private const float SourceAabbCarveHu = (0.1f + 1f / 16f) * 4f;

    private static float BottomCarveWorld => SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu;

    private static bool ExitClear(IHullQuery world, PortalPassage passage, Vector3 entryPoint, Vector3 half, uint mask)
    {
        Vector3 exitPoint = passage.Link.MapPoint(entryPoint);
        var mapped = MapHull(passage.Link, half);
        if (!PortalSpace.Fits(passage.Entry.Frame, entryPoint, half) ||
            !PortalSpace.Fits(passage.Exit.Frame, exitPoint, half) ||
            !PortalSpace.FitsOriented(passage.Exit.Frame, exitPoint, mapped.Half, mapped.Rotation)) return false;
        bool Blocked(Vector3 extents, Quaternion rotation) => world.OverlapBox(exitPoint, extents, rotation, mask)
            .Any(h => h.Entity != passage.Exit.SurfaceId && h.Penetration > .0015f &&
                passage.Exit.Frame.SignedDistance(h.Point) >= -.002f);
        return !Blocked(mapped.Half, mapped.Rotation) &&
            (mapped.Rotation == Quaternion.Identity || !Blocked(half, Quaternion.Identity));
    }

    // Unity Portal.cs:6454-6515 FitsPortalWallPassage (+ 4132-4157 back-cap ignore).
    public static bool FitsPortalWallPassage(PortalFrame frame, Vector3 hullCenter, Vector3 hullHalf,
        Quaternion hullRotation, Vector3 hullSweepDelta, bool allowApertureEdgeOverlap, bool requireWholeHull)
    {
        Vector3 planeNormal = frame.Normal;
        float startDistance = frame.SignedDistance(hullCenter);
        float sweepDistance = Vector3.Dot(hullSweepDelta, planeNormal);
        float endDistance = startDistance + sweepDistance;

        float fraction;
        if (MathF.Abs(sweepDistance) > 1e-6f && startDistance * endDistance <= 0f)
            fraction = Math.Clamp(-startDistance / sweepDistance, 0f, 1f);
        else
            fraction = MathF.Abs(endDistance) < MathF.Abs(startDistance) ? 1f : 0f;

        Vector3 centerAtPlane = hullCenter + hullSweepDelta * fraction;
        float distanceAtPlane = frame.SignedDistance(centerAtPlane);
        centerAtPlane -= planeNormal * distanceAtPlane;

        float hullNormalExtent = ProjectHalfExtent(planeNormal, hullRotation, hullHalf);
        if (MathF.Abs(distanceAtPlane) > PlayerCutoutDepth + hullNormalExtent + PlayerCutoutTolerance)
            return false;

        float tolerance = allowApertureEdgeOverlap ? PlayerCutoutMargin : PlayerCutoutTolerance;
        if (requireWholeHull)
            return FitsPortalOpening(frame, centerAtPlane, hullHalf, BottomCarveWorld);
        return IntersectsPortalOpening(frame, centerAtPlane, hullHalf, tolerance, BottomCarveWorld);
    }

    private static float ProjectHalfExtent(Vector3 axis, Quaternion hullRotation, Vector3 hullHalfExtents)
    {
        Vector3 hullRight = Vector3.Transform(Vector3.UnitX, hullRotation);
        Vector3 hullUp = Vector3.Transform(Vector3.UnitY, hullRotation);
        Vector3 hullForward = Vector3.Transform(Vector3.UnitZ, hullRotation);
        return MathF.Abs(Vector3.Dot(axis, hullRight)) * hullHalfExtents.X +
            MathF.Abs(Vector3.Dot(axis, hullUp)) * hullHalfExtents.Y +
            MathF.Abs(Vector3.Dot(axis, hullForward)) * hullHalfExtents.Z;
    }

    private static bool IsRecessBackCapHit(PhysicsHit hit, PortalFrame frame, Vector3 hullHalf)
    {
        // Floor/ceiling portals are cut through, so their host has no blind back cap.
        Vector3 normal = frame.Normal.LengthSquared() < 1e-12f
            ? Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, frame.Rotation))
            : Vector3.Normalize(frame.Normal);
        if (MathF.Abs(normal.Y) > 0.7f) return false;

        float recess = PortalHostBrushCarve.RecessDepthWorld(frame);
        float depth = -Vector3.Dot(hit.Point - frame.Position, normal);
        // SourceBrushWorld reports the swept hull center as PhysicsHit.Point,
        // not the triangle contact point. Add the hull's support radius along
        // the portal normal to recover the actual back-cap plane depth.
        float hullReach = Vector3.Dot(Vector3.Abs(normal), hullHalf);
        if (depth + hullReach + 0.002f < recess) return false;
        // Unity's blind back cap normal points toward the portal aperture.
        return Vector3.Dot(hit.Normal, normal) >= 0.85f;
    }

    private static bool FitsPortalOpening(PortalFrame frame, Vector3 hullCenter, Vector3 hullHalf, float bottomMargin)
    {
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float halfWidth = ProjectHalfExtent(right, Quaternion.Identity, hullHalf);
        float halfHeight = ProjectHalfExtent(up, Quaternion.Identity, hullHalf);
        Vector3 offset = hullCenter - frame.Position;
        float rightOffset = Vector3.Dot(offset, right);
        float upOffset = Vector3.Dot(offset, up);
        return MathF.Abs(rightOffset) + halfWidth <= frame.HalfSize.X + PlayerCutoutTolerance &&
            upOffset + halfHeight <= frame.HalfSize.Y + PlayerCutoutTolerance &&
            upOffset - halfHeight >= -frame.HalfSize.Y - PlayerCutoutTolerance - bottomMargin;
    }

    // Unity Portal.TryFitHullIntoPortalOpening: clamp the mapped hull centre
    // laterally inside the exit aperture, with a small inset to keep the hull
    // clear of the carved rim. The portal plane depth is intentionally unchanged.
    public static bool TryClampHullCenterIntoOpening(PortalFrame frame, Vector3 hullCenter,
        Vector3 hullHalf, out Vector3 clampedCenter)
    {
        clampedCenter = hullCenter;
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float halfWidth = ProjectHalfExtent(right, Quaternion.Identity, hullHalf);
        float halfHeight = ProjectHalfExtent(up, Quaternion.Identity, hullHalf);
        const float verifyInset = 0.0005f;
        float maxRight = MathF.Max(0f, frame.HalfSize.X - halfWidth - verifyInset);
        float maxUp = MathF.Max(0f, frame.HalfSize.Y - halfHeight - verifyInset);
        float minUp = -MathF.Max(0f, frame.HalfSize.Y + BottomCarveWorld - halfHeight - verifyInset);
        if (minUp > maxUp) minUp = maxUp;

        Vector3 offset = hullCenter - frame.Position;
        float rightOffset = Vector3.Dot(offset, right);
        float upOffset = Vector3.Dot(offset, up);
        float clampedRight = Math.Clamp(rightOffset, -maxRight, maxRight);
        float clampedUp = Math.Clamp(upOffset, minUp, maxUp);
        clampedCenter = hullCenter + right * (clampedRight - rightOffset) + up * (clampedUp - upOffset);
        // Unity TryFitHullIntoPortalOpening returns false when the clamp did
        // not move at least 1 mm; callers then test the original pose.
        return Vector3.DistanceSquared(clampedCenter, hullCenter) >= 1e-6f;
    }

    // Unity Portal.cs:4090-4201 ShouldIgnoreMovementCollision.
    public bool CanIgnoreSurface(PhysicsHit hit, Vector3 center, Vector3 half, Vector3 delta,
        Vector3 movementUp, Vector3? duckHalf = null)
    {
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            bool hostCollider = hit.Entity == passage.Entry.SurfaceId;
            if (!hostCollider) continue;

            Vector3 testHalf = half;
            if (duckHalf is { } duck && ShouldForcePortalCrouch(passage, movementUp, half, duck))
                testHalf = duck;

            // A carved host is already real collision geometry. Match Unity's
            // mesh path: filter only its blind-recess back cap from the
            // traversable side; leave aperture rims and every other carved
            // surface solid. Filtering the whole host by portal fit hides ramp
            // support contacts and lets side caps be crossed as if they were air.
            if (carvedHostEntities.Contains(hit.Entity))
            {
                if (IsRecessBackCapHit(hit, frame, half) && frame.SignedDistance(center) > 0f)
                {
                    return true;
                }
                continue;
            }

            // Uncarved thin-wall fallback only.
            float apertureStart = frame.SignedDistance(center);
            float apertureSweep = Vector3.Dot(delta, frame.Normal);
            if (apertureStart < 0f && apertureSweep > 0f) continue;

            if (FitsPortalWallPassage(frame, center, testHalf, Quaternion.Identity, delta,
                    allowApertureEdgeOverlap: false, requireWholeHull: true))
            {
                return true;
            }
        }
        return false;
    }

    // Unity Portal.cs:4349-4380 IsPairedPortalWallContact, consumed by
    // GokzKzTimerMovement.cs:978-981 / 1036-1043: a step whose raise or lower
    // trace lands on a linked portal's host wall is refused, so StepMove can
    // never climb the hull over the aperture rim.
    public bool IsPortalWallContact(PhysicsHit hit, Vector3 center, Vector3 half, Vector3 delta)
    {
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer || hit.Entity != passage.Entry.SurfaceId) continue;
            if (FitsPortalWallPassage(passage.Entry.Frame, center, half, Quaternion.Identity, delta,
                    allowApertureEdgeOverlap: false, requireWholeHull: true)) return true;
        }
        return false;
    }

    // Contacts on the visible exit side constrain the part of the hull that crosses the plane.
    public PhysicsHit? TraceRemote(IHullQuery world, Vector3 center, Vector3 half, Vector3 delta, uint mask = uint.MaxValue)
    {
        PhysicsHit? nearest = null;
        void Consider(PhysicsHit hit)
        {
            if (nearest is not { } n || hit.Fraction < n.Fraction) nearest = hit;
        }
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            float a = frame.SignedDistance(center), b = frame.SignedDistance(center + delta);
            float reach = Vector3.Dot(Vector3.Abs(frame.Normal), half);
            if (a < -.002f || MathF.Min(a, b) > reach + .002f || MathF.Max(a, b) < -.002f) continue;
            float limit = b < 0 && a - b > 0 ? Math.Clamp(a / (a - b), 0, 1) : 1;
            var link = passage.Link;
            var mapped = MapHull(link, half);
            var inverse = link.Reverse();
            Vector3 motion = link.MapDirection(delta) * limit;
            if (motion.LengthSquared() > 1e-12f)
            {
                foreach (var hit in world.SweepBoxAll(link.MapPoint(center), mapped.Half, mapped.Rotation, motion, mask))
                {
                    if (hit.Entity == passage.Exit.SurfaceId || passage.Exit.Frame.SignedDistance(hit.Point) < -.002f) continue;
                    if (hit.Fraction <= 1e-5f && hit.Penetration <= .002f &&
                        Vector3.Dot(motion, hit.Normal) >= -1e-7f) continue;
                    float fraction = Math.Clamp(hit.Fraction, 0, 1) * limit;
                    if (!FitsPortalWallPassage(frame, center, half, Quaternion.Identity, delta * fraction,
                            allowApertureEdgeOverlap: false, requireWholeHull: true)) continue;
                    Vector3 normal = inverse.MapDirection(hit.Normal);
                    if (normal.LengthSquared() < 1e-8f) continue;
                    Consider(new(hit.Body, hit.Entity, fraction, hit.Penetration, Vector3.Normalize(normal), inverse.MapPoint(hit.Point)));
                }
            }
        }
        return nearest;
    }

    // Unity Portal.TryGetPortalableObjectSpaceCollision (Portal.cs:4920-5121).
    public PhysicsHit? TraceObjectSpace(IHullQuery world, Vector3 center, Vector3 half, Vector3 delta,
        uint ignoreEntity = 0, uint recentExitId = 0, uint mask = uint.MaxValue)
    {
        // Unity Portal.TryGetPortalableObjectSpaceCollision returns before
        // examining portals when sweepDelta.sqrMagnitude <= 0.000001f.
        if (delta.LengthSquared() <= 0.000001f) return null;
        PhysicsHit? nearest = null;
        float firstCrossing = float.PositiveInfinity;
        foreach (var passage in passages)
        {
            if (recentExitId != 0 && passage.Entry.Id == recentExitId) continue;
            var frame = passage.Entry.Frame;
            Vector3 normal = frame.Normal;
            float startDistance = Vector3.Dot(center - frame.Position, normal);
            float deltaDistance = Vector3.Dot(delta, normal);
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), half);
            if (deltaDistance >= -1e-6f ||
                startDistance < -normalExtent - 0.02f ||
                startDistance + deltaDistance > normalExtent)
                continue;
            float planeFraction = Math.Clamp(startDistance / -deltaDistance, 0f, 1f);
            Vector3 centerAtPlane = center + delta * planeFraction;
            // Unity TryGetPortalableObjectSpaceCollisionThroughPortal uses
            // FitsPortalOpening here (whole AABB must clear each aperture);
            // IsHullInsidePortalOpening is the looser crossing overlap test.
            if (!FitsPortalOpening(frame, centerAtPlane, half, SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu)) continue;
            if (planeFraction >= firstCrossing) continue;
            firstCrossing = planeFraction;

            var link = passage.Link;
            Quaternion portalRotation = link.MapRotation(Quaternion.Identity);
            Vector3 remoteHalf = TransformAabbHalfExtents(half, portalRotation);
            Vector3 remoteCenterAtPlane = link.MapPoint(centerAtPlane);
            if (!FitsPortalOpening(passage.Exit.Frame, remoteCenterAtPlane, remoteHalf,
                    SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu))
            {
                nearest = null;
                continue;
            }
            float remoteNormalExtent = Vector3.Dot(Vector3.Abs(passage.Exit.Frame.Normal), remoteHalf);
            Vector3 remoteShift = passage.Exit.Frame.Normal * (remoteNormalExtent - normalExtent);
            Vector3 remoteStart = link.MapPoint(center) + remoteShift;
            Vector3 remoteDelta = link.MapDirection(delta);
            float remoteDistance = remoteDelta.Length();
            if (remoteDistance <= 1e-6f) { nearest = null; continue; }

            PhysicsHit? found = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var hit in world.SweepBoxAll(remoteStart, remoteHalf, Quaternion.Identity, remoteDelta, mask))
            {
                if (hit.Entity == ignoreEntity) continue;
                if (hit.Entity == passage.Exit.SurfaceId &&
                    FitsPortalWallPassage(passage.Exit.Frame, remoteStart, remoteHalf, Quaternion.Identity,
                        remoteDelta, allowApertureEdgeOverlap: false, requireWholeHull: true))
                    continue;
                if (hit.Fraction * remoteDistance <= RemoteStartSolidEpsilon) continue;
                float distance = hit.Fraction * delta.Length();
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                Vector3 mappedNormal = link.Reverse().MapDirection(hit.Normal);
                if (mappedNormal.LengthSquared() < 1e-8f) continue;
                found = new(hit.Body, hit.Entity, Math.Clamp(hit.Fraction, 0, 1), hit.Penetration,
                    Vector3.Normalize(mappedNormal), link.Reverse().MapPoint(hit.Point - remoteShift));
            }
            nearest = found;
        }
        return nearest;
    }

    public bool IsHullClear(IHullQuery world, Vector3 center, Vector3 half, float tolerance, uint mask = uint.MaxValue,
        Vector3 movementUp = default, Vector3? duckHalf = null, bool stuckRecovery = false)
    {
        if (movementUp.LengthSquared() < 0.5f) movementUp = Vector3.UnitY;
        Vector3 testHalf = half;
        foreach (var hit in world.OverlapBox(center, half, Quaternion.Identity, mask))
        {
            if (hit.Penetration <= tolerance) continue;
            // Unity Portal.cs:4272-4280 ShouldIgnoreStuckRecoveryCollision:
            // stuck recovery ignores all linked portal host walls (carved or uncarved).
            if (stuckRecovery && ShouldIgnoreStuckPortalWall(hit, center, Vector3.Zero)) continue;
            if (passages.Any(p => p.SupportsPlayer &&
                    IgnoresPortalWallOverlap(p, hit, center, testHalf, movementUp, duckHalf))) continue;
            return false;
        }
        foreach (var passage in passages)
        {
            if (duckHalf is { } duck && ShouldForcePortalCrouch(passage, movementUp, half, duck))
                testHalf = duck;
            if (!passage.SupportsPlayer || !FitsPortalWallPassage(passage.Entry.Frame, center, testHalf, Quaternion.Identity,
                    Vector3.Zero, allowApertureEdgeOverlap: false, requireWholeHull: true)) continue;
            var mapped = MapHull(passage.Link, half);
            if (world.OverlapBox(passage.Link.MapPoint(center), mapped.Half, mapped.Rotation, mask)
                .Any(h => h.Entity != passage.Exit.SurfaceId && h.Penetration > tolerance &&
                    passage.Exit.Frame.SignedDistance(h.Point) >= -.002f)) return false;
        }
        return true;
    }

    // Unity GokzKzTimerMovement.TryRecoverPortalExit explicitly checks the
    // fitted landing pose against exitPortal.WallCollider before running the
    // stuck-recovery query (which intentionally ignores linked portal walls).
    public bool IsPortalHostPenetrating(IHullQuery world, uint surfaceId, Vector3 center,
        Vector3 half, float tolerance, uint mask = uint.MaxValue)
    {
        if (surfaceId == 0) return false;
        return world.OverlapBox(center, half, Quaternion.Identity, mask)
            .Any(hit => hit.Entity == surfaceId && hit.Penetration > tolerance);
    }

    private bool IgnoresPortalWallOverlap(PortalPassage passage, PhysicsHit hit, Vector3 center, Vector3 half,
        Vector3 movementUp, Vector3? duckHalf)
    {
        if (hit.Entity != passage.Entry.SurfaceId) return false;
        var frame = passage.Entry.Frame;
        Vector3 testHalf = half;
        if (duckHalf is { } duck && ShouldForcePortalCrouch(passage, movementUp, half, duck))
            testHalf = duck;
        if (carvedHostEntities.Contains(hit.Entity))
            return IsRecessBackCapHit(hit, frame, half) && frame.SignedDistance(center) > 0f;
        return FitsPortalWallPassage(frame, center, testHalf, Quaternion.Identity, Vector3.Zero,
            allowApertureEdgeOverlap: false, requireWholeHull: true);
    }

    // Unity Portal.cs:4209-4280 ShouldIgnoreStuckRecoveryCollision (allowApertureEdgeOverlap: true).
    public bool ShouldIgnoreStuckPortalWall(PhysicsHit hit, Vector3 hullCenter, Vector3 hullSweepDelta)
    {
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer || hit.Entity != passage.Entry.SurfaceId) continue;
            // Thin/carved portal hosts intentionally overlap the hull at the plane; treating
            // that as stuck zeros velocity and prevents slope/floor crossings from ever firing.
            if (hullSweepDelta.LengthSquared() <= 1e-12f) return true;
            if (IsPortalQuadSweepOverOpening(passage.Entry.Frame, hullCenter, hullSweepDelta)) return true;
        }
        return false;
    }

    // Unity Portal.cs:6419-6452 IsPortalQuadSweepOverOpening (centre projected on portal plane).
    public static bool IsPortalQuadSweepOverOpening(PortalFrame frame, Vector3 hullCenter, Vector3 hullSweepDelta)
    {
        Vector3 normal = frame.Normal;
        float startDistance = frame.SignedDistance(hullCenter);
        float sweepDistance = Vector3.Dot(hullSweepDelta, normal);
        float endDistance = startDistance + sweepDistance;
        float fraction;
        if (MathF.Abs(sweepDistance) > 1e-6f && startDistance * endDistance <= 0f)
            fraction = Math.Clamp(-startDistance / sweepDistance, 0f, 1f);
        else
            fraction = MathF.Abs(endDistance) < MathF.Abs(startDistance) ? 1f : 0f;

        Vector3 centerAtPlane = hullCenter + hullSweepDelta * fraction;
        Vector3 offset = centerAtPlane - frame.Position;
        offset -= normal * Vector3.Dot(offset, normal);
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float margin = SourcePortalQuadMarginWorld;
        float upDot = Vector3.Dot(offset, up);
        float bottomCarve = BottomCarveWorld;
        return MathF.Abs(Vector3.Dot(offset, right)) <= frame.HalfSize.X + margin &&
            upDot <= frame.HalfSize.Y + margin &&
            upDot >= -frame.HalfSize.Y - margin - bottomCarve;
    }

    public bool TryCross(IHullQuery world, Vector3 from, Vector3 to, Vector3 half,
        out PortalPassage? passage, out PortalCrossing crossing, uint mask = uint.MaxValue)
    {
        passage = null; crossing = default;
        float earliest = float.PositiveInfinity;
        foreach (var candidate in passages)
        {
            if (!candidate.SupportsPlayer ||
                !PortalSpace.TryCross(candidate.Link, from, to, half, out var hit) ||
                hit.Fraction >= earliest || !ExitClear(world, candidate, hit.EntryPoint, half, mask)) continue;
            earliest = hit.Fraction; passage = candidate; crossing = hit;
        }
        return passage != null;
    }

    // Unity Portal.cs:5968-6036 TryGetPortalViewPose + RecursivePortalCamera.cs:838-885 ApplyMainCameraPortalPose.
    // While the eye has crossed the entry plane but the body has not, the un-mapped main camera
    // looks into the host wall and flashes for a frame. Redirect the main camera (and therefore
    // PortalViews recursion + viewmodel overlays) to the linked exit until the body clears the plane.
    public bool TryGetMainCameraViewPose(Vector3 eyePosition, Vector3 bodyRenderOrigin,
        Quaternion eyeRotation, out Vector3 viewPosition, out Quaternion viewRotation,
        uint environmentPortalId = 0)
    {
        viewPosition = eyePosition;
        viewRotation = eyeRotation;
        foreach (var passage in passages)
        {
            var frame = passage.Entry.Frame;
            Vector3 normal = frame.Normal;
            float eyeDistance = Vector3.Dot(eyePosition - frame.Position, normal);
            float bodyDistance = Vector3.Dot(bodyRenderOrigin - frame.Position, normal);
            if (eyeDistance >= 0f || bodyDistance < 0f) continue;

            float totalDistance = bodyDistance - eyeDistance;
            if (totalDistance <= 0f) continue;
            // Source intersects the body->eye segment with the portal plane and requires the
            // crossing point to lie inside the aperture before mapping the view.
            Vector3 intersection = eyePosition * (bodyDistance / totalDistance) -
                bodyRenderOrigin * (eyeDistance / totalDistance);
            var local = frame.ToLocal(intersection);
            if (MathF.Abs(local.X) > frame.HalfSize.X ||
                MathF.Abs(local.Y) > frame.HalfSize.Y)
                continue;

            viewPosition = passage.Link.MapPoint(eyePosition);
            viewRotation = passage.Link.MapRotation(eyeRotation);
            return true;
        }

        // Unity Portal.cs:6022-6035 PortalEnvironment fallback (m_hPortalEnvironment).
        if (environmentPortalId != 0)
        {
            foreach (var passage in passages)
            {
                if (passage.Entry.Id != environmentPortalId) continue;
                if (passage.Entry.Frame.SignedDistance(eyePosition) >= 0f) continue;
                viewPosition = passage.Link.MapPoint(eyePosition);
                viewRotation = passage.Link.MapRotation(eyeRotation);
                return true;
            }
        }
        return false;
    }

    // Unity Portal.cs:5798-5890 FindPlayerPortalEnvironment (m_hPortalEnvironment).
    // Unity only rejects the projected hull point when the most-penetrating
    // extent enters the quad-test epsilon. Before that threshold, keep the
    // nearest front-side portal as the environment fallback for camera mapping.
    public uint FindPlayerPortalEnvironment(Vector3 previousFeet, Vector3 currentFeet,
        Vector3 half, Vector3 movementUp, uint previousEnvironmentId)
    {
        if (passages.Count == 0 || movementUp.LengthSquared() < 0.5f) return 0;
        Vector3 up = Vector3.Normalize(movementUp);
        Vector3 centerOffset = up * half.Y;
        Vector3 previousCenter = previousFeet + centerOffset;
        Vector3 currentCenter = currentFeet + centerOffset;
        float quadTestEpsilon = -0.03125f * Movement.SourcePlayer.UnitPerHu;
        float quadMargin = SourcePortalQuadMarginWorld;

        uint nearestId = 0;
        float nearestDistSq = float.PositiveInfinity;
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            Vector3 normal = frame.Normal;
            float startDistance = Vector3.Dot(previousCenter - frame.Position, normal);
            float endDistance = Vector3.Dot(currentCenter - frame.Position, normal);
            if (startDistance <= 0f && passage.Entry.Id != previousEnvironmentId) continue;

            Vector3 frameRight = Vector3.Transform(Vector3.UnitX, frame.Rotation);
            Vector3 frameUp = Vector3.Transform(Vector3.UnitY, frame.Rotation);

            if (endDistance < 0f)
            {
                Vector3 projected = currentCenter - normal * endDistance;
                Vector3 off = projected - frame.Position;
                float u = Vector3.Dot(off, frameUp);
                if (MathF.Abs(Vector3.Dot(off, frameRight)) > frame.HalfSize.X ||
                    MathF.Abs(u) > frame.HalfSize.Y)
                    continue;
            }
            else
            {
                Vector3 testExtent = new(
                    currentCenter.X - (normal.X >= 0f ? 1f : -1f) * half.X,
                    currentCenter.Y - (normal.Y >= 0f ? 1f : -1f) * half.Y,
                    currentCenter.Z - (normal.Z >= 0f ? 1f : -1f) * half.Z);
                float testDistance = Vector3.Dot(testExtent - frame.Position, normal);
                if (testDistance < quadTestEpsilon)
                {
                    float totalDistance = endDistance - testDistance;
                    if (MathF.Abs(totalDistance) > 1e-6f)
                    {
                        Vector3 planePoint = testExtent * (endDistance / totalDistance) -
                            currentCenter * (testDistance / totalDistance);
                        Vector3 off = planePoint - frame.Position;
                        float u = Vector3.Dot(off, frameUp);
                        if (MathF.Abs(Vector3.Dot(off, frameRight)) > frame.HalfSize.X + quadMargin ||
                            MathF.Abs(u) > frame.HalfSize.Y + quadMargin)
                            continue;
                    }
                }
            }

            float distSq = Vector3.DistanceSquared(currentCenter, frame.Position);
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearestId = passage.Entry.Id;
            }
        }
        return nearestId;
    }

    // Unity Portal.cs:4441-4686 TryHandlePlayerMovement — cross relief, anti-ping-pong, settled recovery, overlap test.
    private const float SourcePortalCrossReliefFraction = 0.5f;
    private const float SourceExitClearanceMargin = 0.02f;

    public bool TryCrossPlayer(Vector3 previousCenter, Vector3 currentCenter, Vector3 half, Vector3 up,
        ref uint recentExitPortalId, out PortalPassage? passage, out float crossingFraction)
    {
        passage = null;
        crossingFraction = 0f;
        float nearestCrossing = float.PositiveInfinity;
        float bottomCarve = SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu;

        foreach (var candidate in passages)
        {
            if (!candidate.SupportsPlayer) continue;
            var frame = candidate.Entry.Frame;
            Vector3 normal = frame.Normal;
            float crossRelief = SourcePortalCrossReliefFraction * half.Y * MathF.Abs(Vector3.Dot(up, normal));

            if (candidate.Entry.Id == recentExitPortalId && crossRelief > 0f)
            {
                float frontDistance = Vector3.Dot(currentCenter - frame.Position, normal);
                if (frontDistance <= crossRelief + SourceExitClearanceMargin)
                    continue;
                recentExitPortalId = 0;
            }

            float startDistance = Vector3.Dot(previousCenter - frame.Position, normal) - crossRelief;
            float endDistance = Vector3.Dot(currentCenter - frame.Position, normal) - crossRelief;
            float distanceTravelled = startDistance - endDistance;
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), half);
            // Unity Portal.cs:4554-4584: settledBehindPlane & recoveringFromWallOverlap MUST
            // use startDistance (shifted by crossRelief), otherwise a hull sinking into a
            // floor portal between plane and plane+crossRelief gets negative fraction and
            // falls straight through the floor without teleporting.
            bool settledBehindPlane = startDistance < 0f && distanceTravelled > -0.0001f;

            if (startDistance < -normalExtent - PlayerCutoutTolerance - crossRelief ||
                endDistance >= -1e-6f ||
                (distanceTravelled <= 1e-6f && !settledBehindPlane))
                continue;

            bool recoveringFromWallOverlap = startDistance < 0f;
            float fraction = recoveringFromWallOverlap ? 0f : startDistance / distanceTravelled;
            if (fraction < 0f || fraction > 1f || fraction >= nearestCrossing)
                continue;

            Vector3 centerAtPlane = recoveringFromWallOverlap
                ? currentCenter - normal * endDistance
                : Vector3.Lerp(previousCenter, currentCenter, fraction);

            // Unity Portal.cs:4585-4595 accepts the swept hull overlap with the
            // aperture here. Do not add a stricter center-inside-quad gate:
            // Source permits the hull to overlap the opening before its center
            // reaches the plane.
            if (!IntersectsPortalOpening(frame, centerAtPlane, half, PlayerCutoutTolerance, bottomCarve))
                continue;

            nearestCrossing = fraction;
            passage = candidate;
            crossingFraction = fraction;
        }
        return passage != null;
    }

    // Unity Portal.cs:1839-1851 IsHullInsidePortalOpening.
    public static bool IsHullInsidePortalOpening(PortalFrame frame, Vector3 center, Vector3 half) =>
        IntersectsPortalOpening(frame, center, half, 0.02f,
            SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu);

    // Unity Portal.cs:5124-5141 TransformAabbHalfExtents.
    public static Vector3 TransformAabbHalfExtents(Vector3 half, Quaternion rotation)
    {
        Vector3 x = Vector3.Transform(Vector3.UnitX, rotation);
        Vector3 y = Vector3.Transform(Vector3.UnitY, rotation);
        Vector3 z = Vector3.Transform(Vector3.UnitZ, rotation);
        return new(
            MathF.Abs(x.X) * half.X + MathF.Abs(y.X) * half.Y + MathF.Abs(z.X) * half.Z,
            MathF.Abs(x.Y) * half.X + MathF.Abs(y.Y) * half.Y + MathF.Abs(z.Y) * half.Z,
            MathF.Abs(x.Z) * half.X + MathF.Abs(y.Z) * half.Y + MathF.Abs(z.Z) * half.Z);
    }

    private static bool IntersectsPortalOpening(PortalFrame frame, Vector3 center, Vector3 half,
        float tolerance, float bottomCarve)
    {
        Vector3 offset = center - frame.Position;
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float extentX = Vector3.Dot(Vector3.Abs(right), half);
        float extentY = Vector3.Dot(Vector3.Abs(up), half);
        float upLimit = frame.HalfSize.Y + extentY + tolerance;
        float rightOffset = Vector3.Dot(offset, right);
        float upOffset = Vector3.Dot(offset, up);
        return MathF.Abs(rightOffset) <= frame.HalfSize.X + extentX + tolerance &&
            upOffset <= upLimit &&
            upOffset >= -upLimit - bottomCarve;
    }

    // Unity Portal.cs:5897-5958 ShouldForcePortalCrouch + FitsPortalAxis.
    // A rotated exit or an opening that only fits the duck hull requires the
    // player to crouch through the crossing.
    public static bool ShouldForcePortalCrouch(PortalPassage passage, Vector3 movementUp,
        Vector3 standingHalf, Vector3 duckHalf)
    {
        if (movementUp.LengthSquared() < .5f || duckHalf.LengthSquared() < 1e-12f) return false;
        Vector3 up = Vector3.Normalize(movementUp);
        Vector3 transformedUp = passage.Link.MapDirection(up);
        const float cosPiOverSix = 0.8660254f;
        if (MathF.Abs(Vector3.Dot(transformedUp, up)) < cosPiOverSix) return true;

        var exit = passage.Exit.Frame;
        float tolerance = 0.02f; // PlayerCutoutTolerance
        Vector3 right = Vector3.Transform(Vector3.UnitX, exit.Rotation);
        Vector3 exitUp = Vector3.Transform(Vector3.UnitY, exit.Rotation);
        static bool Fits(Vector3 axis, Vector3 half, float limit) =>
            Vector3.Dot(Vector3.Abs(axis), half) <= limit;
        if (Fits(right, standingHalf, exit.HalfSize.X + tolerance) &&
            Fits(exitUp, standingHalf, exit.HalfSize.Y + tolerance)) return false;
        return Fits(right, duckHalf, exit.HalfSize.X + tolerance) &&
            Fits(exitUp, duckHalf, exit.HalfSize.Y + tolerance);
    }

    // Unity Portal.cs:5727-5795 GetSourceMinimumPortalableExitSpeed (floor 300 HU/s + slope perch ballistic speed).
    public static float GetSourceMinimumPortalableExitSpeed(PortalFrame exitFrame, Vector3 exitCenter,
        Vector3 half, float gravityAcceleration)
    {
        Vector3 forward = exitFrame.Normal;
        if (forward.LengthSquared() < 1e-6f) return 0f;
        forward = Vector3.Normalize(forward);

        const float cosPiOverSix = 0.8660254f;
        float floorMinimum = 300f * Movement.SourcePlayer.UnitPerHu;
        if (forward.Y > cosPiOverSix)
            return floorMinimum;
        if (forward.Y <= 0.5f)
            return 0f;

        float gravity = gravityAcceleration > 0f ? gravityAcceleration : 800f * Movement.SourcePlayer.UnitPerHu;
        Vector3 upward = Vector3.Transform(Vector3.UnitY, exitFrame.Rotation);
        Vector3 right = Vector3.Transform(Vector3.UnitX, exitFrame.Rotation);
        Vector3 perch = exitFrame.Position - upward * exitFrame.HalfSize.Y;
        Vector3 testBBoxPoint = exitCenter - new Vector3(0f, half.Y, 0f);
        Vector3 testToPerch = perch - testBBoxPoint;
        testToPerch -= Vector3.Dot(testToPerch, right) * right;

        float horizontalDistance = MathF.Sqrt(testToPerch.X * testToPerch.X + testToPerch.Z * testToPerch.Z);
        float horizontalForward = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        float a = (forward.Y * -2f) * (horizontalDistance * horizontalForward - testToPerch.Y * forward.Y);
        float c = horizontalDistance * horizontalDistance * gravity;
        float disc = -4f * a * c;
        if (MathF.Abs(a) < 1e-6f || disc < 0f) return 0f;
        float rootA = MathF.Sqrt(disc) / (2f * a);
        float rootB = -rootA;
        float maxRoot = MathF.Max(rootA, rootB);
        if (maxRoot <= 0f) return 0f;
        return MathF.Min(maxRoot, floorMinimum);
    }
}
