using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record UnityProgressPreview(GameProgress Merged, int Matched, int Unknown, int NewlyCompleted,
    bool ResumeAdopted, bool CheckpointAdopted);

// Merge a copy of the Unity progress document. Existing local progress is never
// downgraded, and an existing local resume target takes precedence.
public static class UnityProgressImport
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "UnityProgress.json");

    public static UnityProgressPreview Read(string path, GameProgress current) =>
        Merge(UnityJsonFile.Read(path, MaxBytes), current);

    private static Dictionary<string, JsonElement> Fields(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("进度条目必须是 JSON 对象。");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
            if (!fields.TryAdd(field.Name, field.Value)) throw new InvalidDataException("进度包含重复字段。");
        return fields;
    }

    private static string StringField(Dictionary<string, JsonElement> fields, string name, bool required = false)
    {
        if (!fields.TryGetValue(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new InvalidDataException("缺少进度标识。");
            return "";
        }
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException("进度标识格式无效。");
        string result = value.GetString() ?? "";
        if (required && string.IsNullOrWhiteSpace(result)) throw new InvalidDataException("进度标识为空。");
        return result;
    }

    private static long Integer(Dictionary<string, JsonElement> fields, string name, long fallback = 0)
    {
        if (!fields.TryGetValue(name, out var value)) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number) || number < 0)
            throw new InvalidDataException("进度整数字段无效：" + name);
        return number;
    }

    private static double? Time(Dictionary<string, JsonElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out var value)) return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double seconds) ||
            !double.IsFinite(seconds) || (seconds < 0 && seconds != -1))
            throw new InvalidDataException("进度时间字段无效：" + name);
        return seconds < 0 ? null : seconds;
    }

    private static PlayerLocation? CopyLocation(PlayerLocation? p) => p == null ? null : new()
    {
        Feet = p.Feet, Rotation = p.Rotation, Velocity = p.Velocity, GravitySign = p.GravitySign,
        Crouched = p.Crouched, DuckAmount = p.DuckAmount, OnLadder = p.OnLadder,
        LadderNormal = p.LadderNormal, RunCourse = p.RunCourse, RunCheckpoint = p.RunCheckpoint
    };

    private static GameProgress Copy(GameProgress source) => new()
    {
        Version = source.Version, LastLevelId = source.LastLevelId, ResumeEligible = source.ResumeEligible,
        CompletedIds = new(source.CompletedIds, StringComparer.Ordinal),
        Levels = source.Levels.ToDictionary(pair => pair.Key, pair => new LevelProgress
        {
            Completed = pair.Value.Completed, Attempts = pair.Value.Attempts, CheckpointUses = pair.Value.CheckpointUses,
            BestSeconds = pair.Value.BestSeconds, LastSeconds = pair.Value.LastSeconds,
            LastPlayedUtcTicks = pair.Value.LastPlayedUtcTicks, CheckpointId = pair.Value.CheckpointId,
            CheckpointSeconds = pair.Value.CheckpointSeconds, CheckpointJumps = pair.Value.CheckpointJumps,
            Checkpoint = CopyLocation(pair.Value.Checkpoint)
        }, StringComparer.Ordinal)
    };

    public static UnityProgressPreview Merge(string json, GameProgress current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.Version != 1 || json.Length > MaxBytes) throw new InvalidDataException("进度版本或大小无效。");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        var root = Fields(document.RootElement);
        if (Integer(root, "schemaVersion") != 1 || !root.TryGetValue("levels", out var levels) ||
            levels.ValueKind != JsonValueKind.Array || levels.GetArrayLength() > 10000)
            throw new InvalidDataException("仅支持包含关卡列表的 Unity 进度版本 1。");

        var catalog = GameCatalog.Entries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var draft = Copy(current);
        int matched = 0, unknown = 0, completed = 0;
        foreach (var item in levels.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Null) { unknown++; continue; }
            var fields = Fields(item);
            string id = StringField(fields, "levelId", true);
            if (!seen.Add(id)) throw new InvalidDataException("进度包含重复关卡标识。");
            bool legacy = false;
            if (!catalog.TryGetValue(id, out var entry))
            {
                if (!id.StartsWith("legacy:", StringComparison.OrdinalIgnoreCase) ||
                    !catalog.TryGetValue(id[7..], out entry)) { unknown++; continue; }
                legacy = true;
            }

            long status = Integer(fields, "status");
            long attempts = Integer(fields, "attempts"), uses = Integer(fields, "checkpointUses");
            long ticks = Integer(fields, "lastPlayedUtcTicks");
            if (status > 1 || attempts > int.MaxValue || uses > int.MaxValue || ticks > DateTime.MaxValue.Ticks)
                throw new InvalidDataException("进度字段超出范围。");
            double? best = Time(fields, "bestTimeSeconds"), last = Time(fields, "lastTimeSeconds");
            string recordId = legacy ? "legacy:" + entry.Id : entry.Id;
            var record = draft.Level(recordId);
            matched++;
            if (status == 1)
            {
                if (!draft.IsContentComplete(entry.Id)) completed++;
                draft.CompletedIds.Add(recordId);
                record.Completed = true;
            }
            record.Attempts = Math.Max(record.Attempts, (int)attempts);
            record.CheckpointUses = Math.Max(record.CheckpointUses, (int)uses);
            if (best.HasValue && (!record.BestSeconds.HasValue || best.Value < record.BestSeconds.Value))
                record.BestSeconds = best;
            if (last.HasValue && (ticks >= record.LastPlayedUtcTicks || !record.LastSeconds.HasValue))
                record.LastSeconds = last;
            record.LastPlayedUtcTicks = Math.Max(record.LastPlayedUtcTicks, ticks);
        }

        bool resume = false, checkpoint = false;
        string lastId = StringField(root, "lastLevelId"), anchor = StringField(root, "currentCheckpointId");
        if (string.IsNullOrWhiteSpace(draft.LastLevelId) && !draft.ResumeEligible &&
            catalog.TryGetValue(lastId, out var lastLevel) && GameCatalog.CanEnter(lastLevel, draft))
        {
            draft.LastLevelId = lastLevel.Id;
            draft.ResumeEligible = true;
            resume = true;
            var record = draft.Level(lastLevel.Id);
            string? validAnchor = (lastLevel.CheckpointIds ?? []).FirstOrDefault(id =>
                string.Equals(id, anchor, StringComparison.OrdinalIgnoreCase));
            if (lastLevel.SaveCheckpoints && !string.IsNullOrWhiteSpace(validAnchor) &&
                string.IsNullOrWhiteSpace(record.CheckpointId))
            {
                record.CheckpointId = validAnchor;
                record.Checkpoint = null;
                // Unity stores the anchor ID here, without elapsed time or jump count.
                record.CheckpointSeconds = 0;
                record.CheckpointJumps = 0;
                checkpoint = true;
            }
        }
        if (matched == 0 && !resume) throw new InvalidDataException("没有可合并的关卡进度。");
        return new(draft, matched, unknown, completed, resume, checkpoint);
    }
}
