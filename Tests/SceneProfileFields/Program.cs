using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;
using LUO.Game.Gameplay;

var fields = new (string Source, string Property, object Default, object Changed)[]
{
    ("virtualButtonIndicators", "VirtualButtonIndicators", false, true),
    ("buttonThroughPlayers", "ButtonThroughPlayers", true, false),
    ("safeguard", "Safeguard", 0, 3),
    ("tpAngleFix", "TpAngleFix", false, true),
    ("checkpointSounds", "CheckpointSounds", true, false),
    ("teleportSounds", "TeleportSounds", false, true),
    ("errorSounds", "ErrorSounds", true, false),
    ("jumpstatsChatReport", "JumpStatsChatReport", true, false),
    ("jumpstatsConsoleReport", "JumpStatsConsoleReport", false, true),
    ("jumpstatsSounds", "JumpStatsSounds", true, false),
    ("jumpstatsFailstatsChat", "JumpStatsFailstatsChat", false, true),
    ("jumpstatsFailstatsConsole", "JumpStatsFailstatsConsole", false, true),
    ("quietSoundscapes", "QuietSoundscapes", false, true),
    ("quietFallDamageSound", "QuietFallDamageSound", false, true),
    ("quietAmbientSounds", "QuietAmbientSounds", false, true),
    ("checkpointVolume", "CheckpointVolume", 1f, .1f),
    ("teleportVolume", "TeleportVolume", 1f, .2f),
    ("timerVolume", "TimerVolume", 1f, .3f),
    ("errorVolume", "ErrorVolume", 1f, .4f),
    ("jumpstatsVolume", "JumpStatsVolume", 1f, .5f),
    ("jumpstatsMinimumBroadcastTier", "JumpStatsMinimumBroadcastTier", 5, 3),
};

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

static object? Read(GameSettings settings, string property) =>
    typeof(GameSettings).GetProperty(property)!.GetValue(settings);

var pinned = new GameSettings();
ScenePlayerProfile.FirstLevelDefaults().Apply(pinned);
foreach (var field in fields)
    Check(Equals(Read(pinned, field.Property), field.Default), "pinned " + field.Source);

var current = new GameSettings();
var json = JsonSerializer.Serialize(fields.ToDictionary(f => f.Source, f => f.Changed));
var preview = UnityGokzProfileImport.Parse(json, current);
Check(preview.Imported.Length == fields.Length && preview.Skipped.Length == 0, "all fields imported");
var saved = ScenePlayerProfile.From(preview.Draft);
var reloaded = JsonSerializer.Deserialize<ScenePlayerProfile>(JsonSerializer.Serialize(saved, LuoJson.Options), LuoJson.Options)!;
var restored = new GameSettings();
reloaded.Apply(restored);
foreach (var field in fields)
{
    Check(Equals(Read(current, field.Property), field.Default), "original unchanged " + field.Source);
    Check(Equals(Read(restored, field.Property), field.Changed), "round trip " + field.Source);
}
foreach (string field in new[] { "virtualButtonIndicators", "buttonThroughPlayers", "safeguard", "tpAngleFix" })
    Check(UnityGokzProfileImport.IsPreservedOnly(field), "preserved only " + field);
Check(!UnityGokzProfileImport.IsPreservedOnly("showKeys"), "ordinary field");
foreach (var invalid in new[] { "{\"checkpointSounds\":1}", "{\"timerVolume\":1e400}",
                                 "{\"virtualButtonIndicators\":1}", "{\"safeguard\":2.5}",
                                 "{\"jumpstatsMinimumBroadcastTier\":2.5}" })
{
    try
    {
        UnityGokzProfileImport.Parse(invalid, current);
        throw new InvalidOperationException("Invalid value accepted");
    }
    catch (InvalidDataException) { Console.WriteLine("PASS rejected invalid profile value"); }
}

var store = new MemorySaves();
string path = Path.GetTempFileName();
try
{
    File.WriteAllText(path, json);
    using (var fixture = new RuntimeFixture(store))
    {
        var game = fixture.Game;
        var context = fixture.Context;
        void Click(string label) => context.Overlay.Buttons.Single(b => b.Text == label).Action();
        game.Command(context, "import-gokz-profile \"" + path + "\"");
        Check(context.Overlay.Title == "GOKZ 配置预览", "runtime import preview");
        Click("返回设置"); Click("取消并返回");
        Check(store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start") == null, "cancel leaves scene unsaved");
        game.Command(context, "import-gokz-profile \"" + path + "\"");
        Click("采用到草稿"); Click("应用更改");
        var savedProfile = store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start")!;
        var storedSettings = new GameSettings();
        savedProfile.Apply(storedSettings);
        foreach (var field in fields)
            Check(Equals(Read(game.Settings, field.Property), field.Changed) &&
                  Equals(Read(storedSettings, field.Property), field.Changed), "runtime save " + field.Source);
    }
    using (var restarted = new RuntimeFixture(store))
        foreach (var field in fields)
            Check(Equals(Read(restarted.Game.Settings, field.Property), field.Changed), "runtime restart " + field.Source);
    Check(File.ReadAllText(path) == json, "import source unchanged");
}
finally { File.Delete(path); }

sealed class RuntimeFixture : IDisposable
{
    public BoxTestWorld World { get; } = new();
    public GameContext Context { get; }
    public LuoGameModule Game { get; } = new();

    public RuntimeFixture(ISaveStore store)
    {
        World.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, .2f, 20) },
            new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
        Context = new GameContext
        {
            Physics = World, Level = new LevelData { Id = "test.coordinate.start" },
            Bodies = new Dictionary<uint, uint>(), Saves = store,
            RequestLevel = _ => {}, RequestExit = () => {}, Log = _ => {}
        };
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
