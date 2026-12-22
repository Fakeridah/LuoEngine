using System.Numerics;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game;

if (args.Length != 1) throw new ArgumentException("Expected packaged project path.");
var project = ProjectFile.Open(args[0]);
using var session = new GameSession(project, saves: new MemorySaves(), log: Console.WriteLine);

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

void Click(string label) => session.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
Require(session.Context.Level.Id == LuoGameModule.MenuLevel, "project starts at main menu");
Click("章节选择");
var first = GameCatalog.Find(LuoGameModule.FirstLevel) ?? throw new InvalidOperationException("Missing first level.");
session.Context.Overlay.Buttons.Single(b => b.Text.EndsWith("选择 " + first.Label, StringComparison.Ordinal)).Action();
Click("开始");
Require(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.FirstLevel &&
    !session.Context.Paused, "catalog starts the first level");
var start = session.Context.Camera.Position;
for (int tick = 0; tick < 64; tick++)
    session.FixedUpdate(new InputState { Move = new(0, 1) }, 1f / 128f);
float distance = Vector3.Distance(start, session.Context.Camera.Position);
Console.WriteLine($"First level camera displacement after 64 ticks: {distance:F6}");
Require(distance > .05f, "first-level input moves the camera");

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
