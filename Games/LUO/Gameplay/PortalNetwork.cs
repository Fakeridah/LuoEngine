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
    private readonly List<PortalPassage> passages = [];
    public IReadOnlyList<PortalPassage> Passages => passages;
    public bool Any => passages.Count != 0;

    public PortalNetwork(IEnumerable<SceneObject> objects, IReadOnlyList<PortalPassage>? additionalPassages = null)
    {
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

    private static (Vector3 Half, Quaternion Rotation) MapHull(PortalLink link, Vector3 half)
    {
        Vector3 x = link.MapDirection(Vector3.UnitX), y = link.MapDirection(Vector3.UnitY), z = link.MapDirection(Vector3.UnitZ);
        static bool Cardinal(Vector3 v) => MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z))) > .99999f;
        if (Cardinal(x) && Cardinal(y) && Cardinal(z))
            return (Vector3.Abs(x) * half.X + Vector3.Abs(y) * half.Y + Vector3.Abs(z) * half.Z, Quaternion.Identity);
        return (half, link.MapRotation(Quaternion.Identity));
    }

    private static bool AtAperture(PortalPassage passage, Vector3 center, Vector3 half, float tolerance)
    {
        var frame = passage.Entry.Frame;
        float distance = frame.SignedDistance(center);
        float reach = Vector3.Dot(Vector3.Abs(frame.Normal), half);
        if (distance < -reach - tolerance || distance > reach + tolerance) return false;
        Vector3 plane = center - frame.Normal * distance;
        float bottomCarve = SourceAabbCarveHu * Movement.SourcePlayer.UnitPerHu;
        return IntersectsPortalOpening(frame, plane, half, tolerance, bottomCarve);
    }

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

    private static bool HiddenFace(PortalFrame frame, PhysicsHit hit) =>
        Vector3.Dot(hit.Normal, frame.Normal) > .999f && frame.SignedDistance(hit.Point) < -.002f;

    // The host face (including coincident duplicate walls) and surfaces behind the opening do not block the local hull.
    public bool CanIgnoreSurface(PhysicsHit hit, Vector3 center, Vector3 half, Vector3 delta)
    {
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            bool coplanarFace = Vector3.Dot(hit.Normal, frame.Normal) >= .8f &&
                MathF.Abs(frame.SignedDistance(hit.Point)) <= .08f;
            bool hostFace = (hit.Entity == passage.Entry.SurfaceId && Vector3.Dot(hit.Normal, frame.Normal) >= .8f) || coplanarFace;
            if (!hostFace && !HiddenFace(frame, hit)) continue;
            Vector3 atHit = center + delta * Math.Clamp(hit.Fraction, 0, 1);
            if (AtAperture(passage, atHit, half, .025f)) return true;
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
                    Vector3 atHit = center + delta * fraction;
                    if (!AtAperture(passage, atHit, half, .002f)) continue;
                    Vector3 normal = inverse.MapDirection(hit.Normal);
                    if (normal.LengthSquared() < 1e-8f) continue;
                    // Remote bodies have no local platform pose for CarryGround.
                    Consider(new(0, hit.Entity, fraction, hit.Penetration, Vector3.Normalize(normal), inverse.MapPoint(hit.Point)));
                }
            }
        }
        return nearest;
    }

    public bool IsHullClear(IHullQuery world, Vector3 center, Vector3 half, float tolerance, uint mask = uint.MaxValue)
    {
        foreach (var hit in world.OverlapBox(center, half, Quaternion.Identity, mask))
        {
            if (hit.Penetration <= tolerance) continue;
            if (passages.Any(p => p.SupportsPlayer &&
                (p.Entry.SurfaceId == hit.Entity ||
                 (Vector3.Dot(hit.Normal, p.Entry.Frame.Normal) >= .8f && MathF.Abs(p.Entry.Frame.SignedDistance(hit.Point)) <= .08f) ||
                 HiddenFace(p.Entry.Frame, hit)) &&
                AtAperture(p, center, half, .002f))) continue;
            return false;
        }
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer || !AtAperture(passage, center, half, .002f)) continue;
            var mapped = MapHull(passage.Link, half);
            if (world.OverlapBox(passage.Link.MapPoint(center), mapped.Half, mapped.Rotation, mask)
                .Any(h => h.Entity != passage.Exit.SurfaceId && h.Penetration > tolerance &&
                    passage.Exit.Frame.SignedDistance(h.Point) >= -.002f)) return false;
        }
        return true;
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

    // Unity Portal.cs:4441-4686 TryHandlePlayerMovement — cross relief, anti-ping-pong, settled recovery, overlap test.
    private const float SourcePortalCrossReliefFraction = 0.5f;
    private const float SourceExitClearanceMargin = 0.02f;
    private const float PlayerCutoutTolerance = 0.02f;
    private const float SourceAabbCarveHu = (0.1f + 1f / 16f) * 4f;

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
        Vector3 local = frame.ToLocal(center);
        Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
        Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
        float extentX = Vector3.Dot(Vector3.Abs(right), half);
        float extentY = Vector3.Dot(Vector3.Abs(up), half);
        if (MathF.Abs(local.X) > frame.HalfSize.X + extentX + tolerance) return false;
        if (local.Y > frame.HalfSize.Y + extentY + tolerance) return false;
        if (local.Y < -(frame.HalfSize.Y + bottomCarve) - extentY - tolerance) return false;
        return true;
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
