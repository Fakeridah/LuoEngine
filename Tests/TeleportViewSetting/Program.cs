using System.Numerics;
using System.Reflection;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;
using LUO.Game.Gameplay;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

static bool Same(Quaternion a, Quaternion b) =>
    MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))) > .99999f;

Check(PlayerFeatureSettings.FirstLevel.TeleportAngleFixEnabled, "pinned setting");
foreach (bool enabled in new[] { true, false })
{
    using var world = new BoxTestWorld();
    world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, .2f, 20) },
        new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
    var target = new SceneObject { Id = 99, Position = new(3, 0, 0), Rotation = Quaternion.CreateFromYawPitchRoll(1.2f, -.4f, 0) };
    var context = new GameContext { Physics = world, Level = new() { Id = "test.coordinate.start", Objects = [target] },
        Bodies = new Dictionary<uint, uint>(), Saves = new EmptySaves(), RequestLevel = _ => { },
        RequestExit = () => { }, Log = _ => { } };
    var game = new LuoGameModule(new PlayerFeatureSettings { TeleportAngleFixEnabled = enabled });
    game.Initialize(context);
    try
    {
        game.FixedUpdate(context, new(), 1f / 128);
        var player = game.Player!;
        var savedView = Quaternion.CreateFromYawPitchRoll(.7f, -.45f, 0);
        var currentView = Quaternion.CreateFromYawPitchRoll(-1, .3f, 0);
        player.SetViewRotation(savedView);
        var savedBody = player.BodyRotation;
        game.Command(context, "saveloc");
        player.SetViewRotation(currentView);
        var before = player.ViewRotation;
        game.Command(context, "loadloc");
        Check(Same(player.ViewRotation, enabled ? savedBody : before), "saved location " + enabled);

        player.Reset(Vector3.Zero, Quaternion.Identity);
        game.FixedUpdate(context, new(), 1f / 128);
        player.SetViewRotation(savedView);
        var checkpointView = player.ViewRotation;
        game.Command(context, "cp");
        player.SetViewRotation(currentView); before = player.ViewRotation;
        game.Command(context, "tp");
        Check(Same(player.ViewRotation, enabled ? checkpointView : before), "checkpoint " + enabled);

        player.SetViewRotation(currentView); before = player.ViewRotation;
        game.Command(context, "startpos");
        Check(Same(player.ViewRotation, enabled ? Quaternion.Identity : before), "return to start " + enabled);

        var zone = new SceneObject { Role = "teleport", Properties = new() { ["targetId"] = "99", ["teleportType"] = "Normal" } };
        player.SetViewRotation(currentView); before = player.ViewRotation;
        var teleport = typeof(LuoGameModule).GetMethod("Teleport", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Check((bool)teleport.Invoke(game, [context, zone])! && Same(player.ViewRotation, enabled ? target.Rotation : before),
            "GOKZ zone " + enabled);
        zone.Properties["useDestinationAngles"] = "false";
        player.SetViewRotation(currentView); before = player.ViewRotation;
        var body = player.BodyRotation;
        Check((bool)teleport.Invoke(game, [context, zone])! && Same(player.ViewRotation, enabled ? body : before),
            "GOKZ zone without destination angles " + enabled);
        zone.Properties.Remove("teleportType"); zone.Properties.Remove("useDestinationAngles");
        Check((bool)teleport.Invoke(game, [context, zone])! && Same(player.ViewRotation, target.Rotation),
            "ordinary scene teleport " + enabled);
    }
    finally { game.Shutdown(context); }
}

sealed class EmptySaves : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
