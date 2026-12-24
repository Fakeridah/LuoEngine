using System.Numerics;
using Luo.Engine;
using Luo.ProcMesh;
using Luo.ProcMesh.Compat;
using Luo.ProcMesh.Collision;
using LUO.Game.Gameplay;

namespace LUO.Game.Movement;

// Source engine world collision, ported from the CS:GO brush trace path.
//
// The authoritative algorithm is CM_ClipBoxToBrush in cstrike15_src-master:
//   engine/cmodel.cpp:1511
// For a convex brush, each side plane is expanded by the traced hull's extents
// (DotProductAbs(normal, extents)), then the sweep interval is clipped against
// every plane. The latest entering plane becomes the contact normal. This is a
// deterministic slab clip: no broadphase, no convex-sweep separating axes, and
// no penetration heuristics from a general-purpose physics engine.
//
// Scope (D33): player collision against BOTH static world geometry and moving
// rigid bodies is resolved here with Source brush/plane semantics. Static
// colliders are built once; dynamic/kinematic bodies are re-read from their
// previous-tick Jolt poses and rebuilt as brushes. Jolt only solves rigid body
// dynamics; it no longer supplies the player's hull queries.
//
// Shape coverage:
//   Box      -> 6 oriented planes.
//   Mesh     -> one thin convex prism brush per triangle (irregular shapes).
//   Sphere   -> convex polytope brush from a 252-direction tangent set.
//   Capsule  -> convex polytope brush from the same direction set over its
//               segment support; exact top/bottom plates along local Y.

/// <summary>One brush side plane in world space: dot(normal, p) = distance.</summary>
public readonly record struct SourcePlane(Vector3 Normal, float Distance);

/// <summary>
/// A convex brush. Boxes become oriented plane sets; static or moving triangle
/// meshes expand into one thin convex brush per triangle; sphere/capsule use
/// support-plane polytopes. Every brush obeys Source's convention: the solid is
/// on the negative side of every plane.
/// </summary>
public sealed class SourceBrush
{
    public required uint Body { get; init; }
    public required uint Entity { get; init; }
    public required uint Layer { get; init; }
    public required SourcePlane[] Planes { get; init; }
    public bool Dynamic { get; init; }
    // Non-solid volumes (water, triggers) are built from the same Source plane
    // geometry but live in a separate list: solid hull queries never see them,
    // and sensor queries never see solid brushes (mirrors Jolt's sensors flag).
    public bool Sensor { get; init; }
}

/// <summary>
/// Deterministic Source-style hull vs brush queries. Pure C#, synchronous, no Jolt queries.
/// </summary>
public sealed class SourceBrushWorld : IHullQuery
{
    private const float DIST_EPSILON = 0.03125f * (1f / 52.4934383202f); // Source DIST_EPSILON in world units
    private const float MeshThickness = 0.02f;
    private static readonly Vector3[] BoxAxes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
    // Fixed support directions for curved primitives. Index 0..5 are the six
    // world axes so axis-aligned contacts (floor/ceiling/walls) stay exact;
    // the rest are a frequency-5 icosphere set (252 directions).
    private static readonly Vector3[] SupportDirections = BuildSupportDirections();
    private readonly List<SourceBrush> brushes = [];
    private readonly List<SourceBrush> sensorBrushes = [];
    private readonly List<DynamicSpec> dynamicSpecs = [];
    private readonly Dictionary<uint, List<SourceBrush>> dynamicByBody = [];
    private readonly Dictionary<uint, BodyPose> dynamicPoses = [];
    private readonly HashSet<uint> coveredBodies = [];
    private readonly Dictionary<uint, List<SourceBrush>> staticBrushesByEntity = [];
    private readonly Dictionary<uint, List<StaticSupplementalCollider>> staticSupplementalByEntity = [];
    private readonly HashSet<uint> portalCarvedEntityIds = [];
    private readonly Dictionary<uint, EntityCarveSnapshot> portalCarveSnapshots = [];
    private sealed record StaticSupplementalCollider(List<SourceBrush> Brushes, PortalCarveHostContext Host);
    private sealed class EntityCarveSnapshot(List<(uint PortalId, PortalFrame Frame)> openings, List<SourceBrush> brushes)
    {
        public List<(uint PortalId, PortalFrame Frame)> Openings { get; } = openings;
        public List<SourceBrush> Brushes { get; } = brushes;
    }
    private sealed record DynamicSpec(SceneObject Object, ColliderSpec Spec, uint Body, Vector3 Scale);

    private SourceBrushWorld() { }

    /// <summary>Read-only view of the built brushes, for differential verification.</summary>
    public IReadOnlyList<SourceBrush> Brushes => brushes;

    /// <summary>World-space edges of the live solid brushes, including portal carves.</summary>
    public void CollectBrushEdges(List<(Vector3 A, Vector3 B)> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        foreach (var brush in brushes)
            AppendBrushEdges(brush, edges);
    }

