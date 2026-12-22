using System.Numerics;

namespace LUO.Game.Gameplay;

public enum CatalogHitKind { Search, Category, Level, Footer, Preview }
public readonly record struct CatalogPointerHit(CatalogHitKind Kind, int Index, bool Enabled = true);
public sealed record CatalogRowLayout(CatalogFocusRegion Region, int Index, Vector4 Bounds, Vector4 Clip,
    Vector4 LabelRect, Vector4? ValueRect, string Label, string? Value, bool Selected, bool Focused, bool CanEnter);
public sealed record CatalogFooterLayout(CatalogFooterAction Action, int Index, Vector4 Bounds, Vector4 LabelRect,
    Vector4? KeyRect, string Label, string? Key, float FontSize, bool Enabled, bool Focused);
public sealed record CatalogBrowserView(IReadOnlyList<CatalogRowLayout> Categories,
    IReadOnlyList<CatalogRowLayout> Levels, IReadOnlyList<CatalogFooterLayout> Footer,
    string Search, string SearchPlaceholder, string PreviewTitle, string PreviewBody)
{
    public CatalogPreviewLayout Preview { get; init; } = CatalogPreviewLayout.Create(false, false);

    // All rectangles are in 1672 × 941 design pixels with a top-left origin.
    public static readonly Vector4 CategoryViewport = new(75, 244, 355, 514);
    public static readonly Vector4 SearchRect = new(463, 238, 550, 54);
    public static readonly Vector4 LevelViewport = new(463, 306, 550, 450);
    public static readonly Vector4 PreviewRect = new(1050, 244, 559.5f, 420);
    public static readonly Vector4 FooterRect = new(64, 847, 1548, 62);

    private static bool Contains(Vector4 r, Vector2 p) =>
        p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Z && p.Y < r.Y + r.W;

    public CatalogPointerHit? HitTest(Vector2 pointer, int width, int height)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(pointer.X) || !float.IsFinite(pointer.Y) ||
            pointer.X < 0 || pointer.Y < 0 || pointer.X >= 1 || pointer.Y >= 1) return null;
        Vector4 stage = MenuArtwork.FitStage(width, height);
        if (!Contains(stage, pointer)) return null;
        Vector2 p = new((pointer.X - stage.X) / stage.Z * MenuArtwork.DesignWidth,
            (pointer.Y - stage.Y) / stage.W * MenuArtwork.DesignHeight);
        if (Contains(SearchRect, p)) return new(CatalogHitKind.Search, 0);
        foreach (var row in Categories)
            if (Contains(row.Clip, p)) return new(CatalogHitKind.Category, row.Index);
        foreach (var row in Levels)
            if (Contains(row.Clip, p)) return new(CatalogHitKind.Level, row.Index);
        foreach (var item in Footer)
            if (Contains(item.Bounds, p)) return new(CatalogHitKind.Footer, item.Index, item.Enabled);
        if (Contains(PreviewRect, p)) return new(CatalogHitKind.Preview, 0);
        return null;
    }
}

public sealed partial class CatalogBrowser
{
    private static Vector4 Clip(Vector4 r, Vector4 clip)
    {
        float x = MathF.Max(r.X, clip.X), y = MathF.Max(r.Y, clip.Y);
        float right = MathF.Min(r.X + r.Z, clip.X + clip.Z);
        float bottom = MathF.Min(r.Y + r.W, clip.Y + clip.W);
        return new(x, y, MathF.Max(0, right - x), MathF.Max(0, bottom - y));
    }

    private string FooterLabel(CatalogFooterAction action, bool favorite) => action switch
    {
        CatalogFooterAction.Back => english ? "Back" : "返回",
        CatalogFooterAction.ToggleSource => Legacy
            ? english ? "Render catalog" : "渲染目录"
            : english ? "Legacy catalog" : "原有目录",
        CatalogFooterAction.PreviousPage => english ? "Previous" : "上一页",
        CatalogFooterAction.PageIndicator => (Page + 1) + "/" + PageCount,
        CatalogFooterAction.NextPage => english ? "Next" : "下一页",
        CatalogFooterAction.Favorite => favorite ? english ? "Unfavorite" : "取消收藏" : english ? "Favorite" : "收藏",
        CatalogFooterAction.EntrySettings => english ? "Entry settings" : "进入设置",
        CatalogFooterAction.Start => english ? "Start" : "开始游戏",
        _ => ""
    };

