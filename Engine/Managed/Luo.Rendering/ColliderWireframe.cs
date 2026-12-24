using System.Numerics;
using Luo.Engine;

namespace Luo.Rendering;

// Debug overlay: draw every collider as an unlit green wireframe so the shape
// can be eyeballed against the rendered mesh. Pure draw-data generation; no
// C++ changes. Each wire segment is a thin cube stretched between two points.
internal static class ColliderWireframe
{
    private const float LineHalf = 0.008f; // world-space half-thickness of a wire
    private static readonly Vector4 Green = new(0.05f, 1f, 0.15f, 1f);

    public static void AppendLines(IReadOnlyList<(Vector3 A, Vector3 B)> lines, string contentRoot,
        Func<string, string, uint> mesh,
        List<(DrawData Draw, LightmapData? Lightmap, SurfaceEffectData? Surface, uint Id)> draws)
    {
        uint cube = mesh("cube", contentRoot);
        foreach (var (a, b) in lines) Add(draws, cube, a, b);
    }

    // Appends wireframe draws into the given list. `mesh` resolves the built-in cube.
    public static void Append(IReadOnlyList<SceneObject> objects, string contentRoot,
        Func<string, string, uint> mesh,
        List<(DrawData Draw, LightmapData? Lightmap, SurfaceEffectData? Surface, uint Id)> draws)
    {
        uint cube = mesh("cube", contentRoot);
        foreach (var obj in objects)
        {
            var c = obj.Collider;
            if (c is null) continue;
            Vector3 scale = obj.Scale;
            Quaternion rot = obj.Rotation.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(obj.Rotation);
            Matrix4x4 toWorld = Matrix4x4.CreateScale(scale) *
                Matrix4x4.CreateFromQuaternion(rot) *
                Matrix4x4.CreateTranslation(obj.Position);
            // Collider center is in the object's local space, scale-then-rotate-then-translate.
            Vector3 origin = Vector3.Transform(c.Center, toWorld);
            // Local geometry (half-extents / mesh vertices) is pre-scale local space,
            // so it uses the same S*R*T matrix as the center. Rotating it again would
            // draw rotated colliders twice-rotated (e.g. sloped mesh colliders).
            Matrix4x4 localToWorld = toWorld;

            switch (c.Kind)
            {
                case ShapeKind.Box:
                    Box(draws, cube, c.Center, localToWorld, c.HalfExtents);
                    break;
                case ShapeKind.Sphere:
                    Sphere(draws, cube, origin, c.Radius, scale);
                    break;
                case ShapeKind.Capsule:
                    Capsule(draws, cube, origin, localToWorld, c.Radius, c.Height, scale);
                    break;
                case ShapeKind.Mesh:
                    Mesh(draws, cube, c, localToWorld, scale);
                    break;
            }
        }
    }

