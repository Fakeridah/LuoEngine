using System.Globalization;
using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public sealed record PortalSide(uint Id, uint SurfaceId, PortalFrame Frame);
public sealed record PortalPassage(PortalSide Entry, PortalSide Exit, PortalLink Link)
{
    // The current player hull supports gravity along the world Y axis.
    public bool SupportsPlayer => MathF.Abs(Vector3.Dot(Link.MapDirection(Vector3.UnitY), Vector3.UnitY)) > .9999f;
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
        if (distance < -tolerance || distance > reach + tolerance) return false;
        Vector3 plane = center - frame.Normal * distance;
        Vector3 exit = passage.Link.MapPoint(plane);
        var mapped = MapHull(passage.Link, half);
        return PortalSpace.Fits(frame, plane, half) && PortalSpace.Fits(passage.Exit.Frame, exit, half) &&
            PortalSpace.FitsOriented(passage.Exit.Frame, exit, mapped.Half, mapped.Rotation);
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

    // The host face and surfaces entirely behind the opening do not block the local hull.
    public bool CanIgnoreSurface(PhysicsHit hit, Vector3 center, Vector3 half, Vector3 delta)
    {
        foreach (var passage in passages)
        {
            if (!passage.SupportsPlayer) continue;
            var frame = passage.Entry.Frame;
            bool hostFace = hit.Entity == passage.Entry.SurfaceId && Vector3.Dot(hit.Normal, frame.Normal) >= .8f;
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
            // A blocked destination must never let the centre pass through the host wall.
            if (PortalSpace.TryCross(link, center, center + delta, half, out var crossing) &&
                !ExitClear(world, passage, crossing.EntryPoint, half, mask))
                Consider(new(0, passage.Exit.SurfaceId, crossing.Fraction, 0, frame.Normal, crossing.EntryPoint));
        }
        return nearest;
    }

    public bool IsHullClear(IHullQuery world, Vector3 center, Vector3 half, float tolerance, uint mask = uint.MaxValue)
    {
        foreach (var hit in world.OverlapBox(center, half, Quaternion.Identity, mask))
        {
            if (hit.Penetration <= tolerance) continue;
            if (passages.Any(p => p.SupportsPlayer &&
                (p.Entry.SurfaceId == hit.Entity || HiddenFace(p.Entry.Frame, hit)) &&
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
}
