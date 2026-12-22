using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Movement;

// Source engine static-world collision, ported from the CS:GO brush trace path.
//
// The authoritative algorithm is CM_ClipBoxToBrush in cstrike15_src-master:
//   engine/cmodel.cpp:1511
// For a convex brush, each side plane is expanded by the traced hull's extents
// (DotProductAbs(normal, extents)), then the sweep interval is clipped against
// every plane. The latest entering plane becomes the contact normal. This is a
// deterministic slab clip: no broadphase, no convex-sweep separating axes, and
// no penetration heuristics from a general-purpose physics engine.
//
// Scope (D33): STATIC world geometry only. Jolt continues to solve/query dynamic
// bodies. SourcePlayer combines both: brush hits for static geometry, Jolt hits
// for non-brush (dynamic) bodies.

/// <summary>One brush side plane in world space: dot(normal, p) = distance.</summary>
public readonly record struct SourcePlane(Vector3 Normal, float Distance);

/// <summary>
/// A convex brush. Boxes become 6 planes (oriented by the object transform).
/// Static triangle meshes are represented as thin one-sided planes with an
/// outer slab so a hull sweep has a well-defined contact interval.
/// </summary>
public sealed class SourceBrush
{
    public required uint Body { get; init; }
    public required uint Entity { get; init; }
    public required uint Layer { get; init; }
    public required SourcePlane[] Planes { get; init; }
}

/// <summary>
/// Deterministic Source-style hull vs brush trace. Pure C#, synchronous, no Jolt.
/// </summary>
public sealed class SourceBrushWorld
{
    private const float DIST_EPSILON = 0.03125f * (1f / 52.4934383202f); // Source DIST_EPSILON in world units
    private static readonly Vector3[] BoxAxes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
    private readonly List<SourceBrush> brushes = [];

    private SourceBrushWorld() { }

    /// <summary>Read-only view of the built brushes, for differential verification.</summary>
    public IReadOnlyList<SourceBrush> Brushes => brushes;

    /// <summary>
    /// Build a brush world with real Jolt body ids so SourcePlayer can ignore
    /// bodies the same way it does for Jolt hits.
    /// </summary>
    public static SourceBrushWorld Create(IEnumerable<SceneObject> objects, uint playerLayer,
        LayerTagSettings? layerTags, IReadOnlyDictionary<uint, uint> entityToBody)
    {
        var world = new SourceBrushWorld();
        foreach (var obj in objects)
        {
            var spec = obj.Collider;
            if (spec is null || spec.Sensor || spec.Motion != MotionKind.Static) continue;
            if (!CollisionAllowed(layerTags, spec.Layer, (int)playerLayer)) continue;
            if (!entityToBody.TryGetValue(obj.Id, out uint body)) continue;

            // A Box is one convex brush. A mesh expands into one convex
            // triangle-brush per triangle; each is an independent solid slab.
            if (spec.Kind == ShapeKind.Box)
            {
                var planes = BoxPlanes(obj, spec);
                if (planes.Length > 0)
                    world.brushes.Add(new SourceBrush { Body = body, Entity = obj.Id, Layer = spec.Layer, Planes = planes });
            }
            else if (spec.Kind == ShapeKind.Mesh)
            {
                foreach (var planes in MeshBrushes(obj, spec))
                    world.brushes.Add(new SourceBrush { Body = body, Entity = obj.Id, Layer = spec.Layer, Planes = planes });
            }
        }
        return world;
    }

    private static bool CollisionAllowed(LayerTagSettings? tags, uint other, int player)
    {
        if (tags is null) return true;
        return tags.GetCollision(player, (int)other);
    }