    private static void AppendBrushEdges(SourceBrush brush, List<(Vector3 A, Vector3 B)> edges)
    {
        var planes = brush.Planes;
        for (int i = 0; i < planes.Length; i++)
        {
            for (int j = i + 1; j < planes.Length; j++)
            {
                Vector3 dir = Vector3.Cross(planes[i].Normal, planes[j].Normal);
                float dirLenSq = dir.LengthSquared();
                if (dirLenSq < 1e-10f) continue;
                Vector3 point = (Vector3.Cross(planes[j].Normal, dir) * planes[i].Distance +
                    Vector3.Cross(dir, planes[i].Normal) * planes[j].Distance) / dirLenSq;
                float tMin = float.NegativeInfinity, tMax = float.PositiveInfinity;
                bool clipped = true;
                for (int k = 0; k < planes.Length; k++)
                {
                    if (k == i || k == j) continue;
                    float denom = Vector3.Dot(planes[k].Normal, dir);
                    float side = planes[k].Distance - Vector3.Dot(planes[k].Normal, point);
                    if (MathF.Abs(denom) < 1e-8f)
                    {
                        if (side < -1e-4f) { clipped = false; break; }
                        continue;
                    }
                    float t = side / denom;
                    if (denom > 0f) tMax = MathF.Min(tMax, t);
                    else tMin = MathF.Max(tMin, t);
                    if (tMin > tMax + 1e-5f) { clipped = false; break; }
                }
                if (!clipped || !(tMax > tMin + 1e-5f) || !float.IsFinite(tMin) || !float.IsFinite(tMax))
                    continue;
                edges.Add((point + dir * tMin, point + dir * tMax));
            }
        }
    }

    /// <summary>Body handles whose solid collision is answered by this brush world.</summary>
    public IReadOnlySet<uint> CoveredBodies => coveredBodies;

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
            if (spec is null || spec.Kind == ShapeKind.None) continue;
            bool sensor = spec.Sensor;
            // Solids respect the player's layer matrix; sensor volumes (water,
            // trigger zones) are queried by entity like Jolt's sensors flag and
            // are not filtered by the solid collision matrix.
            if (!sensor && !CollisionAllowed(layerTags, spec.Layer, (int)playerLayer)) continue;
            if (!entityToBody.TryGetValue(obj.Id, out uint body)) continue;

