namespace LUO.Game.Gameplay;

// These actions are delivered as key-down edges by the current host.
public enum ShortcutAction
{
    FreeView, Gravity, CreateCheckpoint, LoadCheckpoint, SaveLocation, LoadLocation, Interact, Paint, Screenshot
}

public static class ShortcutBindings
{
    // Unity LuoPlayerActions: <Keyboard>/c -> FirstRoom/NoClip
    private static readonly string[] Defaults = ["C", "Q", "K", "L", "F5", "F9", "F", "P", "F1"];
    private static readonly string[] Keys = Enumerable.Range('A', 26).Select(n => ((char)n).ToString())
        .Where(k => !new[] { "W", "A", "S", "D" }.Contains(k, StringComparer.Ordinal))
        .Concat(["F1", "F2", "F3", "F5", "F6", "F7", "F8", "F9", "F11", "F12"])
        .Concat(Enumerable.Range(0, 10).Select(n => "D" + n)).ToArray();
    public static IReadOnlyList<string> AvailableKeys { get; } = Array.AsReadOnly(Keys);

    public static string Label(ShortcutAction action) => action switch
    {
        ShortcutAction.FreeView => "切换自由视角",
        ShortcutAction.Gravity => "切换重力",
        ShortcutAction.CreateCheckpoint => "建立检查点",
        ShortcutAction.LoadCheckpoint => "读取检查点",
        ShortcutAction.SaveLocation => "保存位置",
        ShortcutAction.LoadLocation => "读取位置",
        ShortcutAction.Interact => "交互",
        ShortcutAction.Paint => "放置涂鸦",
        ShortcutAction.Screenshot => "截图",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    public static string KeyFor(IReadOnlyDictionary<string, string>? overrides, ShortcutAction action) =>
        overrides != null && overrides.TryGetValue(action.ToString(), out var key) && Keys.Contains(key, StringComparer.Ordinal)
            ? key : Defaults[(int)action];

    public static Dictionary<string, string> Normalize(IReadOnlyDictionary<string, string>? source)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (source == null) return result;
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            if (!source.TryGetValue(action.ToString(), out var key) || !Keys.Contains(key, StringComparer.Ordinal)) continue;
            if (key != Defaults[(int)action]) result[action.ToString()] = key;
        }
        var effective = Enum.GetValues<ShortcutAction>().Select(a => KeyFor(result, a));
        return effective.Distinct(StringComparer.Ordinal).Count() == Defaults.Length ? result : new(StringComparer.Ordinal);
    }

    public static bool TrySet(Dictionary<string, string> overrides, ShortcutAction action, string key)
    {
        if (!Enum.IsDefined(action) || !Keys.Contains(key, StringComparer.Ordinal)) return false;
        if (Enum.GetValues<ShortcutAction>().Any(a => a != action && KeyFor(overrides, a) == key)) return false;
        if (key == Defaults[(int)action]) overrides.Remove(action.ToString());
        else overrides[action.ToString()] = key;
        return true;
    }

    public static bool Pressed(IReadOnlySet<string> pressed, IReadOnlyDictionary<string, string>? overrides,
        ShortcutAction action) => pressed.Contains(KeyFor(overrides, action));
}
