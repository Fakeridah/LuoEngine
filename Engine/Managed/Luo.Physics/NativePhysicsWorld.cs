using System.Numerics;
using Luo.Engine;

namespace Luo.Physics;

// Use on the simulation thread. Body poses describe the collider origin in world space.
public sealed class NativePhysicsWorld : IPhysicsWorld
{
    private IntPtr world;
    private IntPtr World => world != IntPtr.Zero ? world : throw new ObjectDisposedException(nameof(NativePhysicsWorld));
    private static Exception Error() => new InvalidOperationException(Native.Error);
    private static void Check(int result) { if (result <= 0) throw Error(); }
    private static PhysicsHit Convert(NativeHit h) => new(h.Body, h.Entity, h.Fraction, h.Penetration, h.Normal, h.Point);
    public NativePhysicsWorld()
    {
        if (Native.LuoApiVersion() != 1) throw new InvalidOperationException("LuoNative ABI version mismatch");
        world = Native.LuoPhysicsCreate();
        if (world == IntPtr.Zero) throw Error();
    }
    public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks)
    {
        ArgumentNullException.ThrowIfNull(masks);
        if (masks.Count != LayerTagSettings.LayerCount)
            throw new ArgumentException($"The collision matrix must contain {LayerTagSettings.LayerCount} masks.", nameof(masks));
        for (int layer = 0; layer < LayerTagSettings.LayerCount; layer++)
            for (int otherLayer = layer + 1; otherLayer < LayerTagSettings.LayerCount; otherLayer++)
            {
                bool forward = (masks[layer] & (1u << otherLayer)) != 0;
                bool reverse = (masks[otherLayer] & (1u << layer)) != 0;
                if (forward != reverse)
                    throw new ArgumentException($"Collision matrix must be symmetric for layers {layer} and {otherLayer}.", nameof(masks));
            }
        for (uint layer = 0; layer < LayerTagSettings.LayerCount; layer++)
            Check(Native.LuoPhysicsSetLayerCollisionMask(World, layer, masks[(int)layer]));
    }
    public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var abs = Vector3.Abs(scale);
        var center = position + Vector3.Transform(spec.Center * scale, rotation);
        int motion = (int)spec.Motion, sensor = spec.Sensor ? 1 : 0;
        uint body;
        switch (spec.Kind)
        {
            case ShapeKind.Box:
                body = Native.LuoPhysicsAddBox(World, center, rotation, Vector3.Abs(spec.HalfExtents) * abs, motion, spec.Layer, sensor, spec.Friction, spec.Restitution, spec.Mass, entity);
                break;
            case ShapeKind.Sphere:
                body = Native.LuoPhysicsAddSphere(World, center, rotation, spec.Radius * MathF.Max(abs.X, MathF.Max(abs.Y, abs.Z)), motion, spec.Layer, sensor, spec.Friction, spec.Restitution, spec.Mass, entity);
                break;
            case ShapeKind.Capsule:
                float radius = spec.Radius * MathF.Max(abs.X, abs.Z);
                float halfCylinder = MathF.Max(0, spec.Height * abs.Y * .5f - radius);
                body = Native.LuoPhysicsAddCapsule(World, center, rotation, radius, halfCylinder, motion, spec.Layer, sensor, spec.Friction, spec.Restitution, spec.Mass, entity);
                break;
            case ShapeKind.Mesh:
                var vertices = spec.MeshVertices?.Select(v => v * scale).ToArray() ?? throw new ArgumentException("Mesh vertices missing", nameof(spec));
                var indices = MeshTransform.IndicesForScale(
                    spec.MeshIndices ?? throw new ArgumentException("Mesh indices missing", nameof(spec)), scale);
                body = motion == 0
                    ? Native.LuoPhysicsAddMesh(World, vertices, vertices.Length, indices, indices.Length, center, rotation, spec.Layer, sensor, entity)
                    : Native.LuoPhysicsAddMeshEx(World, vertices, vertices.Length, indices, indices.Length, center, rotation,
                        motion, spec.Layer, sensor, spec.Friction, spec.Restitution, spec.Mass, entity);
                break;
            default: throw new ArgumentException("Collider has no supported shape", nameof(spec));
        }
        if (body == 0) throw Error();
        return body;
    }
    public void Remove(uint body) => Native.LuoPhysicsRemove(World, body);
    public void SetPose(uint body, Vector3 position, Quaternion rotation) => Check(Native.LuoPhysicsSetPose(World, body, position, rotation));
    public BodyPose GetPose(uint body)
    {
        Check(Native.LuoPhysicsGetPose(World, body, out var p, out var q));
        return new BodyPose(p, q);
    }
    public void SetVelocity(uint body, Vector3 velocity) => Check(Native.LuoPhysicsSetVelocity(World, body, velocity));
    public Vector3 GetVelocity(uint body)
    {
        Check(Native.LuoPhysicsGetVelocity(World, body, out var velocity));
        return velocity;
    }
    public void SetAngularVelocity(uint body, Vector3 velocity) =>
        Check(Native.LuoPhysicsSetAngularVelocity(World, body, velocity));
    public Vector3 GetAngularVelocity(uint body)
    {
        Check(Native.LuoPhysicsGetAngularVelocity(World, body, out var velocity));
        return velocity;
    }
    public void SetGravity(Vector3 gravity) => Native.LuoPhysicsSetGravity(World, gravity);
    public void Step(float dt) => Check(Native.LuoPhysicsStep(World, dt));
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        if (displacement.LengthSquared() < 1e-12f) return null;
        int result = Native.LuoPhysicsRay(World, origin, displacement, mask, ignore, sensors ? 1 : 0, out var hit);
        if (result < 0) throw Error();
        return result == 0 ? null : Convert(hit);
    }
    public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        if (displacement.LengthSquared() < 1e-12f) return null;
        int result = Native.LuoPhysicsSweepBox(World, center, half, rotation, displacement, mask, ignore, sensors ? 1 : 0, out var hit);
        if (result < 0) throw Error();
        return result == 0 ? null : Convert(hit);
    }
    private static IReadOnlyList<PhysicsHit> Collect(Func<NativeHit[], int> query)
    {
        var buffer = new NativeHit[32];
        int count = query(buffer);
        if (count < 0) throw Error();
        if (count > buffer.Length)
        {
            buffer = new NativeHit[count];
            count = query(buffer);
            if (count < 0) throw Error();
            if (count > buffer.Length) throw new InvalidOperationException("Physics world changed during query");
        }
        return buffer.Take(count).Select(Convert).OrderBy(h => h.Fraction).ThenByDescending(h => h.Penetration)
            .ThenBy(h => h.Entity).ThenBy(h => h.Body).ToArray();
    }
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        if (displacement.LengthSquared() < 1e-12f) return Array.Empty<PhysicsHit>();
        return Collect(h => Native.LuoPhysicsSweepBoxAll(World, center, half, rotation, displacement, mask, ignore, sensors ? 1 : 0, h, h.Length));
    }
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        => Collect(h => Native.LuoPhysicsOverlapBox(World, center, half, rotation, mask, ignore, sensors ? 1 : 0, h, h.Length));    public void Dispose()
    {
        if (world == IntPtr.Zero) return;
        Native.LuoPhysicsDestroy(world);
        world = IntPtr.Zero;
    }
}
