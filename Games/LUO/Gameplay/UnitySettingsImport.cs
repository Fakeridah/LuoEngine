using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record UnitySettingsPreview(GameSettings Draft, int SchemaVersion, string[] Imported, string[] Skipped)
{
    public UnityBindingPreview? Bindings { get; init; }
}

// Reads an explicitly supplied copy of the Unity PlayerPrefs JSON value.
// The caller decides when to apply and save the resulting draft.
public static class UnitySettingsImport
{
    public const int MaxBytes = 65536;
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "UnitySettings.json");

    public static UnitySettingsPreview Read(string path, GameSettings current)
    {
        return Parse(UnityJsonFile.Read(path, MaxBytes), current);
    }

    public static UnitySettingsPreview Parse(string json, GameSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (json.Length > MaxBytes) throw new InvalidDataException("设置内容超过大小限制。");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("设置必须是 JSON 对象。");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
            if (!fields.TryAdd(property.Name, property.Value))
                throw new InvalidDataException("设置包含重复字段：" + property.Name);
        if (!fields.TryGetValue("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out int schema) || schema < 1 || schema > 3)
            throw new InvalidDataException("仅支持 Unity 设置版本 1 至 3。");

        static bool Bool(string name, JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("布尔字段格式无效：" + name)
        };
        static float Number(string name, JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out float number) || !float.IsFinite(number))
                throw new InvalidDataException("数值字段格式无效：" + name);
            return number;
        }

        var draft = current.Copy();
        var imported = new List<string>();
        var skipped = new List<string>();
        UnityBindingPreview? bindings = null;
        foreach (var (name, value) in fields)
        {
            switch (name)
            {
                case "schemaVersion": continue;
                case "showSpeed": draft.ShowSpeed = Bool(name, value); break;
                case "showTimer": draft.ShowTimer = Bool(name, value); break;
                case "showMovementData":
                    draft.ShowJumpStats = draft.ShowStrafeStats = Bool(name, value); break;
                case "showTips": draft.ShowTips = Bool(name, value); break;
                case "showSubtitles":
                    bool subtitles = Bool(name, value);
                    draft.ShowSubtitles = schema <= 1 || subtitles; break;
                case "autoSave": draft.AutoSave = Bool(name, value); break;
                case "english": draft.AtlasEnglish = Bool(name, value); break;
                case "reduceMotion": draft.ReduceMotion = Bool(name, value); break;
                case "highContrast": draft.HighContrast = Bool(name, value); break;
                case "sensitivity": draft.Sensitivity = LookSensitivity.Normalize(Number(name, value)); break;
                case "speedFontSize": draft.SpeedFontSize = SpeedFontPolicy.Normalize(Number(name, value)); break;
                case "masterVolume": draft.MasterVolume = AudioLevels.Normalize(Number(name, value)); break;
                case "musicVolume": draft.MusicVolume = AudioLevels.Normalize(Number(name, value)); break;
                case "effectsVolume": draft.EffectsVolume = AudioLevels.Normalize(Number(name, value)); break;
                case "bindingOverridesJson":
                    if (value.ValueKind == JsonValueKind.Null) continue;
                    if (value.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException("按键覆盖格式无效。");
                    if (string.IsNullOrWhiteSpace(value.GetString())) continue;
                    var inputBindings = UnityInputBindingsImport.Parse(value.GetString()!, draft);
                    bindings = new(inputBindings.ShortcutKeys, inputBindings.Changes, inputBindings.Skipped, inputBindings.Conflict);
                    if (bindings.Changes.Length > 0)
                    {
                        draft.ShortcutKeys = inputBindings.ShortcutKeys;
                        draft.ControlKeys = inputBindings.ControlKeys;
                    }
                    else { skipped.Add(name); continue; }
                    if (bindings.Skipped > 0) skipped.Add(name);
                    break;
                case "antiAliasing":
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int samples))
                        throw new InvalidDataException("整数字段格式无效：" + name);
                    int normalized = MsaaPolicy.Normalize(samples);
                    // The host has not exposed device capabilities to the game yet.
                    if (normalized is not (0 or 2)) { skipped.Add(name); continue; }
                    draft.MsaaSamples = normalized; break;
                default: skipped.Add(name); continue;
            }
            imported.Add(name);
        }
        if (schema <= 1 && !fields.ContainsKey("showSubtitles"))
        {
            draft.ShowSubtitles = true;
            imported.Add("showSubtitles");
        }
        if (imported.Count == 0) throw new InvalidDataException("没有可导入的设置字段。");
        return new(draft, schema, imported.ToArray(), skipped.ToArray()) { Bindings = bindings };
    }
}
