using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public sealed class AtlasCategory
{
    public string Id { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public int SortOrder { get; set; }
}

public sealed class AtlasTopic
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public int SortOrder { get; set; }
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string Abbreviation { get; set; } = "";
    public string SummaryZh { get; set; } = "";
    public string SummaryEn { get; set; } = "";
    public string PrincipleZh { get; set; } = "";
    public string PrincipleEn { get; set; } = "";
    public string KeyParametersZh { get; set; } = "";
    public string KeyParametersEn { get; set; } = "";
    public string ReferencesZh { get; set; } = "";
    public string ReferencesEn { get; set; } = "";
    public string[] Aliases { get; set; } = [];
    public string[] RelatedTerms { get; set; } = [];
    public string[] RelatedLevelIds { get; set; } = [];
    public string[] RelatedEntryIds { get; set; } = [];
    public string[] PrerequisiteLevelIds { get; set; } = [];
    public bool Visible { get; set; } = true;
}

public sealed class AtlasDocument
{
    public int Version { get; set; }
    public AtlasCategory[] Categories { get; set; } = [];
    public AtlasTopic[] Entries { get; set; } = [];
}

public sealed class AtlasEntryState
{
    public string Id { get; set; } = "";
    public bool Read { get; set; }
    public bool Favorite { get; set; }
    public long LastViewedUtcTicks { get; set; }
}

public sealed class AtlasStateData
{
    public int Version { get; set; } = 1;
    public List<AtlasEntryState> Entries { get; set; } = [];
}

public sealed class AtlasState
{
    private readonly Dictionary<string, AtlasEntryState> entries = new(StringComparer.OrdinalIgnoreCase);
    public AtlasState(AtlasStateData? data = null)
    {
        if (data is not { Version: 1, Entries: not null }) return;
        foreach (var entry in data.Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || entry.LastViewedUtcTicks < 0) continue;
            if (!entries.TryGetValue(entry.Id, out var old) || entry.LastViewedUtcTicks > old.LastViewedUtcTicks)
                entries[entry.Id] = entry;
        }
    }
    public AtlasEntryState? Get(string id) => entries.GetValueOrDefault(id);
    private AtlasEntryState GetOrCreate(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An atlas ID is required.", nameof(id));
        if (!entries.TryGetValue(id, out var entry)) entries.Add(id, entry = new() { Id = id });
        return entry;
    }
    public void MarkViewed(string id, long utcTicks)
    {
        if (utcTicks <= 0) throw new ArgumentOutOfRangeException(nameof(utcTicks));
        var entry = GetOrCreate(id); entry.Read = true; entry.LastViewedUtcTicks = utcTicks;
    }
    public void ToggleFavorite(string id) { var entry = GetOrCreate(id); entry.Favorite = !entry.Favorite; }
    public AtlasStateData Snapshot() => new()
    {
        Entries = entries.Values.OrderBy(e => e.Id, StringComparer.Ordinal).Select(e => new AtlasEntryState
        { Id = e.Id, Read = e.Read, Favorite = e.Favorite, LastViewedUtcTicks = e.LastViewedUtcTicks }).ToList()
    };
}

public enum AtlasFilter { All, Recent, Favorites, Unfinished }

public sealed record AtlasRow(string Id, string Number, string CategoryId, int CategoryOrder,
    string NameZh, string NameEn, string[] SearchTerms, CatalogEntry? Level, AtlasTopic? Topic);

// The index joins the level catalog to the independently exported article catalog.
public sealed class AtlasIndex
{
    private static readonly Lazy<AtlasDocument> document = new(() =>
    {
        using var stream = typeof(AtlasIndex).Assembly.GetManifestResourceStream("LUO.Game.atlas.json")
            ?? throw new InvalidDataException("Embedded atlas missing.");
        var data = JsonSerializer.Deserialize<AtlasDocument>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty atlas.");
        if (data.Version != 1) throw new InvalidDataException("Unsupported atlas version.");
        return data;
    });
    private readonly AtlasRow[] rows;
    private readonly Dictionary<string, AtlasRow> byId = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<AtlasCategory> Categories { get; }
    public IReadOnlyList<AtlasRow> Rows => rows;

    public AtlasIndex()
    {
        var categories = new Dictionary<string, AtlasCategory>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in document.Value.Categories)
            categories.Add(category.Id, category);
        var levels = GameCatalog.Entries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var category in levels.Values.Where(e => e.Kind == "category"))
            categories.TryAdd(category.Id, new()
            { Id = category.Id, NameZh = category.NameZh, NameEn = category.NameEn, SortOrder = category.SortOrder });
        Categories = categories.Values.OrderBy(c => c.SortOrder).ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase).ToArray();

        var list = new List<AtlasRow>();
        foreach (var level in levels.Values.Where(e => e.Kind == "level"))
        {
            var chapter = levels.GetValueOrDefault(level.ParentId);
            var category = chapter == null ? null : levels.GetValueOrDefault(chapter.ParentId);
            string id = category?.Id ?? "";
            var terms = level.Aliases.Concat(new[] { chapter?.NameZh ?? "", chapter?.NameEn ?? "",
                category?.NameZh ?? "", category?.NameEn ?? "" }).ToArray();
            list.Add(new(level.Id, level.Number, id, categories.GetValueOrDefault(id)?.SortOrder ?? int.MaxValue,
                level.NameZh, level.NameEn, terms, level, null));
        }
        foreach (var topic in document.Value.Entries.Where(e => e.Visible))
        {
            var category = categories[topic.CategoryId];
            var terms = topic.Aliases.Concat(topic.RelatedTerms).Concat(new[]
            { topic.Abbreviation, category.NameZh, category.NameEn }).ToArray();
            list.Add(new(topic.Id, topic.Number, category.Id, category.SortOrder, topic.NameZh, topic.NameEn, terms, null, topic));
        }
        rows = list.OrderBy(r => r.CategoryOrder).ThenBy(r => r.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var row in rows) byId.TryAdd(row.Id, row);
    }

    public AtlasRow? Find(string id) => byId.GetValueOrDefault(id);
    public static bool Unlocked(AtlasRow row, GameProgress progress) =>
        row.Topic == null || row.Topic.PrerequisiteLevelIds.All(progress.IsContentComplete);
    public static long Viewed(AtlasRow row, AtlasState state, GameProgress progress) =>
        row.Topic != null ? state.Get(row.Id)?.LastViewedUtcTicks ?? 0
            : progress.Levels.GetValueOrDefault(row.Id)?.LastPlayedUtcTicks ?? 0;

    public IEnumerable<AtlasRow> Query(AtlasFilter filter, AtlasState state, GameProgress progress,
        string category = "", string search = "")
    {
        bool Matches(AtlasRow row)
        {
            bool Match(string value) => value.Contains(search, StringComparison.OrdinalIgnoreCase);
            return (category.Length == 0 || string.Equals(row.CategoryId, category, StringComparison.OrdinalIgnoreCase)) &&
                (search.Length == 0 || new[] { row.Id, row.Number, row.NameZh, row.NameEn }.Concat(row.SearchTerms).Any(Match)) &&
                (filter switch
                {
                    AtlasFilter.Recent => Viewed(row, state, progress) > 0,
                    AtlasFilter.Favorites => state.Get(row.Id)?.Favorite == true,
                    AtlasFilter.Unfinished => row.Topic != null ? state.Get(row.Id)?.Read != true : !progress.CompletedIds.Contains(row.Id),
                    _ => true
                });
        }
        var result = rows.Where(Matches);
        return filter == AtlasFilter.Recent ? result.OrderByDescending(r => Viewed(r, state, progress)) : result;
    }
}
