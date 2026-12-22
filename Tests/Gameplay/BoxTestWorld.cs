using System.Numerics;
using Luo.Engine;

namespace Luo.Gameplay.Tests;

// Axis-aligned boxes for deterministic rule tests. Native tests cover real shapes.
internal sealed class BoxTestWorld : IPhysicsWorld
{
    private sealed class Body
    {
        public required uint Entity;
        public required ColliderSpec Spec;
        public required Vector3 Position;
        public required Vector3 Half;
        public Vector3 Velocity;
    }
    private readonly Dictionary<uint, Body> bodies = [];
    private uint next = 1;
    private Vector3 gravity;
    // This test world records the matrix for host contract tests. It does not simulate rigid-body contacts.
    internal IReadOnlyList<uint> CollisionMasks { get; private set; } =
        Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray();
    public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks)
    {
        ArgumentNullException.ThrowIfNull(masks);
        if (masks.Count != LayerTagSettings.LayerCount)
            throw new ArgumentException("Invalid collision matrix length.", nameof(masks));
        var copy = masks.ToArray();
        for (int a = 0; a < LayerTagSettings.LayerCount; a++)
            for (int b = a + 1; b < LayerTagSettings.LayerCount; b++)
                if (((copy[a] >> b) & 1) != ((copy[b] >> a) & 1))
                    throw new ArgumentException("Collision matrix must be symmetric.", nameof(masks));
        CollisionMasks = copy;
    }
    internal Func<Vector3, Vector3, Vector3, IReadOnlyList<PhysicsHit>?>? SweepOverride { get; set; }
    public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity)
    {
        if (spec.Kind != ShapeKind.Box || MathF.Abs(Quaternion.Dot(rotation, Quaternion.Identity)) < .99999f)
            throw new NotSupportedException("Test world supports axis-aligned boxes only");
        uint id = next++;
        bodies.Add(id, new Body { Entity = entity, Spec = spec, Position = position + spec.Center * scale,
            Half = Vector3.Abs(spec.HalfExtents * scale) });
        return id;
    }
    public void Remove(uint body) => bodies.Remove(body);
    public void SetPose(uint body, Vector3 position, Quaternion rotation) => bodies[body].Position = position;
    public BodyPose GetPose(uint body) => new(bodies[body].Position, Quaternion.Identity);
    public void SetVelocity(uint body, Vector3 velocity) => bodies[body].Velocity = velocity;
    public Vector3 GetVelocity(uint body) => bodies[body].Velocity;
    public void SetGravity(Vector3 value) => gravity = value;
    public void Step(float dt)
    {
        foreach (var b in bodies.Values)
            if (b.Spec.Motion == MotionKind.Dynamic)
            { b.Velocity += gravity * dt; b.Position += b.Velocity * dt; }
    }
    private static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    private static Vector3 Unit(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
    private static Vector3 ContactPoint(Vector3 center, Vector3 normal, Vector3 bodyCenter, Vector3 bodyHalf)
    {
        Vector3 point = Vector3.Clamp(center, bodyCenter - bodyHalf, bodyCenter + bodyHalf);
        if (normal.X != 0) point.X = bodyCenter.X + normal.X * bodyHalf.X;
        if (normal.Y != 0) point.Y = bodyCenter.Y + normal.Y * bodyHalf.Y;
        if (normal.Z != 0) point.Z = bodyCenter.Z + normal.Z * bodyHalf.Z;
        return point;
    }
    private static bool Initial(Vector3 center, Vector3 half, out Vector3 normal, out float depth)
    {
        Vector3 gaps = half - Vector3.Abs(center);
        normal = Vector3.Zero; depth = 0;
        if (gaps.X <= 0 || gaps.Y <= 0 || gaps.Z <= 0) return false;
        int axis = gaps.X < gaps.Y ? 0 : 1;
        if (gaps.Z < Axis(gaps, axis)) axis = 2;
        depth = Axis(gaps, axis);
        normal = Unit(axis) * (Axis(center, axis) < 0 ? -1 : 1);
        return true;
    }
    private IEnumerable<(uint Id, Body Body)> Filter(uint mask, uint ignore, bool sensors) =>
        bodies.Where(p => p.Key != ignore && p.Value.Spec.Layer < 32 &&
            (mask & (1u << (int)p.Value.Spec.Layer)) != 0 && (sensors || !p.Value.Spec.Sensor))
        .Select(p => (p.Key, p.Value));
    private static void Identity(Quaternion rotation)
    {
        if (MathF.Abs(Quaternion.Dot(rotation, Quaternion.Identity)) < .99999f)
            throw new NotSupportedException("Test world supports axis-aligned queries only");
    }
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        Identity(rotation);
        List<PhysicsHit> hits = [];
        foreach (var (id, b) in Filter(mask, ignore, sensors))
            if (Initial(center - b.Position, half + b.Half, out var n, out float d))
                hits.Add(new(id, b.Entity, 0, d, n, ContactPoint(center, n, b.Position, b.Half)));
        return hits;
    }
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation,
        Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        Identity(rotation);
        if (SweepOverride?.Invoke(center, half, displacement) is { } overridden) return overridden;
        List<PhysicsHit> hits = [];
        foreach (var (id, b) in Filter(mask, ignore, sensors))
        {
            Vector3 p = center - b.Position, h = half + b.Half;
            if (Initial(p, h, out var initialNormal, out float depth))
            { hits.Add(new(id, b.Entity, 0, depth, initialNormal, ContactPoint(center, initialNormal, b.Position, b.Half))); continue; }
            float enter = float.NegativeInfinity, exit = float.PositiveInfinity;
            Vector3 normal = Vector3.Zero;
            bool miss = false;
            for (int axis = 0; axis < 3; axis++)
            {
                float origin = Axis(p, axis), size = Axis(h, axis), delta = Axis(displacement, axis);
                if (MathF.Abs(delta) < 1e-9f)
                {
                    if (origin < -size || origin > size) { miss = true; break; }
                    continue;
                }
                float a = (-size - origin) / delta, z = (size - origin) / delta;
                if (a > z) (a, z) = (z, a);
                if (a > enter) { enter = a; normal = Unit(axis) * (delta > 0 ? -1 : 1); }
                exit = MathF.Min(exit, z);
                if (enter > exit) { miss = true; break; }
            }
            if (!miss && enter >= 0 && enter <= 1 && exit >= 0)
                hits.Add(new(id, b.Entity, enter, 0, normal, ContactPoint(center + displacement * enter, normal, b.Position, b.Half)));
        }
        return hits.OrderBy(h => h.Fraction).ThenBy(h => h.Body).ToArray();
    }
    public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        var hits = SweepBoxAll(center, half, rotation, displacement, mask, ignore, sensors);
        return hits.Count == 0 ? null : hits[0];
    }
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue,
        uint ignore = 0, bool sensors = false) =>
        SweepBox(origin, Vector3.Zero, Quaternion.Identity, displacement, mask, ignore, sensors);
    public void Dispose() => bodies.Clear();
}
