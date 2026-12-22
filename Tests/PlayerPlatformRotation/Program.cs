using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Movement;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

foreach (var (name, rotationStep, translationStep) in new[]
{
    ("translation", 0f, new Vector3(.003f, 0, 0)),
    ("rotation", MathF.PI / 180, Vector3.Zero),
    ("combined", MathF.PI / 180, new Vector3(.003f, 0, 0))
})
{
    using var world = new NativePhysicsWorld();
    world.SetGravity(Vector3.Zero);
    var shape = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(3, .2f, 3), Motion = MotionKind.Kinematic };
    Vector3 origin = new(0, -.2f, 0);
    uint body = world.AddBody(shape, origin, Quaternion.Identity, Vector3.One, 1);
    var player = new SourcePlayer(world, new(1, 0, 0), Quaternion.Identity, MovementMode.KzTimer);
    var input = new InputState();
    player.Step(input, SourcePlayer.TickInterval);
    world.Step(SourcePlayer.TickInterval);
    Require(player.Grounded && player.GroundBody == body, name + " initial contact");
    var initial = world.GetPose(body);
    var local = Vector3.Transform(player.Feet - initial.Position, Quaternion.Inverse(initial.Rotation));
    float maxError = 0;
    for (int tick = 1; tick <= 64; tick++)
    {
        var position = origin + translationStep * tick;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotationStep * tick);
        world.SetPose(body, position, rotation);
        player.Step(input, SourcePlayer.TickInterval);
        world.Step(SourcePlayer.TickInterval);
        var expected = position + Vector3.Transform(local, rotation);
        float error = Vector3.Distance(player.Feet, expected);
        maxError = MathF.Max(maxError, error);
        if (!player.Grounded || player.GroundBody != body || error > .03f)
            throw new InvalidOperationException($"{name} tick={tick} feet={player.Feet} expected={expected} error={error} grounded={player.Grounded} body={player.GroundBody}");
        if (tick is 1 or 32 or 64)
            Console.WriteLine($"{name} tick={tick} feet={player.Feet} expected={expected} error={error:F6}");
    }
    Require(maxError <= .03f, $"{name} follows platform for 64 ticks, maxError={maxError:F6}");
}
