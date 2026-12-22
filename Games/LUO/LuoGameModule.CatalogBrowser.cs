using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    public CatalogBrowser Browser { get; private set; } = new();
    public bool IsCatalogBrowserOpen => screen == Screen.CatalogBrowser;
    public bool IsHomeMenuOpen => screen == Screen.Main;
    public IReadOnlyList<CatalogFooterItem> CatalogFooter => Browser.FooterActions(BrowserCanEnter);

    public CatalogBrowserView? BuildCatalogBrowserView(Func<string, float, float> measure)
    {
        if (!IsCatalogBrowserOpen) return null;
        bool favorite = Browser.Selected is { } row && Atlas.Get(row.Level.Id)?.Favorite == true;
        return Browser.BuildLayout(level => GameCatalog.CanEnter(level, progress), favorite, measure,
            level => GameCatalog.UnavailableReason(level, progress, English));
    }
    private bool entrySettingsReturnToBrowser, entrySettingsReturnToPause;
    private AtlasRow? catalogAtlasReturn;

    private void OpenCatalogBrowser(GameContext context)
    {
        catalogAtlasReturn = null; libraryCatalogReturn = false;
        // The approved Unity chapter browser resets to the render catalog on each opening.
        Browser.Open(English);
        ShowCatalogBrowser(context);
    }

    private bool BrowserCanEnter => Browser.Selected is { } row && GameCatalog.CanEnter(row.Level, progress);

    // The sidebar is also a fallback until the host provides the three-pane screen.
    private void ShowCatalogBrowser(GameContext context)
    {
        screen = Screen.CatalogBrowser;
        BeginOverlay(context, "关卡选择");
        Line(context, Browser.Legacy ? (English ? "Legacy catalog" : "原有目录") :
            (English ? "Render catalog" : "渲染目录"));
        foreach (var category in Browser.Categories)
        {
            string label = (Browser.Category?.Id == category.Id ? "✓ " : "") + "分类 " + CatalogLabel(category);
            Button(context, label, () =>
            {
                if (Browser.SelectCategory(category.Id)) ShowCatalogBrowser(context);
            });
        }
        foreach (var row in Browser.Visible)
        {
            string label = (Browser.Selected?.Level.Id == row.Level.Id ? "✓ " : "") + "选择 " + CatalogLabel(row.Level);
            Button(context, label, () =>
            {
                if (Browser.SelectLevel(row.Level.Id)) ShowCatalogBrowser(context);
            });
        }
        if (Browser.Selected is { } selected)
        {
            Line(context, CatalogLabel(selected.Level));
            AddLevelInfo(context, selected.Level);
        }
        var footer = Browser.FooterActions(BrowserCanEnter);
        for (int i = 0; i < footer.Count; i++)
        {
            var item = footer[i];
            if (item.Action == CatalogFooterAction.PageIndicator)
            {
                Line(context, English ? $"Page {Browser.Page + 1}/{Browser.PageCount} · {Browser.MatchCount} items" :
                    $"第 {Browser.Page + 1}/{Browser.PageCount} 页 · {Browser.MatchCount} 项");
                continue;
            }
            if (!item.Enabled) continue;
            string label = item.Action switch
            {
                CatalogFooterAction.Back => "返回",
                CatalogFooterAction.ToggleSource => Browser.Legacy ? "渲染目录" : "原有目录",
                CatalogFooterAction.PreviousPage => "上一页",
                CatalogFooterAction.NextPage => "下一页",
                CatalogFooterAction.Favorite => Browser.Selected is { } row && Atlas.Get(row.Level.Id)?.Favorite == true ? "取消收藏" : "收藏",
                CatalogFooterAction.EntrySettings => "进入设置",
                CatalogFooterAction.Start => "开始",
                _ => ""
            };
            var action = item.Action;
            int index = i;
            Button(context, label, () =>
            {
                Browser.Focus(CatalogFocusRegion.Footer, index);
                ExecuteCatalogAction(context, action);
            });
        }
    }

    public bool SearchCatalog(GameContext context, string query)
    {
        if (!IsCatalogBrowserOpen) return false;
        Browser.SetSearch(query);
        ShowCatalogBrowser(context);
        return true;
    }

    public bool CycleCatalogFocus(GameContext context, bool reverse = false)
    {
        if (!IsCatalogBrowserOpen) return false;
        Browser.CycleFocus(reverse);
        ShowCatalogBrowser(context);
        return true;
    }

    public bool MoveCatalogFocus(GameContext context, int direction, bool horizontal = false)
    {
        if (!IsCatalogBrowserOpen || !Browser.MoveFocus(direction, horizontal)) return false;
        ShowCatalogBrowser(context);
        return true;
    }

    public bool ActivateCatalogFocus(GameContext context)
    {
        if (!IsCatalogBrowserOpen) return false;
        var action = Browser.ActivateFocused(BrowserCanEnter);
        if (Browser.FocusRegion == CatalogFocusRegion.Footer && action == null) return false;
        if (Browser.FocusRegion == CatalogFocusRegion.Categories && Browser.Categories.Count == 0 ||
            Browser.FocusRegion == CatalogFocusRegion.Levels && Browser.Visible.Count == 0) return false;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        if (action is { } item) return ExecuteCatalogAction(context, item.Action);
        ShowCatalogBrowser(context);
        return true;
    }

    private bool ExecuteCatalogAction(GameContext context, CatalogFooterAction action)
    {
        if (!IsCatalogBrowserOpen || !Browser.FooterActions(BrowserCanEnter).Any(a => a.Action == action && a.Enabled))
            return false;
        switch (action)
        {
            case CatalogFooterAction.Back:
                CloseCatalogBrowser(context);
                return true;
            case CatalogFooterAction.ToggleSource:
                Browser.ToggleSource();
                break;
            case CatalogFooterAction.PreviousPage:
                Browser.SelectPage(Browser.Page - 1);
                break;
            case CatalogFooterAction.NextPage:
                Browser.SelectPage(Browser.Page + 1);
                break;
            case CatalogFooterAction.Favorite when Browser.Selected is { } favorite:
                ChangeAtlasState(context, () => Atlas.ToggleFavorite(favorite.Level.Id));
                break;
            case CatalogFooterAction.EntrySettings when Browser.Selected is { } entry:
                entrySettingsReturnToBrowser = true; entrySettingsReturnToPause = false;
                ShowEntrySettings(context, entry.Level, LevelSessionPolicy.Normalize(entry.Level, null));
                return true;
            case CatalogFooterAction.Start when Browser.Selected is { } start:
                Request(context, start.Level.Id);
                return true;
            default:
                return false;
        }
        ShowCatalogBrowser(context);
        return true;
    }

    private void CloseCatalogBrowser(GameContext context)
    {
        if (libraryCatalogReturn) { ReturnFromLibraryCatalog(context); return; }
        if (catalogAtlasReturn is { } atlasRow)
        {
            catalogAtlasReturn = null;
            ShowAtlasDetail(context, atlasRow, false);
            return;
        }
        if (player == null) ShowMain(context);
        else if (finished) Request(context, MenuLevel);
        else ShowPause(context);
    }

    private void ReturnFromEntrySettings(GameContext context, CatalogEntry level)
    {
        if (entrySettingsReturnToPause)
        {
            entrySettingsReturnToPause = false;
            ShowPause(context);
        }
        else if (entrySettingsReturnToBrowser)
        {
            entrySettingsReturnToBrowser = false;
            ShowCatalogBrowser(context);
        }
        else ShowDetail(context, level);
    }
}
