namespace LUO.Game.Gameplay;

public sealed record CatalogBrowserRow(CatalogEntry Category, CatalogEntry Chapter, CatalogEntry Level);

// State for the approved chapter browser. Levels are grouped by category and chapter.
public sealed partial class CatalogBrowser
{
    public const int PageSize = 50;
    private readonly CatalogBrowserRow[] all;
    private readonly CatalogEntry[] categoryOrder;
    private bool english;

    public bool Legacy { get; private set; }
    public string Search { get; private set; } = "";
    public int Page { get; private set; }
    public int PageCount { get; private set; } = 1;
    public int MatchCount { get; private set; }
    public IReadOnlyList<CatalogEntry> Categories { get; private set; } = [];
    public IReadOnlyList<CatalogBrowserRow> Visible { get; private set; } = [];
    public CatalogEntry? Category { get; private set; }
    public CatalogBrowserRow? Selected { get; private set; }

    public CatalogBrowser() : this(GameCatalog.Entries) { }
    public CatalogBrowser(bool includeDemonstrations, bool includeFirstLevel = false) : this(
        GameCatalog.Entries.Concat(includeFirstLevel ? GameCatalog.FirstLevelEntries : [])
            .Concat(includeDemonstrations ? GameCatalog.Demonstrations : []).ToArray()) { }

    public CatalogBrowser(IReadOnlyList<CatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        categoryOrder = entries.Where(e => e.Kind == "category").OrderBy(e => e.SortOrder).ToArray();
        var chapters = entries.Where(e => e.Kind == "chapter").ToLookup(e => e.ParentId);
        var levels = entries.Where(e => e.Kind == "level").ToLookup(e => e.ParentId);
        List<CatalogBrowserRow> rows = [];
        foreach (var category in categoryOrder)
        foreach (var chapter in chapters[category.Id].OrderBy(e => e.SortOrder))
        foreach (var level in levels[chapter.Id].OrderBy(e => e.SortOrder))
            rows.Add(new(category, chapter, level));
        all = rows.ToArray();
    }

    private static bool IsRender(CatalogEntry entry) => entry.Id.StartsWith("render.level.", StringComparison.Ordinal) ||
        entry.Id == LuoGameModule.PortalLabLevel || entry.Id == LuoGameModule.FirstLevel;
    private bool InSource(CatalogBrowserRow row) => IsRender(row.Level) != Legacy;
    private string Name(CatalogEntry entry) => english && !string.IsNullOrWhiteSpace(entry.NameEn) ? entry.NameEn :
        !string.IsNullOrWhiteSpace(entry.NameZh) ? entry.NameZh : entry.NameEn;

    public void Open(bool useEnglish, bool legacy = false)
    {
        english = useEnglish;
        ResetNavigation();
        Legacy = legacy;
        Search = "";
        Page = 0;
        Rebuild();
    }

    // Navigate from a related atlas or record entry, including its containing page.
    public bool OpenAt(string levelId, bool useEnglish)
    {
        var row = all.FirstOrDefault(r => string.Equals(r.Level.Id, levelId, StringComparison.OrdinalIgnoreCase));
        if (row == null) return false;
        Open(useEnglish);
        Legacy = !IsRender(row.Level);
        Category = row.Category;
        var siblings = all.Where(r => InSource(r) && r.Category.Id == row.Category.Id).ToArray();
        int index = Array.FindIndex(siblings, r => r.Level.Id == row.Level.Id);
        if (index < 0) return false;
        Page = index / PageSize;
        Selected = null;
        Rebuild();
        return SelectLevel(row.Level.Id);
    }

    public void ToggleSource()
    {
        Legacy = !Legacy;
        CategoryOffset = LevelOffset = 0;
        if (FocusRegion == CatalogFocusRegion.Levels) FocusIndex = 0;
        Search = "";
        Page = 0;
        Category = null;
        Selected = null;
        Rebuild();
    }

    public bool SelectCategory(string id)
    {
        var category = Categories.FirstOrDefault(e => e.Id == id);
        if (category == null) return false;
        Category = category;
        FocusRegion = CatalogFocusRegion.Categories;
        FocusIndex = Categories.ToList().FindIndex(c => c.Id == id);
        LevelOffset = 0;
        Selected = null;
        Search = "";
        Page = 0;
        Rebuild();
        return true;
    }

    public void SetSearch(string query)
    {
        Search = query ?? "";
        LevelOffset = 0;
        if (FocusRegion == CatalogFocusRegion.Levels) FocusIndex = 0;
        Page = 0;
        Selected = null;
        Rebuild();
    }

    public bool SelectPage(int page)
    {
        if (page < 0 || page >= PageCount || page == Page) return false;
        Page = page;
        LevelOffset = 0;
        if (FocusRegion == CatalogFocusRegion.Levels) FocusIndex = 0;
        Selected = null;
        Rebuild();
        return true;
    }

    public bool SelectLevel(string id)
    {
        var row = Visible.FirstOrDefault(r => r.Level.Id == id);
        if (row == null) return false;
        Selected = row;
        Category = row.Category;
        FocusRegion = CatalogFocusRegion.Levels;
        FocusIndex = Visible.ToList().FindIndex(r => r.Level.Id == id);
        RevealSelection();
        return true;
    }

    private void Rebuild()
    {
        var source = all.Where(InSource).ToArray();
        var categoryIds = source.Select(r => r.Category.Id).ToHashSet(StringComparer.Ordinal);
        Categories = categoryOrder.Where(c => categoryIds.Contains(c.Id)).ToArray();
        if (Category == null || !categoryIds.Contains(Category.Id)) Category = Categories.FirstOrDefault();

        string query = Search.Trim();
        bool Match(CatalogBrowserRow row)
        {
            if (query.Length == 0) return row.Category.Id == Category?.Id;
            string text = row.Level.Number + " " + Name(row.Level) + " " + Name(row.Category) + " " +
                string.Join(" ", row.Level.Aliases ?? []);
            return text.Contains(query, StringComparison.OrdinalIgnoreCase);
        }
        var matches = source.Where(Match).ToArray();
        MatchCount = matches.Length;
        PageCount = Math.Max(1, (matches.Length + PageSize - 1) / PageSize);
        Page = Math.Clamp(Page, 0, PageCount - 1);
        Visible = matches.Skip(Page * PageSize).Take(PageSize).ToArray();
        Selected = Visible.FirstOrDefault(r => r.Level.Id == Selected?.Level.Id) ?? Visible.FirstOrDefault();
        if (Selected != null) Category = Selected.Category;
        RevealSelection();
    }
}
