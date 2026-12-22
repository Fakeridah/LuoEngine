using System.Numerics;

namespace LUO.Game.Gameplay;

public enum LibraryRecordFilter { Recent, All, Favorites }
public enum LibraryRecordStatus { All, Completed, InProgress }

public static class LibraryRecords
{
    public static IEnumerable<AtlasRow> Query(IEnumerable<AtlasRow> rows, GameProgress progress, AtlasState atlas,
        LibraryRecordFilter filter, LibraryRecordStatus status, string category = "", string chapter = "")
    {
        var levels = rows.Where(r => r.Level != null);
        levels = filter switch
        {
            LibraryRecordFilter.Recent => levels.Where(r => AtlasIndex.Viewed(r, atlas, progress) > 0)
                .OrderByDescending(r => AtlasIndex.Viewed(r, atlas, progress)).Take(50),
            LibraryRecordFilter.Favorites => levels.Where(r => atlas.Get(r.Id)?.Favorite == true),
            _ => levels.Where(r => progress.Levels.ContainsKey(r.Id))
        };
        return levels.Where(r =>
            (category.Length == 0 || string.Equals(r.CategoryId, category, StringComparison.OrdinalIgnoreCase)) &&
            (chapter.Length == 0 || string.Equals(r.Level!.ParentId, chapter, StringComparison.OrdinalIgnoreCase)) &&
            (status == LibraryRecordStatus.All || (status == LibraryRecordStatus.Completed
                ? progress.CompletedIds.Contains(r.Id)
                : progress.Levels.ContainsKey(r.Id) && !progress.CompletedIds.Contains(r.Id))));
    }
}

public static class LibraryMenuTabs
{
    private static readonly float[] Starts = [75, 349, 606, 863, 1619];

    public static IReadOnlyList<SecondaryMenuTab> Create(bool english, bool records, int active,
        SecondaryMenuFocus focus, Func<string, float, float> measure)
    {
        string[] labels = records
            ? english ? ["Recent", "All records", "Favorites"] : ["最近", "全部记录", "收藏"]
            : english ? ["All", "Recent", "Favorites", "Unfinished"] : ["全部", "最近", "收藏", "未完成"];
        List<SecondaryMenuTab> tabs = [];
        for (int i = 0; i < labels.Length; i++)
        {
            float width = measure(labels[i], 30);
            if (!float.IsFinite(width) || width < 0) throw new ArgumentException("Invalid text width", nameof(measure));
            Vector4 bounds = new(Starts[i], 124, (i == labels.Length - 1 ? 1619 : Starts[i + 1]) - Starts[i], 68);
            tabs.Add(new(i, labels[i], bounds, i == active ? new Vector4(bounds.X, 190, MathF.Min(bounds.Z, width + 8), 3) : null,
                i == active, focus == new SecondaryMenuFocus(SecondaryMenuRegion.Tabs, i)));
        }
        return tabs;
    }
}
