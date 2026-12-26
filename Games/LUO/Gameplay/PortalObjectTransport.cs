using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

/// <summary>
/// Dynamic rigid-body portal traversal, matching Unity <c>Portal.TryHandlePortalableObjectMovement</c>
/// (Portal.cs:4817-4911) and <c>PortalableObject.ProcessMovement</c> (PortalableObject.cs:198-380).
/// Static world geometry is carved by <see cref="PortalHostBrushCarve"/>; dynamic bodies cross by
/// transforming their pose and velocity through the linked <see cref="PortalLink"/>.
/// </summary>
public sealed class PortalObjectTransport
{
    /// <summary>Visual-only proxy for a dynamic body straddling a portal opening (Unity "Invisable" ghost layer).</summary>
    public sealed record GhostClone(uint Id, SceneObject Visual);

    private const float ExitClearance = 0.02f; // Unity Portal.PortalableObjectExitClearance
    private const float GravityAccel = 800f * SourcePlayer.UnitPerHu;
    // Unity Portal.cs:148-157 Source ghosting volume.
    private const float GhostBackSideLimitHu = 5f;
    private const float GhostHoleFrontInsetHu = 0.5f;
    private const float GhostHoleDepthHu = 500f;
    private const float GhostHoleHalfScale = 0.98f;
    private const uint GhostCloneIdBase = 0xE000_0000u;

    private readonly Dictionary<uint, BodyPose> previous = [];
    private readonly Dictionary<uint, uint> recentExit = [];

    public void Reset()
    {
        previous.Clear();
        recentExit.Clear();
    }

    /// <summary>
    /// Called once per fixed step before <c>physics.Step</c>. Reads the last native step's pose as
    /// the current sample and compares it with the previous sample to detect a plane crossing.
    /// </summary>
    public void Step(IPhysicsWorld physics, PortalNetwork portals, IReadOnlyList<SceneObject> objects,
        IReadOnlyDictionary<uint, uint> entityToBody, IHullQuery solidWorld, float dt)
    {
        if (!portals.Any)
        {
            previous.Clear();
            recentExit.Clear();
            return;
        }
        var live = new HashSet<uint>();
        foreach (var obj in objects)
        {
            var col = obj.Collider;
            if (col is null || col.Sensor || col.Motion is not (MotionKind.Dynamic or MotionKind.Kinematic) ||
                !entityToBody.TryGetValue(obj.Id, out uint body))
                continue;
            live.Add(body);
            BodyPose pose = physics.GetPose(body);
            Vector3 half = LocalHalfExtents(col, obj.Scale);
            Vector3 center = pose.Position + Vector3.Transform(col.Center * obj.Scale, pose.Rotation);

            if (col.Motion == MotionKind.Dynamic)
                ResolveObjectSpaceCollision(physics, portals, solidWorld, body, obj.Id, center, half, dt);

            if (previous.TryGetValue(body, out var prevPose))
            {
                Vector3 prevCenter = prevPose.Position +
                    Vector3.Transform(col.Center * obj.Scale, prevPose.Rotation);
                Vector3 prevHalf = LocalHalfExtents(col, obj.Scale);
                if (TryTransport(physics, portals, solidWorld, body, prevCenter, center,
                        Vector3.Max(prevHalf, half), pose, dt, col.Motion == MotionKind.Dynamic))
                    pose = physics.GetPose(body);
            }
            previous[body] = pose;
        }
        previous.KeepFrom(live);
        foreach (var key in recentExit.Keys.Where(k => !live.Contains(k)).ToArray()) recentExit.Remove(key);
    }

