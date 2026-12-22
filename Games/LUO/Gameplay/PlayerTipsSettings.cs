using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public sealed record PlayerTipsSettings
{
    public int Version { get; init; } = 1;
    public string ChatPrefix { get; init; } = "[GOKZ] ";
    public float IntervalSeconds { get; init; } = 45;
    public string[] Tips { get; init; } = [];

    public static PlayerTipsSettings FirstLevel { get; } = LoadFirstLevel();

    public PlayerTipsSettings Validate()
    {
        if (Version != 1 || ChatPrefix == null || Tips == null || Tips.Any(t => t == null) ||
            !float.IsFinite(IntervalSeconds))
            throw new InvalidDataException("Invalid player tips settings.");
        return this with { IntervalSeconds = MathF.Max(1, IntervalSeconds), Tips = (string[])Tips.Clone() };
    }

    private static PlayerTipsSettings LoadFirstLevel()
    {
        using var stream = typeof(PlayerTipsSettings).Assembly.GetManifestResourceStream("LUO.Game.first-level-player-tips.json")
            ?? throw new InvalidDataException("Missing first-level player tips.");
        return (JsonSerializer.Deserialize<PlayerTipsSettings>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty first-level player tips.")).Validate();
    }
}
