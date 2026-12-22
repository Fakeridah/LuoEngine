using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using LUO.Game.Movement;

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int NativeStep(float ordinaryX, float raisedX);

// Script only the three sweeps used by TryStep. The raised slide moves freely.
sealed class StepWorld : IPhysicsWorld
{
    public bool Active;
    int sweeps;
    public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation,
        Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
    {
        if (!Active || ++sweeps != 3) return Array.Empty<PhysicsHit>();
        return new[] { new PhysicsHit(1, 1, .5f, 0, Vector3.UnitY, center + displacement * .5f) };
    }
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => Array.Empty<PhysicsHit>();
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue,
        uint ignore = 0, bool sensors = false) => null;
    public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => throw new NotSupportedException();
    public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) { }
    public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) => throw new NotSupportedException();
    public void Remove(uint body) => throw new NotSupportedException();
    public void SetPose(uint body, Vector3 position, Quaternion rotation) => throw new NotSupportedException();
    public BodyPose GetPose(uint body) => throw new NotSupportedException();
    public void SetVelocity(uint body, Vector3 velocity) => throw new NotSupportedException();
    public Vector3 GetVelocity(uint body) => throw new NotSupportedException();
    public void SetGravity(Vector3 gravity) { }
    public void Step(float dt) { }
    public void Dispose() { }
}

static class Program
{
    static int Main(string[] args)
    {
        var method = typeof(SourcePlayer).GetMethod("TryStep", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var resultType = typeof(SourcePlayer).GetNestedType("SlideResult", BindingFlags.NonPublic)!;
        var velocityProperty = resultType.GetProperty("Velocity")!;
        nint library = NativeLibrary.Load(Path.GetFullPath(args[0]));
        try
        {
            var reference = Marshal.GetDelegateForFunctionPointer<NativeStep>(NativeLibrary.GetExport(library, "RunStep"));
            const float dt = 1f / 128;
            const float travel = 3 * dt;
            var results = new List<object>();
            int failures = 0;
            foreach (float offset in new[] { -.01f, -.00001f, 0, .00001f, .01f })
            {
                using var world = new StepWorld();
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.Vanilla);
                world.Active = true;
                float ordinaryX = travel + offset;
                object ordinary = Activator.CreateInstance(resultType, new object[] {
                    new Vector3(ordinaryX, 0, 0), new Vector3(1, -.4f, 0), true })!;
                object result = method.Invoke(player, new object[] {
                    Vector3.Zero, new Vector3(3, 0, 0), dt, ordinary })!;
                var velocity = (Vector3)velocityProperty.GetValue(result)!;
                bool actual = velocity.X > 2;
                bool expected = reference(ordinaryX / SourcePlayer.UnitPerHu, travel / SourcePlayer.UnitPerHu) != 0;
                if (actual != expected) failures++;
                results.Add(new { offset, expectedRaised = expected, actualRaised = actual });
            }
            Console.WriteLine(JsonSerializer.Serialize(new { failures, results }));
            return failures == 0 ? 0 : 1;
        }
        finally { NativeLibrary.Free(library); }
    }
}
