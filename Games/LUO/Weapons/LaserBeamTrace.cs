using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

internal readonly record struct LaserBeamSegment(Vector3 Start, Vector3 End);

internal static class LaserBeamTrace
{
    // Player.prefab overrides LaserGun.prefab's default maxLaserLines=100 to
    // 88; drCast draws one segment per index and recurses while index < 87.
    private const int UnityMaxLaserLines = 88;
    private const int MaxSegments = UnityMaxLaserLines - 1;
    // Unity LaserWeapon.cs:211 draws 100 UU on a miss; its RaycastIgnoringOwner
    // uses Mathf.Infinity for every segment that has a hit to find.
    private const float NoHitLineLengthUu = 100f;
    private const float PortalNudgeUu = 0.3f; // Unity LaserWeapon.cs:166: hit.point += dr.dir * .3f
    // Player.prefab overrides LaserWeapon.layerMask to 4491 (Unity layer bits).
    internal const uint UnityRayMask = 4491u;

    public static void Trace(SourceBrushWorld world, IPhysicsWorld physics, IReadOnlyList<SceneObject> objects,
        Vector3 start, Vector3 direction,
        IReadOnlyList<PortalPassage> passages, IReadOnlyList<PortalSide> unpairedPortals,
        List<LaserBeamSegment> segments, List<(Vector3 Point, Vector3 Normal)> impacts,
        List<Vector3> crossoverMarkers)
    {
        segments.Clear();
        impacts.Clear();
        crossoverMarkers.Clear();
        CollectBounds(world, objects, passages, unpairedPortals,
            out bool hasBounds, out Vector3 boundsMin, out Vector3 boundsMax);
        Cast(world, physics, objects, passages, start, Vector3.Normalize(direction), hasBounds, boundsMin, boundsMax,
            0, unpairedPortals, segments, impacts, crossoverMarkers);
    }

    internal static PhysicsHit? RaycastClosest(SourceBrushWorld world, IPhysicsWorld physics,
        Vector3 origin, Vector3 displacement, uint mask)
    {
        PhysicsHit? brushHit = world.Raycast(origin, displacement, mask, ignore: 0);
        PhysicsHit? bodyHit = physics.Raycast(origin, displacement, mask, ignore: 0, sensors: false);
        if (brushHit is null) return bodyHit;
        if (bodyHit is null) return brushHit;
        return bodyHit.Value.Fraction < brushHit.Value.Fraction ? bodyHit : brushHit;
    }

    internal static float SceneRayDistance(SourceBrushWorld world, IReadOnlyList<SceneObject> objects,
        IReadOnlyList<PortalPassage> passages, IReadOnlyList<PortalSide> unpairedPortals, Vector3 origin)
    {
        CollectBounds(world, objects, passages, unpairedPortals,
            out bool hasBounds, out Vector3 boundsMin, out Vector3 boundsMax);
        return hasBounds ? MathF.Max(NoHitLineLengthUu, FarthestBoundsDistance(origin, boundsMin, boundsMax))
            : NoHitLineLengthUu;
    }