    /// <summary>
    /// Unity Portal.FindPortalableObjectOccupancy (Portal.cs:4707-4790) +
    /// PortalableObject.UpdatePortalOccupancy/BuildVisualClone (1213-1471).
    /// A body straddling a paired portal gets a visual-only clone mapped to the exit portal;
    /// the main camera hides it (Invisable layer) while portal views render it.
    /// </summary>
    public List<GhostClone> BuildGhostClones(IPhysicsWorld physics, PortalNetwork portals,
        IReadOnlyList<SceneObject> objects, IReadOnlyDictionary<uint, uint> entityToBody)
    {
        var clones = new List<GhostClone>();
        if (!portals.Any) return clones;
        foreach (var obj in objects)
        {
            var col = obj.Collider;
            if (col is null || col.Sensor || col.Motion is not (MotionKind.Dynamic or MotionKind.Kinematic) ||
                !entityToBody.TryGetValue(obj.Id, out uint body))
                continue;
            BodyPose pose = physics.GetPose(body);
            Vector3 half = LocalHalfExtents(col, obj.Scale);
            Vector3 center = pose.Position + Vector3.Transform(col.Center * obj.Scale, pose.Rotation);
            Vector3 worldExtents = WorldAabbExtents(half, pose.Rotation);
            if (!TryFindGhostOccupancy(portals, center, worldExtents, out var passage)) continue;

            clones.Add(new GhostClone(GhostCloneIdBase + obj.Id, new SceneObject
            {
                Id = GhostCloneIdBase + obj.Id,
                Name = obj.Name + " Portal Clone",
                Position = passage.Link.MapPoint(pose.Position),
                Rotation = passage.Link.MapRotation(pose.Rotation),
                Scale = obj.Scale,
                Mesh = obj.Mesh,
                Proc = obj.Proc,
                Visible = true,
                Material = obj.Material,
                Role = obj.Role,
                Layer = obj.Layer,
                Tag = obj.Tag,
                Properties = new Dictionary<string, string>(obj.Properties)
            }));
        }
        return clones;
    }

