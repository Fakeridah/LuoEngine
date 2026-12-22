using System.Numerics;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

static bool SameRotation(Quaternion a, Quaternion b) =>
    MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))) > .99999f;

using var world = new BoxTestWorld();
world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, .2f, 20) },
    new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
var context = new GameContext { Physics = world, Level = new() { Id = "test.coordinate.start" },
    Bodies = new Dictionary<uint, uint>(), Saves = new EmptySaves(), RequestLevel = _ => { },
    RequestExit = () => { }, Log = _ => { } };
var game = new LuoGameModule();
game.Initialize(context);
try
{
    game.FixedUpdate(context, new(), 1f / 128);
    var player = game.Player!;
    player.SetViewRotation(Quaternion.CreateFromYawPitchRoll(.7f, -.45f, 0));
    var view = player.ViewRotation;
    var body = player.BodyRotation;
    Check(!SameRotation(view, body), "fixture has pitch");
    player.SetVelocity(new(3, 2, 1));
    game.Command(context, "saveloc");
    Check(game.SavedLocation != null && SameRotation(game.SavedLocation.Rotation, body), "saved body rotation");
    player.SetViewRotation(Quaternion.CreateFromYawPitchRoll(-1, .3f, 0));
    player.SetVelocity(Vector3.Zero);
    game.Command(context, "loadloc");
    Check(SameRotation(player.ViewRotation, body) && player.Velocity == new Vector3(3, 2, 1), "restored yaw and velocity");
    player.SetVelocity(Vector3.Zero);
    game.FixedUpdate(context, new(), 1f / 128);
    player.SetViewRotation(view);
    game.Command(context, "cp");
    player.SetViewRotation(Quaternion.CreateFromYawPitchRoll(-1, .3f, 0));
    game.Command(context, "tp");
    Check(SameRotation(player.ViewRotation, view), "checkpoint retains full view");
}
finally { game.Shutdown(context); }

sealed class EmptySaves : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
