namespace LUO.Game.Gameplay;

public enum CatalogFocusRegion { Categories = 1, Levels = 2, Footer = 3 }
public enum CatalogFooterAction { Back, ToggleSource, PreviousPage, PageIndicator, NextPage, Favorite, EntrySettings, Start }
public readonly record struct CatalogFooterItem(CatalogFooterAction Action, bool Enabled);

public sealed partial class CatalogBrowser
{
    public const float RowHeight = 48, CategoryViewportHeight = 514, LevelViewportHeight = 450;
    public CatalogFocusRegion FocusRegion { get; private set; } = CatalogFocusRegion.Levels;
    public int FocusIndex { get; private set; }
    public float CategoryOffset { get; private set; }
    public float LevelOffset { get; private set; }

    public IReadOnlyList<CatalogFooterItem> FooterActions(bool canEnter)
    {
        List<CatalogFooterItem> actions =
        [
            new(CatalogFooterAction.Back, true), new(CatalogFooterAction.ToggleSource, true)
        ];
        if (PageCount > 1)
        {
            actions.Add(new(CatalogFooterAction.PreviousPage, Page > 0));
            actions.Add(new(CatalogFooterAction.PageIndicator, false));
            actions.Add(new(CatalogFooterAction.NextPage, Page + 1 < PageCount));
        }
        if (Selected != null) actions.Add(new(CatalogFooterAction.Favorite, true));
        actions.Add(new(CatalogFooterAction.EntrySettings, Selected != null && canEnter));
        actions.Add(new(CatalogFooterAction.Start, Selected != null && canEnter));
        return actions;
    }

    private int Count(CatalogFocusRegion region) => region switch
    {
        CatalogFocusRegion.Categories => Categories.Count,
        CatalogFocusRegion.Levels => Visible.Count,
        CatalogFocusRegion.Footer => FooterActions(false).Count,
        _ => 0
    };

    private static float LimitOffset(float offset, int count, float viewport) =>
        Math.Clamp(offset, 0, MathF.Max(0, count * RowHeight - viewport));

    private static float Reveal(float offset, int index, int count, float viewport)
    {
        if (index < 0 || index >= count) return LimitOffset(offset, count, viewport);
        float top = index * RowHeight;
        if (top < offset) offset = top;
        else if (top + RowHeight > offset + viewport) offset = top + RowHeight - viewport;
        return LimitOffset(offset, count, viewport);
    }

    private void ResetNavigation()
    {
        FocusRegion = CatalogFocusRegion.Levels;
        FocusIndex = 0;
        CategoryOffset = LevelOffset = 0;
    }

    private void RevealSelection()
    {
        int category = Category == null ? -1 : Categories.ToList().FindIndex(e => e.Id == Category.Id);
        int level = Selected == null ? -1 : Visible.ToList().FindIndex(r => r.Level.Id == Selected.Level.Id);
        CategoryOffset = Reveal(CategoryOffset, category, Categories.Count, CategoryViewportHeight);
        LevelOffset = Reveal(LevelOffset, level, Visible.Count, LevelViewportHeight);
        FocusIndex = Math.Clamp(FocusIndex, 0, Math.Max(0, Count(FocusRegion) - 1));
    }

    // Pointer entry changes keyboard focus. Activation remains a separate operation.
    public bool Focus(CatalogFocusRegion region, int index)
    {
        if (index < 0 || index >= Count(region)) return false;
        FocusRegion = region;
        FocusIndex = index;
        return true;
    }

    public void CycleFocus(bool reverse = false)
    {
        int direction = reverse ? -1 : 1;
        int region = (int)FocusRegion;
        for (int i = 0; i < 3; i++)
        {
            region = (region - 1 + direction + 3) % 3 + 1;
            var candidate = (CatalogFocusRegion)region;
            if (Count(candidate) == 0) continue;
            FocusRegion = candidate;
            FocusIndex = candidate == CatalogFocusRegion.Categories && Category != null
                ? Math.Max(0, Categories.ToList().FindIndex(c => c.Id == Category.Id)) : 0;
            return;
        }
    }

    // Vertical navigation previews categories and levels immediately.
    public bool MoveFocus(int direction, bool horizontal = false)
    {
        if (direction == 0 || horizontal && FocusRegion != CatalogFocusRegion.Categories) return false;
        int count = Count(FocusRegion);
        if (count == 0) return false;
        int index = (FocusIndex + (direction > 0 ? 1 : count - 1)) % count;
        if (FocusRegion == CatalogFocusRegion.Categories)
        {
            string id = Categories[index].Id;
            SelectCategory(id);
            FocusIndex = index;
            CategoryOffset = Reveal(CategoryOffset, index, Categories.Count, CategoryViewportHeight);
        }
        else if (FocusRegion == CatalogFocusRegion.Levels)
        {
            SelectLevel(Visible[index].Level.Id);
            FocusIndex = index;
            LevelOffset = LimitOffset(index * RowHeight + RowHeight / 2 - LevelViewportHeight / 2,
                Visible.Count, LevelViewportHeight);
        }
        else FocusIndex = index;
        return true;
    }

    public CatalogFooterItem? ActivateFocused(bool canEnter)
    {
        if (FocusRegion == CatalogFocusRegion.Categories && FocusIndex < Categories.Count)
            SelectCategory(Categories[FocusIndex].Id);
        else if (FocusRegion == CatalogFocusRegion.Levels && FocusIndex < Visible.Count)
            SelectLevel(Visible[FocusIndex].Level.Id);
        else if (FocusRegion == CatalogFocusRegion.Footer)
        {
            var actions = FooterActions(canEnter);
            if (FocusIndex < actions.Count && actions[FocusIndex].Enabled) return actions[FocusIndex];
        }
        return null;
    }

    public void SetScroll(CatalogFocusRegion region, float offset)
    {
        if (!float.IsFinite(offset)) return;
        if (region == CatalogFocusRegion.Categories)
            CategoryOffset = LimitOffset(offset, Categories.Count, CategoryViewportHeight);
        else if (region == CatalogFocusRegion.Levels)
            LevelOffset = LimitOffset(offset, Visible.Count, LevelViewportHeight);
    }
}
