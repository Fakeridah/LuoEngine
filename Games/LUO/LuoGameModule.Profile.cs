using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private GameSettings globalSettings = new();
    private ScenePlayerProfile sceneProfileSnapshot = new();
    private MovementMode firstSceneModeSnapshot;
    private HudKeys hudKeys;
    public TipScheduler Tips { get; } = new();

    private static string ProfileKey(string id) => "luo.playerprofile.v1." + id;

    private void LoadSceneProfile(GameContext context, string id)
    {
        var fallback = id == FirstLevel ? ScenePlayerProfile.FirstLevelDefaults() : ScenePlayerProfile.From(settings);
        var profile = Read(context, ProfileKey(id), fallback);
        profile.Apply(settings);
        if (id == FirstLevel)
        {
            var preference = Read(context, "luo.playermode.v1." + id, new SceneMovementPreference());
            settings.Mode = Enum.IsDefined(preference.Mode) ? preference.Mode : MovementMode.KzTimer;
            firstSceneModeSnapshot = settings.Mode;
        }
        sceneProfileSnapshot = ScenePlayerProfile.From(settings);
    }

    private bool SaveSettings(GameContext context)
    {
        if (current == null)
        {
            var defaults = settings.Copy();
            if (!Save(context, SettingsKey, defaults)) return false;
            globalSettings = defaults;
            return true;
        }
        var profile = ScenePlayerProfile.From(settings);
        var global = settings.Copy();
        ScenePlayerProfile.From(globalSettings).Apply(global);
        if (current.Id == FirstLevel) global.Mode = globalSettings.Mode;
        bool globalSaved = Save(context, SettingsKey, global);
        if (globalSaved) globalSettings = global;
        bool profileSaved = true;
        if (profile != sceneProfileSnapshot)
        {
            profileSaved = Save(context, ProfileKey(current.Id), profile);
            if (profileSaved) sceneProfileSnapshot = profile;
        }
        if (current.Id == FirstLevel && settings.Mode != firstSceneModeSnapshot)
        {
            bool saved = Save(context, "luo.playermode.v1." + current.Id, new SceneMovementPreference { Mode = settings.Mode });
            profileSaved &= saved;
            if (saved) firstSceneModeSnapshot = settings.Mode;
        }
        return globalSaved && profileSaved;
    }

    private void StartRun(GameContext context, int course)
    {
        Run.Start(course); checkpointMenuPaused = false;
        manualCheckpoints.Clear(); manualIndex = -1;
        if (settings.ShowCheckpointMessages) Publish(context, "计时开始");
    }

    private void ResetRun()
    {
        savedLocation = null;
        Run.Reset(); checkpointMenuPaused = false;
        manualCheckpoints.Clear(); manualIndex = -1;
    }

    private void ReachRunCheckpoint(GameContext context, int checkpoint)
    {
        Run.CheckpointReached(checkpoint); SyncCheckpointIndex();
        if (settings.ShowCheckpointMessages) Publish(context, "检查点 " + Run.Checkpoint);
    }

    public void Publish(GameContext context, string text) => Notify(context, Tips.ChatPrefix + (text ?? ""));
}
