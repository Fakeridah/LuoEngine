using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record UnityBindingPreview(Dictionary<string, string> Keys, string[] Changes,
    int Skipped, bool Conflict);

// Unity Input System SaveBindingOverridesAsJson, using the saved LUO action IDs.
// Only shortcuts that the current host can represent are adopted.
public static class UnityBindingOverrides
{
    public const int MaxBytes = 65536;
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "UnityBindings.json");

    private sealed record Definition(ShortcutAction Action, string Name, Guid Id);
    private static readonly Definition[] Definitions =
    [
        new(ShortcutAction.FreeView, "FirstRoom/NoClip", new("aa92388e-6676-45aa-81d7-0b671b5f1085")),
        new(ShortcutAction.Gravity, "FirstRoom/GravityShift", new("ecfbc81b-af2a-45cb-9fc9-901276fe020b")),
        new(ShortcutAction.Interact, "FirstRoom/Interact", new("fee586a0-eaa8-4548-91c1-b51f74a192ca")),
        new(ShortcutAction.Paint, "FirstRoom/PaintHold", new("c509bbf5-f835-47f0-9517-f4dc63850671"))
    ];

    public static UnityBindingPreview Read(string path, IReadOnlyDictionary<string, string>? current) =>
        Parse(UnityJsonFile.Read(path, MaxBytes), current);

    public static UnityBindingPreview Parse(string json, IReadOnlyDictionary<string, string>? current)
    {
        if (json.Length > MaxBytes) throw new InvalidDataException("按键文件超过大小限制。");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        static Dictionary<string, JsonElement> Fields(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("按键记录必须是对象。");
            var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var p in value.EnumerateObject())
                if (!result.TryAdd(p.Name, p.Value)) throw new InvalidDataException("按键记录包含重复字段。");
            return result;
        }
        static string? StringField(Dictionary<string, JsonElement> fields, string name, bool required = false)
        {
            if (!fields.TryGetValue(name, out var value))
            {
                if (required) throw new InvalidDataException("按键记录缺少字段：" + name);
                return null;
            }
            if (value.ValueKind == JsonValueKind.Null) return null;
            if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException("按键字段格式无效：" + name);
            return value.GetString();
        }
        static bool HasOverride(string? value) => !string.IsNullOrEmpty(value) && value != "null";
        static string? Key(string? path)
        {
            const string prefix = "<Keyboard>/";
            if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string key = path[prefix.Length..].ToUpperInvariant();
            if (key.Length == 1 && key[0] is >= '0' and <= '9') key = "D" + key;
            else if (key.Length == 2 && key[0] == 'D' && key[1] is >= '0' and <= '9') return null;
            return ShortcutBindings.AvailableKeys.Contains(key, StringComparer.Ordinal) ? key : null;
        }

        var root = Fields(doc.RootElement);
        if (!root.TryGetValue("bindings", out var bindings) || bindings.ValueKind != JsonValueKind.Array ||
            bindings.GetArrayLength() > 256)
            throw new InvalidDataException("按键文件缺少有效的 bindings 数组。");
        var keys = ShortcutBindings.Normalize(current);
        var proposed = new Dictionary<string, string>(keys, StringComparer.Ordinal);
        var seen = new HashSet<Guid>();
        var changes = new List<string>();
        int skipped = 0;
        foreach (var entry in bindings.EnumerateArray())
        {
            var fields = Fields(entry);
            string? id = StringField(fields, "id", true);
            string? action = StringField(fields, "action", true);
            if (!Guid.TryParse(id, out var guid) || !seen.Add(guid))
                throw new InvalidDataException("按键标识无效或重复。");
            var definition = Definitions.FirstOrDefault(d => d.Id == guid && d.Name == action);
            string? key = Key(StringField(fields, "path", true));
            bool complex = HasOverride(StringField(fields, "interactions")) || HasOverride(StringField(fields, "processors"));
            if (definition == null || key == null || complex) { skipped++; continue; }
            proposed[definition.Action.ToString()] = key;
            changes.Add(ShortcutBindings.Label(definition.Action) + " = " + key);
        }
        if (Enum.GetValues<ShortcutAction>().Select(a => ShortcutBindings.KeyFor(proposed, a))
            .Distinct(StringComparer.Ordinal).Count() != Enum.GetValues<ShortcutAction>().Length)
            return new(keys, [], skipped + changes.Count, true);
        return new(ShortcutBindings.Normalize(proposed), changes.ToArray(), skipped, false);
    }
}
