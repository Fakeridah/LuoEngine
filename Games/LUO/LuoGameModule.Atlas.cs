using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private const string AtlasKey = "luo.atlas.state.v1";
    private AtlasIndex? atlasIndex;
    private AtlasIndex Index => atlasIndex ??= new();
    private AtlasFilter atlasFilter;
    private string atlasCategory = "", atlasQuery = "";
    private int atlasPage, levelRecordPage;
    private readonly Stack<AtlasRow> atlasHistory = new();
    private AtlasRow? atlasRelatedSource;
    private LibraryRecordFilter levelRecordFilter;
    private LibraryRecordStatus levelRecordStatus;
    public AtlasState Atlas { get; private set; } = new();

    private static string Localized(bool english, string zh, string en) =>
        english && !string.IsNullOrWhiteSpace(en) ? en : zh;

    private string RowName(AtlasRow row) => row.Number + "  " + Localized(settings.AtlasEnglish, row.NameZh, row.NameEn);

    private void CloseLibrary(GameContext context)
    {
        if (player == null) ShowMain(context);
        else if (finished && current != null) ShowResults(context, progress.Level(current.Id));
        else ShowPause(context);
    }

    private void OpenAtlas(GameContext context, string search = "")
    {
        ResetLibraryMenu();
        atlasFilter = AtlasFilter.All; atlasCategory = ""; atlasQuery = search.Trim(); atlasPage = 0;
        ShowAtlas(context);
    }

    private void ShowAtlas(GameContext context, int requestedPage = 0)
    {
        atlasHistory.Clear();
        screen = Screen.Atlas; BeginOverlay(context, "图鉴");
        const int size = 10;
        var rows = Index.Query(atlasFilter, Atlas, progress, atlasCategory, atlasQuery.Trim()).ToArray();
        RefreshLibraryMenu(false, rows);
        int pages = Math.Max(1, (rows.Length + size - 1) / size);
        atlasPage = Math.Clamp(requestedPage, 0, pages - 1);
        Line(context, $"第 {atlasPage + 1}/{pages} 页 · {rows.Length} 项");
        if (atlasQuery.Length > 0) Line(context, "搜索  " + atlasQuery);
        foreach (var row in rows.Skip(atlasPage * size).Take(size))
        {
            string suffix = Atlas.Get(row.Id)?.Favorite == true ? " · 已收藏" : "";
            Button(context, RowName(row) + suffix, () => ShowAtlasDetail(context, row));
        }
        Button(context, "筛选 " + atlasFilter, () =>
        { atlasFilter = (AtlasFilter)(((int)atlasFilter + 1) % 4); ShowAtlas(context); });
        var category = Index.Categories.FirstOrDefault(c => c.Id == atlasCategory);
        Button(context, "分类 " + (category == null ? "全部" : Localized(settings.AtlasEnglish, category.NameZh, category.NameEn)),
            () => ShowAtlasCategories(context, 0));
        if (atlasQuery.Length > 0) Button(context, "清除搜索", () => { atlasQuery = ""; ShowAtlas(context); });
        if (atlasPage > 0) Button(context, "上一页", () => ShowAtlas(context, atlasPage - 1));
        if (atlasPage + 1 < pages) Button(context, "下一页", () => ShowAtlas(context, atlasPage + 1));
        if (player == null && current == null) Button(context, "导入 Unity 图鉴", () => BeginUnityAtlasImport(context, null));
        Button(context, "返回", () => CloseLibrary(context));
    }

    private void ShowAtlasCategories(GameContext context, int requestedPage)
    {
        screen = Screen.AtlasCategories; BeginOverlay(context, "图鉴分类");
        const int size = 10;
        int pages = Math.Max(1, (Index.Categories.Count + size - 1) / size);
        int page = Math.Clamp(requestedPage, 0, pages - 1);
        Line(context, $"第 {page + 1}/{pages} 页");
        Button(context, "全部分类", () => { atlasCategory = ""; ShowAtlas(context); });
        foreach (var category in Index.Categories.Skip(page * size).Take(size))
            Button(context, Localized(settings.AtlasEnglish, category.NameZh, category.NameEn), () =>
            { atlasCategory = category.Id; ShowAtlas(context); });
        if (page > 0) Button(context, "上一页", () => ShowAtlasCategories(context, page - 1));
        if (page + 1 < pages) Button(context, "下一页", () => ShowAtlasCategories(context, page + 1));
        Button(context, "返回", () => ShowAtlas(context, atlasPage));
    }

    private void ChangeAtlasState(GameContext context, Action change)
    {
        var previous = Atlas.Snapshot();
        change();
        if (!Save(context, AtlasKey, Atlas.Snapshot())) Atlas = new(previous);
    }

    private void ShowAtlasDetail(GameContext context, AtlasRow row, bool markViewed = true)
    {
        atlasRelatedSource = null;
        screen = Screen.AtlasDetail; BeginOverlay(context, RowName(row));
        if (row.Topic is { } topic)
        {
            if (AtlasIndex.Unlocked(row, progress))
            {
                if (markViewed) ChangeAtlasState(context, () => Atlas.MarkViewed(row.Id, DateTime.UtcNow.Ticks));
                void Section(string title, string zh, string en)
                {
                    string text = Localized(settings.AtlasEnglish, zh, en);
                    if (!string.IsNullOrWhiteSpace(text)) Line(context, title + "\n" + text);
                }
                Section("简介", topic.SummaryZh, topic.SummaryEn);
                Section("原理", topic.PrincipleZh, topic.PrincipleEn);
                Section("关键参数", topic.KeyParametersZh, topic.KeyParametersEn);
                Section("参考", topic.ReferencesZh, topic.ReferencesEn);
                if (AtlasRelatedRows(row).Length > 0)
                    Button(context, "关联内容", () => OpenAtlasRelated(context, row));
            }
            else Line(context, "完成前置关卡后可查看。");
        }
        else if (row.Level != null)
        {
            AddLevelInfo(context, row.Level);
            Button(context, "查看关卡", () => OpenCatalogFromAtlas(context, row, row));
        }

        Button(context, Atlas.Get(row.Id)?.Favorite == true ? "取消收藏" : "收藏", () =>
        {
            ChangeAtlasState(context, () => Atlas.ToggleFavorite(row.Id));
            ShowAtlasDetail(context, row, false);
        });
        if (row.Level is { } level && GameCatalog.CanEnter(level, progress))
            Button(context, "开始关卡", () => Request(context, level.Id));
        Button(context, "返回", () => BackFromAtlasDetail(context));
    }

    private AtlasRow[] AtlasRelatedRows(AtlasRow row) => row.Topic is { } topic && AtlasIndex.Unlocked(row, progress)
        ? topic.RelatedLevelIds.Concat(topic.RelatedEntryIds).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(Index.Find).OfType<AtlasRow>().ToArray()
        : [];

    private void OpenAtlasRelated(GameContext context, AtlasRow row)
    {
        var related = AtlasRelatedRows(row);
        if (related.Length == 1) { FollowAtlasRelated(context, row, related[0]); return; }
        if (related.Length == 0) return;
        ShowAtlasRelated(context, row, related);
    }

    private void ShowAtlasRelated(GameContext context, AtlasRow row, IReadOnlyList<AtlasRow> related)
    {
        atlasRelatedSource = row;
        screen = Screen.AtlasRelated; BeginOverlay(context, "关联内容");
        foreach (var target in related)
            Button(context, RowName(target), () => FollowAtlasRelated(context, row, target));
        Button(context, "返回", () => ShowAtlasDetail(context, row, false));
    }

    private void FollowAtlasRelated(GameContext context, AtlasRow from, AtlasRow target)
    {
        if (target.Level != null)
        {
            OpenCatalogFromAtlas(context, from, target);
            return;
        }
        atlasHistory.Push(from);
        ShowAtlasDetail(context, target);
    }

    private void OpenCatalogFromAtlas(GameContext context, AtlasRow from, AtlasRow target)
    {
        if (target.Level != null && Browser.OpenAt(target.Level.Id, English))
        {
            catalogAtlasReturn = from;
            ShowCatalogBrowser(context);
            return;
        }
        if (from.Id == target.Id) { Notify(context, "此条目尚无独立场景。"); return; }
        atlasHistory.Push(from);
        ShowAtlasDetail(context, target);
    }

    private void BackFromAtlasDetail(GameContext context)
    {
        if (atlasHistory.TryPop(out var previous)) ShowAtlasDetail(context, previous, false);
        else ShowAtlas(context, atlasPage);
    }

    private void AddLevelInfo(GameContext context, CatalogEntry level)
    {
        string description = Localized(settings.AtlasEnglish, level.DescriptionZh, level.DescriptionEn);
        string notes = Localized(settings.AtlasEnglish, level.TechnicalNotesZh, level.TechnicalNotesEn);
        if (!string.IsNullOrWhiteSpace(description)) Line(context, description);
        if (!string.IsNullOrWhiteSpace(notes)) Line(context, notes);
        var record = progress.Levels.GetValueOrDefault(level.Id);
        Line(context, record == null ? "尚无记录" : record.Completed ? "已完成" : "进行中");
        if (record?.BestSeconds is double best) Line(context, "最佳  " + FormatTime(best));
        if (record?.LastSeconds is double last) Line(context, "上次  " + FormatTime(last));
        if (record != null)
        {
            Line(context, $"尝试 {record.Attempts} · 检查点读取 {record.CheckpointUses}");
            if (record.LastPlayedUtcTicks > 0 && record.LastPlayedUtcTicks <= DateTime.MaxValue.Ticks)
                Line(context, "最近游玩  " + new DateTime(record.LastPlayedUtcTicks, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm") + " UTC");
        }
        if (!GameCatalog.CanEnter(level, progress)) Line(context, "尚未开放");
    }

    private void OpenLevelRecords(GameContext context)
    {
        ResetLibraryMenu();
        levelRecordCategory = levelRecordChapter = "";
        levelRecordFilter = LibraryRecordFilter.Recent; levelRecordStatus = LibraryRecordStatus.All;
        ShowLevelRecords(context);
    }

    private void ShowLevelRecords(GameContext context, int requestedPage = 0)
    {
        screen = Screen.LevelRecords; BeginOverlay(context, "关卡记录");
        var results = LibraryRecords.Query(Index.Rows, progress, Atlas, levelRecordFilter, levelRecordStatus,
            levelRecordCategory, levelRecordChapter).ToArray();
        RefreshLibraryMenu(true, results);
        const int size = 10;
        int pages = Math.Max(1, (results.Length + size - 1) / size);
        levelRecordPage = Math.Clamp(requestedPage, 0, pages - 1);
        Line(context, $"第 {levelRecordPage + 1}/{pages} 页 · {results.Length} 项");
        foreach (var row in results.Skip(levelRecordPage * size).Take(size))
            Button(context, RowName(row), () => ShowLevelRecordDetail(context, row));
        Button(context, "范围 " + levelRecordFilter, () =>
        { levelRecordFilter = (LibraryRecordFilter)(((int)levelRecordFilter + 1) % 3); ShowLevelRecords(context); });
        Button(context, "状态 " + levelRecordStatus, () =>
        { levelRecordStatus = (LibraryRecordStatus)(((int)levelRecordStatus + 1) % 3); ShowLevelRecords(context); });
        if (levelRecordPage > 0) Button(context, "上一页", () => ShowLevelRecords(context, levelRecordPage - 1));
        if (levelRecordPage + 1 < pages) Button(context, "下一页", () => ShowLevelRecords(context, levelRecordPage + 1));
        if (player == null && current == null) Button(context, "导入 Unity 进度", () => BeginUnityProgressImport(context, null));
        Button(context, "返回", () => CloseLibrary(context));
    }

    private void ShowLevelRecordDetail(GameContext context, AtlasRow row)
    {
        if (row.Level is not { } level) return;
        screen = Screen.LevelRecordDetail; BeginOverlay(context, RowName(row));
        AddLevelInfo(context, level);
        Button(context, Atlas.Get(row.Id)?.Favorite == true ? "取消收藏" : "收藏", () =>
        { ChangeAtlasState(context, () => Atlas.ToggleFavorite(row.Id)); ShowLevelRecordDetail(context, row); });
        if (GameCatalog.CanEnter(level, progress)) Button(context, "开始关卡", () => Request(context, level.Id));
        Button(context, "返回", () => ShowLevelRecords(context, levelRecordPage));
    }
}
