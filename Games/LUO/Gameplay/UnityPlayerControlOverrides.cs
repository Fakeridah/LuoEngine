using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record UnityPlayerControlPreview(Dictionary<string, string> Keys, string[] Changes, int Skipped, bool Conflict);

// Maps only the simple keyboard bindings from the saved FirstRoom action map.
public static class UnityPlayerControlOverrides
{
    private sealed record Definition(PlayerControlAction Action, string Name, Guid BindingId);
    private static readonly Definition[] Definitions =
    [
        new(PlayerControlAction.Forward, "FirstRoom/Forward", new("9c705af6-aa08-45fd-aefc-80adadb12e34")),
        new(PlayerControlAction.Back, "FirstRoom/Back", new("a11b3bfd-1a73-4906-ba79-ad29f89b7902")),
        new(PlayerControlAction.Left, "FirstRoom/Left", new("52095a3a-9248-4ea5-92d4-febb6c02ae6c")),
        new(PlayerControlAction.Right, "FirstRoom/Right", new("d05c2d49-517d-4573-9a2c-2ffa5041c3ec")),
        new(PlayerControlAction.Jump, "FirstRoom/Jump", new("aa5453b5-fc5f-4dd2-b2db-e23efa0ba2ec")),
        new(PlayerControlAction.Crouch, "FirstRoom/Crouch", new("c8f47645-8401-48fa-8908-94e129dee754")),
        new(PlayerControlAction.Pause, "FirstRoom/Pause", new("54b630f2-61e5-4c66-85b0-c81db164b595")),
        new(PlayerControlAction.Choose, "FirstRoom/Chose", new("bb2bbe39-3daa-4237-a92d-2e8452a31986"))
    ];

    private static string? KeyboardKey(string? path)
    {
        const string prefix = "<Keyboard>/";
        if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string name = path[prefix.Length..].ToLowerInvariant();
        string? key = name switch
        {
            "tab" => "Tab", "space" => "Space", "leftctrl" => "ControlKey", "leftshift" => "ShiftKey", "escape" => "Escape",
            "uparrow" => "Up", "downarrow" => "Down", "leftarrow" => "Left", "rightarrow" => "Right",
            _ when name.Length == 1 && name[0] is >= 'a' and <= 'z' => name.ToUpperInvariant(),
            _ when name.Length == 1 && name[0] is >= '0' and <= '9' => "D" + name,
            _ when name.StartsWith('f') => name.ToUpperInvariant(),
            _ => null
        };
        return key != null && PlayerControlBindings.AvailableKeys.Contains(key, StringComparer.Ordinal) ? key : null;
    }

    public static UnityPlayerControlPreview Parse(string json, IReadOnlyDictionary<string, string>? current,
        IReadOnlyDictionary<string, string>? shortcuts = null, IReadOnlyDictionary<string, string>? currentShortcuts = null)
    {
        if (json.Length > UnityBindingOverrides.MaxBytes) throw new InvalidDataException("按键文件超过大小限制。");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        static Dictionary<string, JsonElement> Fields(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("按键记录必须是对象。");
            var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
                if (!result.TryAdd(property.Name, property.Value)) throw new InvalidDataException("按键记录包含重复字段。");
            return result;
        }
        static string? Field(Dictionary<string, JsonElement> fields, string name, bool required = false)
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
        var root = Fields(doc.RootElement);
        if (!root.TryGetValue("bindings", out var bindings) || bindings.ValueKind != JsonValueKind.Array ||
            bindings.GetArrayLength() > 256) throw new InvalidDataException("按键文件缺少有效的 bindings 数组。");
        var previous = PlayerControlBindings.Normalize(current, currentShortcuts ?? shortcuts);
        var proposed = new Dictionary<string, string>(previous, StringComparer.Ordinal);
        var seen = new HashSet<Guid>();
        List<string> changes = [];
        int skipped = 0;
        foreach (var entry in bindings.EnumerateArray())
        {
            var fields = Fields(entry);
            if (!Guid.TryParse(Field(fields, "id", true), out var id) || !seen.Add(id))
                throw new InvalidDataException("按键标识无效或重复。");
            string? name = Field(fields, "action", true);
            var definition = Definitions.FirstOrDefault(d => d.BindingId == id && d.Name == name);
            string? key = KeyboardKey(Field(fields, "path", true));
            static bool HasOverride(string? value) => !string.IsNullOrEmpty(value) && value != "null";
            bool complex = HasOverride(Field(fields, "interactions")) || HasOverride(Field(fields, "processors"));
            if (definition == null || key == null || complex) { skipped++; continue; }
            proposed[definition.Action.ToString()] = key;
            changes.Add(definition.Action + " = " + key);
        }
        if (!PlayerControlBindings.Valid(proposed, shortcuts)) return new(previous, [], skipped + changes.Count, true);
        return new(PlayerControlBindings.Normalize(proposed, shortcuts), changes.ToArray(), skipped, false);
    }
}