    private static void Add(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-6f) return;
        Vector3 mid = (a + b) * 0.5f;
        // Orient a unit cube's +Y axis along the segment, then scale to segment length.
        Vector3 dir = d / len;
        Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0f);
        Vector3 up = Vector3.UnitY;
        float dot = Vector3.Dot(up, dir);
        if (dot < -0.9999f) q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        else if (dot < 0.9999f)
        {
            Vector3 axis = Vector3.Cross(up, dir);
            q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
        }
        Matrix4x4 world = Matrix4x4.CreateScale(LineHalf, len, LineHalf) *
            Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(mid);
        Matrix4x4 inv = Matrix4x4.Identity;
        Matrix4x4.Invert(world, out inv);
        draws.Add((new DrawData
        {
            World = world, NormalMatrix = Matrix4x4.Transpose(inv), Mesh = cube,
            Material = new MaterialData
            {
                BaseColor = Green, Emission = new Vector3(Green.X, Green.Y, Green.Z),
                Smoothness = 0f, Flags = 8u | 16u // unlit | no shadow
            }
        }, null, null, 0));
    }

    private static void Box(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, Vector3 center, Matrix4x4 localToWorld, Vector3 halfExtents)
    {
        // 8 corners in collider-local space (half-extents are pre-scale local units).
        Vector3[] v = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var local = new Vector3(
                (i & 1) != 0 ? halfExtents.X : -halfExtents.X,
                (i & 2) != 0 ? halfExtents.Y : -halfExtents.Y,
                (i & 4) != 0 ? halfExtents.Z : -halfExtents.Z);
            v[i] = Vector3.Transform(local + center, localToWorld);
        }
        int[] edges = [0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7];
        for (int i = 0; i < edges.Length; i += 2) Add(draws, cube, v[edges[i]], v[edges[i + 1]]);
    }

    private static void Sphere(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, Vector3 origin, float radius, Vector3 scale)
    {
        float rx = radius * scale.X, ry = radius * scale.Y, rz = radius * scale.Z;
        int seg = 24;
        // Three orthogonal great circles.
        for (int k = 0; k < 3; k++)
        {
            Vector3 prev = origin + AxisPoint(k, 0, rx, ry, rz);
            for (int i = 1; i <= seg; i++)
            {
                float a = i * MathF.Tau / seg;
                Add(draws, cube, prev, origin + AxisPoint(k, a, rx, ry, rz));
                prev = origin + AxisPoint(k, a, rx, ry, rz);
            }
        }
    }

    private static Vector3 AxisPoint(int axis, float a, float rx, float ry, float rz) => axis switch
    {
        0 => new Vector3(0, MathF.Cos(a) * ry, MathF.Sin(a) * rz),
        1 => new Vector3(MathF.Cos(a) * rx, 0, MathF.Sin(a) * rz),
        _ => new Vector3(MathF.Cos(a) * rx, MathF.Sin(a) * ry, 0)
    };

    private static void Capsule(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, Vector3 origin, Matrix4x4 localToWorld, float radius, float height, Vector3 scale)
    {
        float half = MathF.Max(0f, height * 0.5f - radius);
        // Two rings at the cylinder ends plus four verticals, in collider-local space.
        int seg = 20;
        Vector3[][] rings = [new Vector3[seg], new Vector3[seg]];
        for (int r = 0; r < 2; r++)
        {
            float y = r == 0 ? -half : half;
            for (int i = 0; i < seg; i++)
            {
                float a = i * MathF.Tau / seg;
                rings[r][i] = Vector3.Transform(new Vector3(MathF.Cos(a) * radius, y, MathF.Sin(a) * radius), localToWorld);
            }
        }
        for (int i = 0; i < seg; i++)
        {
            int j = (i + 1) % seg;
            Add(draws, cube, rings[0][i], rings[0][j]);
            Add(draws, cube, rings[1][i], rings[1][j]);
        }
        for (int i = 0; i < seg; i += Math.Max(1, seg / 4))
        {
            Add(draws, cube, rings[0][i], rings[1][i]);
        }
    }

    private static void Mesh(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, ColliderSpec c, Matrix4x4 localToWorld, Vector3 scale)
    {
        if (c.MeshVertices is not { Length: >= 3 } v || c.MeshIndices is null) return;
        // Draw unique triangle edges. Scale is already baked into localToWorld.
        var seen = new HashSet<(int, int)>();
        for (int i = 0; i + 2 < c.MeshIndices.Length; i += 3)
        {
            int a = (int)c.MeshIndices[i], b = (int)c.MeshIndices[i + 1], d = (int)c.MeshIndices[i + 2];
            if (a >= v.Length || b >= v.Length || d >= v.Length) continue;
            Edge(draws, cube, v, localToWorld, a, b, seen);
            Edge(draws, cube, v, localToWorld, b, d, seen);
            Edge(draws, cube, v, localToWorld, d, a, seen);
        }
    }

    private static void Edge(List<(DrawData, LightmapData?, SurfaceEffectData?, uint)> draws,
        uint cube, Vector3[] v, Matrix4x4 localToWorld, int a, int b, HashSet<(int, int)> seen)
    {
        var key = a < b ? (a, b) : (b, a);
        if (!seen.Add(key)) return;
        Add(draws, cube, Vector3.Transform(v[a], localToWorld), Vector3.Transform(v[b], localToWorld));
    }
}
