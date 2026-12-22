using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

if (args.Length != 2 || Directory.Exists(args[1]))
    throw new ArgumentException("Expected project and a new save directory.");

var project = ProjectFile.Open(args[0]);
var level = project.ReadLevel(project.Data.EntryLevel);
Directory.CreateDirectory(args[1]);
var saves = new SaveStore(project.Data.ProjectId, args[1]);
SettingsSnapshot expected = new(75, 0, 1, SceneAntialiasingMode.Smaa, false, .35f, .4f, .7f, .65f);

void WithGame(Action<LuoGameModule, GameContext> test)
{
    using var world = new NativePhysicsWorld();
    using var audio = new SilentAudio();
    world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
    var bodies = new Dictionary<uint, uint>();
    foreach (var obj in level.Objects)
        if (obj.Collider is { Kind: not ShapeKind.None } collider)
            bodies.Add(obj.Id, world.AddBody(collider, obj.Position, obj.Rotation, obj.Scale, obj.Id));
    var context = new GameContext
    {
        Physics = world, Audio = audio, Level = level, LayerTags = project.Data.LayerTags,
        AvailableLevelIds = project.Data.Levels.Keys.ToHashSet(StringComparer.Ordinal), Bodies = bodies,
        Saves = saves, RequestLevel = _ => throw new InvalidOperationException("Unexpected level change."),
        RequestExit = () => throw new InvalidOperationException("Unexpected exit."), Log = Console.WriteLine
    };
    var game = new LuoGameModule();
    game.Initialize(context);
    try { test(game, context); }
    finally { game.Shutdown(context); }
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Open(LuoGameModule game, GameContext context)
{
    Require(game.ActivateHomeMenu(context, 4), "Open settings");
    Require(game.BuildSecondaryMenuView((text, size) => text.Length * size * .6f)?.Kind == SecondaryMenuKind.Settings,
        "Settings view");
}

static void Tab(LuoGameModule game, GameContext context, SettingsMenuTab tab)
{
    Require(game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)tab)) &&
        game.ActivateSecondaryMenuFocus(context), "Select tab " + tab);
}

static void Choice(LuoGameModule game, GameContext context, SecondaryMenuAction action, int index)
{
    Require(game.ActivateSecondaryMenuAction(context, action), "Open " + action);
    Require(game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, index)) &&
        game.ActivateSecondaryMenuFocus(context), "Select " + action);
}

static void Slider(LuoGameModule game, GameContext context, SecondaryMenuAction action, float value) =>
    Require(game.SetSecondaryMenuSlider(context, action, value), "Set " + action);

static void Edit(LuoGameModule game, GameContext context)
{
    Tab(game, context, SettingsMenuTab.Graphics);
    Slider(game, context, SecondaryMenuAction.SettingsRenderScale, .5f);
    Choice(game, context, SecondaryMenuAction.SettingsUpscaling, 0);
    Choice(game, context, SecondaryMenuAction.SettingsShadowQuality, 1);
    Choice(game, context, SecondaryMenuAction.SettingsFxaa, 2);
    Tab(game, context, SettingsMenuTab.Audio);
    Slider(game, context, SecondaryMenuAction.SettingsMaster, .35f);
    Slider(game, context, SecondaryMenuAction.SettingsMusic, .4f);
    Slider(game, context, SecondaryMenuAction.SettingsEffects, .65f);
}

WithGame((game, context) =>
{
    var original = SettingsSnapshot.From(game.Settings);
    Open(game, context);
    Edit(game, context);
    Require(SettingsSnapshot.From(game.Settings) == original, "Draft changed live settings");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Back), "Cancel");
    Require(SettingsSnapshot.From(game.Settings) == original, "Cancel changed live settings");
    Open(game, context);
    Edit(game, context);
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.ApplySettings), "Apply");
    Require(SettingsSnapshot.From(game.Settings) == expected, "Applied values: " + SettingsSnapshot.From(game.Settings));
    var stored = saves.Read<GameSettings>("luo.settings.v1");
    Require(stored != null && SettingsSnapshot.From(stored) == expected, "Stored values");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Back), "Close after apply");
    Open(game, context);
    Tab(game, context, SettingsMenuTab.Graphics);
    Slider(game, context, SecondaryMenuAction.SettingsRenderScale, 1);
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Back), "Cancel after reopen");
    Require(SettingsSnapshot.From(game.Settings) == expected, "Reopened draft changed live settings");
    Console.WriteLine("PASS graphics and audio draft, cancel, apply, stored values and reopen");
});

WithGame((game, context) =>
{
    Require(SettingsSnapshot.From(game.Settings) == expected, "Restart values: " + SettingsSnapshot.From(game.Settings));
    Console.WriteLine("PASS settings restored by a new game instance");
});

readonly record struct SettingsSnapshot(int Scale, int Upscaling, int? Shadow, SceneAntialiasingMode? Aa,
    bool? Fxaa, float Master, float Music, float Ui, float Effects)
{
    public static SettingsSnapshot From(GameSettings s) => new(s.RenderScalePercent, s.UpscalingMode,
        s.ShadowQuality, s.AntialiasingMode, s.FastApproximateAntialiasing,
        s.MasterVolume, s.MusicVolume, s.UiVolume, s.EffectsVolume);
}

sealed class SilentAudio : IAudioSystem
{
    public uint Load(string asset) => 1;
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1) => 1;
    public void Unload(uint sound) { }
    public void Stop(uint voice) { }
    public void SetVoicePosition(uint voice, Vector3 position) { }
    public void SetVoiceVolume(uint voice, float volume) { }
    public void SetListener(Vector3 position, Vector3 right) { }
    public void SetBusVolume(AudioBus bus, float volume) { }
    public void Update() { }
    public void Dispose() { }
}
