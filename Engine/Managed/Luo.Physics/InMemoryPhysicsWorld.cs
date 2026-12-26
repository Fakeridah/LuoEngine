using System.Numerics;
using Luo.Engine;

namespace Luo.Physics;

/// <summary>Pure C# physics stub for browser-wasm until W3 Jolt WASM lands.</summary>
public class InMemoryPhysicsWorld : IPhysicsWorld
{
    private sealed record BodyState(ColliderSpec Spec, BodyPose Pose, Vector3 Velocity, Vector3 AngularVelocity, uint Entity);
    private readonly Dictionary<uint, BodyState> bodies = new();
    private uint nextBody = 1;
    private Vector3 gravity;

    public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) { }

    public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity)
    {
        var center = position + Vector3.Transform(spec.Center * scale, rotation);
        uint id = nextBody++;
        bodies[id] = new BodyState(spec, new BodyPose(center, rotation), Vector3.Zero, Vector3.Zero, entity);
        return id;
    }

    public void Remove(uint body) => bodies.Remove(body);
    public void SetPose(uint body, Vector3 position, Quaternion rotation) =>
        bodies[body] = bodies[body] with { Pose = new BodyPose(position, rotation) };
    public BodyPose GetPose(uint body) => bodies[body].Pose;
    public void SetVelocity(uint body, Vector3 velocity) => bodies[body] = bodies[body] with { Velocity = velocity };
    public Vector3 GetVelocity(uint body) => bodies[body].Velocity;
    public void SetAngularVelocity(uint body, Vector3 velocity) => bodies[body] = bodies[body] with { AngularVelocity = velocity };
    public Vector3 GetAngularVelocity(uint body) => bodies[body].AngularVelocity;
    public void SetGravity(Vector3 gravityValue) => gravity = gravityValue;
    public void Step(float dt)
    {
        foreach (var key in bodies.Keys.ToArray())
        {
            var b = bodies[key];
            if (b.Spec.Motion != MotionKind.Dynamic) continue;
            var pose = b.Pose;
            var nextPos = pose.Position + b.Velocity * dt + gravity * (0.5f * dt * dt);
            bodies[key] = b with { Pose = new BodyPose(nextPos, pose.Rotation), Velocity = b.Velocity + gravity * dt };
        }
    }

    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
    public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => Array.Empty<PhysicsHit>();
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => Array.Empty<PhysicsHit>();
    public void Dispose() => bodies.Clear();
}