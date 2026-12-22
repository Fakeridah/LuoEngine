using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Luo.AudioFailureHost <project> <new save directory>");
    return 2;
}

string savesRoot = Path.GetFullPath(args[1]);
if (Directory.Exists(savesRoot)) throw new InvalidOperationException("The save directory must be new.");
Directory.CreateDirectory(savesRoot);
var project = ProjectFile.Open(args[0]);
var level = project.ReadLevel(project.Data.EntryLevel);

foreach (bool failDuringLoad in new[] { true, false })
{
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
    var bodies = new Dictionary<uint, uint>();
    foreach (var obj in level.Objects)
        if (obj.Collider is { Kind: not ShapeKind.None } collider)
            bodies.Add(obj.Id, world.AddBody(collider, obj.Position, obj.Rotation, obj.Scale, obj.Id));

    var audio = new FailingAudio(failDuringLoad);
    var logs = new List<string>();
    var context = new GameContext
    {
        Physics = world, Audio = audio, Level = level, LayerTags = project.Data.LayerTags,
        AvailableLevelIds = project.Data.Levels.Keys.ToHashSet(StringComparer.Ordinal), Bodies = bodies,
        Saves = new SaveStore(project.Data.ProjectId, Path.Combine(savesRoot, failDuringLoad ? "load" : "play")),
        RequestLevel = _ => throw new InvalidOperationException("Unexpected level change."),
        RequestExit = () => throw new InvalidOperationException("Unexpected exit."), Log = logs.Add
    };
    var game = new LuoGameModule();
    game.Initialize(context);
    try
    {
        for (int i = 0; i < 2; i++)
        {
            if (!game.ActivateHomeMenu(context, 4) ||
                game.BuildSecondaryMenuView((text, size) => text.Length * size * .6f)?.Kind != SecondaryMenuKind.Settings)
                throw new InvalidOperationException("Could not open settings after an audio failure.");
            if (!game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.ApplySettings))
                throw new InvalidOperationException("Could not apply settings after an audio failure.");
            game.Update(context, 1f / 128f);
            if (!game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Back))
                throw new InvalidOperationException("Could not return to the main menu after an audio failure.");
        }
        if (audio.Loads != 1 || audio.Plays != (failDuringLoad ? 0 : 1) ||
            logs.Count(line => line.Contains("音频不可用", StringComparison.Ordinal)) != 1)
            throw new InvalidOperationException($"Unexpected audio attempts: loads={audio.Loads}, plays={audio.Plays}, logs={logs.Count}.");
        Console.WriteLine($"PASS audio {(failDuringLoad ? "load" : "play")} failure, menu recovery, attempts and logging");
    }
    finally { game.Shutdown(context); }
}
return 0;

sealed class FailingAudio(bool failDuringLoad) : IAudioSystem
{
    public int Loads { get; private set; }
    public int Plays { get; private set; }
    public uint Load(string asset)
    {
        Loads++;
        if (failDuringLoad) throw new InvalidOperationException("Simulated audio device initialization failure.");
        return 1;
    }
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1)
    {
        Plays++;
        throw new InvalidOperationException("Simulated audio playback failure.");
    }
    public void Unload(uint sound) { }
    public void Stop(uint voice) { }
    public void SetVoicePosition(uint voice, Vector3 position) { }
    public void SetVoiceVolume(uint voice, float volume) { }
    public void SetListener(Vector3 position, Vector3 right) { }
    public void SetBusVolume(AudioBus bus, float volume) { }
    public void Update() { }
    public void Dispose() { }
}
