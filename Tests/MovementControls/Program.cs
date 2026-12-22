using System.Numerics;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game.Movement;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static BoxTestWorld World()
{
    var world = new BoxTestWorld();
    world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, .2f, 5) },
        new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
    return world;
}
static void Step(SourcePlayer p, InputState input) => p.Step(input, SourcePlayer.TickInterval);
foreach (var input in new[] {
    new InputState { JumpPressed = true }, new InputState { JumpHeld = true },
    new InputState { Pressed = new HashSet<string> { "WheelUp" } } })
{
    using var world = World();
    var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
    Step(player, new());
    player.JumpEnabled = false;
    Step(player, input);
    Check(player.Grounded && player.JumpCount == 0, "disabled jump input");
    Step(player, new());
    player.JumpEnabled = true;
    Step(player, input);
    Check(!player.Grounded && player.JumpCount == 1, "re-enabled jump input");
}
using (var world = World())
{
    var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
    Step(player, new());
    player.CrouchingEnabled = false;
    for (int i = 0; i < 50; i++) Step(player, new() { Crouch = true });
    Check(!player.Crouched && !player.EffectiveDuckButton, "disabled crouch input");
    player.CrouchingEnabled = true;
    for (int i = 0; i < 50; i++) Step(player, new() { Crouch = true });
    Check(player.Crouched && player.EffectiveDuckButton, "re-enabled crouch input");
    uint roof = world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(2, .05f, 2) },
        new(0, 1.2f, 0), Quaternion.Identity, Vector3.One, 2);
    player.CrouchingEnabled = false;
    for (int i = 0; i < 50; i++) Step(player, new() { Crouch = true });
    Check(player.Crouched && !player.EffectiveDuckButton, "blocked stand remains crouched");
    world.Remove(roof);
    for (int i = 0; i < 50; i++) Step(player, new() { Crouch = true });
    Check(!player.Crouched && !player.EffectiveDuckButton, "stands when clearance returns");
}