    // World-space planes of an oriented box. The object's scale is applied to
    // the collider half-extents before rotation, matching Jolt AddBody.
    private static SourcePlane[] BoxPlanes(SceneObject obj, ColliderSpec spec)
    {
        Vector3 half = spec.HalfExtents * Vector3.Abs(obj.Scale);
        Vector3 center = obj.Position + Vector3.Transform(spec.Center * obj.Scale, obj.Rotation);
        var axes = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            Vector3 axis = Vector3.Transform(BoxAxes[i], obj.Rotation);
            axes[i] = axis.LengthSquared() < 1e-12f ? BoxAxes[i] : Vector3.Normalize(axis);
        }
        var planes = new SourcePlane[6];
        for (int i = 0; i < 3; i++)
        {
            // axes[i] is this box's own local axis i in world space, so its
            // support half-extent along that axis is simply half[i]. (The old
            // support-dot formula mixed local components and collapsed rotated
            // boxes: a 1 HU-thick slanted wall became several HU thick.)
            float extent = half[i];
            planes[i * 2] = new(axes[i], Vector3.Dot(axes[i], center) + extent);
            planes[i * 2 + 1] = new(-axes[i], -Vector3.Dot(axes[i], center) + extent);
        }
        return planes;
    }

    // A static triangle becomes a thin convex prism: front face, back face,
    // and three edge planes pointing inward. This is a closed convex brush,
    // so CM_ClipBoxToBrush's enter/leave interval is well defined.
    private const float MeshThickness = 0.02f;
    private static IEnumerable<SourcePlane[]> MeshBrushes(SceneObject obj, ColliderSpec spec)
    {
        if (spec.MeshVertices is not { Length: >= 3 } v || spec.MeshIndices is null) yield break;
        for (int i = 0; i + 2 < spec.MeshIndices.Length; i += 3)
        {
            int ia = (int)spec.MeshIndices[i], ib = (int)spec.MeshIndices[i + 1], ic = (int)spec.MeshIndices[i + 2];
            if (ia >= v.Length || ib >= v.Length || ic >= v.Length) continue;
            Vector3 a = obj.Position + Vector3.Transform(v[ia] * obj.Scale, obj.Rotation);
            Vector3 b = obj.Position + Vector3.Transform(v[ib] * obj.Scale, obj.Rotation);
            Vector3 c = obj.Position + Vector3.Transform(v[ic] * obj.Scale, obj.Rotation);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);

            var planes = new List<SourcePlane>
            {
                new(n, Vector3.Dot(n, a)),
                new(-n, -Vector3.Dot(n, a) + MeshThickness)
            };
            // Edge planes: inward normal points toward the opposite vertex.
            AddEdgePlane(planes, a, b, c, n);
            AddEdgePlane(planes, b, c, a, n);
            AddEdgePlane(planes, c, a, b, n);
            yield return planes.ToArray();
        }
    }

    private static void AddEdgePlane(List<SourcePlane> planes, Vector3 p0, Vector3 p1, Vector3 opposite, Vector3 faceNormal)
    {
        Vector3 edge = p1 - p0;
        Vector3 side = Vector3.Cross(faceNormal, edge);
        if (side.LengthSquared() < 1e-12f) return;
        side = Vector3.Normalize(side);
        // Source brush convention: the solid is on the negative side of every
        // plane (dot(n,p) - dist <= 0). Edge normals must point AWAY from the
        // triangle interior, so the opposite vertex stays on the negative side.
        if (Vector3.Dot(side, opposite - p0) > 0) side = -side;
        planes.Add(new(side, Vector3.Dot(side, p0)));
    }

    /// <summary>
    /// Sweep an axis-aligned hull against every brush. Mirrors Source's
    /// CM_ClipBoxToBrush: expand each side by the hull extents, clip the
    /// [enter, leave] interval, keep the largest entering fraction.
    /// </summary>
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Vector3 delta,
        uint mask, uint ignore)
    {
        List<PhysicsHit> hits = [];
        foreach (var brush in brushes)
        {
            if (brush.Body == ignore) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;
            if (ClipBoxToBrush(center, half, delta, brush, out float fraction, out Vector3 normal))
                hits.Add(new PhysicsHit(brush.Body, brush.Entity, fraction, 0f, normal,
                    center + delta * fraction));
        }
        hits.Sort((a, b) => a.Fraction.CompareTo(b.Fraction));
        return hits;
    }

    /// <summary>
    /// Overlap an axis-aligned hull against static brushes. Returns the
    /// penetration depth and separating normal for each overlapping brush,
    /// matching the PhysicsHit fields SourcePlayer reads for occupancy checks.
    /// </summary>
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, uint mask, uint ignore)
    {
        List<PhysicsHit> hits = [];
        foreach (var brush in brushes)
        {
            if (brush.Body == ignore) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;

            float deepest = float.NegativeInfinity;
            Vector3 contactNormal = Vector3.Zero;
            foreach (var plane in brush.Planes)
            {
                float reach = Vector3.Dot(Vector3.Abs(plane.Normal), half);
                float signed = Vector3.Dot(plane.Normal, center) - (plane.Distance + reach);
                if (signed > deepest)
                {
                    deepest = signed;
                    contactNormal = plane.Normal;
                }
            }
            // Brush convention: inside means every plane signed <= 0. The
            // largest signed value is the penetration depth (positive).
            // A hull resting exactly on a face registers a tiny positive value
            // from float error; ignore it just like Jolt's contact offset so a
            // grounded player is not reported as overlapping the floor.
            if (deepest <= DIST_EPSILON) continue;
            // Match Jolt: Penetration positive, Normal is the separating
            // direction from the brush surface toward the hull.
            hits.Add(new PhysicsHit(brush.Body, brush.Entity, 0f, deepest - DIST_EPSILON, contactNormal, center));
        }
        return hits;
    }

    /// <summary>
    /// Port of CM_ClipBoxToBrush<cstrike15_src-master/engine/cmodel.cpp:1511>.
    /// Returns true only when the sweep enters the brush before leaving it.
    /// </summary>
    private static bool ClipBoxToBrush(Vector3 start, Vector3 half, Vector3 delta, SourceBrush brush,
        out float fraction, out Vector3 normal)
    {
        fraction = 1f;
        normal = Vector3.Zero;
        float enter = -1f, leave = 1f;
        bool startOut = false;
        SourcePlane? lead = null;

        foreach (var plane in brush.Planes)
        {
            // Source: dist = plane.dist + DotProductAbs(normal, extents)
            float expanded = plane.Distance +
                MathF.Abs(plane.Normal.X) * half.X +
                MathF.Abs(plane.Normal.Y) * half.Y +
                MathF.Abs(plane.Normal.Z) * half.Z;

            float d1 = Vector3.Dot(start, plane.Normal) - expanded;
            float d2 = Vector3.Dot(start + delta, plane.Normal) - expanded;

            if (d1 > 0f)
            {
                startOut = true;
                if (d2 > 0f) return false; // entirely in front
            }
            else if (d2 <= 0f)
            {
                continue; // entirely behind
            }

            if (d1 > d2)
            {
                float f = MathF.Max(0f, d1 - DIST_EPSILON) / (d1 - d2);
                if (f > enter) { enter = f; lead = plane; }
            }
            else
            {
                float f = (d1 + DIST_EPSILON) / (d1 - d2);
                if (f < leave) leave = f;
            }
        }

        if (!startOut) return false; // started inside; Jolt handles recovery
        if (enter >= leave || enter < 0f || enter >= 1f || lead is null) return false;
        fraction = enter;
        normal = lead.Value.Normal;
        return true;
    }

    /// <summary>Point/ray sweep against static brushes.</summary>
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask, uint ignore)
    {
        PhysicsHit? best = null;
        foreach (var brush in brushes)
        {
            if (brush.Body == ignore) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;
            var zero = Vector3.Zero;
            if (ClipBoxToBrush(origin, zero, displacement, brush, out float fraction, out Vector3 normal))
            {
                if (best is not { } b || fraction < b.Fraction)
                    best = new PhysicsHit(brush.Body, brush.Entity, fraction, 0f, normal, origin + displacement * fraction);
            }
        }
        return best;
    }
}
