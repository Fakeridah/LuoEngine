using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;

if (args.Length != 1) throw new ArgumentException("Pass the LUO project file.");
var project = ProjectFile.Open(args[0]);
var spawn = new Vector3(-4.23061f, 0, .48611f);
var level = project.Data.Levels.Keys.Select(project.ReadLevel)
    .Single(l => Vector3.Distance(l.SpawnPosition, spawn) < .0001f);
string[] expected = ["Plane", "Plane (1)", "Cube", "Cube (1)", "Cube (2)", "Cube (3)", "Cube (4)", "Cube (5)", "Cube (6)"];
var bodies = expected.Select(name => level.Objects.Single(o => o.Name == name)).ToArray();

foreach (var obj in bodies)
{
    var collider = obj.Collider ?? throw new InvalidDataException("Missing collider on " + obj.Name);
    using var world = new NativePhysicsWorld();
    world.AddBody(collider, obj.Position, obj.Rotation, obj.Scale, obj.Id);
    var center = obj.Position + Vector3.Transform(collider.Center * obj.Scale, obj.Rotation);
    var normal = Vector3.Transform(Vector3.UnitY, obj.Rotation);
    float extent = collider.Kind == ShapeKind.Box ? MathF.Abs(obj.Scale.Y) * collider.HalfExtents.Y : 0;
    var origin = center + normal * (extent + 1);
    var hit = world.Raycast(origin, -normal * (2 * extent + 2));
    if (hit is not { } h || h.Entity != obj.Id || Vector3.Dot(h.Normal, normal) < .9f)
        throw new InvalidOperationException("Collision ray missed the top of " + obj.Name);
    Console.WriteLine($"{obj.Name}: {collider.Kind}, fraction={h.Fraction:F5}, point={h.Point}");
}

using (var world = new NativePhysicsWorld())
{
    foreach (var obj in bodies)
        world.AddBody(obj.Collider!, obj.Position, obj.Rotation, obj.Scale, obj.Id);
    var hit = world.Raycast(new(spawn.X, 8, spawn.Z), new(0, -16, 0));
    if (hit is not { } ground || ground.Normal.Y < .9f || MathF.Abs(ground.Point.Y - .5f) > .03f)
        throw new InvalidOperationException("The first-level spawn has no expected floor.");
    Console.WriteLine($"Spawn floor: entity={ground.Entity}, point={ground.Point}, normal={ground.Normal}");
}
Console.WriteLine($"First-level collision checks passed for {level.Id}.");