    // Unity Portal.FindPortalableObjectOccupancy (:4712-4781): world AABB vs 98% ghost hole.
    private static bool TryFindGhostOccupancy(PortalNetwork portals, Vector3 center, Vector3 worldExtents,
        out PortalPassage best)
    {
        best = null!;
        float nearest = float.PositiveInfinity;
        foreach (var passage in portals.Passages)
        {
            var frame = passage.Entry.Frame;
            Vector3 offset = center - frame.Position;
            float searchRadius = frame.HalfSize.Y;
            if (offset.LengthSquared() > searchRadius * searchRadius) continue;

            Vector3 normal = frame.Normal;
            float centerDistance = Vector3.Dot(offset, normal);
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), worldExtents);
            float frontInset = GhostHoleFrontInsetHu * SourcePlayer.UnitPerHu;
            if (centerDistance < -GhostBackSideLimitHu * SourcePlayer.UnitPerHu ||
                centerDistance - normalExtent > -frontInset ||
                centerDistance + normalExtent < -GhostHoleDepthHu * SourcePlayer.UnitPerHu)
                continue;

            Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation);
            Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation);
            float halfWidth = Vector3.Dot(Vector3.Abs(right), worldExtents);
            float halfHeight = Vector3.Dot(Vector3.Abs(up), worldExtents);
            if (MathF.Abs(Vector3.Dot(offset, right)) > frame.HalfSize.X * GhostHoleHalfScale + halfWidth ||
                MathF.Abs(Vector3.Dot(offset, up)) > frame.HalfSize.Y * GhostHoleHalfScale + halfHeight)
                continue;

            float dist = offset.LengthSquared();
            if (dist >= nearest) continue;
            nearest = dist;
            best = passage;
        }
        return best is not null;
    }

    private bool TryTransport(IPhysicsWorld physics, PortalNetwork portals, IHullQuery solidWorld,
        uint body, Vector3 prevCenter, Vector3 currCenter, Vector3 half, BodyPose pose, float dt, bool dynamicBody)
    {
        float nearestFraction = float.PositiveInfinity;
        PortalPassage? chosen = null;
        PortalCrossing? chosenCrossing = null;

        foreach (var passage in portals.Passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            Vector3 normal = frame.Normal;
            float startDist = Vector3.Dot(prevCenter - frame.Position, normal);
            float endDist = Vector3.Dot(currCenter - frame.Position, normal);
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), half);

            if (recentExit.TryGetValue(body, out uint recentId) && recentId == passage.Entry.Id &&
                endDist <= ExitClearance + normalExtent)
                continue;
            if (recentId == passage.Entry.Id && endDist > ExitClearance + normalExtent)
                recentExit.Remove(body);

            float travelled = startDist - endDist;
            bool crossedPlane = startDist > 1e-6f && endDist <= 0f && travelled > 1e-6f;
            float missedDepth = normalExtent + RecessDepthWorld(frame) + 0.02f;
            bool recovering = recentId == passage.Entry.Id && endDist <= 0f && endDist >= -missedDepth;
            if (endDist > 0f || (!crossedPlane && !recovering)) continue;

            float fraction = crossedPlane ? startDist / travelled : 1f;
            if (fraction < 0f || fraction > 1f || fraction >= nearestFraction) continue;

            Vector3 centerAtPlane = crossedPlane
                ? Vector3.Lerp(prevCenter, currCenter, fraction)
                : currCenter - normal * endDist;
            if (!PortalNetwork.IsHullInsidePortalOpening(frame, centerAtPlane, half)) continue;

            nearestFraction = fraction;
            chosen = passage;
            chosenCrossing = new PortalCrossing(fraction, centerAtPlane,
                passage.Link.MapPoint(centerAtPlane), passage.Link.MapDirection(currCenter - centerAtPlane));
        }
        if (chosen is null || chosenCrossing is null) return false;

        var link = chosen.Link;
        Vector3 transformedCenter = link.MapPoint(currCenter);
        Vector3 transformedPos = link.MapPoint(pose.Position);
        Quaternion transformedRot = link.MapRotation(pose.Rotation);
        Quaternion portalRotation = link.MapRotation(Quaternion.Identity);
        Vector3 exitHalf = PortalNetwork.TransformAabbHalfExtents(half, portalRotation);

        // Exit pose recovery: push outward along the exit normal in 1-HU steps (Unity TryPushPortalableObjectOutOfExit).
        Vector3 exitNormal = Vector3.Normalize(chosen.Exit.Frame.Normal);
        if (!ExitClear(solidWorld, chosen, transformedCenter, exitHalf, transformedRot))
        {
            bool found = false;
            for (int hu = 1; hu <= 100; hu++)
            {
                Vector3 candidate = transformedCenter + exitNormal * (hu * SourcePlayer.UnitPerHu);
                if (ExitClear(solidWorld, chosen, candidate, exitHalf, transformedRot))
                {
                    transformedCenter = candidate;
                    transformedPos += exitNormal * (hu * SourcePlayer.UnitPerHu);
                    found = true;
                    break;
                }
            }
            if (!found) return false;
        }

        // Unity PortalableObject.cs:311-351: gravity split only for dynamic gravity bodies.
        Vector3 velocity = physics.GetVelocity(body);
        Vector3 angularVelocity = physics.GetAngularVelocity(body);
        Vector3 mappedVelocity;
        if (dynamicBody)
        {
            Vector3 postGravity = -Vector3.UnitY * GravityAccel * dt * (1f - nearestFraction);
            mappedVelocity = link.MapDirection(velocity - postGravity) + postGravity * 1.008f;
        }
        else
            mappedVelocity = link.MapDirection(velocity);

        Vector3 exitForward = chosen.Exit.Frame.Normal;
        if (exitForward.LengthSquared() > 1e-6f)
        {
            exitForward = Vector3.Normalize(exitForward);
            float minSpeed = PortalNetwork.GetSourceMinimumPortalableExitSpeed(
                chosen.Exit.Frame, transformedCenter, exitHalf, GravityAccel);
            float forwardSpeed = Vector3.Dot(mappedVelocity, exitForward);
            if (forwardSpeed < minSpeed)
                mappedVelocity += exitForward * (minSpeed - forwardSpeed);
        }

        physics.SetPose(body, transformedPos, transformedRot);
        physics.SetVelocity(body, mappedVelocity);
        physics.SetAngularVelocity(body, link.MapDirection(angularVelocity));
        recentExit[body] = chosen.Exit.Id;
        return true;
    }

    private void ResolveObjectSpaceCollision(IPhysicsWorld physics, PortalNetwork portals, IHullQuery solidWorld,
        uint body, uint entity, Vector3 center, Vector3 half, float dt)
    {
        if (dt <= 0f) return;
        Vector3 velocity = physics.GetVelocity(body);
        Vector3 gravityDisplacement = -Vector3.UnitY * GravityAccel * (0.5f * dt * dt);
        Vector3 predictedDelta = velocity * dt + gravityDisplacement;
        uint recentId = recentExit.GetValueOrDefault(body);
        if (portals.TraceObjectSpace(solidWorld, center, half, predictedDelta, entity, recentId) is not { } remoteHit)
            return;
        float distance = predictedDelta.Length();
        if (remoteHit.Fraction * distance >= distance || Vector3.Dot(predictedDelta, remoteHit.Normal) >= 0f)
            return;
        Vector3 direction = predictedDelta / distance;
        float beforeContact = MathF.Max(0f, remoteHit.Fraction * distance - 0.0015f);
        Vector3 stepToContact = direction * beforeContact;
        Vector3 remaining = predictedDelta - stepToContact;
        Vector3 slideRemainder = remaining - Vector3.Dot(remaining, remoteHit.Normal) * remoteHit.Normal;
        Vector3 resolvedDisplacement = stepToContact + slideRemainder;
        physics.SetVelocity(body, (resolvedDisplacement - gravityDisplacement) / dt);
    }

    private static bool ExitClear(IHullQuery world, PortalPassage passage, Vector3 center, Vector3 half, Quaternion rotation)
    {
        return !world.OverlapBox(center, half, rotation, uint.MaxValue)
            .Any(h => h.Entity != passage.Exit.SurfaceId && h.Penetration > 0.0015f &&
                passage.Exit.Frame.SignedDistance(h.Point) >= -0.002f);
    }

    private static float RecessDepthWorld(PortalFrame frame)
    {
        Vector3 n = frame.Normal;
        if (n.LengthSquared() < 1e-12f) return 0f;
        n = Vector3.Normalize(n);
        float sinkHu = MathF.Abs(n.X) * 16f + MathF.Abs(n.Y) * 36f + MathF.Abs(n.Z) * 16f;
        return (sinkHu + 2f + 2f) * SourcePlayer.UnitPerHu;
    }

    private static Vector3 LocalHalfExtents(ColliderSpec col, Vector3 scale) => col.Kind switch
    {
        ShapeKind.Capsule => new(col.Radius * scale.X, col.Height * .5f * scale.Y, col.Radius * scale.Z),
        ShapeKind.Sphere => new(col.Radius * scale.X, col.Radius * scale.Y, col.Radius * scale.Z),
        _ => col.HalfExtents * Vector3.Abs(scale)
    };

    private static Vector3 WorldAabbExtents(Vector3 localHalf, Quaternion rotation)
    {
        Vector3 x = Vector3.Transform(new Vector3(localHalf.X, 0f, 0f), rotation);
        Vector3 y = Vector3.Transform(new Vector3(0f, localHalf.Y, 0f), rotation);
        Vector3 z = Vector3.Transform(new Vector3(0f, 0f, localHalf.Z), rotation);
        return Vector3.Abs(x) + Vector3.Abs(y) + Vector3.Abs(z);
    }
}

internal static class DictionaryKeepExtension
{
    public static void KeepFrom<TKey, TValue>(this Dictionary<TKey, TValue> dict, HashSet<TKey> keep) where TKey : notnull
    {
        foreach (var key in dict.Keys.Where(k => !keep.Contains(k)).ToArray()) dict.Remove(key);
    }
}
