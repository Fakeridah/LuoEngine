using System.Numerics;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Movement;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

if (args.Length != 1) throw new ArgumentException("Expected packaged project path.");
using var session = new GameSession(ProjectFile.Open(args[0]), saves: new MemorySaves(), log: Console.WriteLine);
void Click(string label) => session.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
Click("章节选择");
var first = GameCatalog.Find(LuoGameModule.FirstLevel)!;
session.Context.Overlay.Buttons.Single(b => b.Text.EndsWith("选择 " + first.Label, StringComparison.Ordinal)).Action();
Click("开始");
Require(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.FirstLevel, "first level loaded");

var ramp = session.Context.Level.Objects.Single(o => o.Name == "Cube (4)");
Require(ramp.Collider?.Kind == ShapeKind.Box, "target is the first-level tilted box");
var sample = ramp.Position + Vector3.Transform(new(-.5f, 1, 0), ramp.Rotation);
var surface = session.Context.Physics.Raycast(sample + Vector3.UnitY * 10, -Vector3.UnitY * 20);
Require(surface is { } s && s.Entity == ramp.Id && s.Normal.Y > .7f && s.Normal.Y < .99f,
    "ray finds the walkable inclined face");
var normal = surface!.Value.Normal;
float hullRise = SourcePlayer.Radius * (MathF.Abs(normal.X) + MathF.Abs(normal.Z)) / normal.Y;
var start = surface.Value.Point + Vector3.UnitY * (hullRise + .005f);
var player = new SourcePlayer(session.Context.Physics, start,
    Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), MovementMode.KzTimer);
player.Step(new(), SourcePlayer.TickInterval);
Require(player.Grounded, "player settles on the ramp");
var initial = player.Feet;
var forward = new InputState { Move = new(0, 1) };
bool grounded = true;
for (int tick = 1; tick <= 64; tick++)
{
    player.Step(forward, SourcePlayer.TickInterval);
    session.Context.Physics.Step(SourcePlayer.TickInterval);
    grounded &= player.Grounded;
    if (tick is 16 or 32 or 64)
        Console.WriteLine($"ramp tick={tick} feet={player.Feet} velocity={player.Velocity} grounded={player.Grounded}");
}
Console.WriteLine($"surface={surface.Value.Point} normal={normal} initial={initial} delta={player.Feet - initial}");
Require(grounded && player.Feet.X > initial.X + 1 && player.Feet.Y > initial.Y + .3f,
    "player climbs the first-level ramp while grounded");

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