    // The host clips row drawing to Clip. Bounds and text rectangles retain
    // their full positions so partially visible rows do not shift their text.
    public CatalogBrowserView BuildLayout(Func<CatalogEntry, bool> canEnter, bool favorite,
        Func<string, float, float> measure, Func<CatalogEntry, string>? unavailableReason = null)
    {
        ArgumentNullException.ThrowIfNull(canEnter);
        ArgumentNullException.ThrowIfNull(measure);
        List<CatalogRowLayout> categories = [], levels = [];
        static Vector4 Bounds(Vector4 viewport, float offset, int i) =>
            new(viewport.X, viewport.Y + i * RowHeight - offset, viewport.Z, RowHeight);
        for (int i = 0; i < Categories.Count; i++)
        {
            var entry = Categories[i];
            var r = Bounds(CatalogBrowserView.CategoryViewport, CategoryOffset, i);
            var clip = Clip(r, CatalogBrowserView.CategoryViewport);
            if (clip.W <= 0) continue;
            categories.Add(new(CatalogFocusRegion.Categories, i, r, clip,
                new(r.X + 12, r.Y, 335, 46), null, $"{i + 1:00}  {Name(entry)}", null,
                Category?.Id == entry.Id, FocusRegion == CatalogFocusRegion.Categories && FocusIndex == i, true));
        }
        for (int i = 0; i < Visible.Count; i++)
        {
            var entry = Visible[i].Level;
            var r = Bounds(CatalogBrowserView.LevelViewport, LevelOffset, i);
            var clip = Clip(r, CatalogBrowserView.LevelViewport);
            if (clip.W <= 0) continue;
            bool ready = canEnter(entry);
            string value = ready ? english ? "Ready" : "可进入" :
                !entry.Playable || string.IsNullOrWhiteSpace(entry.ScenePath)
                    ? english ? "No map" : "未配置" : english ? "Locked" : "已锁定";
            levels.Add(new(CatalogFocusRegion.Levels, i, r, clip,
                new(r.X + 12, r.Y, 425, 46), new(r.X + 440, r.Y, 105, 46),
                entry.Number + "  " + Name(entry), value, Selected?.Level.Id == entry.Id,
                FocusRegion == CatalogFocusRegion.Levels && FocusIndex == i, ready));
        }

        var actions = FooterActions(Selected != null && canEnter(Selected.Level));
        List<CatalogFooterLayout> footer = [];
        float next = 0;
        for (int i = 0; i < actions.Count; i++)
        {
            var item = actions[i];
            string label = FooterLabel(item.Action, favorite);
            bool accent = item.Action == CatalogFooterAction.Start;
            string? key = item.Action == CatalogFooterAction.Back ? "ESC" : accent ? "Enter" : null;
            float font = accent ? 28 : 22, keyWidth = key == "ESC" ? 60 : key == "Enter" ? 58 : 0;
            float textWidth = measure(label, font);
            if (!float.IsFinite(textWidth) || textWidth < 0) throw new InvalidDataException("Invalid catalog font width.");
            float w = MathF.Ceiling(textWidth) + 4 + (keyWidth > 0 ? keyWidth + 14 : 0);
            bool right = i > 0 && i == actions.Count - 1;
            float x = CatalogBrowserView.FooterRect.X + (right ? 1546 - w : next);
            float y = CatalogBrowserView.FooterRect.Y;
            Vector4 bounds = new(x, y, w, 62);
            Vector4? keyRect = keyWidth > 0 ? new(x + (right ? w - keyWidth : 0), y + 16, keyWidth, 30) : null;
            Vector4 labelRect = keyWidth == 0 ? bounds : right
                ? new(x, y - 2, w - keyWidth - 14, 62)
                : new(x + keyWidth + 14 + (key == "ESC" ? 1 : 0), y - 2,
                    w - keyWidth - 14 - (key == "ESC" ? 1 : 0), 62);
            footer.Add(new(item.Action, i, bounds, labelRect, keyRect, label, key, font, item.Enabled,
                FocusRegion == CatalogFocusRegion.Footer && FocusIndex == i));
            if (!right) next = i == 0 ? MathF.Max(179, next + w + 24) : next + w + 36;
        }
        string title = "", body = "";
        bool placeholder = false;
        if (Selected?.Level is { } selected)
        {
            title = selected.Number + "  " + Name(selected);
            string description = english && !string.IsNullOrWhiteSpace(selected.DescriptionEn)
                ? selected.DescriptionEn : selected.DescriptionZh;
            string notes = english && !string.IsNullOrWhiteSpace(selected.TechnicalNotesEn)
                ? selected.TechnicalNotesEn : selected.TechnicalNotesZh;
            placeholder = canEnter(selected);
            string reason = placeholder ? "" : unavailableReason?.Invoke(selected) ??
                (english ? "Unavailable." : "暂不可进入。");
            body = description + (string.IsNullOrEmpty(reason) ? "" : "\n\n" + reason) +
                (string.IsNullOrEmpty(notes) ? "" : "\n\n" + notes);
        }
        else
        {
            title = english ? "No matching levels" : "没有匹配的关卡";
            body = english ? "Try another category or search." : "尝试其他分类或搜索词。";
        }
        return new(categories, levels, footer, Search, english ? "Search all levels" : "搜索全部关卡", title, body)
        {
            Preview = CatalogPreviewLayout.Create(placeholder, english)
        };
    }
}
