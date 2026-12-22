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

var wall = session.Context.Level.Objects.Single(o => o.Name == "Cube (6)");
Require(wall.Collider?.Kind == ShapeKind.Box && Quaternion.Dot(wall.Rotation, Quaternion.Identity) > .99999f,
    "target is the first-level axis-aligned box");
float face = wall.Position.X + MathF.Abs(wall.Scale.X) * wall.Collider!.HalfExtents.X;
float startX = face + 2.5f;
var floor = session.Context.Physics.Raycast(new(startX, 20, wall.Position.Z), new(0, -50, 0));
Require(floor is { } hit && hit.Normal.Y > .7f, "walkable floor below test start");
Vector3 start = new(startX, floor!.Value.Point.Y + .01f, wall.Position.Z);
var wallHit = session.Context.Physics.Raycast(start + Vector3.UnitY, -Vector3.UnitX * 4);
Require(wallHit?.Entity == wall.Id, "horizontal ray reaches the selected wall");
var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2);
var player = new SourcePlayer(session.Context.Physics, start, rotation, MovementMode.KzTimer);
var forward = new InputState { Move = new(0, 1) };
float minX = float.PositiveInfinity;
for (int tick = 1; tick <= 256; tick++)
{
    player.Step(forward, SourcePlayer.TickInterval);
    session.Context.Physics.Step(SourcePlayer.TickInterval);
    minX = MathF.Min(minX, player.Feet.X);
    if (tick is 64 or 128 or 256)
        Console.WriteLine($"wall tick={tick} feet={player.Feet} velocity={player.Velocity} grounded={player.Grounded}");
}
Console.WriteLine($"face={face:F6} radius={SourcePlayer.Radius:F6} minX={minX:F6} start={start}");
Require(minX >= face + SourcePlayer.Radius - .02f && player.Feet.X < startX - 1 && player.Grounded,
    "player hull stops at the first-level wall");
var beforeSlide = player.Feet;
var diagonal = new InputState { Move = new(1, 1) };
for (int tick = 0; tick < 48; tick++)
{
    player.Step(diagonal, SourcePlayer.TickInterval);
    session.Context.Physics.Step(SourcePlayer.TickInterval);
    minX = MathF.Min(minX, player.Feet.X);
}
Console.WriteLine($"slide tick=304 feet={player.Feet} velocity={player.Velocity} delta={player.Feet - beforeSlide}");
Require(player.Grounded && player.Feet.Z > beforeSlide.Z + .5f && minX >= face + SourcePlayer.Radius - .02f,
    "player slides along the first-level wall without crossing it");

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
