using System.Numerics;
using Luo.Engine;
using Luo.Physics;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

static void Throws<T>(Action action, string message) where T : Exception
{
    try { action(); }
    catch (T) { Console.WriteLine("PASS " + message); return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + message);
}

static ColliderSpec Box(float half) => new() { Kind = ShapeKind.Box, HalfExtents = new(half) };
static uint Add(NativePhysicsWorld world, uint entity) =>
    world.AddBody(Box(.5f), new(0, 0, 5), Quaternion.Identity, Vector3.One, entity);
static uint? Hit(NativePhysicsWorld world) => world.Raycast(Vector3.Zero, new(0, 0, 10))?.Entity;

for (uint cycle = 1; cycle <= 4; ++cycle)
{
    using var first = new NativePhysicsWorld();
    using var second = new NativePhysicsWorld();
    uint a = Add(first, cycle * 10 + 1), b = Add(second, cycle * 10 + 2);
    Check(Hit(first) == cycle * 10 + 1 && Hit(second) == cycle * 10 + 2, $"cycle {cycle} independent body queries");
    Throws<InvalidOperationException>(() => first.AddBody(Box(0), Vector3.Zero, Quaternion.Identity, Vector3.One, 999),
        $"cycle {cycle} native rejects invalid geometry");
    Check(Hit(first) == cycle * 10 + 1 && Hit(second) == cycle * 10 + 2, $"cycle {cycle} error preserves both worlds");
    first.Remove(a);
    Check(Hit(first) == null && Hit(second) == cycle * 10 + 2, $"cycle {cycle} removal is isolated");
    Throws<InvalidOperationException>(() => first.GetPose(a), $"cycle {cycle} removed body is rejected");
    first.Dispose();
    first.Dispose();
    Throws<ObjectDisposedException>(() => first.Raycast(Vector3.Zero, new(0, 0, 10)), $"cycle {cycle} disposed world rejects queries");
    second.SetPose(b, new(0, 0, 7), Quaternion.Identity);
    Check(Hit(second) == cycle * 10 + 2 && MathF.Abs(second.GetPose(b).Position.Z - 7) < .001f,
        $"cycle {cycle} surviving world remains usable");
}
Console.WriteLine("Physics lifetime contract completed.");
