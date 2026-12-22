namespace LUO.Game.Gameplay;

public sealed record UnityInputBindingPreview(Dictionary<string, string> ShortcutKeys,
    Dictionary<string, string> ControlKeys, string[] Changes, int Skipped, bool Conflict);

// Both binding groups are accepted together, after checking their effective keys.
public static class UnityInputBindingsImport
{
    public static UnityInputBindingPreview Read(string path, GameSettings current) =>
        Parse(UnityJsonFile.Read(path, UnityBindingOverrides.MaxBytes), current);

    public static UnityInputBindingPreview Parse(string json, GameSettings current)
    {
        var shortcuts = UnityBindingOverrides.Parse(json, current.ShortcutKeys);
        var controls = UnityPlayerControlOverrides.Parse(json, current.ControlKeys, shortcuts.Keys, current.ShortcutKeys);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        int total = doc.RootElement.GetProperty("bindings").GetArrayLength();
        if (shortcuts.Conflict || controls.Conflict || !PlayerControlBindings.Valid(controls.Keys, shortcuts.Keys))
            return new(new(current.ShortcutKeys, StringComparer.Ordinal), new(current.ControlKeys, StringComparer.Ordinal), [], total, true);
        var changes = shortcuts.Changes.Concat(controls.Changes).ToArray();
        return new(shortcuts.Keys, controls.Keys, changes, Math.Max(0, total - changes.Length), false);
    }
}
