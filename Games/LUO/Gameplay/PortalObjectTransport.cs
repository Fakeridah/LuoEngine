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
    public sealed record GhostClone(uint Id, uint EntryPortalId, SceneObject Visual);

    private const float ExitClearance = 0.02f; // Unity Portal.PortalableObjectExitClearance
    // Unity PortalableObject uses Physics.gravity (the project default is 9.81 m/s^2),
    // not the Source-player movement gravity of 800 HU/s^2.
    private const float GravityAccel = 9.81f;
    private const float TransformCollisionSkin = 0.005f;
    private const float UnityDefaultContactOffset = 0.01f; // LUO ProjectSettings/DynamicsManager.asset
    // Unity Portal.cs:148-157 Source ghosting volume.
    private const float GhostBackSideLimitHu = 5f;
    private const float GhostHoleFrontInsetHu = 0.5f;
    private const float GhostHoleDepthHu = 500f;
    private const float GhostHoleHalfScale = 0.98f;
    private const uint GhostCloneIdBase = 0xE000_0000u;
    // Unity PortalableObject.GetTransformCollisionMask starts from Physics.DefaultRaycastLayers.
    // That excludes the built-in Ignore Raycast layer (2), even before the per-layer collision matrix.
    private const uint UnityDefaultRaycastLayers = ~(1u << 2);

    private readonly Dictionary<uint, BodyPose> previous = [];
    private readonly Dictionary<uint, uint> recentExit = [];
    private readonly Dictionary<uint, uint> occupiedPortal = [];

    public void Reset()
    {
        previous.Clear();
        recentExit.Clear();
        occupiedPortal.Clear();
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
            occupiedPortal.Clear();
            return;
        }
        var live = new HashSet<uint>();
        foreach (var obj in objects)
        {
            var col = obj.Collider;
            if (col is null || col.Sensor || col.Motion is not (MotionKind.Dynamic or MotionKind.Kinematic) ||
                !IsPortalableItem(portals, obj, col) ||
                !entityToBody.TryGetValue(obj.Id, out uint body))
                continue;
            live.Add(body);
            BodyPose pose = physics.GetPose(body);
            Vector3 localHalf = LocalHalfExtents(col, obj.Scale);
            Vector3 half = WorldAabbExtents(localHalf, pose.Rotation);
            Vector3 center = pose.Position + Vector3.Transform(col.Center * obj.Scale, pose.Rotation);
            uint collisionMask = GetTransformCollisionMask(portals, obj, col);
            PortalPassage? previousPortalEnvironment = null;
            if (occupiedPortal.TryGetValue(body, out uint previousPortalId))
                previousPortalEnvironment = portals.Passages.FirstOrDefault(
                    p => p.Entry.Id == previousPortalId);
            PortalPassage? currentPortalEnvironment = TryFindGhostOccupancy(
                portals, center, half, out var currentOccupancy)
                ? currentOccupancy
                : null;
            PortalPassage? portalEnvironment = currentPortalEnvironment ?? previousPortalEnvironment;
            if (currentPortalEnvironment is { } occupied)
                occupiedPortal[body] = occupied.Entry.Id;
            else
                occupiedPortal.Remove(body);
            ClearRecentExitIfSeparated(portals, body, center, half);

            if (col.Motion == MotionKind.Dynamic)
                ResolveObjectSpaceCollision(physics, portals, solidWorld, body, obj.Id, center, half, dt,
                    collisionMask);

            if (previous.TryGetValue(body, out var prevPose))
            {
                Vector3 prevCenter = prevPose.Position +
                    Vector3.Transform(col.Center * obj.Scale, prevPose.Rotation);
                Vector3 prevHalf = WorldAabbExtents(localHalf, prevPose.Rotation);
                if (col.Motion == MotionKind.Kinematic)
                    (pose, center) = ResolveKinematicTransformCollisions(
                        physics, portals, solidWorld, body, obj.Id,
                        prevCenter, center, Vector3.Max(prevHalf, half), pose,
                        recentExit.GetValueOrDefault(body), collisionMask);
                if (TryTransport(physics, portals, solidWorld, body, obj.Id, prevCenter, center,
                        prevHalf, half, localHalf, portalEnvironment, prevPose, pose, dt,
                        col.Motion == MotionKind.Dynamic, collisionMask))
                    pose = physics.GetPose(body);
            }
            previous[body] = pose;
        }
        previous.KeepFrom(live);
        foreach (var key in recentExit.Keys.Where(k => !live.Contains(k)).ToArray()) recentExit.Remove(key);
        foreach (var key in occupiedPortal.Keys.Where(k => !live.Contains(k)).ToArray()) occupiedPortal.Remove(key);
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
                !IsPortalableItem(portals, obj, col) ||
                !entityToBody.TryGetValue(obj.Id, out uint body))
                continue;
            BodyPose pose = physics.GetPose(body);
            Vector3 half = LocalHalfExtents(col, obj.Scale);
            Vector3 center = pose.Position + Vector3.Transform(col.Center * obj.Scale, pose.Rotation);
            Vector3 worldExtents = WorldAabbExtents(half, pose.Rotation);
            if (!TryFindGhostOccupancy(portals, center, worldExtents, out var passage)) continue;

            clones.Add(new GhostClone(GhostCloneIdBase + obj.Id, passage.Entry.Id, new SceneObject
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
        uint body, uint entity, Vector3 prevCenter, Vector3 currCenter,
        Vector3 previousHalf, Vector3 currentHalf, Vector3 localHalf, PortalPassage? portalEnvironment,
        BodyPose previousPose, BodyPose pose, float dt, bool dynamicBody, uint collisionMask)
    {
        float nearestFraction = float.PositiveInfinity;
        PortalPassage? chosen = null;
        PortalCrossing? chosenCrossing = null;
        // Unity PortalableObject.FixedUpdate passes max(previousBoundsExtents,
        // currentBounds.extents) to TryHandlePortalableObjectMovement.
        Vector3 crossingHalf = Vector3.Max(previousHalf, currentHalf);

        foreach (var passage in portals.Passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            Vector3 normal = frame.Normal;
            float startDist = Vector3.Dot(prevCenter - frame.Position, normal);
            float endDist = Vector3.Dot(currCenter - frame.Position, normal);
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), crossingHalf);

            if (recentExit.TryGetValue(body, out uint recentId) && recentId == passage.Entry.Id &&
                endDist <= ExitClearance + normalExtent)
                continue;
            if (recentId == passage.Entry.Id && endDist > ExitClearance + normalExtent)
                recentExit.Remove(body);

            float travelled = startDist - endDist;
            bool crossedPlane = startDist > 1e-6f && endDist <= 0f && travelled > 1e-6f;
            float missedDepth = normalExtent + RecessDepthWorld(frame) + 0.02f;
            bool recovering = portalEnvironment?.Entry.Id == passage.Entry.Id &&
                endDist <= 0f && endDist >= -missedDepth;
            if (endDist > 0f || (!crossedPlane && !recovering)) continue;

            float fraction = crossedPlane ? startDist / travelled : 1f;
            if (fraction < 0f || fraction > 1f || fraction >= nearestFraction) continue;

            Vector3 centerAtPlane = crossedPlane
                ? Vector3.Lerp(prevCenter, currCenter, fraction)
                : currCenter - normal * endDist;
            if (!PortalNetwork.IsHullInsidePortalOpening(frame, centerAtPlane, crossingHalf)) continue;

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
        // Unity recomputes GetObjectBounds after applying the mapped rotation
        // before exit depenetration. Transforming the already axis-aligned
        // current bounds again overestimates rotated props and changes which
        // exit search positions count as clear.
        Vector3 exitHalf = WorldAabbExtents(localHalf, transformedRot);
        // Unity GetSourceMinimumPortalableExitSpeed instead transforms the
        // pre-crossing bounds AABB by the portal rotation.
        Vector3 exitSpeedHalf = PortalNetwork.TransformAabbHalfExtents(currentHalf, portalRotation);
        Vector3 mappedCenterForExitSpeed = transformedCenter;

        // Exit pose recovery: push outward along the exit normal in 1-HU steps (Unity TryPushPortalableObjectOutOfExit).
        Vector3 exitNormal = Vector3.Normalize(chosen.Exit.Frame.Normal);
        Vector3 sourceLinearVelocity = physics.GetVelocity(body);
        Vector3 sourceAngularVelocity = physics.GetAngularVelocity(body);
        bool pushedForward = false;
        if (!ExitClear(solidWorld, portals, entity, transformedCenter, exitHalf, collisionMask))
        {
            bool found = false;
            for (int hu = 1; hu <= 100; hu++)
            {
                Vector3 candidate = transformedCenter + exitNormal * (hu * SourcePlayer.UnitPerHu);
                if (chosen.Exit.Frame.SignedDistance(candidate) < 0f ||
                    !ExitClear(solidWorld, portals, entity, candidate, exitHalf, collisionMask))
                    continue;
                transformedCenter = candidate;
                transformedPos += exitNormal * (hu * SourcePlayer.UnitPerHu);
                pushedForward = true;
                found = true;
                break;
            }
            if (!found)
            {
                Vector3 rollback = FindSafeEntryRollback(
                    solidWorld, portals, entity, chosen.Entry.Frame,
                    previousPose.Position, prevCenter, previousHalf, collisionMask);
                Vector3 entryNormal = chosen.Entry.Frame.Normal;
                if (dynamicBody && entryNormal.LengthSquared() > 1e-6f)
                {
                    entryNormal = Vector3.Normalize(entryNormal);
                    float inwardSpeed = Vector3.Dot(sourceLinearVelocity, entryNormal);
                    if (inwardSpeed < 0f) sourceLinearVelocity -= entryNormal * inwardSpeed;
                }
                physics.SetPose(body, rollback, previousPose.Rotation);
                physics.SetVelocity(body, sourceLinearVelocity);
                physics.SetAngularVelocity(body, sourceAngularVelocity);
                return true;
            }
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
                chosen.Exit.Frame, mappedCenterForExitSpeed, exitSpeedHalf, GravityAccel);
            float forwardSpeed = Vector3.Dot(mappedVelocity, exitForward);
            if (forwardSpeed < minSpeed)
                mappedVelocity += exitForward * (minSpeed - forwardSpeed);
        }

        // Unity PortalableObject.cs:448-453 clips a pushed dynamic prop's
        // velocity against nearby exit geometry before the next physics step.
        if (pushedForward && dynamicBody)
            mappedVelocity = ClipExitVelocityAgainstNearbyColliders(
                solidWorld, portals, entity, transformedCenter, exitHalf, mappedVelocity, dt, collisionMask);

        physics.SetPose(body, transformedPos, transformedRot);
        physics.SetVelocity(body, mappedVelocity);
        physics.SetAngularVelocity(body, link.MapDirection(angularVelocity));
        recentExit[body] = chosen.Exit.Id;
        return true;
    }

    private void ResolveObjectSpaceCollision(IPhysicsWorld physics, PortalNetwork portals, IHullQuery solidWorld,
        uint body, uint entity, Vector3 center, Vector3 half, float dt, uint collisionMask)
    {
        if (dt <= 0f) return;
        Vector3 velocity = physics.GetVelocity(body);
        Vector3 gravityDisplacement = -Vector3.UnitY * GravityAccel * (0.5f * dt * dt);
        Vector3 predictedDelta = velocity * dt + gravityDisplacement;
        uint recentId = recentExit.GetValueOrDefault(body);
        if (portals.TraceObjectSpace(solidWorld, center, half, predictedDelta, entity, recentId,
                collisionMask) is not { } remoteHit)
            return;
        float distance = predictedDelta.Length();
        if (remoteHit.Fraction * distance >= distance || Vector3.Dot(predictedDelta, remoteHit.Normal) >= 0f)
            return;
        Vector3 direction = predictedDelta / distance;
        float beforeContact = MathF.Max(0f, remoteHit.Fraction * distance - TransformCollisionSkin);
        Vector3 stepToContact = direction * beforeContact;
        Vector3 remaining = predictedDelta - stepToContact;
        Vector3 slideRemainder = remaining - Vector3.Dot(remaining, remoteHit.Normal) * remoteHit.Normal;
        Vector3 resolvedDisplacement = stepToContact + slideRemainder;
        physics.SetVelocity(body, (resolvedDisplacement - gravityDisplacement) / dt);
    }

    // Unity PortalableObject.ResolveTransformCollisions (:551-659):
    // kinematic bodies resolve their transform against local and remote-space
    // blockers, then slide for up to MaxTransformSlideIterations (3) passes.
    private static (BodyPose Pose, Vector3 Center) ResolveKinematicTransformCollisions(
        IPhysicsWorld physics, PortalNetwork portals, IHullQuery solidWorld, uint body, uint entity,
        Vector3 startCenter, Vector3 desiredCenter, Vector3 half, BodyPose pose,
        uint recentExitId, uint collisionMask)
    {
        Vector3 remaining = desiredCenter - startCenter;
        if (remaining.LengthSquared() <= 1e-7f) return (pose, desiredCenter);
        Vector3 resolvedCenter = startCenter;
        for (int iteration = 0; iteration < 3 && remaining.LengthSquared() > 1e-7f; iteration++)
        {
            float distance = remaining.Length();
            Vector3 direction = remaining / distance;
            float nearestDistance = float.PositiveInfinity;
            PhysicsHit nearest = default;
            bool foundBlocker = false;
            foreach (var hit in solidWorld.SweepBoxAll(
                         resolvedCenter, half, Quaternion.Identity, remaining, collisionMask))
            {
                if (hit.Entity == entity || portals.CanIgnoreSurface(
                        hit, resolvedCenter, half, remaining, Vector3.UnitY))
                    continue;
                float hitDistance = Math.Clamp(hit.Fraction, 0f, 1f) * distance;
                if (hitDistance >= nearestDistance) continue;
                nearest = hit;
                nearestDistance = hitDistance;
                foundBlocker = true;
            }

            if (portals.TraceObjectSpace(solidWorld, resolvedCenter, half, remaining,
                    entity, recentExitId, collisionMask) is { } remoteHit)
            {
                float hitDistance = Math.Clamp(remoteHit.Fraction, 0f, 1f) * distance;
                if (hitDistance < nearestDistance)
                {
                    nearest = remoteHit;
                    nearestDistance = hitDistance;
                    foundBlocker = true;
                }
            }

            if (!foundBlocker)
            {
                resolvedCenter += remaining;
                remaining = Vector3.Zero;
                break;
            }

            float stepDistance = MathF.Max(0f, nearestDistance - TransformCollisionSkin);
            Vector3 step = direction * stepDistance;
            resolvedCenter += step;
            Vector3 leftover = remaining - step;
            Vector3 slide = nearest.Normal.LengthSquared() > 1e-6f
                ? leftover - Vector3.Dot(leftover, nearest.Normal) * nearest.Normal
                : Vector3.Zero;
            if ((slide - leftover).LengthSquared() <= 1e-7f)
            {
                remaining = Vector3.Zero;
                break;
            }
            remaining = slide;
        }

        Vector3 resolvedPosition = pose.Position + resolvedCenter - desiredCenter;
        if (resolvedPosition == pose.Position) return (pose, desiredCenter);
        physics.SetPose(body, resolvedPosition, pose.Rotation);
        return (pose with { Position = resolvedPosition }, resolvedCenter);
    }

    // Unity PortalableObject.ProcessMovement clears recentExitPortal before
    // resolving the next remote-space collision once the whole AABB has cleared.
    private void ClearRecentExitIfSeparated(PortalNetwork portals, uint body, Vector3 center, Vector3 half)
    {
        if (!recentExit.TryGetValue(body, out uint exitId)) return;
        foreach (var passage in portals.Passages)
        {
            if (passage.Entry.Id != exitId) continue;
            Vector3 normal = passage.Entry.Frame.Normal;
            float distance = Vector3.Dot(center - passage.Entry.Frame.Position, normal);
            float normalExtent = Vector3.Dot(Vector3.Abs(normal), half);
            if (distance > ExitClearance + normalExtent) recentExit.Remove(body);
            return;
        }
        recentExit.Remove(body);
    }

    private static bool ExitClear(IHullQuery world, PortalNetwork portals, uint entity,
        Vector3 center, Vector3 half, uint collisionMask)
    {
        return !world.OverlapBox(center, half, Quaternion.Identity, collisionMask)
            .Any(h => h.Entity != entity && !portals.CanIgnoreSurface(h, center, half, Vector3.Zero, Vector3.UnitY) &&
                h.Penetration > TransformCollisionSkin);
    }

    private static Vector3 ClipExitVelocityAgainstNearbyColliders(IHullQuery world,
        PortalNetwork portals, uint entity, Vector3 center, Vector3 half, Vector3 velocity, float dt,
        uint collisionMask)
    {
        if (dt <= 0f || velocity.LengthSquared() <= 1e-6f) return velocity;

        float castSkin = MathF.Max(TransformCollisionSkin, UnityDefaultContactOffset);
        Vector3 castHalf = half + new Vector3(castSkin);
        for (int planeCount = 0; planeCount < 4; planeCount++)
        {
            float speed = velocity.Length();
            if (speed <= 0.0001f) break;
            Vector3 sweepDelta = velocity * dt;
            float castDistance = sweepDelta.Length() + castSkin;
            if (castDistance <= 1e-6f) break;
            Vector3 direction = velocity / speed;

            PhysicsHit? nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var hit in world.SweepBoxAll(center, castHalf, Quaternion.Identity,
                         direction * castDistance, collisionMask))
            {
                if (hit.Entity == entity || portals.CanIgnoreSurface(hit, center, half, sweepDelta, Vector3.UnitY))
                    continue;
                float hitDistance = Math.Clamp(hit.Fraction, 0f, 1f) * castDistance;
                if (hitDistance >= nearestDistance) continue;
                nearestDistance = hitDistance;
                nearest = hit;
            }

            if (nearest is not { } contact) break;
            Vector3 normal = contact.Normal;
            if (normal.LengthSquared() <= 1e-12f) break;
            normal = Vector3.Normalize(normal);
            float inwardSpeed = Vector3.Dot(velocity, normal);
            if (inwardSpeed >= -0.0001f) break;
            velocity -= normal * inwardSpeed;
        }
        return velocity;
    }

    private static Vector3 FindSafeEntryRollback(IHullQuery world, PortalNetwork portals, uint entity,
        PortalFrame entry, Vector3 previousRoot, Vector3 previousCenter, Vector3 half, uint collisionMask)
    {
        Vector3 normal = entry.Normal;
        if (normal.LengthSquared() < 1e-12f) return previousRoot;
        normal = Vector3.Normalize(normal);
        float centerDistance = entry.SignedDistance(previousCenter);
        float normalExtent = Vector3.Dot(Vector3.Abs(normal), half);
        float requiredBackoff = MathF.Max(0f, normalExtent + TransformCollisionSkin - centerDistance);
        int firstDistanceHu = (int)MathF.Ceiling(requiredBackoff / SourcePlayer.UnitPerHu);
        for (int hu = firstDistanceHu; hu <= firstDistanceHu + 100; hu++)
        {
            Vector3 offset = normal * (hu * SourcePlayer.UnitPerHu);
            Vector3 candidateRoot = previousRoot + offset;
            Vector3 candidateCenter = previousCenter + offset;
            if (ExitClear(world, portals, entity, candidateCenter, half, collisionMask)) return candidateRoot;
        }
        return previousRoot;
    }

    private static uint GetTransformCollisionMask(PortalNetwork portals, SceneObject obj, ColliderSpec collider)
    {
        uint mask = UnityDefaultRaycastLayers;
        if (portals.LayerTags is not { } layerTags) return mask;
        int layer = obj.Layer ?? (int)collider.Layer;
        if (layer < 0 || layer >= LayerTagSettings.LayerCount) return mask;
        return mask & layerTags.CollisionMasks[layer];
    }

    // Unity PortalableObject.EnsureForItemLayer walks from the collider up
    // through its ancestors, so either the collider or its scene root can be
    // the Item-layer object in the flattened runtime representation.
    private static bool IsPortalableItem(PortalNetwork portals, SceneObject obj, ColliderSpec collider)
    {
        if (portals.LayerTags is not { } layerTags) return false;
        int itemLayer = layerTags.NameToLayer("Item");
        if (itemLayer < 0) return false;
        return obj.Layer == itemLayer || collider.Layer == (uint)itemLayer;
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
