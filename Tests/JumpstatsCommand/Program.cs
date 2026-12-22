using System.Text.Json;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

using var world = new BoxTestWorld();
var saves = new MemorySaves();
List<string> logs = [];
var context = new GameContext
{
    Physics = world, Level = new LevelData { Id = "test.coordinate.start" }, Bodies = new Dictionary<uint, uint>(),
    Saves = saves, RequestLevel = _ => {}, RequestExit = () => {}, Log = logs.Add
};
var game = new LuoGameModule();
game.Initialize(context);
try
{
    game.Settings.ShowJumpStats = true;
    game.Settings.ShowStrafeStats = false;
    game.Command(context, "sm_jso");
    Check(logs.Last() == "Jumpstats: on, strafe details: off. Use sm_jso <jumpstats|strafe> [on|off|toggle].",
        "jumpstats summary");
    game.Command(context, "gokz jso");
    Check(logs.Last().StartsWith("Jumpstats: on, strafe details: off."), "prefixed alias summary");
    Check(game.Settings.ShowJumpStats && !game.Settings.ShowStrafeStats, "summary does not mutate settings");
    game.Command(context, "sm_options");
    Check(logs.Last().StartsWith("HUD: speed="), "HUD options retain their own summary");
    game.Command(context, "sm_jso jumpstats off");
    game.Command(context, "gokz sm_jso strafe toggle");
    Check(!game.Settings.ShowJumpStats && game.Settings.ShowStrafeStats, "option values and toggle");
    game.Command(context, "sm_jso strafe invalid");
    Check(!game.Settings.ShowJumpStats && game.Settings.ShowStrafeStats, "invalid value preserves settings");
    game.Command(context, "sm_jso strafe off extra");
    Check(game.Settings.ShowStrafeStats, "extra arguments preserve settings");
    game.Command(context, "jso");
    Check(logs.Last().StartsWith("Jumpstats: off, strafe details: on."), "summary reflects current values");
}
finally { game.Shutdown(context); }

var restored = new LuoGameModule();
restored.Initialize(context);
try
{
    Check(!restored.Settings.ShowJumpStats && restored.Settings.ShowStrafeStats, "scene profile restored");
}
finally { restored.Shutdown(context); }

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, string> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) ? JsonSerializer.Deserialize<T>(value, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}
