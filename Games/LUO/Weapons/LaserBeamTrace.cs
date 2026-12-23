using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

internal readonly record struct LaserBeamSegment(Vector3 Start, Vector3 End);

internal static class LaserBeamTrace
{
    private const int MaxSegments = 500;
    private const float MaxDistanceUu = 250f;
    private const uint RayMask = uint.MaxValue & ~(1u << 2);

    public static void Trace(SourceBrushWorld world, IReadOnlyList<SceneObject> objects, Vector3 start, Vector3 direction,
        PortalPassage? portals, List<LaserBeamSegment> segments, List<(Vector3 Point, Vector3 Normal)> impacts)
    {
        segments.Clear();
        impacts.Clear();
        Cast(world, objects, portals, start, Vector3.Normalize(direction), MaxDistanceUu * SourcePlayer.UnitPerHu,
            0, segments, impacts);
    }

    private static void Cast(SourceBrushWorld world, IReadOnlyList<SceneObject> objects, PortalPassage? portals,
        Vector3 start, Vector3 dir, float remaining, int depth, List<LaserBeamSegment> segments,
        List<(Vector3, Vector3)> impacts)
    {
        if (depth >= MaxSegments || remaining <= 1e-5f) return;
        var hit = world.Raycast(start, dir * remaining, RayMask, ignore: 0);
        if (hit is null)
        {
            segments.Add(new(start, start + dir * remaining));
            return;
        }
        var h = hit.Value;
        segments.Add(new(start, h.Point));
        var obj = WeaponGameplayTags.FindObject(objects, h.Entity);
        if (portals is { SupportsPlayer: true } && TryPortalExit(portals, h, dir, out var outPos, out var outDir))
        {
            Cast(world, objects, portals, outPos, outDir, remaining * (1f - h.Fraction), depth + 1, segments, impacts);
            return;
        }
        var normal = h.Normal;
        if (normal.LengthSquared() > 1e-8f)
        {
            normal = Vector3.Normalize(normal);
            bool reflect = WeaponGameplayTags.IsReflector(obj) ||
                (Vector3.Dot(dir, normal) < -.01f && WeaponGameplayTags.IsLaserReceiver(obj) == false);
            if (reflect)
            {
                var reflectDir = Vector3.Reflect(dir, normal);
                Cast(world, objects, portals, h.Point, reflectDir, remaining * (1f - h.Fraction), depth + 1, segments, impacts);
                return;
            }
        }
        if (WeaponGameplayTags.IsLaserReceiver(obj))
            impacts.Add((h.Point, h.Normal));
        else
            impacts.Add((h.Point, h.Normal));
    }

    private static bool TryPortalExit(PortalPassage passage, PhysicsHit hit, Vector3 dir,
        out Vector3 outPos, out Vector3 outDir)
    {
        outPos = default;
        outDir = default;
        if (hit.Entity != passage.Entry.SurfaceId && hit.Entity != passage.Exit.SurfaceId) return false;
        var entry = passage.Entry.Frame;
        if (Vector3.Dot(hit.Normal, entry.Normal) < 0.65f) return false;
        var nudged = hit.Point + dir * 0.3f;
        outPos = passage.Link.MapPoint(nudged);
        outDir = passage.Link.MapDirection(dir);
        return outDir.LengthSquared() > 1e-8f;
    }
}