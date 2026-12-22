using System.Numerics;
using System.Reflection;
using Luo.Engine;
using Luo.Physics;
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
Require(player.Grounded && !player.Crouched, "player settles standing");
var standingEye = session.Context.Camera.Position;
for (int tick = 1; tick <= 48; tick++)
{
    session.FixedUpdate(new() { Crouch = true }, SourcePlayer.TickInterval);
    if (tick is 1 or 16 or 48)
        Console.WriteLine($"crouch tick={tick} amount={player.DuckAmount:F6} crouched={player.Crouched} eye={session.Context.Camera.Position}");
}
var crouchedEye = session.Context.Camera.Position;
Require(player.Crouched && player.DuckAmount == 1 && player.Grounded && player.Height == SourcePlayer.CrouchingHeight,
    "player reaches crouched hull");
Require(MathF.Abs((standingEye.Y - crouchedEye.Y) - 18 * SourcePlayer.UnitPerHu) < .01f &&
    Vector3.Distance(crouchedEye, player.EyePosition) < .001f, "camera follows crouched eye height");
for (int tick = 1; tick <= 64; tick++)
{
    session.FixedUpdate(new(), SourcePlayer.TickInterval);
    if (tick is 1 or 16 or 64)
        Console.WriteLine($"release tick={tick} amount={player.DuckAmount:F6} crouched={player.Crouched} eye={session.Context.Camera.Position}");
    if (tick == 1)
        Require(!player.Crouched && player.Height == SourcePlayer.StandingHeight && player.DuckAmount > 0,
            "first clear release tick uses standing hull while eye animation continues");
}
Require(!player.Crouched && player.DuckAmount == 0 && player.Grounded && player.Height == SourcePlayer.StandingHeight,
    "player returns to standing hull");
Require(Vector3.Distance(standingEye, session.Context.Camera.Position) < .01f, "camera returns to standing height");

foreach (int sign in new[] { 1, -1 })
{
    using var world = new NativePhysicsWorld();
    void Box(Vector3 center, Vector3 half, uint id) => world.AddBody(
        new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half },
        center, Quaternion.Identity, Vector3.One, id);
    Box(new(0, -sign * .1f, 0), new(10, .1f, 10), 1);
    Box(new(0, sign * 1.2f, 0), new(2, .05f, 2), 2);
    var underRoof = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
    underRoof.RestorePose(new(0, sign * .001f, 0), Quaternion.Identity, Vector3.Zero, sign, true, 1);
    for (int tick = 0; tick < 8; tick++)
        underRoof.Step(new() { Crouch = true }, SourcePlayer.TickInterval);
    Require(underRoof.Grounded, $"gravity {sign} crouched on floor");
    for (int tick = 0; tick < 16; tick++)
    {
        underRoof.Step(new(), SourcePlayer.TickInterval);
        Require(underRoof.Crouched && underRoof.DuckAmount == 1 && underRoof.Grounded,
            $"gravity {sign} blocked release tick {tick + 1}");
    }
    for (int tick = 0; tick < 320; tick++)
        underRoof.Step(new() { Crouch = true, Move = new(0, 1) }, SourcePlayer.TickInterval);
    Console.WriteLine($"low ceiling exit gravity={sign} feet={underRoof.Feet} grounded={underRoof.Grounded}");
    Require(underRoof.Feet.Z > 2 + SourcePlayer.Radius && underRoof.Grounded,
        $"gravity {sign} leaves the low ceiling");
    underRoof.Step(new(), SourcePlayer.TickInterval);
    Console.WriteLine($"clear release gravity={sign} tick={underRoof.Tick} amount={underRoof.DuckAmount:F6} crouched={underRoof.Crouched}");
    Require(!underRoof.Crouched && underRoof.Height == SourcePlayer.StandingHeight &&
        underRoof.DuckAmount > 0 && underRoof.IsClear(underRoof.Feet, sign),
        $"gravity {sign} clear release changes hull immediately");
}

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
