using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;
using LUO.Game.Gameplay;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

var original = PlayerFeatureSettings.FirstLevel;
Check(original.JumpStatsEnabled && original.PaintEnabled && original.PaintInterval == .1f &&
      original.MaximumPaintMarks == 512 && original.MaximumRecords == 100 && !original.RecordOnStart,
    "pinned first-level settings");
var normalized = new PlayerFeatureSettings { PaintInterval = -1, MaximumPaintMarks = 0, MaximumRecords = -1 }.Validate();
Check(normalized.PaintInterval == .02f && normalized.MaximumPaintMarks == 1 && normalized.MaximumRecords == 1,
    "source minimum values");
try { _ = new PlayerFeatureSettings { PaintInterval = float.NaN }.Validate(); throw new Exception("NaN accepted"); }
catch (InvalidDataException) { Console.WriteLine("PASS nonfinite interval rejected"); }

using (var fixture = new Fixture(new() { PaintEnabled = false }))
{
    Check(!fixture.Game.Paint.Place(fixture.Context, "red", PaintSize.Medium) &&
          !fixture.Game.Paint.Tick(fixture.Context, .01f, true, true, "red", PaintSize.Medium), "paint disabled");
}
using (var fixture = new Fixture(new() { PaintInterval = .03f, MaximumPaintMarks = 2 }))
{
    var paint = fixture.Game.Paint;
    var context = fixture.Context;
    context.Camera.Position = new(0, 1, 0);
    Check(paint.Tick(context, .01f, true, true, "red", PaintSize.Medium), "first paint sample");
    var first = paint.Marks[0];
    context.Camera.Position = new(.05f, 1, 0);
    bool early = paint.Tick(context, .01f, false, true, "red", PaintSize.Medium);
    early |= paint.Tick(context, .01f, false, true, "red", PaintSize.Medium);
    Check(!early && paint.Tick(context, .01f, false, true, "red", PaintSize.Medium), "configured sample interval");
    context.Camera.Position = new(.1f, 1, 0);
    for (int i = 0; i < 3; i++) paint.Tick(context, .01f, false, true, "red", PaintSize.Medium);
    Check(paint.Count == 2 && !paint.Marks.Contains(first), "configured paint capacity");
}

static void Jump(Fixture f)
{
    for (int i = 0; i < 180; i++)
    {
        f.Game.FixedUpdate(f.Context, new InputState { JumpPressed = i == 3 }, 1f / 128);
        f.World.Step(1f / 128);
    }
}
using (var enabled = new Fixture(new() { JumpStatsEnabled = true }))
using (var disabled = new Fixture(new() { JumpStatsEnabled = false }))
{
    Jump(enabled); Jump(disabled);
    Check(enabled.Game.JumpStats.Last != null && disabled.Game.JumpStats.Last == null, "component jumpstats gate");
}
using (var automatic = new Fixture(new() { RecordOnStart = true }))
using (var manual = new Fixture(new() { RecordOnStart = false }))
{
    automatic.Game.FixedUpdate(automatic.Context, new(), 1f / 128);
    manual.Game.FixedUpdate(manual.Context, new(), 1f / 128);
    automatic.Game.Command(automatic.Context, "replay save");
    manual.Game.Command(manual.Context, "replay save");
    const string key = "luo.replay.manual.v1.test.coordinate.start";
    Check(automatic.Saves.Read<ReplayData>(key)?.Frames.Count == 1 && manual.Saves.Read<ReplayData>(key) == null,
        "automatic recording setting");
}
Check(!original.SlayOnEnd, "pinned finish-stop setting");
var imported = UnityGokzProfileImport.Parse("""{"slayOnEnd":true}""", new GameSettings());
Check(imported.Draft.SlayOnEnd && imported.Imported.SequenceEqual(new[] { "slayOnEnd" }), "finish-stop profile import");
var restored = new GameSettings();
ScenePlayerProfile.From(imported.Draft).Apply(restored);
Check(restored.SlayOnEnd, "finish-stop scene profile round trip");
foreach (var (component, profile) in new[] { (false, false), (true, false), (false, true) })
{
    using var fixture = new Fixture(new() { SlayOnEnd = component });
    fixture.Game.Settings.SlayOnEnd = profile;
    var player = fixture.Game.Player!;
    player.JumpEnabled = false;
    player.CrouchingEnabled = true;
    player.SetVelocity(new Vector3(1, 2, 3));
    fixture.Game.Run.Start(1);
    Check(fixture.Game.Run.Finish(), "finish run");
    var finish = typeof(LuoGameModule).GetMethod("FinishRun",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
    finish.Invoke(fixture.Game, new object[] { fixture.Context });
    bool stopped = component || profile;
    Check(player.MoveEnabled == !stopped && player.Velocity == (stopped ? Vector3.Zero : new Vector3(1, 2, 3)) &&
          !player.JumpEnabled && player.CrouchingEnabled, "finish-stop source flags and velocity");
}
var records = new RunRecordBook("test", maximumRecords: 2);
foreach (double seconds in new[] { 3d, 1d, 2d }) records.Add(new RunRecord { LevelId = "test", Seconds = seconds });
Check(records.Records.Select(r => r.Seconds).SequenceEqual(new[] { 1d, 2d }), "configured record capacity");
var loaded = new RunRecordBook("test", records.Snapshot(), 1);
Check(loaded.Records.Count == 1 && loaded.Records[0].Seconds == 1, "record limit on reload");

sealed class Fixture : IDisposable
{
    public BoxTestWorld World { get; } = new();
    public MemorySaves Saves { get; } = new();
    public GameContext Context { get; }
    public LuoGameModule Game { get; }

    public Fixture(PlayerFeatureSettings settings)
    {
        World.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, .2f, 20) },
            new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
        World.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, 20, .1f) },
            new(0, 1, 2), Quaternion.Identity, Vector3.One, 2);
        Context = new GameContext
        {
            Physics = World, Level = new LevelData { Id = "test.coordinate.start" },
            Bodies = new Dictionary<uint, uint>(), Saves = Saves,
            RequestLevel = _ => {}, RequestExit = () => {}, Log = _ => {}
        };
        Game = new LuoGameModule(settings);
        Game.Initialize(Context);
    }

    public void Dispose() { Game.Shutdown(Context); World.Dispose(); }
}

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, string> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) ? JsonSerializer.Deserialize<T>(value, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}
