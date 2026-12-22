using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private SecondaryMenuKind? libraryKind;
    private SecondaryMenuFocus libraryFocus = new(SecondaryMenuRegion.Rows, 0);
    private float libraryScroll, libraryChoiceScroll;
    private AtlasRow[] libraryEntries = [];
    private SecondaryMenuItem[] libraryItems = [];
    private AtlasRow? librarySelected;
    private bool libraryReading, libraryCatalogReturn;
    private readonly Stack<AtlasRow> libraryHistory = new();
    private SecondaryMenuAction? libraryChoice;
    private (string Id, string Label)[] libraryOptions = [];
    private int libraryChoiceFocus, libraryChoiceSelected;
    private string levelRecordCategory = "", levelRecordChapter = "";

    private bool LibraryOpen => screen is Screen.Atlas or Screen.LevelRecords;
    private bool LibraryIsRecords => screen == Screen.LevelRecords;
    private int LibraryPrefix => LibraryIsRecords ? 3 : 1;
    private string LibraryText(string zh, string en) => English ? en : zh;

    private void ResetLibraryMenu()
    {
        libraryKind = null; libraryFocus = new(SecondaryMenuRegion.Rows, 0);
        libraryScroll = libraryChoiceScroll = 0; librarySelected = null;
        libraryReading = libraryCatalogReturn = false; libraryChoice = null;
        libraryEntries = []; libraryItems = []; libraryOptions = []; libraryHistory.Clear();
    }

    private void ResetLibrarySelection()
    {
        librarySelected = null; libraryReading = false; libraryHistory.Clear();
        libraryScroll = 0; libraryFocus = new(SecondaryMenuRegion.Rows, 0);
    }

    private string CategoryName(string id, bool records)
    {
        if (id.Length == 0) return LibraryText("全部分类", "All categories");
        if (records && GameCatalog.Find(id) is { } category) return Localized(English, category.NameZh, category.NameEn);
        var item = Index.Categories.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
        return item == null ? id : Localized(English, item.NameZh, item.NameEn);
    }

    private string ChapterName(string id)
    {
        if (id.Length == 0) return LibraryText("全部章节", "All chapters");
        var item = GameCatalog.Find(id);
        return item == null ? id : Localized(English, item.NameZh, item.NameEn);
    }

    private string StatusName(LibraryRecordStatus status) => status switch
    {
        LibraryRecordStatus.Completed => LibraryText("已完成", "Completed"),
        LibraryRecordStatus.InProgress => LibraryText("进行中", "In progress"),
        _ => LibraryText("全部状态", "All")
    };

    private void RefreshLibraryMenu(bool records, AtlasRow[] entries)
    {
        var kind = records ? SecondaryMenuKind.Records : SecondaryMenuKind.Atlas;
        if (libraryKind != kind) ResetLibraryMenu();
        libraryKind = kind; libraryEntries = entries;
        if (!libraryReading && (librarySelected == null || !entries.Any(r => r.Id == librarySelected.Id)))
            librarySelected = entries.FirstOrDefault();
        var items = new List<SecondaryMenuItem>
        {
            new(SecondaryMenuAction.LibraryCategory, LibraryText("分类", "Category"),
                Value: CategoryName(records ? levelRecordCategory : atlasCategory, records), Dropdown: true)
        };
        if (records)
        {
            items.Add(new(SecondaryMenuAction.LibraryChapter, LibraryText("章节", "Chapter"),
                Value: ChapterName(levelRecordChapter), Dropdown: true));
            items.Add(new(SecondaryMenuAction.LibraryStatus, LibraryText("状态", "Status"),
                Value: StatusName(levelRecordStatus), Dropdown: true));
        }
        foreach (var row in entries)
        {
            string? value = records ? (progress.CompletedIds.Contains(row.Id)
                ? LibraryText("完成", "Complete") : LibraryText("进行中", "In progress")) : null;
            items.Add(new(SecondaryMenuAction.None, RowName(row), Value: value));
        }
        libraryItems = items.ToArray();
        if (libraryFocus.Region == SecondaryMenuRegion.Rows && libraryFocus.Index >= libraryItems.Length)
            libraryFocus = new(SecondaryMenuRegion.Rows, 0);
        libraryScroll = Math.Clamp(libraryScroll, 0, SecondaryMenuView.ScrollLimit(libraryItems.Length, !records));
    }

    private SecondaryMenuItem[] LibraryFooter()
    {
        List<SecondaryMenuItem> footer = [new(SecondaryMenuAction.LibraryBack, LibraryText("返回", "Back"), Key: "ESC")];
        if (LibraryIsRecords)
            footer.Add(new(SecondaryMenuAction.LibraryView, LibraryText("查看关卡", "View level"), librarySelected?.Level != null,
                "Enter", true));
        else if (librarySelected is { } row)
        {
            bool favorite = Atlas.Get(row.Id)?.Favorite == true;
            footer.Add(new(SecondaryMenuAction.LibraryFavorite, favorite ? LibraryText("取消收藏", "Unfavorite") : LibraryText("收藏", "Favorite")));
            if (row.Level != null || AtlasRelatedRows(row).Length > 0)
                footer.Add(new(SecondaryMenuAction.LibraryRelated, LibraryText("关联内容", "Related"), Key: "Enter", Accent: true));
        }
        return footer.ToArray();
    }

    private (string Title, string Body) LibraryPreview()
    {
        if (!libraryReading && libraryFocus.Region == SecondaryMenuRegion.Rows && libraryFocus.Index < LibraryPrefix)
        {
            string title = libraryFocus.Index == 0 ? LibraryText("分类", "Category") :
                libraryFocus.Index == 1 ? LibraryText("章节", "Chapter") : LibraryText("状态", "Status");
            string body = libraryFocus.Index == 0 ? LibraryText("筛选分类。", "Filter by category.") :
                libraryFocus.Index == 1 ? LibraryText("筛选章节。", "Filter by chapter.") : LibraryText("按完成状态筛选。", "Filter by completion state.");
            return (title, body);
        }
        AtlasRow? row = libraryReading ? librarySelected :
            libraryFocus.Region == SecondaryMenuRegion.Rows && libraryFocus.Index >= LibraryPrefix &&
            libraryFocus.Index - LibraryPrefix < libraryEntries.Length
                ? libraryEntries[libraryFocus.Index - LibraryPrefix] : librarySelected;
        if (row == null)
            return LibraryIsRecords
                ? (LibraryText("记录总览", "Records overview"), LibraryText("游玩关卡后会显示记录。", "Play a level to create a record."))
                : (LibraryText("渲染图鉴", "Render Atlas"), LibraryText("搜索编号、名称或缩写。", "Search by number, name or abbreviation."));
        string L(string zh, string en) => Localized(English, zh, en);
        if (row.Topic is { } topic)
        {
            if (!AtlasIndex.Unlocked(row, progress))
                return (RowName(row), LibraryText("完成前置关卡后可查看。", "Complete the prerequisite levels to view this entry."));
            string body = L(topic.SummaryZh, topic.SummaryEn);
            if (libraryReading)
            {
                void Add(string title, string text) { if (!string.IsNullOrWhiteSpace(text)) body += "\n\n" + title + "\n" + text; }
                Add(LibraryText("原理", "Principle"), L(topic.PrincipleZh, topic.PrincipleEn));
                Add(LibraryText("关键参数", "Key parameters"), L(topic.KeyParametersZh, topic.KeyParametersEn));
                Add(LibraryText("参考", "References"), L(topic.ReferencesZh, topic.ReferencesEn));
            }
            return (RowName(row), body);
        }
        if (row.Level is not { } level) return (RowName(row), "");
        if (!LibraryIsRecords)
            return (RowName(row), L(level.DescriptionZh, level.DescriptionEn) + "\n\n" + L(level.TechnicalNotesZh, level.TechnicalNotesEn));
        var record = progress.Levels.GetValueOrDefault(row.Id);
        string Time(double? seconds) => seconds.HasValue ? FormatTime(seconds.Value) : "--:--.---";
        return (RowName(row), LibraryText("最佳  ", "Best: ") + Time(record?.BestSeconds) + "\n" +
            LibraryText("上次  ", "Last: ") + Time(record?.LastSeconds) + "\n" +
            LibraryText("尝试次数  ", "Attempts: ") + (record?.Attempts ?? 0) + "\n" +
            LibraryText("检查点读取  ", "Checkpoint loads: ") + (record?.CheckpointUses ?? 0));
    }

    public SecondaryMenuView? BuildLibraryMenuView(Func<string, float, float> measure)
    {
        if (!LibraryOpen || libraryKind == null) return null;
        bool records = LibraryIsRecords;
        var preview = LibraryPreview();
        var focus = libraryChoice == null ? libraryFocus : new(SecondaryMenuRegion.Choice, libraryChoiceFocus);
        var search = records ? null : new SecondaryMenuSearch(atlasQuery, LibraryText("搜索", "Search"),
            libraryFocus.Region == SecondaryMenuRegion.Search);
        int tab = records ? (int)levelRecordFilter : (int)atlasFilter;
        var view = SecondaryMenuView.Create(records ? SecondaryMenuKind.Records : SecondaryMenuKind.Atlas,
            records ? LibraryText("游戏记录", "Records") : LibraryText("渲染图鉴", "Render Atlas"),
            (records ? "RECORDS / " : "ATLAS / ") + (tab + 1).ToString("00"), libraryItems, LibraryFooter(),
            preview.Title, preview.Body, focus, measure, libraryScroll, search) with
        {
            HighContrast = settings.HighContrast, ReducedMotion = settings.ReduceMotion,
            Tabs = LibraryMenuTabs.Create(English, records, tab, focus, measure)
        };
        if (libraryChoice != null)
            view = view with { Choice = SecondaryMenuChoicePopup.Create(libraryOptions.Select(o => o.Label).ToArray(),
                libraryChoiceSelected, libraryChoiceFocus, libraryChoiceScroll, measure) };
        return view;
    }

    public bool FocusLibraryMenu(SecondaryMenuFocus focus)
    {
        if (!LibraryOpen || libraryKind == null || focus.Index < 0) return false;
        if (libraryChoice != null)
        {
            if (focus.Region != SecondaryMenuRegion.Choice || focus.Index >= libraryOptions.Length) return false;
            libraryChoiceFocus = focus.Index;
            libraryChoiceScroll = SecondaryMenuChoicePopup.EnsureVisible(focus.Index, libraryOptions.Length, libraryChoiceScroll);
            return true;
        }
        int count = focus.Region switch
        {
            SecondaryMenuRegion.Rows => libraryItems.Length,
            SecondaryMenuRegion.Footer => LibraryFooter().Length,
            SecondaryMenuRegion.Tabs => LibraryIsRecords ? 3 : 4,
            SecondaryMenuRegion.Search => LibraryIsRecords ? 0 : 1,
            _ => 0
        };
        if (focus.Index >= count) return false;
        libraryFocus = focus;
        if (focus.Region == SecondaryMenuRegion.Rows)
            libraryScroll = SecondaryMenuView.EnsureRowVisible(focus.Index, libraryItems.Length, libraryScroll, !LibraryIsRecords);
        return true;
    }

    public bool MoveLibraryMenuFocus(int direction, bool changeRegion = false)
    {
        if (!LibraryOpen || libraryKind == null || direction == 0) return false;
        int step = Math.Sign(direction);
        if (libraryChoice != null)
            return !changeRegion && libraryOptions.Length > 0 &&
                FocusLibraryMenu(new(SecondaryMenuRegion.Choice, (libraryChoiceFocus + step + libraryOptions.Length) % libraryOptions.Length));
        SecondaryMenuRegion[] regions = LibraryIsRecords
            ? [SecondaryMenuRegion.Tabs, SecondaryMenuRegion.Rows, SecondaryMenuRegion.Footer]
            : [SecondaryMenuRegion.Tabs, SecondaryMenuRegion.Search, SecondaryMenuRegion.Rows, SecondaryMenuRegion.Footer];
        if (changeRegion)
        {
            int n = Array.IndexOf(regions, libraryFocus.Region);
            var region = regions[(Math.Max(0, n) + step + regions.Length) % regions.Length];
            int index = region == SecondaryMenuRegion.Tabs ? LibraryIsRecords ? (int)levelRecordFilter : (int)atlasFilter : 0;
            return FocusLibraryMenu(new(region, index));
        }
        int count = libraryFocus.Region switch
        {
            SecondaryMenuRegion.Rows => libraryItems.Length,
            SecondaryMenuRegion.Footer => LibraryFooter().Length,
            SecondaryMenuRegion.Tabs => LibraryIsRecords ? 3 : 4,
            _ => 0
        };
        return count > 0 && FocusLibraryMenu(new(libraryFocus.Region, (libraryFocus.Index + step + count) % count));
    }

    public bool SetLibraryMenuScroll(float offset)
    {
        if (!LibraryOpen || !float.IsFinite(offset)) return false;
        if (libraryChoice != null)
            libraryChoiceScroll = Math.Clamp(offset, 0, MathF.Max(0, libraryOptions.Length * 54 - 432));
        else libraryScroll = Math.Clamp(offset, 0, SecondaryMenuView.ScrollLimit(libraryItems.Length, !LibraryIsRecords));
        return true;
    }

    public bool SearchLibraryMenu(GameContext context, string query)
    {
        if (screen != Screen.Atlas || libraryChoice != null) return false;
        atlasQuery = query ?? ""; atlasPage = 0;
        ResetLibrarySelection();
        libraryFocus = new(SecondaryMenuRegion.Search, 0);
        ShowAtlas(context);
        return true;
    }

    private void OpenLibraryChoice(SecondaryMenuAction action, (string Id, string Label)[] options, string selected)
    {
        if (options.Length == 0) return;
        libraryChoice = action; libraryOptions = options;
        libraryChoiceSelected = libraryChoiceFocus = Math.Max(0, Array.FindIndex(options, o => string.Equals(o.Id, selected, StringComparison.OrdinalIgnoreCase)));
        libraryChoiceScroll = SecondaryMenuChoicePopup.EnsureVisible(libraryChoiceFocus, options.Length, 0);
    }

    public bool DismissLibraryMenuChoice()
    {
        if (libraryChoice == null) return false;
        libraryChoice = null; libraryOptions = []; return true;
    }

    private void OpenLibraryFilter(SecondaryMenuAction action)
    {
        if (action == SecondaryMenuAction.LibraryCategory)
        {
            var categories = LibraryIsRecords ? GameCatalog.Entries.Where(e => e.Kind == "category").OrderBy(e => e.SortOrder)
                .Select(e => (e.Id, Localized(English, e.NameZh, e.NameEn))) :
                Index.Categories.Select(e => (e.Id, Localized(English, e.NameZh, e.NameEn)));
            OpenLibraryChoice(action, new[] { ("", LibraryText("全部分类", "All categories")) }.Concat(categories).ToArray(),
                LibraryIsRecords ? levelRecordCategory : atlasCategory);
        }
        else if (action == SecondaryMenuAction.LibraryChapter)
        {
            var chapters = GameCatalog.Entries.Where(e => e.Kind == "chapter" &&
                (levelRecordCategory.Length == 0 || e.ParentId == levelRecordCategory)).OrderBy(e => e.SortOrder);
            OpenLibraryChoice(action, new[] { ("", LibraryText("全部章节", "All chapters")) }
                .Concat(chapters.Select(e => (e.Id, Localized(English, e.NameZh, e.NameEn)))).ToArray(), levelRecordChapter);
        }
        else if (action == SecondaryMenuAction.LibraryStatus)
        {
            var options = Enum.GetValues<LibraryRecordStatus>().Select(s => (((int)s).ToString(), StatusName(s))).ToArray();
            OpenLibraryChoice(action, options, ((int)levelRecordStatus).ToString());
        }
    }

    private bool OpenLibraryLevel(GameContext context, AtlasRow source, AtlasRow target)
    {
        if (target.Level == null || !Browser.OpenAt(target.Id, English)) return false;
        catalogAtlasReturn = source; libraryCatalogReturn = true;
        ShowCatalogBrowser(context); return true;
    }

    private void FollowLibraryRelated(GameContext context, AtlasRow source, AtlasRow target)
    {
        if (target.Level != null) { OpenLibraryLevel(context, source, target); return; }
        libraryHistory.Push(source); librarySelected = target; libraryReading = true;
        if (AtlasIndex.Unlocked(target, progress))
            ChangeAtlasState(context, () => Atlas.MarkViewed(target.Id, DateTime.UtcNow.Ticks));
        ShowAtlas(context);
    }

    public bool ActivateLibraryMenuFocus(GameContext context)
    {
        if (!LibraryOpen || libraryKind == null) return false;
        if (libraryChoice is { } choice)
        {
            if (libraryChoiceFocus < 0 || libraryChoiceFocus >= libraryOptions.Length) return false;
            PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
            string id = libraryOptions[libraryChoiceFocus].Id;
            DismissLibraryMenuChoice();
            if (choice == SecondaryMenuAction.LibraryRelated && librarySelected is { } source && Index.Find(id) is { } target)
            { FollowLibraryRelated(context, source, target); return true; }
            if (choice == SecondaryMenuAction.LibraryCategory)
            {
                if (LibraryIsRecords) { levelRecordCategory = id; levelRecordChapter = ""; }
                else atlasCategory = id;
            }
            else if (choice == SecondaryMenuAction.LibraryChapter) levelRecordChapter = id;
            else if (choice == SecondaryMenuAction.LibraryStatus && int.TryParse(id, out int status))
                levelRecordStatus = (LibraryRecordStatus)status;
            ResetLibrarySelection();
            if (LibraryIsRecords) ShowLevelRecords(context); else ShowAtlas(context);
            return true;
        }
        if (libraryFocus.Region == SecondaryMenuRegion.Tabs)
        {
            PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
            if (LibraryIsRecords) levelRecordFilter = (LibraryRecordFilter)libraryFocus.Index;
            else atlasFilter = (AtlasFilter)libraryFocus.Index;
            ResetLibrarySelection();
            if (LibraryIsRecords) ShowLevelRecords(context); else ShowAtlas(context);
            libraryFocus = new(SecondaryMenuRegion.Tabs, LibraryIsRecords ? (int)levelRecordFilter : (int)atlasFilter);
            return true;
        }
        if (libraryFocus.Region == SecondaryMenuRegion.Search) return true;
        if (libraryFocus.Region == SecondaryMenuRegion.Footer)
        {
            var footer = LibraryFooter();
            return libraryFocus.Index < footer.Length && ActivateLibraryMenuAction(context, footer[libraryFocus.Index].Action);
        }
        if (libraryFocus.Region != SecondaryMenuRegion.Rows || libraryFocus.Index >= libraryItems.Length) return false;
        if (libraryFocus.Index < LibraryPrefix)
        { PlayCue(context, "Audio/ui.wav", AudioBus.Ui); OpenLibraryFilter(libraryItems[libraryFocus.Index].Action); return true; }
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        var row = libraryEntries[libraryFocus.Index - LibraryPrefix];
        librarySelected = row;
        if (!LibraryIsRecords)
        {
            libraryReading = true; libraryHistory.Clear();
            if (row.Topic != null && AtlasIndex.Unlocked(row, progress))
            {
                ChangeAtlasState(context, () => Atlas.MarkViewed(row.Id, DateTime.UtcNow.Ticks));
                ShowAtlas(context);
            }
        }
        return true;
    }

    public bool ActivateLibraryMenuAction(GameContext context, SecondaryMenuAction action)
    {
        if (!LibraryOpen || libraryChoice != null) return false;
        if (action == SecondaryMenuAction.LibraryCategory ||
            LibraryIsRecords && action is SecondaryMenuAction.LibraryChapter or SecondaryMenuAction.LibraryStatus)
        { PlayCue(context, "Audio/ui.wav", AudioBus.Ui); OpenLibraryFilter(action); return true; }
        if (!LibraryFooter().Any(f => f.Action == action && f.Enabled)) return false;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        switch (action)
        {
            case SecondaryMenuAction.LibraryBack:
                if (!LibraryIsRecords && libraryReading)
                {
                    if (libraryHistory.TryPop(out var previous)) librarySelected = previous;
                    else { libraryReading = false; if (!libraryEntries.Any(r => r.Id == librarySelected?.Id)) librarySelected = libraryEntries.FirstOrDefault(); }
                    ShowAtlas(context);
                }
                else CloseLibrary(context);
                return true;
            case SecondaryMenuAction.LibraryFavorite when librarySelected is { } favorite:
                ChangeAtlasState(context, () => Atlas.ToggleFavorite(favorite.Id));
                ShowAtlas(context); return true;
            case SecondaryMenuAction.LibraryView when librarySelected is { } record:
                return OpenLibraryLevel(context, record, record);
            case SecondaryMenuAction.LibraryRelated when librarySelected is { } row:
                if (row.Level != null) return OpenLibraryLevel(context, row, row);
                var related = AtlasRelatedRows(row);
                if (related.Length == 1) FollowLibraryRelated(context, row, related[0]);
                else if (related.Length > 1)
                    OpenLibraryChoice(action, related.Select(r => (r.Id, RowName(r))).ToArray(), "");
                else return false;
                return true;
            default: return false;
        }
    }

    private void ReturnFromLibraryCatalog(GameContext context)
    {
        libraryCatalogReturn = false; catalogAtlasReturn = null;
        if (libraryKind == SecondaryMenuKind.Records) ShowLevelRecords(context);
        else ShowAtlas(context);
    }
}
