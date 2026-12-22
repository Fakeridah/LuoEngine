using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Movement;

const float dt = SourcePlayer.TickInterval;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

foreach (var motion in new[] { MotionKind.Static, MotionKind.Dynamic })
{
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
    world.SetGravity(Vector3.Zero);
    var floor = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(10, .5f, 12) };
    var obstacle = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.8f, 1, .5f), Motion = motion };
    var objects = new[]
    {
        new SceneObject { Id = 1, Position = new(0, -.5f, 3), Collider = floor },
        new SceneObject { Id = 2, Position = new(0, 1, 3), Collider = obstacle }
    };
    world.AddBody(floor, objects[0].Position, Quaternion.Identity, Vector3.One, 1);
    uint body = world.AddBody(obstacle, objects[1].Position, Quaternion.Identity, Vector3.One, 2);
    Require(world.Raycast(new(0, 1, 0), new(0, 0, 5))?.Body == body, motion + " query sees obstacle");

    var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, objects);
    var input = new InputState { Move = new(0, 1) };
    float maxZ = float.NegativeInfinity;
    for (int tick = 0; tick < 256; tick++)
    {
        player.Step(input, dt);
        world.Step(dt);
        maxZ = MathF.Max(maxZ, player.Feet.Z);
    }
    var pose = world.GetPose(body);
    Console.WriteLine($"{motion} tick={player.Tick} feet={player.Feet} velocity={player.Velocity} maxZ={maxZ:F6} obstacle={pose.Position}");
    Require(maxZ > 1 && maxZ <= pose.Position.Z - obstacle.HalfExtents.Z - SourcePlayer.Radius + .02f,
        motion + " blocks the player hull");
    world.Remove(body);
    for (int tick = 0; tick < 128; tick++)
    {
        player.Step(input, dt);
        world.Step(dt);
    }
    Console.WriteLine($"{motion} after removal tick={player.Tick} feet={player.Feet} velocity={player.Velocity}");
    Require(player.Feet.Z > 4, motion + " movement resumes after removal");
}
