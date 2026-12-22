using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Settings from GokzPlayerFeatures on the pinned player prefab.
public sealed record PlayerFeatureSettings
{
    public int Version { get; init; } = 1;
    public bool JumpStatsEnabled { get; init; } = true;
    public bool PaintEnabled { get; init; } = true;
    public float PaintInterval { get; init; } = .1f;
    public int MaximumPaintMarks { get; init; } = 512;
    public int MaximumRecords { get; init; } = 100;
    public bool RecordOnStart { get; init; }
    public bool TeleportAngleFixEnabled { get; init; } = true;
    public bool AutoFinishLocalRuntime { get; init; } = true;
    public bool SlayOnEnd { get; init; }

    public static PlayerFeatureSettings FirstLevel { get; } = LoadFirstLevel();

    public PlayerFeatureSettings Validate()
    {
        if (Version != 1 || !float.IsFinite(PaintInterval))
            throw new InvalidDataException("Invalid player feature settings.");
        return this with
        {
            PaintInterval = MathF.Max(.02f, PaintInterval),
            MaximumPaintMarks = Math.Max(1, MaximumPaintMarks),
            MaximumRecords = Math.Max(1, MaximumRecords)
        };
    }

    private static PlayerFeatureSettings LoadFirstLevel()
    {
        using var stream = typeof(PlayerFeatureSettings).Assembly.GetManifestResourceStream("LUO.Game.first-level-player-features.json")
            ?? throw new InvalidDataException("Missing first-level player feature settings.");
        return (JsonSerializer.Deserialize<PlayerFeatureSettings>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty first-level player feature settings.")).Validate();
    }
}
