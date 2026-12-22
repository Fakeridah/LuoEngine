using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Movement;

// Unity's non-convex mesh recovery probes the six world axes with back faces
// enabled. Static mesh vertices are stored in the same scaled body space as the
// scene's rigid body; the pose comes from the scene object, never from Jolt.
internal static class MeshShellRecovery
{
    internal sealed record Shell(Vector3[] Vertices, uint[] Indices, BodyPose Pose);

    private const float Skin = .001f;
    // ProjectSettings/DynamicsManager.asset uses a default contact offset of .01.
    internal const float ContactTolerance = .01f + Skin;
    private const float Tolerance = ContactTolerance + Skin;
    private static readonly Vector3[] Axes =
        [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    internal static Dictionary<uint, Shell> Create(IEnumerable<SceneObject> objects)
    {
        Dictionary<uint, Shell> shells = [];
        foreach (var obj in objects)
        {
            if (obj.Collider is not { Kind: ShapeKind.Mesh, Motion: MotionKind.Static, Sensor: false,
                MeshVertices: { } vertices, MeshIndices: { } indices } collider) continue;
            // Collider origin matches the brush builder: position + rotated center offset.
            Vector3 origin = obj.Position + Vector3.Transform(collider.Center * obj.Scale, obj.Rotation);
            shells.Add(obj.Id, new(vertices.Select(v => v * obj.Scale).ToArray(),
                MeshTransform.IndicesForScale(indices, obj.Scale), new BodyPose(origin, obj.Rotation)));
        }
        return shells;
    }

    // Double-sided triangle intersection. The direction is unit length in body
    // space, so the returned distance remains in world units.
    private static bool Intersect(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c,
        float maxDistance, out float distance)
    {
        distance = 0;
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(direction, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-8f) return false;
        float inv = 1 / det;
        Vector3 t = origin - a;
        float u = Vector3.Dot(t, p) * inv;
        if (u < -1e-6f || u > 1 + 1e-6f) return false;
        Vector3 q = Vector3.Cross(t, e1);
        float v = Vector3.Dot(direction, q) * inv;
        if (v < -1e-6f || u + v > 1 + 1e-6f) return false;
        float d = Vector3.Dot(e2, q) * inv;
        if (d < 0 || d > maxDistance || !float.IsFinite(d)) return false;
        distance = d;
        return true;
    }

    private static float Penetration(Shell shell, BodyPose pose, Vector3 feet, Vector3 up,
        Vector3 half, out Vector3 push, out bool backfacesOnly)
    {
        push = Vector3.Zero;
        backfacesOnly = false;
        bool hasBackface = false, hasFrontface = false;
        Vector3 center = feet + up * half.Y;
        Quaternion inverse = Quaternion.Conjugate(pose.Rotation);
        Vector3 localCenter = Vector3.Transform(center - pose.Position, inverse);
        float smallest = float.PositiveInfinity;
        Vector3 axis = Vector3.Zero;
        foreach (Vector3 direction in Axes)
        {
            float extent = Vector3.Dot(Vector3.Abs(direction), half);
            float nearest = extent + Tolerance;
            bool hit = false, nearestBackface = false;
            Vector3 localDirection = Vector3.Transform(direction, inverse);
            for (int i = 0; i + 2 < shell.Indices.Length; i += 3)
            {
                uint a = shell.Indices[i], b = shell.Indices[i + 1], c = shell.Indices[i + 2];
                if (a >= shell.Vertices.Length || b >= shell.Vertices.Length || c >= shell.Vertices.Length) continue;
                if (Intersect(localCenter, localDirection, shell.Vertices[a], shell.Vertices[b], shell.Vertices[c],
                    nearest, out float distance))
                {
                    nearest = distance;
                    hit = true;
                    nearestBackface = Vector3.Dot(Vector3.Cross(
                        shell.Vertices[b] - shell.Vertices[a], shell.Vertices[c] - shell.Vertices[a]), localDirection) > 0;
                }
            }
            if (!hit) continue;
            float depth = extent - nearest;
            if (depth <= Tolerance) continue;
            if (nearestBackface) hasBackface = true;
            else hasFrontface = true;
            if (depth >= smallest) continue;
            smallest = depth;
            axis = direction;
        }
        backfacesOnly = hasBackface && !hasFrontface;
        if (axis == Vector3.Zero) return 0;
        push = axis * (smallest + Skin);
        return smallest;
    }

    // poseWorld is null on the D33 brush path: the shell pose comes from the
    // scene object, never from Jolt. Legacy callers without a brush world pass
    // their physics world so live body poses remain visible.
    internal static bool TryRecover(IPhysicsWorld? poseWorld, IReadOnlyDictionary<uint, Shell> shells,
        IReadOnlyList<PhysicsHit> overlaps, Vector3 feet, Vector3 up, Vector3 half,
        Func<Vector3, bool> isClear, out Vector3 recovered)
    {
        recovered = feet;
        // Brush planes are two-sided; Unity's penetration query misses back
        // faces. Leave ordinary solid and front-face contacts to normal recovery.
        foreach (var hit in overlaps)
        {
            if (hit.Penetration <= ContactTolerance) continue;
            if (!shells.TryGetValue(hit.Entity, out var shell)) return false;
            BodyPose pose = poseWorld is null ? shell.Pose : poseWorld.GetPose(hit.Body);
            if (Penetration(shell, pose, feet, up, half, out _, out bool backfacesOnly) <= 0 ||
                !backfacesOnly) return false;
        }
        foreach (var hit in overlaps)
        {
            if (!shells.TryGetValue(hit.Entity, out var shell)) continue;
            BodyPose pose = poseWorld is null ? shell.Pose : poseWorld.GetPose(hit.Body);
            if (hit.Penetration > Skin &&
                (Penetration(shell, pose, feet, up, half, out _, out bool backfacesOnly) <= 0 || !backfacesOnly)) continue;
            Vector3 candidate = feet;
            bool embedded = false;
            for (int iteration = 0; iteration < 4; iteration++)
            {
                float depth = Penetration(shell, pose, candidate, up, half, out Vector3 push, out _);
                if (depth <= 0) break;
                embedded = true;
                candidate += push;
            }
            if (!embedded || Vector3.DistanceSquared(candidate, feet) < 1e-7f) continue;
            if (Penetration(shell, pose, candidate, up, half, out _, out _) > 0 || !isClear(candidate)) continue;
            recovered = candidate;
            return true;
        }
        return false;
    }
}
