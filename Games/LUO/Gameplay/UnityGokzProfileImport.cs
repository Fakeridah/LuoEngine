using System.Numerics;
using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record GokzProfilePreview(GameSettings Draft, string[] Imported, string[] Skipped);

// GokzProfile saves its scene path in the PlayerPrefs key, outside the JSON value.
public static class UnityGokzProfileImport
{
    public const int MaxBytes = 65536;
    public static bool IsPreservedOnly(string field) =>
        field is "virtualButtonIndicators" or "buttonThroughPlayers" or "safeguard" or "tpAngleFix";
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "GokzProfile.json");

    public static GokzProfilePreview Read(string path, GameSettings current) =>
        Parse(UnityJsonFile.Read(path, MaxBytes), current);

    public static GokzProfilePreview Parse(string json, GameSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (json.Length > MaxBytes) throw new InvalidDataException("配置超过大小限制。");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });

        static Dictionary<string, JsonElement> Fields(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("配置必须是 JSON 对象。");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in element.EnumerateObject())
                if (!fields.TryAdd(field.Name, field.Value)) throw new InvalidDataException("重复字段：" + field.Name);
            return fields;
        }
        static bool Bool(string name, JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("布尔字段无效：" + name)
        };
        static float Number(string name, JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out float number) || !float.IsFinite(number))
                throw new InvalidDataException("数值字段无效：" + name);
            return number;
        }

        var fields = Fields(doc.RootElement);
        var draft = current.Copy();
        List<string> imported = [], skipped = [];
        foreach (var (name, value) in fields)
        {
            switch (name)
            {
                case "virtualButtonIndicators": draft.VirtualButtonIndicators = Bool(name, value); break;
                case "buttonThroughPlayers": draft.ButtonThroughPlayers = Bool(name, value); break;
                case "tpAngleFix": draft.TpAngleFix = Bool(name, value); break;
                case "safeguard":
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int legacyValue))
                        throw new InvalidDataException("整数无效：" + name);
                    draft.Safeguard = legacyValue; break;
                case "showPlayers": draft.ShowPlayers = Bool(name, value); break;
                case "centerPanel": draft.ShowCenterPanel = Bool(name, value); break;
                case "showTimeType": draft.ShowTimeType = Bool(name, value); break;
                case "timerText": draft.ShowTimer = Bool(name, value); break;
                case "speedText": draft.ShowSpeed = Bool(name, value); break;
                case "deadStrafe": draft.ShowDeadStrafe = Bool(name, value); break;
                case "showKeys": draft.ShowKeys = Bool(name, value); break;
                case "showStrafeStats": draft.ShowStrafeStats = Bool(name, value); break;
                case "showControls": draft.ShowControls = Bool(name, value); break;
                case "jumpstatsEnabled": draft.ShowJumpStats = Bool(name, value); break;
                case "checkpointMessages": draft.ShowCheckpointMessages = Bool(name, value); break;
                case "slayOnEnd": draft.SlayOnEnd = Bool(name, value); break;
                case "checkpointSounds": draft.CheckpointSounds = Bool(name, value); break;
                case "teleportSounds": draft.TeleportSounds = Bool(name, value); break;
                case "errorSounds": draft.ErrorSounds = Bool(name, value); break;
                case "jumpstatsChatReport": draft.JumpStatsChatReport = Bool(name, value); break;
                case "jumpstatsConsoleReport": draft.JumpStatsConsoleReport = Bool(name, value); break;
                case "jumpstatsSounds": draft.JumpStatsSounds = Bool(name, value); break;
                case "jumpstatsFailstatsChat": draft.JumpStatsFailstatsChat = Bool(name, value); break;
                case "jumpstatsFailstatsConsole": draft.JumpStatsFailstatsConsole = Bool(name, value); break;
                case "quietSoundscapes": draft.QuietSoundscapes = Bool(name, value); break;
                case "quietFallDamageSound": draft.QuietFallDamageSound = Bool(name, value); break;
                case "quietAmbientSounds": draft.QuietAmbientSounds = Bool(name, value); break;
                case "checkpointVolume": draft.CheckpointVolume = Number(name, value); break;
                case "teleportVolume": draft.TeleportVolume = Number(name, value); break;
                case "timerVolume": draft.TimerVolume = Number(name, value); break;
                case "errorVolume": draft.ErrorVolume = Number(name, value); break;
                case "jumpstatsVolume": draft.JumpStatsVolume = Number(name, value); break;
                case "jumpstatsMinimumBroadcastTier": if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int tier)) throw new InvalidDataException("整数无效：" + name); draft.JumpStatsMinimumBroadcastTier = tier; break;
                case "tips": draft.ShowTips = Bool(name, value); break;
                case "paintColor":
                    var color = Fields(value);
                    float Component(string channel) => color.TryGetValue(channel, out var component)
                        ? Number(channel, component) : throw new InvalidDataException("颜色缺少字段：" + channel);
                    var rgba = new Vector4(Component("r"), Component("g"), Component("b"), Component("a"));
                    draft.PaintColor = PaintTool.ClosestPaletteColor(rgba); break;
                case "paintSize":
                    float size = Math.Clamp(Number(name, value), 1, 32);
                    draft.PaintSize = PaintTool.ClosestSize(size);
                    draft.PaintDiameterHu = size == PaintTool.DiameterHu(draft.PaintSize) ? null : size;
                    break;
                default: skipped.Add(name); continue;
            }
            imported.Add(name);
        }
        if (imported.Count == 0) throw new InvalidDataException("没有可导入的 GOKZ 配置字段。");
        return new(draft, imported.ToArray(), skipped.ToArray());
    }
}
