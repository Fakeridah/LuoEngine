using System.Text.Json;

namespace LUO.Game.Gameplay;

public sealed record UnityAtlasPreview(AtlasStateData Merged, int Matched, int Unknown, int NewRead,
    int NewFavorites, int UpdatedTimes);

// Accepts a copy of Unity AtlasEntries.json or the favorites in Progress.json.
// Existing read flags and favorites are retained. No timestamps are invented.
public static class UnityAtlasImport
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "UnityAtlas.json");

    public static UnityAtlasPreview Read(string path, AtlasStateData current, AtlasIndex index) =>
        Merge(UnityJsonFile.Read(path, MaxBytes), current, index);

    private static Dictionary<string, JsonElement> Fields(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("图鉴条目必须是 JSON 对象。");
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
            if (!fields.TryAdd(field.Name, field.Value)) throw new InvalidDataException("图鉴包含重复字段。");
        return fields;
    }

    private static bool Flag(Dictionary<string, JsonElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true, JsonValueKind.False => false,
            _ => throw new InvalidDataException("图鉴状态字段无效：" + name)
        };
    }

    private static string Id(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException("图鉴标识无效。");
        return value.GetString()!;
    }

    public static UnityAtlasPreview Merge(string json, AtlasStateData current, AtlasIndex index)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(index);
        if (current.Version != 1 || json.Length > MaxBytes) throw new InvalidDataException("图鉴版本或大小无效。");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        var root = Fields(document.RootElement);
        if (!root.TryGetValue("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out int schema) || schema != 1)
            throw new InvalidDataException("仅支持 Unity 图鉴和进度版本 1。");
        bool entriesFile = root.TryGetValue("entries", out var entries);
        bool favoritesFile = root.TryGetValue("favorites", out var favorites);
        if (entriesFile == favoritesFile) throw new InvalidDataException("请选择图鉴条目或进度收藏文件。");
        var list = entriesFile ? entries : favorites;
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 10000)
            throw new InvalidDataException("图鉴列表格式无效。");

        var known = index.Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        var draft = new AtlasState(current).Snapshot();
        var states = draft.Entries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int matched = 0, unknown = 0, read = 0, saved = 0, times = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Null) { unknown++; continue; }
            Dictionary<string, JsonElement>? fields = entriesFile ? Fields(item) : null;
            if (fields != null && !fields.ContainsKey("entryId")) throw new InvalidDataException("缺少图鉴标识。");
            string id = Id(fields == null ? item : fields["entryId"]);
            if (!seen.Add(id)) throw new InvalidDataException("图鉴包含重复标识。");
            if (!known.TryGetValue(id, out var row)) { unknown++; continue; }
            bool incomingRead = fields != null && Flag(fields, "isRead");
            bool incomingFavorite = fields == null || Flag(fields, "isFavorite");
            long viewed = 0;
            if (fields != null && fields.TryGetValue("lastViewedUtcTicks", out var timestamp) &&
                (timestamp.ValueKind != JsonValueKind.Number || !timestamp.TryGetInt64(out viewed) ||
                 viewed < 0 || viewed > DateTime.MaxValue.Ticks))
                throw new InvalidDataException("图鉴时间无效。");

            matched++;
            if (!states.TryGetValue(row.Id, out var state))
            {
                if (!incomingRead && !incomingFavorite && viewed == 0) continue;
                state = new() { Id = row.Id };
                states.Add(row.Id, state);
            }
            if (incomingRead && !state.Read) { state.Read = true; read++; }
            if (incomingFavorite && !state.Favorite) { state.Favorite = true; saved++; }
            if (viewed > state.LastViewedUtcTicks) { state.LastViewedUtcTicks = viewed; times++; }
        }
        if (matched == 0) throw new InvalidDataException("没有可合并的图鉴条目。");
        draft.Entries = states.Values.OrderBy(e => e.Id, StringComparer.Ordinal).ToList();
        return new(draft, matched, unknown, read, saved, times);
    }
}
