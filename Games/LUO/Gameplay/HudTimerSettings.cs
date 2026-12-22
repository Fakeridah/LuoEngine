using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// GokzHud fields serialized on the first-level player prefab.
public sealed record HudTimerSettings
{
    public int Version { get; init; } = 1;
    public bool PreciseTimer { get; init; }
    public bool ShowStoppedTimer { get; init; } = true;

    public static HudTimerSettings FirstLevel { get; } = LoadFirstLevel();

    private static HudTimerSettings LoadFirstLevel()
    {
        using var stream = typeof(HudTimerSettings).Assembly.GetManifestResourceStream("LUO.Game.first-level-hud-timer.json")
            ?? throw new InvalidDataException("Missing first-level HUD timer settings.");
        var settings = JsonSerializer.Deserialize<HudTimerSettings>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty first-level HUD timer settings.");
        return settings.Version == 1 ? settings : throw new InvalidDataException("Invalid HUD timer settings.");
    }
}
