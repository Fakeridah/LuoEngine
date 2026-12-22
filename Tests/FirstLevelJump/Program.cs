using System.Reflection;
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
var module = (LuoGameModule)typeof(GameSession).GetField("module", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
var player = module.Player ?? throw new InvalidOperationException("Missing player.");
for (int i = 0; i < 128 && !player.Grounded; i++) session.FixedUpdate(new(), SourcePlayer.TickInterval);
Require(player.Grounded && player.Mode == MovementMode.KzTimer, "first-level player settles in KZTimer mode");
float floorY = player.Feet.Y;
session.FixedUpdate(new() { JumpPressed = true, JumpHeld = true }, SourcePlayer.TickInterval);
float takeoff = player.Velocity.Y;
Console.WriteLine($"jump tick=1 feet={player.Feet} velocity={player.Velocity} grounded={player.Grounded}");
Require(!player.Grounded && takeoff > 0 && player.JumpCount == 1, "jump starts from the first-level floor");
float apex = player.Feet.Y;
int landed = 0;
for (int tick = 2; tick <= 256; tick++)
{
    session.FixedUpdate(new(), SourcePlayer.TickInterval);
    apex = MathF.Max(apex, player.Feet.Y);
    if (tick is 16 or 32 or 64)
        Console.WriteLine($"jump tick={tick} feet={player.Feet} velocity={player.Velocity} grounded={player.Grounded}");
    if (player.Grounded) { landed = tick; break; }
}
Console.WriteLine($"floor={floorY:F6} apex={apex:F6} landedTick={landed} finalY={player.Feet.Y:F6}");
Require(landed > 1 && apex > floorY + .3f && MathF.Abs(player.Feet.Y - floorY) < .03f,
    "jump reaches an apex and lands on the same floor");
session.FixedUpdate(new(), SourcePlayer.TickInterval);
Require(player.Grounded && player.JumpCount == 1, "player remains grounded after landing");

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
