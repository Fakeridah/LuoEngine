using System.Numerics;
using Luo.Engine;
using Luo.Physics;

static void Expect(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static void Near(float actual, float expected, float tolerance, string message) =>
    Expect(MathF.Abs(actual - expected) <= tolerance, message + $" ({actual:F4}, expected {expected:F4})");
static ColliderSpec Box(Vector3 half, uint layer = 0, bool sensor = false, MotionKind motion = MotionKind.Static) =>
    new() { Kind = ShapeKind.Box, HalfExtents = half, Layer = layer, Sensor = sensor, Motion = motion };
var identity = Quaternion.Identity;

using (var world = new NativePhysicsWorld())
{
    uint wall = world.AddBody(Box(Vector3.One, 2), new(0, 0, 5), identity, Vector3.One, 100);
    uint sensor = world.AddBody(Box(new(.5f), 1, true), new(0, 0, 2), identity, Vector3.One, 101);
    var ray = world.Raycast(Vector3.Zero, new(0, 0, 10))!.Value;
    Expect(ray.Body == wall && ray.Entity == 100, "ray ignores sensors by default");
    Near(ray.Fraction, .4f, .001f, "ray fraction");
    Near(ray.Normal.Z, -1, .001f, "ray surface normal");
    var trigger = world.Raycast(Vector3.Zero, new(0, 0, 10), sensors: true)!.Value;
    Expect(trigger.Body == sensor, "ray includes sensors on request");
    var filtered = world.Raycast(Vector3.Zero, new(0, 0, 10), mask: 1u << 2, sensors: true)!.Value;
    Expect(filtered.Body == wall, "query layer mask");
    Expect(world.Raycast(Vector3.Zero, new(0, 0, 10), ignore: wall) is null, "query ignores body");
    var sweep = world.SweepBox(Vector3.Zero, new(.5f), identity, new(0, 0, 10))!.Value;
    Expect(sweep.Body == wall, "sweep identifies wall");
    Near(sweep.Fraction, .35f, .003f, "sweep fraction");
    Near(sweep.Normal.Z, -1, .01f, "sweep surface normal");
    var overlap = world.OverlapBox(new(0, 0, 5), new(.5f), identity);
    Expect(overlap.Count == 1 && overlap[0].Body == wall && overlap[0].Penetration > 0, "overlap reports body and depth");
    Expect(world.OverlapBox(new(0, 0, 2), new(.2f), identity, sensors: true).Any(h => h.Body == sensor), "overlap includes trigger");
    world.SetPose(wall, new(4, 0, 5), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4));
    Near(world.GetPose(wall).Position.X, 4, .001f, "set and get pose");
    Expect(world.Raycast(Vector3.Zero, new(0, 0, 10)) is null, "broadphase updates after move");
    world.Remove(wall);
    world.Remove(sensor);
    Expect(world.OverlapBox(new(0, 0, 5), Vector3.One, identity, sensors: true).Count == 0, "remove bodies");

    uint dynamicBody = world.AddBody(new ColliderSpec { Kind = ShapeKind.Sphere, Radius = .5f, Motion = MotionKind.Dynamic },
        new(0, 10, 0), identity, Vector3.One, 200);
    world.SetGravity(new(0, -9.81f, 0));
    for (int i = 0; i < 64; ++i) world.Step(1f / 128);
    Expect(world.GetPose(dynamicBody).Position.Y < 9, "dynamic body responds to gravity");
    world.SetVelocity(dynamicBody, new(3, 0, 0));
    Near(world.GetVelocity(dynamicBody).X, 3, .01f, "set velocity");
}
using (var world = new NativePhysicsWorld())
{
    uint capsule = world.AddBody(new ColliderSpec { Kind = ShapeKind.Capsule, Radius = .5f, Height = 3 },
        new(3, 0, 0), identity, Vector3.One, 300);
    Expect(world.Raycast(new(3, 0, -3), new(0, 0, 6))?.Body == capsule, "capsule ray");
    uint mesh = world.AddBody(new ColliderSpec {
        Kind = ShapeKind.Mesh,
        MeshVertices = new[] { new Vector3(-2, 0, -2), new Vector3(0, 0, 2), new Vector3(2, 0, -2) },
        MeshIndices = new uint[] { 0, 1, 2 }
    }, new(0, -2, 0), identity, Vector3.One, 301);
    Expect(world.Raycast(new(0, 1, 0), new(0, -5, 0))?.Body == mesh, "static mesh ray");
}
foreach (var scale in new[] { new Vector3(-1, 1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, -1),
    new Vector3(-1, -1, -1), new Vector3(-1, -1, 1) })
{
    using var world = new NativePhysicsWorld();
    uint[] indices = [0, 1, 2];
    uint mesh = world.AddBody(new ColliderSpec {
        Kind = ShapeKind.Mesh,
        MeshVertices = [new(-2, 0, -2), new(0, 0, 2), new(2, 0, -2)], MeshIndices = indices
    }, Vector3.Zero, identity, scale, 302);
    Vector3 normal = Vector3.UnitY * MathF.Sign(scale.Y);
    var hit = world.Raycast(normal * 3, -normal * 6);
    Expect(hit?.Body == mesh && Vector3.Dot(hit.Value.Normal, normal) > .99f, $"scaled mesh front face {scale}");
    Expect(world.Raycast(-normal * 3, normal * 6) is null, $"scaled mesh back face {scale}");
    Expect(indices.SequenceEqual(new uint[] { 0, 1, 2 }), "source mesh indices remain unchanged");
}
foreach (var enclosing in new[] {
    Box(Vector3.One),
    new ColliderSpec { Kind = ShapeKind.Sphere, Radius = 1 },
    new ColliderSpec { Kind = ShapeKind.Capsule, Radius = .5f, Height = 3 }
})
{
    using var world = new NativePhysicsWorld();
    world.AddBody(enclosing, Vector3.Zero, identity, Vector3.One, 303);
    uint wall = world.AddBody(Box(Vector3.One), new(0, 0, 5), identity, Vector3.One, 304);
    Expect(world.Raycast(Vector3.Zero, new(0, 0, 2)) is null, $"ray inside {enclosing.Kind} ignores enclosing body");
    Expect(world.Raycast(Vector3.Zero, new(0, 0, 10))?.Body == wall, $"ray inside {enclosing.Kind} finds next body");
}
using (var world = new NativePhysicsWorld())
{
    for (uint i = 0; i < 40; ++i)
        world.AddBody(Box(new(.25f)), new(0, 0, 3 + i * 2), identity, Vector3.One, i + 1);
    var hits = world.SweepBoxAll(Vector3.Zero, new(.25f), identity, new(0, 0, 90));
    Expect(hits.Count == 40 && hits[0].Entity == 1 && hits[^1].Entity == 40, "multi-hit sweep grows buffer and sorts");
    var overlaps = world.OverlapBox(new(0, 0, 42), new(1, 1, 42), identity);
    Expect(overlaps.Count == 40, "overlap grows buffer");
}
{
    var disabled = new uint[LayerTagSettings.LayerCount];
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(disabled);
    uint floor = world.AddBody(Box(new(5, .5f, 5), 2), Vector3.Zero, identity, Vector3.One, 400);
    uint body = world.AddBody(Box(new(.5f), 7, motion: MotionKind.Dynamic), new(0, 3, 0), identity, Vector3.One, 401);
    world.SetGravity(new(0, -9.81f, 0));
    for (int i = 0; i < 256; i++) world.Step(1f / 128);
    float disabledPosition = world.GetPose(body).Position.Y;
    Expect(disabledPosition < 0, $"collision matrix disables selected layer pair (y={disabledPosition:F3})");
    Expect(world.Raycast(new(0, 4, 0), new(0, -5, 0), mask: 1u << 2)?.Body == floor,
        "query layer masks remain independent of collision matrix");
}
{
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
    world.AddBody(Box(new(5, .5f, 5), 2), Vector3.Zero, identity, Vector3.One, 410);
    uint body = world.AddBody(Box(new(.5f), 7, motion: MotionKind.Dynamic), new(0, 3, 0), identity, Vector3.One, 411);
    world.SetGravity(new(0, -9.81f, 0));
    for (int i = 0; i < 256; i++) world.Step(1f / 128);
    Near(world.GetPose(body).Position.Y, 1, .08f, "enabled layer pair collides");
}
for (int i = 0; i < 3; ++i) using (var world = new NativePhysicsWorld()) { world.Step(1f / 128); }
Console.WriteLine("Physics tests completed.");
