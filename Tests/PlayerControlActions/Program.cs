using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static SceneObject Action(uint id, float z, string action, string value, string role = "player-action") => new()
{
    Id = id, Name = action, Position = new(0, .7f, z), Role = role, Visible = false,
    Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.5f, .7f, .2f), Sensor = true },
    Properties = new() { ["action"] = action, ["value"] = value }
};
using var world = new BoxTestWorld();
var level = new LevelData
{
    Id = "test.coordinate.start",
    Objects =
    [
        new SceneObject { Id = 1, Position = new(0, -.2f, 3), Visible = false,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(8, .2f, 15) } },
        Action(2, 2, "lock-jump", "true"), Action(3, 4, "lock-jump", "false"),
        Action(4, 6, "freeze", "true"), Action(5, 8, "freeze", "false"),
        Action(6, 10, "lock-jump", "true", "interact"),
        Action(7, 12, "freeze", "invalid")
    ]
};
Dictionary<uint, uint> bodies = [];
foreach (var obj in level.Objects)
    if (obj.Collider is { } col)
        bodies[obj.Id] = world.AddBody(col, obj.Position, obj.Rotation, obj.Scale, obj.Id);
List<string> logs = [];
var context = new GameContext
{
    Physics = world, Level = level, Bodies = bodies, Saves = new MemorySaves(),
    RequestLevel = _ => {}, RequestExit = () => {}, Log = logs.Add
};
var game = new LuoGameModule();
game.Initialize(context);
try
{
    var player = game.Player ?? throw new Exception("No player");
    void Tick(InputState input) { game.FixedUpdate(context, input, 1f / 128); world.Step(1f / 128); }
    void Visit(float z) { player.RestorePose(new(0, 0, z), Quaternion.Identity, Vector3.Zero); Tick(new()); }
    Tick(new());
    Check(player.MoveEnabled && player.JumpEnabled && player.CrouchingEnabled, "initial controls enabled");
    Visit(2);
    Check(!player.JumpEnabled && player.MoveEnabled && player.CrouchingEnabled, "lock jump trigger");
    Tick(new() { JumpPressed = true });
    Check(player.JumpCount == 0 && context.HudLines.Any(s => s.StartsWith("Keys:") && s.EndsWith("_")),
        "locked jump and HUD");
    Visit(4);
    Check(player.JumpEnabled, "unlock jump trigger");
    Visit(6);
    Check(!player.MoveEnabled && !player.JumpEnabled && !player.CrouchingEnabled, "freeze trigger");
    var position = player.Feet;
    for (int i = 0; i < 40; i++) Tick(new() { Move = new(0, 1), JumpHeld = true, Crouch = true });
    Check(Vector3.Distance(position, player.Feet) < .001f && player.JumpCount == 0 && !player.Crouched,
        "frozen player does not move or jump");
    Visit(8);
    Check(player.MoveEnabled && player.JumpEnabled && player.CrouchingEnabled, "unfreeze trigger");
    position = player.Feet;
    for (int i = 0; i < 20; i++) Tick(new() { Move = new(0, 1) });
    Check(Vector3.Distance(position, player.Feet) > .1f, "movement resumes");
    player.RestorePose(new(0, 0, 9), Quaternion.Identity, Vector3.Zero);
    game.Command(context, "interact");
    Check(!player.JumpEnabled, "interaction applies control action");
    Visit(12);
    Check(player.MoveEnabled && !player.JumpEnabled && player.CrouchingEnabled &&
        logs.Any(s => s.Contains("Invalid player action value")), "invalid action leaves controls unchanged");
}
finally { game.Shutdown(context); }

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, string> values = [];
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) ? JsonSerializer.Deserialize<T>(value, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}