            if (spec.Motion == MotionKind.Static)
            {
                // Collider origin includes the collider center offset; meshes store
                // vertices relative to that origin (matches NativePhysicsWorld.AddBody).
                Vector3 origin = obj.Position + Vector3.Transform(spec.Center * obj.Scale, obj.Rotation);
                var built = BuildBrushes(spec, obj.Id, body, origin, obj.Rotation, obj.Scale,
                    dynamic: false, sensor: sensor);
                (sensor ? world.sensorBrushes : world.brushes).AddRange(built);
                if (!sensor)
                {
                    world.coveredBodies.Add(body);
                    world.staticBrushesByEntity[obj.Id] = built.ToList();
                }
                TryAppendProcCollisionBrushes(world, obj, body, origin, obj.Rotation, sensor);
            }
            else
            {
                // Dynamic and kinematic bodies are refreshed from their Jolt pose
                // at the start of each player step (previous-tick snapshot).
                world.dynamicSpecs.Add(new DynamicSpec(obj, spec, body, obj.Scale));
                if (!sensor) world.coveredBodies.Add(body);
            }
        }
        return world;
    }

    /// <summary>
    /// Rebuild brushes for moving bodies from their current rigid-body poses.
    /// SourcePlayer calls this once per fixed step before any trace/overlap, so
    /// the player reads the previous Jolt tick's pose snapshot.
    /// </summary>
    public void RefreshDynamic(IPhysicsWorld physics)
    {
        if (dynamicSpecs.Count == 0) return;
        bool changed = false;
        foreach (var item in dynamicSpecs)
        {
            BodyPose pose = physics.GetPose(item.Body);
            if (dynamicPoses.TryGetValue(item.Body, out var previous) &&
                (previous.Position - pose.Position).LengthSquared() <= 1e-12f &&
                MathF.Abs(Quaternion.Dot(previous.Rotation, pose.Rotation)) >= 1f - 1e-7f) continue;
            dynamicPoses[item.Body] = pose;
            dynamicByBody[item.Body] = BuildBrushes(item.Spec, item.Object.Id, item.Body,
                pose.Position, pose.Rotation, item.Scale, dynamic: true, sensor: item.Spec.Sensor);
            changed = true;
        }
        if (!changed) return;
        brushes.RemoveAll(brush => brush.Dynamic);
        sensorBrushes.RemoveAll(brush => brush.Dynamic);
        foreach (var item in dynamicByBody.Values)
            foreach (var brush in item)
                (brush.Sensor ? sensorBrushes : brushes).Add(brush);
    }

    private static bool CollisionAllowed(LayerTagSettings? tags, uint other, int player)
    {
        if (tags is null) return true;
        return tags.GetCollision(player, (int)other);
    }

    private static List<SourceBrush> BuildBrushes(ColliderSpec spec, uint entity, uint body,
        Vector3 origin, Quaternion rotation, Vector3 scale, bool dynamic, bool sensor)
    {
        List<SourceBrush> result = [];
        switch (spec.Kind)
        {
            case ShapeKind.Box:
                result.Add(new SourceBrush
                {
                    Body = body, Entity = entity, Layer = spec.Layer, Planes = BoxPlanes(origin, rotation, spec, scale),
                    Dynamic = dynamic, Sensor = sensor
                });
                break;
            case ShapeKind.Mesh:
                foreach (var planes in MeshBrushes(origin, rotation, scale, spec))
                    result.Add(new SourceBrush
                    {
                        Body = body, Entity = entity, Layer = spec.Layer, Planes = planes, Dynamic = dynamic,
                        Sensor = sensor
                    });
                break;
            case ShapeKind.Sphere:
            {
                float radius = spec.Radius * MathF.Max(MathF.Abs(scale.X), MathF.Max(MathF.Abs(scale.Y), MathF.Abs(scale.Z)));
                if (radius > 0)
                    result.Add(new SourceBrush
                    {
                        Body = body, Entity = entity, Layer = spec.Layer,
                        Planes = SupportPlanes(origin, origin, radius), Dynamic = dynamic, Sensor = sensor
                    });
                break;
            }
            case ShapeKind.Capsule:
            {
                float radius = spec.Radius * MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z));
                float halfCylinder = MathF.Max(0, spec.Height * MathF.Abs(scale.Y) * .5f - radius);
                if (radius > 0)
                {
                    Vector3 axis = Vector3.Transform(Vector3.UnitY, rotation);
                    axis = axis.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(axis);
                    Vector3 a = origin - axis * halfCylinder, b = origin + axis * halfCylinder;
                    result.Add(new SourceBrush
                    {
                        Body = body, Entity = entity, Layer = spec.Layer,
                        Planes = SupportPlanes(a, b, radius), Dynamic = dynamic, Sensor = sensor
                    });
                }
                break;
            }
        }
        return result;
    }

    // World-space planes of an oriented box. origin is the collider origin
    // (object position + rotated center offset); scale already applied to half extents.
    internal static IEnumerable<SourceBrush> CreateTrianglePrismBrushes(
        uint entity, uint body, uint layer, Vector3 a, Vector3 b, Vector3 c, Vector3 faceNormal)
    {
        if (faceNormal.LengthSquared() < 1e-12f) yield break;
        faceNormal = Vector3.Normalize(faceNormal);
        var planes = new List<SourcePlane>
        {
            new(faceNormal, Vector3.Dot(faceNormal, a)),
            new(-faceNormal, -Vector3.Dot(faceNormal, a) + MeshThickness)
        };
        AddEdgePlane(planes, a, b, c, faceNormal);
        AddEdgePlane(planes, b, c, a, faceNormal);
        AddEdgePlane(planes, c, a, b, faceNormal);
        if (planes.Count < 4) yield break;
        yield return new SourceBrush
        {
            Body = body, Entity = entity, Layer = layer, Planes = planes.ToArray(), Dynamic = false, Sensor = false
        };
    }

    private static SourcePlane[] BoxPlanes(Vector3 origin, Quaternion rotation, ColliderSpec spec, Vector3 scale)
    {
        Vector3 half = Vector3.Abs(spec.HalfExtents) * Vector3.Abs(scale);
        var axes = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            Vector3 axis = Vector3.Transform(BoxAxes[i], rotation);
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
            planes[i * 2] = new(axes[i], Vector3.Dot(axes[i], origin) + extent);
            planes[i * 2 + 1] = new(-axes[i], -Vector3.Dot(axes[i], origin) + extent);
        }
        return planes;
    }

    // A triangle becomes a thin convex prism: front face, back face, and three
    // edge planes whose outward normals keep the triangle interior negative.
    // This is a closed convex brush, so CM_ClipBoxToBrush's interval is defined.
    private static IEnumerable<SourcePlane[]> MeshBrushes(Vector3 origin, Quaternion rotation, Vector3 scale,
        ColliderSpec spec)
    {
        if (spec.MeshVertices is not { Length: >= 3 } v || spec.MeshIndices is null) yield break;
        var indices = MeshTransform.IndicesForScale(spec.MeshIndices, scale);
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int ia = (int)indices[i], ib = (int)indices[i + 1], ic = (int)indices[i + 2];
            if (ia >= v.Length || ib >= v.Length || ic >= v.Length) continue;
            Vector3 a = origin + Vector3.Transform(v[ia] * scale, rotation);
            Vector3 b = origin + Vector3.Transform(v[ib] * scale, rotation);
            Vector3 c = origin + Vector3.Transform(v[ic] * scale, rotation);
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

    // Convex polytope brush for a sphere (a == b) or capsule (segment a..b with
    // radius). Each direction d gets the support plane d·p = max(d·a, d·b) + r,
    // so the polytope circumscribes the curved primitive; axes included above
    // keep cardinal contacts exact. Direction spacing is ~10 degrees, radial
    // error below 0.4% of the radius.
    private static SourcePlane[] SupportPlanes(Vector3 a, Vector3 b, float radius)
    {
        var planes = new SourcePlane[SupportDirections.Length];
        for (int i = 0; i < planes.Length; i++)
        {
            Vector3 direction = SupportDirections[i];
            float support = MathF.Max(Vector3.Dot(direction, a), Vector3.Dot(direction, b)) + radius;
            planes[i] = new(direction, support);
        }
        return planes;
    }

    private static Vector3[] BuildSupportDirections()
    {
        List<Vector3> directions =
        [
            Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ
        ];
        // Regular icosahedron, subdivided by frequency 5 and projected to the unit sphere.
        float golden = (1f + MathF.Sqrt(5f)) * .5f;
        Vector3[] vertices =
        [
            new(-1, golden, 0), new(1, golden, 0), new(-1, -golden, 0), new(1, -golden, 0),
            new(0, -1, golden), new(0, 1, golden), new(0, -1, -golden), new(0, 1, -golden),
            new(golden, 0, -1), new(golden, 0, 1), new(-golden, 0, -1), new(-golden, 0, 1)
        ];
        for (int i = 0; i < vertices.Length; i++) vertices[i] = Vector3.Normalize(vertices[i]);
        int[][] faces =
        [
            [0, 11, 5], [0, 5, 1], [0, 1, 7], [0, 7, 10], [0, 10, 11],
            [1, 5, 9], [5, 11, 4], [11, 10, 2], [10, 7, 6], [7, 1, 8],
            [3, 9, 4], [3, 4, 2], [3, 2, 6], [3, 6, 8], [3, 8, 9],
            [4, 9, 5], [2, 4, 11], [6, 2, 10], [8, 6, 7], [9, 8, 1]
        ];
        const int frequency = 5;
        HashSet<(int, int, int)> seen = [];
        foreach (int[] face in faces)
        {
            Vector3 a = vertices[face[0]], b = vertices[face[1]], c = vertices[face[2]];
            for (int i = 0; i <= frequency; i++)
                for (int j = 0; j <= frequency - i; j++)
                {
                    int k = frequency - i - j;
                    Vector3 p = a * i + b * j + c * k;
                    if (p.LengthSquared() < 1e-12f) continue;
                    p = Vector3.Normalize(p);
                    var key = ((int)MathF.Round(p.X * 100000f), (int)MathF.Round(p.Y * 100000f),
                        (int)MathF.Round(p.Z * 100000f));
                    if (seen.Add(key)) directions.Add(p);
                }
        }
        return directions.ToArray();
    }

    private static float HalfReach(Vector3 boundingHalf, Vector3 normal) =>
        MathF.Abs(normal.X) * boundingHalf.X +
        MathF.Abs(normal.Y) * boundingHalf.Y +
        MathF.Abs(normal.Z) * boundingHalf.Z;

    // Oriented hull frame for hull-vs-brush queries (player hulls are always
    // axis-aligned; portal-mapped hulls may be rotated). Reach is the support
    // half-extent of the box along a brush plane normal.
    internal readonly struct BoxHull
    {
        public readonly Vector3 Center, Half, AxisX, AxisY, AxisZ;
        public readonly bool Oriented;

        private BoxHull(Vector3 center, Vector3 half, Vector3 x, Vector3 y, Vector3 z, bool oriented)
        {
            Center = center; Half = half; AxisX = x; AxisY = y; AxisZ = z; Oriented = oriented;
        }

        public static BoxHull Create(Vector3 center, Vector3 half, Quaternion rotation)
        {
            bool identity = MathF.Abs(rotation.W) >= 1f - 1e-6f;
            if (identity)
                return new(center, half, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, false);
            return new(center, half,
                Vector3.Normalize(Vector3.Transform(Vector3.UnitX, rotation)),
                Vector3.Normalize(Vector3.Transform(Vector3.UnitY, rotation)),
                Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, rotation)), true);
        }

        public float Reach(Vector3 normal) => Oriented
            ? MathF.Abs(Vector3.Dot(normal, AxisX)) * Half.X +
              MathF.Abs(Vector3.Dot(normal, AxisY)) * Half.Y +
              MathF.Abs(Vector3.Dot(normal, AxisZ)) * Half.Z
            : HalfReach(Half, normal);
    }

    /// <summary>
    /// Sweep an axis-aligned hull against every brush. Mirrors Source's
    /// CM_ClipBoxToBrush: expand each side by the hull extents, clip the
    /// [enter, leave] interval, keep the largest entering fraction.
    /// </summary>
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Vector3 delta,
        uint mask, uint ignore, bool staticOnly = false) =>
        SweepBoxAllCore(brushes, BoxHull.Create(center, half, Quaternion.Identity), delta, mask, ignore, staticOnly);

    /// <summary>Oriented hull sweep, used by portal hull mapping (IHullQuery).</summary>
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 delta,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
        SweepBoxAllCore(brushes, BoxHull.Create(center, half, rotation), delta, mask, ignore, false);

    private IReadOnlyList<PhysicsHit> SweepBoxAllCore(List<SourceBrush> source, in BoxHull hull, Vector3 delta,
        uint mask, uint ignore, bool staticOnly)
    {
        List<PhysicsHit> hits = [];
        foreach (var brush in source)
        {
            if (brush.Body == ignore) continue;
            if (staticOnly && brush.Dynamic) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;
            if (ClipBoxToBrush(hull, delta, brush, out float fraction, out Vector3 normal))
                hits.Add(new PhysicsHit(brush.Body, brush.Entity, fraction, 0f, normal,
                    hull.Center + delta * fraction));
        }
        hits.Sort((a, b) => a.Fraction.CompareTo(b.Fraction));
        return hits;
    }

    /// <summary>
    /// Overlap an axis-aligned hull against brushes using Source's
    /// CM_TestBoxInBrush core: the hull overlaps a brush when it is not wholly
    /// in front of any side plane. Penetration is the smallest translation that
    /// separates the hull (`-max signed distance`), and the normal is that
    /// limiting plane. Results are grouped per body, deepest brush wins.
    /// </summary>
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, uint mask, uint ignore,
        bool staticOnly = false) =>
        OverlapBoxCore(brushes, BoxHull.Create(center, half, Quaternion.Identity), mask, ignore, staticOnly);

    /// <summary>Oriented hull overlap, used by portal hull mapping (IHullQuery).</summary>
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
        OverlapBoxCore(brushes, BoxHull.Create(center, half, rotation), mask, ignore, false);

    /// <summary>
    /// Hull overlap against static/dynamic non-solid volumes (water, trigger
    /// zones) using the same Source plane test. Keeps trigger checks Source-native
    /// instead of asking Jolt for sensor bodies.
    /// </summary>
    public IReadOnlyList<PhysicsHit> OverlapSensors(Vector3 center, Vector3 half,
        uint mask = uint.MaxValue, uint ignore = 0) =>
        OverlapBoxCore(sensorBrushes, BoxHull.Create(center, half, Quaternion.Identity), mask, ignore, false);

    private IReadOnlyList<PhysicsHit> OverlapBoxCore(List<SourceBrush> source, in BoxHull hull,
        uint mask, uint ignore, bool staticOnly)
    {
        Dictionary<uint, PhysicsHit> byBody = [];
        foreach (var brush in source)
        {
            if (brush.Body == ignore) continue;
            if (staticOnly && brush.Dynamic) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;

            float maxSigned = float.NegativeInfinity;
            Vector3 contactNormal = Vector3.Zero;
            foreach (var plane in brush.Planes)
            {
                float signed = Vector3.Dot(plane.Normal, hull.Center) - (plane.Distance + hull.Reach(plane.Normal));
                if (signed > maxSigned)
                {
                    maxSigned = signed;
                    contactNormal = plane.Normal;
                }
            }
            if (maxSigned > 0f) continue; // wholly in front of a face: no overlap
            float penetration = -maxSigned;
            if (penetration <= 0f) continue;
            if (byBody.TryGetValue(brush.Body, out var existing) && existing.Penetration >= penetration) continue;
            // Match Jolt: Penetration positive, Normal points from the brush
            // surface toward the hull (the direction that separates it).
            byBody[brush.Body] = new PhysicsHit(brush.Body, brush.Entity, 0f, penetration, contactNormal, hull.Center);
        }
        return byBody.Values.OrderByDescending(h => h.Penetration).ThenBy(h => h.Body).ToArray();
    }

    /// <summary>
    /// Port of CM_ClipBoxToBrush<cstrike15_src-master/engine/cmodel.cpp:1511>.
    /// Returns true only when the sweep enters the brush before leaving it.
    /// </summary>
    private static bool ClipBoxToBrush(in BoxHull hull, Vector3 delta, SourceBrush brush,
        out float fraction, out Vector3 normal)
    {
        Vector3 start = hull.Center;
        fraction = 1f;
        normal = Vector3.Zero;
        float enter = -1f, leave = 1f;
        bool startOut = false;
        SourcePlane? lead = null;

        foreach (var plane in brush.Planes)
        {
            // Source: dist = plane.dist + DotProductAbs(normal, extents)
            float expanded = plane.Distance + hull.Reach(plane.Normal);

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

        if (!startOut) return false; // started inside; overlap handles recovery
        if (enter >= leave || enter < 0f || enter >= 1f || lead is null) return false;
        fraction = enter;
        normal = lead.Value.Normal;
        return true;
    }

    /// <summary>IHullQuery raycast: sensor flag selects the non-solid list.</summary>
    PhysicsHit? IHullQuery.Raycast(Vector3 origin, Vector3 displacement, uint mask, uint ignore, bool sensors) =>
        sensors ? RaycastSensors(origin, displacement, mask, ignore) : Raycast(origin, displacement, mask, ignore);

    /// <summary>Point/ray sweep against all solid brushes.</summary>
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask, uint ignore, bool staticOnly = false) =>
        RaycastCore(brushes, origin, displacement, mask, ignore, staticOnly);

    /// <summary>Unity Portal.BeginPlacementProbe: raycast against authored uncarved static walls + dynamic solids.</summary>
    public PhysicsHit? RaycastUncarved(Vector3 origin, Vector3 displacement, uint mask, uint ignore = 0)
    {
        PhysicsHit? best = null;
        var hull = BoxHull.Create(origin, Vector3.Zero, Quaternion.Identity);
        void TestList(List<SourceBrush> list, bool dynamicOnly)
        {
            foreach (var brush in list)
            {
                if (brush.Body == ignore) continue;
                if (dynamicOnly && !brush.Dynamic) continue;
                if ((mask & (1u << (int)brush.Layer)) == 0) continue;
                if (ClipBoxToBrush(hull, displacement, brush, out float fraction, out Vector3 normal))
                {
                    if (best is not { } b || fraction < b.Fraction)
                        best = new PhysicsHit(brush.Body, brush.Entity, fraction, 0f, normal, origin + displacement * fraction);
                }
            }
        }
        foreach (var uncarved in staticBrushesByEntity.Values)
            TestList(uncarved, dynamicOnly: false);
        TestList(brushes, dynamicOnly: true);
        return best;
    }

    /// <summary>Unity Portal.BeginPlacementProbe: overlap against authored uncarved static walls + dynamic solids.</summary>
    public IReadOnlyList<PhysicsHit> OverlapBoxUncarved(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0)
    {
        var all = new List<SourceBrush>(brushes.Count);
        foreach (var uncarved in staticBrushesByEntity.Values)
            all.AddRange(uncarved);
        foreach (var brush in brushes)
            if (brush.Dynamic) all.Add(brush);
        return OverlapBoxCore(all, BoxHull.Create(center, half, rotation), mask, ignore, staticOnly: false);
    }

    /// <summary>Unity Portal.BeginPlacementProbe: sweep against authored uncarved static walls + dynamic solids.</summary>
    public IReadOnlyList<PhysicsHit> SweepBoxAllUncarved(Vector3 center, Vector3 half, Quaternion rotation,
        Vector3 delta, uint mask = uint.MaxValue, uint ignore = 0)
    {
        var all = new List<SourceBrush>(brushes.Count);
        foreach (var uncarved in staticBrushesByEntity.Values)
            all.AddRange(uncarved);
        foreach (var brush in brushes)
            if (brush.Dynamic) all.Add(brush);
        return SweepBoxAllCore(all, BoxHull.Create(center, half, rotation), delta, mask, ignore, staticOnly: false);
    }

    /// <summary>View of this brush world that queries uncarved authored static walls (Unity BeginPlacementProbe).</summary>
    public IHullQuery AsUncarvedQuery() => new UncarvedHullQuery(this);

    /// <summary>Returns the physics layer of an entity's brush, or 0 if unknown.</summary>
    public uint GetEntityLayer(uint entity)
    {
        if (staticBrushesByEntity.TryGetValue(entity, out var list) && list.Count > 0)
            return list[0].Layer;
        foreach (var b in brushes)
            if (b.Entity == entity) return b.Layer;
        return 0;
    }

    private sealed class UncarvedHullQuery(SourceBrushWorld owner) : IHullQuery
    {
        public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation,
            Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            sensors
                ? owner.SweepBoxAll(center, half, rotation, displacement, mask, ignore, sensors: true)
                : owner.SweepBoxAllUncarved(center, half, rotation, displacement, mask, ignore);

        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            sensors
                ? owner.OverlapBox(center, half, rotation, mask, ignore, sensors: true)
                : owner.OverlapBoxUncarved(center, half, rotation, mask, ignore);

        public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0,
            bool sensors = false) =>
            sensors
                ? owner.RaycastSensors(origin, displacement, mask, ignore)
                : owner.RaycastUncarved(origin, displacement, mask, ignore);
    }

    /// <summary>Point/ray sweep against non-solid sensor volumes.</summary>
    public PhysicsHit? RaycastSensors(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0) =>
        RaycastCore(sensorBrushes, origin, displacement, mask, ignore, false);

    private static PhysicsHit? RaycastCore(List<SourceBrush> source, Vector3 origin, Vector3 displacement,
        uint mask, uint ignore, bool staticOnly)
    {
        PhysicsHit? best = null;
        var hull = BoxHull.Create(origin, Vector3.Zero, Quaternion.Identity);
        foreach (var brush in source)
        {
            if (brush.Body == ignore) continue;
            if (staticOnly && brush.Dynamic) continue;
            if ((mask & (1u << (int)brush.Layer)) == 0) continue;
            if (ClipBoxToBrush(hull, displacement, brush, out float fraction, out Vector3 normal))
            {
                if (best is not { } b || fraction < b.Fraction)
                    best = new PhysicsHit(brush.Body, brush.Entity, fraction, 0f, normal, origin + displacement * fraction);
            }
        }
        return best;
    }

    internal static SourceBrush CreateBoxBrush(uint body, uint entity, uint layer, Vector3 center, Quaternion rotation,
        Vector3 halfExtents) => new()
    {
        Body = body,
        Entity = entity,
        Layer = layer,
        Planes = BoxPlanes(center, rotation, new ColliderSpec { HalfExtents = halfExtents }, Vector3.One),
        Dynamic = false,
        Sensor = false
    };

    /// <summary>Replace static host brushes with arbitrary-angle 3D plane-clipped carve (Unity <c>CarveHostWall</c>).</summary>
    public IReadOnlyList<PortalCarvedHost> ApplyPortalCarves(IReadOnlyList<PortalPassage> passages,
        IReadOnlyList<SceneObject> objects, IReadOnlySet<uint>? touchEntitiesOnly = null) =>
        ApplyPortalCarvesCore(passages, objects, touchEntitiesOnly);

    private IReadOnlyList<PortalCarvedHost> ApplyPortalCarvesCore(IReadOnlyList<PortalPassage> passages,
        IReadOnlyList<SceneObject> objects, IReadOnlySet<uint>? touchEntitiesOnly)
    {
        var carvedHosts = new List<PortalCarvedHost>();
        if (touchEntitiesOnly is { Count: > 0 })
        {
            foreach (var (entity, cached) in portalCarveSnapshots)
            {
                if (touchEntitiesOnly.Contains(entity)) continue;
                foreach (var (portalId, frame) in cached.Openings)
                    carvedHosts.Add(new PortalCarvedHost(portalId, entity, frame));
            }
        }

        var openings = new List<PortalCarveOpening>();
        var seenPortalIds = new HashSet<uint>();
        void AddOpening(PortalSide side)
        {
            if (seenPortalIds.Add(side.Id))
                openings.Add(new PortalCarveOpening(side.Id, side.SurfaceId, side.Frame));
        }
        foreach (var passage in passages)
        {
            AddOpening(passage.Entry);
            AddOpening(passage.Exit);
        }

        portalCarvedEntityIds.Clear();
        if (openings.Count == 0)
        {
            if (touchEntitiesOnly is null)
                portalCarveSnapshots.Clear();
            else
            {
                foreach (uint entity in touchEntitiesOnly)
                {
                    if (!portalCarveSnapshots.Remove(entity)) continue;
                    RestoreStaticEntityBrushes(entity);
                }
            }
            return carvedHosts;
        }

        var openingsByEntity = openings.GroupBy(o => o.HostEntityId).ToDictionary(g => g.Key, g => g.ToList());
        IEnumerable<uint> carveEntities = portalCarveSnapshots.Keys.Concat(openingsByEntity.Keys);
        if (touchEntitiesOnly is not null)
            carveEntities = carveEntities.Where(touchEntitiesOnly.Contains);
        foreach (uint entity in carveEntities.ToHashSet())
        {
            openingsByEntity.TryGetValue(entity, out var entityOpenings);
            entityOpenings ??= [];
            if (!EntityCarveChanged(entity, entityOpenings)) continue;
            RestoreStaticEntityBrushes(entity);
        }

        var objectById = objects.ToDictionary(o => o.Id);
        foreach (var (entity, original) in staticBrushesByEntity)
        {
            if (original.Count == 0) continue;
            if (touchEntitiesOnly is not null && !touchEntitiesOnly.Contains(entity)) continue;
            // Unity Portal.cs CarveHostWall: each portal carves only its own host entity.
            if (!openingsByEntity.TryGetValue(entity, out var entityOpenings)) continue;
            if (portalCarveSnapshots.TryGetValue(entity, out var cached) &&
                !EntityCarveChanged(entity, entityOpenings, cached))
            {
                portalCarvedEntityIds.Add(entity);
                foreach (var opening in entityOpenings)
                    carvedHosts.Add(new PortalCarvedHost(opening.PortalId, entity, opening.Frame));
                continue;
            }
            PortalCarveHostContext? hostCtx = null;
            if (objectById.TryGetValue(entity, out var obj) && obj.Collider is { } col)
            {
                Vector3 half = Vector3.Abs(col.HalfExtents) * Vector3.Abs(obj.Scale);
                Vector3 center = col.Center * obj.Scale;
                Vector3[]? meshVerts = col.Kind == ShapeKind.Mesh ? col.MeshVertices : null;
                uint[]? meshIdx = col.Kind == ShapeKind.Mesh ? col.MeshIndices : null;
                hostCtx = new PortalCarveHostContext(
                    entity, original[0].Body, col.Layer, col.Kind,
                    obj.Position, obj.Rotation, obj.Scale, center, half,
                    meshVerts, meshIdx);
            }

            bool anyCarved = PortalHostBrushCarve.TryCarveBrushes(
                original, entityOpenings, hostCtx, out var carvedMain, out var mainCaps);
            var replacement = new List<SourceBrush>(original.Count + 16);
            replacement.AddRange(anyCarved ? carvedMain : original);
            if (anyCarved) carvedHosts.AddRange(mainCaps);

            if (staticSupplementalByEntity.TryGetValue(entity, out var supplemental))
            {
                foreach (var collider in supplemental)
                {
                    if (PortalHostBrushCarve.TryCarveBrushes(
                            collider.Brushes, entityOpenings, collider.Host, out var carvedExtra, out var extraCaps))
                    {
                        replacement.AddRange(carvedExtra);
                        carvedHosts.AddRange(extraCaps);
                        anyCarved = true;
                    }
                    else
                    {
                        replacement.AddRange(collider.Brushes);
                    }
                }
            }

            if (!anyCarved) continue;
            brushes.RemoveAll(b => b.Entity == entity && !b.Dynamic);
            brushes.AddRange(replacement);
            portalCarvedEntityIds.Add(entity);
            portalCarveSnapshots[entity] = new EntityCarveSnapshot(
                SnapshotOpenings(entityOpenings), new List<SourceBrush>(replacement));
        }
        if (touchEntitiesOnly is not null)
        {
            portalCarvedEntityIds.Clear();
            foreach (uint entity in portalCarveSnapshots.Keys)
                portalCarvedEntityIds.Add(entity);
        }
        return carvedHosts;
    }

    private static List<(uint PortalId, PortalFrame Frame)> SnapshotOpenings(IReadOnlyList<PortalCarveOpening> openings)
    {
        var list = new List<(uint, PortalFrame)>(openings.Count);
        foreach (var o in openings.OrderBy(x => x.PortalId))
            list.Add((o.PortalId, o.Frame));
        return list;
    }

    private bool EntityCarveChanged(uint entity, IReadOnlyList<PortalCarveOpening> openings) =>
        !portalCarveSnapshots.TryGetValue(entity, out var cached) || EntityCarveChanged(entity, openings, cached);

    private static bool EntityCarveChanged(uint entity, IReadOnlyList<PortalCarveOpening> openings, EntityCarveSnapshot cached)
    {
        if (openings.Count == 0) return cached.Openings.Count > 0;
        var snap = SnapshotOpenings(openings);
        if (snap.Count != cached.Openings.Count) return true;
        const float posEps = 1e-4f;
        for (int i = 0; i < snap.Count; i++)
        {
            if (snap[i].PortalId != cached.Openings[i].PortalId) return true;
            if (Vector3.DistanceSquared(snap[i].Frame.Position, cached.Openings[i].Frame.Position) > posEps)
                return true;
            if (MathF.Abs(Quaternion.Dot(snap[i].Frame.Rotation, cached.Openings[i].Frame.Rotation)) < 0.99999f)
                return true;
        }
        return false;
    }

    private void RestoreStaticEntityBrushes(uint entity)
    {
        if (!staticBrushesByEntity.TryGetValue(entity, out var original)) return;
        brushes.RemoveAll(b => b.Entity == entity && !b.Dynamic);
        brushes.AddRange(original);
        if (staticSupplementalByEntity.TryGetValue(entity, out var supplemental))
            foreach (var collider in supplemental)
                brushes.AddRange(collider.Brushes);
    }

    private static void TryAppendProcCollisionBrushes(SourceBrushWorld world, SceneObject obj, uint body, Vector3 origin,
        Quaternion rotation, bool sensor)
    {
        if (!obj.Properties.TryGetValue("procCollision", out var mode) ||
            !string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase))
            return;
        if (!LegacyPrimitiveMap.TryCreateRequest(obj.Mesh, obj.Proc, obj.Name, out var request)) return;
        var proc = ProcMesh.Generate(request);
        foreach (var box in proc.Collision.Boxes)
        {
            var colliderCenter = obj.Collider?.Center ?? Vector3.Zero;
            var scaledCenter = Vector3.Transform(box.Center * obj.Scale, rotation) + origin - Vector3.Transform(colliderCenter * obj.Scale, rotation);
            var boxBrushes = BuildBrushes(new ColliderSpec
            {
                Kind = ShapeKind.Box, Motion = MotionKind.Static, Layer = obj.Collider?.Layer ?? 0,
                HalfExtents = box.HalfExtents, Sensor = sensor
            }, obj.Id, body, scaledCenter, rotation, obj.Scale, dynamic: false, sensor: sensor);
            (sensor ? world.sensorBrushes : world.brushes).AddRange(boxBrushes);

            if (!sensor && boxBrushes.Count > 0)
            {
                var boxHost = new PortalCarveHostContext(
                    obj.Id, body, obj.Collider?.Layer ?? 0, ShapeKind.Box,
                    obj.Position, rotation, Vector3.One,
                    box.Center * obj.Scale, Vector3.Abs(box.HalfExtents * obj.Scale),
                    null, null);
                if (!world.staticSupplementalByEntity.TryGetValue(obj.Id, out var colliders))
                    world.staticSupplementalByEntity[obj.Id] = colliders = [];
                colliders.Add(new StaticSupplementalCollider(boxBrushes, boxHost));
            }
        }
    }
}
