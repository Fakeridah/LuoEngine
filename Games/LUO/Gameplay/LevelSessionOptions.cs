namespace LUO.Game.Gameplay;

// Entry settings affect one visit and survive a restart of that visit.
// Null values inherit the current player settings.
public sealed record LevelSessionOptions(
    string StartPointId,
    bool? Timer = null,
    bool? Speed = null,
    bool? Movement = null,
    bool? Tips = null,
    bool? AutoSave = null);

public static class LevelSessionPolicy
{
    public static string[] StartPoints(CatalogEntry level) =>
        new[] { string.IsNullOrWhiteSpace(level.StartPointId) ? "start" : level.StartPointId }
            .Concat(level.CheckpointIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static LevelSessionOptions Normalize(CatalogEntry level, LevelSessionOptions? options)
    {
        string[] points = StartPoints(level);
        string start = points.FirstOrDefault(id =>
            string.Equals(id, options?.StartPointId, StringComparison.OrdinalIgnoreCase)) ?? points[0];
        return new(start,
            level.AllowTimerSetting && level.ForcedTimer == null ? options?.Timer : null,
            level.AllowSpeedSetting && level.ForcedSpeed == null ? options?.Speed : null,
            level.AllowMovementSetting && level.ForcedMovement == null ? options?.Movement : null,
            level.AllowTipsSetting && level.ForcedTips == null ? options?.Tips : null,
            level.AllowAutoSaveSetting ? options?.AutoSave : null);
    }

    public static bool Timer(CatalogEntry level, LevelSessionOptions options, GameSettings settings) =>
        level.ForcedTimer ?? options.Timer ?? settings.ShowTimer;
    public static bool Speed(CatalogEntry level, LevelSessionOptions options, GameSettings settings) =>
        level.ForcedSpeed ?? options.Speed ?? settings.ShowSpeed;
    public static bool Movement(CatalogEntry level, LevelSessionOptions options, bool fallback) =>
        level.ForcedMovement ?? options.Movement ?? fallback;
    public static bool Tips(CatalogEntry level, LevelSessionOptions options, GameSettings settings) =>
        level.ForcedTips ?? options.Tips ?? settings.ShowTips;
    public static bool AutoSave(LevelSessionOptions options, GameSettings settings) =>
        options.AutoSave ?? settings.AutoSave;
}