    private static void CollectBounds(SourceBrushWorld world, IReadOnlyList<SceneObject> objects,
        IReadOnlyList<PortalPassage> passages, IReadOnlyList<PortalSide> unpairedPortals,
        out bool hasBounds, out Vector3 boundsMin, out Vector3 boundsMax)
    {
        var edges = new List<(Vector3 A, Vector3 B)>();
        world.CollectBrushEdges(edges);
        hasBounds = false;
        boundsMin = boundsMax = default;
        foreach (var (a, b) in edges)
        {
            IncludeBoundsPoint(a, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(b, ref hasBounds, ref boundsMin, ref boundsMax);
        }
        foreach (var obj in objects)
        {
            if (obj.Collider is not { } collider || collider.Kind == ShapeKind.None) continue;
            Vector3 scale = Vector3.Abs(obj.Scale);
            Vector3 localHalf = collider.Kind switch
            {
                ShapeKind.Sphere => new(collider.Radius * scale.X, collider.Radius * scale.Y, collider.Radius * scale.Z),
                ShapeKind.Capsule => new(collider.Radius * scale.X, collider.Height * .5f * scale.Y, collider.Radius * scale.Z),
                _ => collider.HalfExtents * scale,
            };
            if (!float.IsFinite(localHalf.LengthSquared())) continue;
            Vector3 center = obj.Position + Vector3.Transform(collider.Center * obj.Scale, obj.Rotation);
            Vector3 half = WorldAabbExtents(localHalf, obj.Rotation);
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                IncludeBoundsPoint(center + new Vector3(half.X * x, half.Y * y, half.Z * z),
                    ref hasBounds, ref boundsMin, ref boundsMax);
        }
        foreach (var passage in passages)
        {
            var frame = passage.Entry.Frame;
            Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation) * frame.HalfSize.X;
            Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation) * frame.HalfSize.Y;
            IncludeBoundsPoint(frame.Position - right - up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position - right + up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position + right - up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position + right + up, ref hasBounds, ref boundsMin, ref boundsMax);
        }
        foreach (var portal in unpairedPortals)
        {
            var frame = portal.Frame;
            Vector3 right = Vector3.Transform(Vector3.UnitX, frame.Rotation) * frame.HalfSize.X;
            Vector3 up = Vector3.Transform(Vector3.UnitY, frame.Rotation) * frame.HalfSize.Y;
            IncludeBoundsPoint(frame.Position - right - up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position - right + up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position + right - up, ref hasBounds, ref boundsMin, ref boundsMax);
            IncludeBoundsPoint(frame.Position + right + up, ref hasBounds, ref boundsMin, ref boundsMax);
        }
    }

    private static void Cast(SourceBrushWorld world, IPhysicsWorld physics,
        IReadOnlyList<SceneObject> objects, IReadOnlyList<PortalPassage> passages,
        Vector3 start, Vector3 dir, bool hasBounds, Vector3 boundsMin, Vector3 boundsMax, int depth,
        IReadOnlyList<PortalSide> unpairedPortals, List<LaserBeamSegment> segments,
        List<(Vector3, Vector3)> impacts, List<Vector3> crossoverMarkers)
    {
        if (depth >= MaxSegments) return;
        crossoverMarkers.Add(start); // Unity LaserWeapon.drCast activates CrossoverVFX at each segment start.
        float rayDistance = hasBounds
            ? MathF.Max(NoHitLineLengthUu, FarthestBoundsDistance(start, boundsMin, boundsMax))
            : NoHitLineLengthUu;

        // Probe solid world and active portal aperture rectangles; closest hit wins
        // (mirrors Unity LaserWeapon.cs:164 hitting SimplePortal's aperture collider).
        var wallHit = RaycastClosest(world, physics, start, dir * rayDistance, UnityRayMask);
        float wallDist = wallHit is { } wh ? wh.Fraction * rayDistance : float.PositiveInfinity;

        if (TryHitPortalAperture(passages, unpairedPortals, start, dir,
                MathF.Min(rayDistance, wallDist), out var hitPassage,
                out Vector3 portalHitPoint, out _))
        {
            segments.Add(new(start, portalHitPoint));
            // Unity hits a placed portal's SimplePortal collider even before
            // its partner is placed. That ray stops at the aperture without
            // reflecting or playing wall-impact VFX.
            if (hitPassage is null) return;
            Vector3 nudged = portalHitPoint + dir * PortalNudgeUu;
            Vector3 outPos = hitPassage.Link.MapPoint(nudged);
            Vector3 outDir = hitPassage.Link.MapDirection(dir);
            if (outDir.LengthSquared() > 1e-8f)
            {
                Cast(world, physics, objects, passages, outPos, Vector3.Normalize(outDir), hasBounds, boundsMin, boundsMax,
                    depth + 1, unpairedPortals, segments, impacts, crossoverMarkers);
            }
            return;
        }

        if (wallHit is null)
        {
            segments.Add(new(start, start + dir * NoHitLineLengthUu));
            crossoverMarkers.Add(start + dir * NoHitLineLengthUu); // Unity also marks the no-hit endpoint.
            return;
        }

        var h = wallHit.Value;
        segments.Add(new(start, h.Point));
        var obj = WeaponGameplayTags.FindObject(objects, h.Entity);

        // Unity LaserWeapon.cs:175: ONLY Reflector or LaserReceiver reflects; ordinary walls stop & play impact VFX.
        bool canContinue = depth + 1 < MaxSegments;
        if (canContinue &&
            (WeaponGameplayTags.IsReflector(obj) || WeaponGameplayTags.IsLaserReceiver(obj)) &&
            h.Normal.LengthSquared() > 1e-8f)
        {
            var normal = Vector3.Normalize(h.Normal);
            var reflectDir = Vector3.Reflect(dir, normal);
            Cast(world, physics, objects, passages, h.Point, reflectDir, hasBounds, boundsMin, boundsMax,
                depth + 1, unpairedPortals, segments, impacts, crossoverMarkers);
            return;
        }

        // Unity LaserWeapon.cs:181-188: Enemy hit disables its LaserManager.isEmit, then plays the same impact VFX.
        if (canContinue && WeaponGameplayTags.IsEnemy(obj) && obj != null)
            obj.Properties["isEmit"] = "false";

        crossoverMarkers.Add(h.Point); // Unity places the terminal impact marker at the hit point.
        impacts.Add((h.Point, h.Normal));
    }

    private static void IncludeBoundsPoint(Vector3 point, ref bool hasBounds, ref Vector3 min, ref Vector3 max)
    {
        if (!hasBounds)
        {
            min = max = point;
            hasBounds = true;
            return;
        }
        min = Vector3.Min(min, point);
        max = Vector3.Max(max, point);
    }

    private static float FarthestBoundsDistance(Vector3 origin, Vector3 min, Vector3 max) =>
        Vector3.Max(Vector3.Abs(min - origin), Vector3.Abs(max - origin)).Length();

    private static Vector3 WorldAabbExtents(Vector3 half, Quaternion rotation)
    {
        Vector3 x = Vector3.Transform(new Vector3(half.X, 0, 0), rotation);
        Vector3 y = Vector3.Transform(new Vector3(0, half.Y, 0), rotation);
        Vector3 z = Vector3.Transform(new Vector3(0, 0, half.Z), rotation);
        return Vector3.Abs(x) + Vector3.Abs(y) + Vector3.Abs(z);
    }

    private static bool TryHitPortalAperture(IReadOnlyList<PortalPassage> passages,
        IReadOnlyList<PortalSide> unpairedPortals, Vector3 start, Vector3 dir, float maxDist,
        out PortalPassage? bestPassage, out Vector3 bestPoint, out float bestDist)
    {
        bestPassage = null;
        bestPoint = default;
        bestDist = maxDist;
        bool found = false;

        foreach (var passage in passages)
        {
            // Unity LaserWeapon.drCast only continues through the player's
            // SimplePortal pair. Authored PortalDoorPair portals do not carry
            // SimplePortal components and must remain opaque to the beam.
            if (!passage.SupportsPlayer || !PortalNetwork.IsWeaponPortal(passage.Entry.Id)) continue;
            if (!TryRayHitPortalAperture(passage.Entry.Frame, start, dir, bestDist,
                    out Vector3 point, out float distance)) continue;
            bestDist = distance;
            bestPoint = point;
            bestPassage = passage;
            found = true;
        }
        foreach (var portal in unpairedPortals)
        {
            if (!PortalNetwork.IsWeaponPortal(portal.Id) ||
                !TryRayHitPortalAperture(portal.Frame, start, dir, bestDist,
                    out Vector3 point, out float distance)) continue;
            bestDist = distance;
            bestPoint = point;
            bestPassage = null;
            found = true;
        }
        return found;
    }

    private static bool TryRayHitPortalAperture(PortalFrame entry, Vector3 start, Vector3 dir,
        float maxDist, out Vector3 point, out float distance)
    {
        point = default;
        distance = maxDist;
        Vector3 normal = entry.Normal;
        float denom = Vector3.Dot(dir, normal);
        // Unity raycasts the portal's BoxCollider from either face.
        if (MathF.Abs(denom) <= 1e-5f) return false;
        float t = Vector3.Dot(entry.Position - start, normal) / denom;
        if (t <= 1e-4f || t >= maxDist) return false;
        Vector3 hitPoint = start + dir * t;
        Vector3 local = entry.ToLocal(hitPoint);
        if (MathF.Abs(local.X) > entry.HalfSize.X || MathF.Abs(local.Y) > entry.HalfSize.Y)
            return false;
        point = hitPoint;
        distance = t;
        return true;
    }
}
