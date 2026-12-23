using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

internal readonly record struct LaserBeamSegment(Vector3 Start, Vector3 End);

internal static class LaserBeamTrace
{
    private const int MaxSegments = 500;
    // Unity LaserWeapon.cs:211 uses Unity world units (UU), not Hammer units.
    private const float MaxDistanceUu = 250f;
    private const float PortalNudgeUu = 0.3f; // Unity LaserWeapon.cs:166: hit.point += dr.dir * .3f
    private const uint RayMask = uint.MaxValue & ~(1u << 2);

    public static void Trace(SourceBrushWorld world, IReadOnlyList<SceneObject> objects, Vector3 start, Vector3 direction,
        IReadOnlyList<PortalPassage> passages, List<LaserBeamSegment> segments, List<(Vector3 Point, Vector3 Normal)> impacts)
    {
        segments.Clear();
        impacts.Clear();
        Cast(world, objects, passages, start, Vector3.Normalize(direction), MaxDistanceUu,
            0, segments, impacts);
    }

    private static void Cast(SourceBrushWorld world, IReadOnlyList<SceneObject> objects, IReadOnlyList<PortalPassage> passages,
        Vector3 start, Vector3 dir, float remaining, int depth, List<LaserBeamSegment> segments,
        List<(Vector3, Vector3)> impacts)
    {
        if (depth >= MaxSegments || remaining <= 1e-5f) return;

        // Probe solid world and active portal aperture rectangles; closest hit wins
        // (mirrors Unity LaserWeapon.cs:164 hitting SimplePortal's aperture collider).
        var wallHit = world.Raycast(start, dir * remaining, RayMask, ignore: 0);
        float wallDist = wallHit is { } wh ? wh.Fraction * remaining : float.PositiveInfinity;

        if (TryHitPortalAperture(passages, start, dir, MathF.Min(remaining, wallDist),
                out var hitPassage, out Vector3 portalHitPoint, out float portalDist))
        {
            segments.Add(new(start, portalHitPoint));
            Vector3 nudged = portalHitPoint + dir * PortalNudgeUu;
            Vector3 outPos = hitPassage.Link.MapPoint(nudged);
            Vector3 outDir = hitPassage.Link.MapDirection(dir);
            if (outDir.LengthSquared() > 1e-8f)
            {
                Cast(world, objects, passages, outPos, Vector3.Normalize(outDir),
                    remaining - portalDist, depth + 1, segments, impacts);
            }
            return;
        }

        if (wallHit is null)
        {
            segments.Add(new(start, start + dir * remaining));
            return;
        }

        var h = wallHit.Value;
        segments.Add(new(start, h.Point));
        var obj = WeaponGameplayTags.FindObject(objects, h.Entity);

        // Unity LaserWeapon.cs:175: ONLY Reflector or LaserReceiver reflects; ordinary walls stop & play impact VFX.
        if ((WeaponGameplayTags.IsReflector(obj) || WeaponGameplayTags.IsLaserReceiver(obj)) &&
            h.Normal.LengthSquared() > 1e-8f)
        {
            var normal = Vector3.Normalize(h.Normal);
            var reflectDir = Vector3.Reflect(dir, normal);
            Cast(world, objects, passages, h.Point, reflectDir, remaining * (1f - h.Fraction), depth + 1, segments, impacts);
            return;
        }

        // Unity LaserWeapon.cs:181-188: Enemy hit disables its LaserManager.isEmit, then plays the same impact VFX.
        if (WeaponGameplayTags.IsEnemy(obj) && obj != null)
            obj.Properties["isEmit"] = "false";

        impacts.Add((h.Point, h.Normal));
    }

    private static bool TryHitPortalAperture(IReadOnlyList<PortalPassage> passages, Vector3 start, Vector3 dir,
        float maxDist, out PortalPassage bestPassage, out Vector3 bestPoint, out float bestDist)
    {
        bestPassage = default!;
        bestPoint = default;
        bestDist = maxDist;
        bool found = false;

        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var entry = passage.Entry.Frame;
            Vector3 normal = entry.Normal;
            float denom = Vector3.Dot(dir, normal);
            // Ray must approach the portal from the front face.
            if (denom >= -1e-5f) continue;

            float t = Vector3.Dot(entry.Position - start, normal) / denom;
            if (t <= 1e-4f || t >= bestDist) continue;

            Vector3 p = start + dir * t;
            Vector3 local = entry.ToLocal(p);
            if (MathF.Abs(local.X) <= entry.HalfSize.X && MathF.Abs(local.Y) <= entry.HalfSize.Y)
            {
                bestDist = t;
                bestPoint = p;
                bestPassage = passage;
                found = true;
            }
        }
        return found;
    }
}
