using System.Numerics;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class CatalogBrowserSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("catalog browser groups, search, selection and pages", () =>
        {
            List<CatalogEntry> entries =
            [
                new() { Id = "a", Kind = "category", SortOrder = 2, NameEn = "Alpha", NameZh = "甲" },
                new() { Id = "b", Kind = "category", SortOrder = 1, NameEn = "Beta", NameZh = "乙" },
                new() { Id = "ca", Kind = "chapter", ParentId = "a" },
                new() { Id = "cb", Kind = "chapter", ParentId = "b" },
                new() { Id = "old", Kind = "level", ParentId = "ca", NameEn = "Legacy" }
            ];
            for (int i = 0; i < 120; i++)
                entries.Add(new()
                {
                    Id = "render.level." + i.ToString("000"), Kind = "level", ParentId = i < 60 ? "cb" : "ca",
                    Number = i.ToString("000"), SortOrder = i, NameEn = "Level " + i, NameZh = "关卡 " + i,
                    Aliases = ["shared"]
                });
            var browser = new CatalogBrowser(entries);
            browser.Open(true);
            Check(browser.Categories.Select(c => c.Id).SequenceEqual(new[] { "b", "a" }) &&
                browser.Category?.Id == "b" && browser.MatchCount == 60 && browser.PageCount == 2 &&
                browser.Visible.Count == 50 && browser.Selected?.Level.Id == "render.level.000", "initial category");
            Check(browser.SelectPage(1) && browser.Visible.Count == 10 &&
                browser.Selected?.Level.Id == "render.level.050" && !browser.SelectPage(2), "page selection");
            Check(browser.SelectCategory("a") && browser.Page == 0 && browser.Search == "" &&
                browser.Selected?.Level.Id == "render.level.060" && !browser.SelectCategory("missing"), "category selection");
            browser.SetSearch("  SHARED  ");
            Check(browser.MatchCount == 120 && browser.PageCount == 3 && browser.SelectPage(1), "global alias search");
            Check(browser.SelectLevel("render.level.065") && browser.Category?.Id == "a" &&
                browser.Selected?.Level.Id == "render.level.065" && !browser.SelectLevel("render.level.119"),
                "selection updates category");
            browser.SetSearch("no result");
            Check(browser.Visible.Count == 0 && browser.Selected == null && browser.PageCount == 1, "empty search");
            browser.ToggleSource();
            Check(browser.Legacy && browser.Search == "" && browser.MatchCount == 1 &&
                browser.Selected?.Level.Id == "old", "legacy source");
            Check(browser.OpenAt("render.level.119", true) && browser.Category?.Id == "a" && browser.Page == 1 &&
                browser.Selected?.Level.Id == "render.level.119", "open at later page");
            Check(browser.OpenAt("old", false) && browser.Legacy && browser.Selected?.Level.Id == "old" &&
                !browser.OpenAt("missing", false), "open legacy and reject missing");
            browser.Open(false);
            browser.SetSearch("甲");
            Check(!browser.Legacy && browser.MatchCount == 60 && browser.Category?.Id == "a", "localized search");
        });

        run("catalog browser keyboard focus and scroll", () =>
        {
            List<CatalogEntry> entries = [];
            for (int c = 0; c < 12; c++)
            {
                string category = "c" + c, chapter = "ch" + c;
                entries.Add(new() { Id = category, Kind = "category", SortOrder = c });
                entries.Add(new() { Id = chapter, Kind = "chapter", ParentId = category });
                for (int l = 0; l < 15; l++)
                    entries.Add(new() { Id = $"render.level.{c}.{l}", Kind = "level", ParentId = chapter,
                        SortOrder = l, Aliases = ["shared"] });
            }
            var browser = new CatalogBrowser(entries);
            browser.Open(false);
            Check(browser.FocusRegion == CatalogFocusRegion.Levels && browser.FocusIndex == 0, "initial focus");
            Check(browser.MoveFocus(-1) && browser.FocusIndex == 14 && browser.LevelOffset == 270 &&
                browser.Selected?.Level.Id == "render.level.0.14", "level wrap and scroll");
            Check(browser.MoveFocus(1) && browser.FocusIndex == 0 && browser.LevelOffset == 0 &&
                !browser.MoveFocus(1, horizontal: true), "level navigation");
            browser.CycleFocus(reverse: true);
            Check(browser.FocusRegion == CatalogFocusRegion.Categories && browser.MoveFocus(-1, horizontal: true) &&
                browser.Category?.Id == "c11" && browser.CategoryOffset == 62, "category wrap and reveal");
            browser.CycleFocus(reverse: true);
            Check(browser.FocusRegion == CatalogFocusRegion.Footer && browser.FocusIndex == 0, "footer tab");
            var footer = browser.FooterActions(false);
            int disabled = footer.ToList().FindIndex(a => a.Action == CatalogFooterAction.Start);
            Check(browser.Focus(CatalogFocusRegion.Footer, disabled) && browser.ActivateFocused(false) == null &&
                browser.ActivateFocused(true)?.Action == CatalogFooterAction.Start, "disabled footer action");
            browser.SetScroll(CatalogFocusRegion.Categories, float.PositiveInfinity);
            Check(browser.CategoryOffset == 62, "nonfinite scroll ignored");
            browser.SetScroll(CatalogFocusRegion.Categories, -100);
            Check(browser.CategoryOffset == 0, "scroll clamp");
            browser.Focus(CatalogFocusRegion.Levels, 5);
            Check(browser.Selected?.Level.Id == "render.level.11.0", "pointer focus does not activate");
            browser.ActivateFocused(false);
            Check(browser.Selected?.Level.Id == "render.level.11.5", "confirm focused level");
            browser.MoveFocus(1);
            Check(browser.FocusIndex == 6 && browser.LevelOffset == 87, "center selected level");
            browser.SetSearch("shared");
            Check(browser.PageCount == 4 && browser.FooterActions(false).Any(a =>
                a.Action == CatalogFooterAction.PageIndicator && !a.Enabled), "paged footer");
        });

        run("catalog layout clips rows and hit tests fitted viewports", () =>
        {
            List<CatalogEntry> entries = [
                new() { Id = "c", Kind = "category", NameEn = "Category" },
                new() { Id = "ch", Kind = "chapter", ParentId = "c" }];
            for (int i = 0; i < 30; i++)
                entries.Add(new() { Id = "render.level." + i, Kind = "level", ParentId = "ch", SortOrder = i,
                    Number = i.ToString("00"), NameEn = "Level " + i, Playable = i != 1, ScenePath = "scene" });
            var browser = new CatalogBrowser(entries); browser.Open(true);
            browser.SetScroll(CatalogFocusRegion.Levels, 30);
            var view = browser.BuildLayout(e => e.Playable, false, (s, size) => s.Length * size * .5f);
            var first = view.Levels[0];
            Check(first.Index == 0 && first.Bounds.Y == 276 && first.Clip.Y == 306 && first.Clip.W == 18 &&
                view.Levels[1].Value == "No map" && view.Levels[1].CanEnter == false, "clipped row and status");
            Check(view.Footer[^1].Action == CatalogFooterAction.Start &&
                MathF.Abs(view.Footer[^1].Bounds.X + view.Footer[^1].Bounds.Z - 1610) < .01f &&
                view.Footer[0].Key == "ESC" && view.Footer[^1].Key == "Enter", "footer placement");
            foreach (var (w, h) in new[] { (1920, 1080), (800, 600), (2560, 1080) })
            {
                Vector2 Pointer(float x, float y)
                {
                    var stage = MenuArtwork.FitStage(w, h);
                    return new(stage.X + x / MenuArtwork.DesignWidth * stage.Z,
                        stage.Y + y / MenuArtwork.DesignHeight * stage.W);
                }
                Check(view.HitTest(Pointer(470, 310), w, h) == new CatalogPointerHit(CatalogHitKind.Level, 0) &&
                    view.HitTest(Pointer(470, 300), w, h) == null, "row clipping hit");
                Check(view.HitTest(Pointer(500, 250), w, h)?.Kind == CatalogHitKind.Search &&
                    view.HitTest(Pointer(1060, 250), w, h)?.Kind == CatalogHitKind.Preview &&
                    view.HitTest(new(float.NaN, 0), w, h) == null && view.HitTest(new(0, 0), w, h) == null,
                    "search, preview and letterbox");
                var footer = view.Footer[^1];
                var hit = view.HitTest(Pointer(footer.Bounds.X + 1, footer.Bounds.Y + 1), w, h);
                Check(hit?.Kind == CatalogHitKind.Footer && hit?.Index == footer.Index && hit.Value.Enabled, "footer hit");
            }
            bool rejected = false;
            try { browser.BuildLayout(_ => true, false, (_, _) => float.NaN); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "invalid font metrics");
            browser.SetSearch("missing");
            view = browser.BuildLayout(_ => false, false, (s, size) => s.Length * size);
            Check(view.Levels.Count == 0 && !view.Footer[^1].Enabled && view.PreviewTitle == "No matching levels", "empty view");
        });

        run("catalog preview placeholder and availability reasons", () =>
        {
            List<CatalogEntry> entries =
            [
                new() { Id = "c", Kind = "category" },
                new() { Id = "ch", Kind = "chapter", ParentId = "c" },
                new() { Id = "render.level.a", Kind = "level", ParentId = "ch", Playable = true,
                    ScenePath = "scene", DescriptionZh = "描述", TechnicalNotesZh = "备注" },
                new() { Id = "render.level.b", Kind = "level", ParentId = "ch", SortOrder = 1,
                    DescriptionZh = "另一个", TechnicalNotesZh = "说明" }
            ];
            var browser = new CatalogBrowser(entries); browser.Open(false);
            CatalogBrowserView Build() => browser.BuildLayout(e => e.Playable, false,
                (s, size) => s.Length * size, e => GameCatalog.UnavailableReason(e, new(), false));
            var view = Build();
            Check(view.Preview.ShowPlaceholder && view.Preview.PlaceholderText == "预览图未配置" &&
                view.Preview.Corners.Count == 8 && view.Preview.ImageBounds == new Vector4(1050, 244, 559.5f, 323.25f) &&
                view.Preview.TitleBounds == new Vector4(1053.75f, 586, 552, 36) &&
                view.Preview.BodyClip == new Vector4(1053.75f, 622, 552, 55.5f) &&
                view.PreviewBody == "描述\n\n备注", "available preview layout");
            Check(browser.SelectLevel("render.level.b"), "select unavailable level");
            view = Build();
            Check(!view.Preview.ShowPlaceholder && view.Preview.Corners.Count == 0 &&
                view.Preview.TitleBounds.Y == 251.5f && view.Preview.BodyClip.W == 390 &&
                view.PreviewBody == "另一个\n\n地图未配置。\n\n说明", "unavailable preview layout");
            var progress = new GameProgress();
            var level = new CatalogEntry { Kind = "level", Status = 0, Playable = true, ScenePath = "scene",
                Prerequisites = ["first"] };
            Check(GameCatalog.UnavailableReason(level, progress, true) == "Complete prerequisite first first.",
                "prerequisite reason");
            progress.CompletedIds.Add("first");
            Check(GameCatalog.UnavailableReason(level, progress, true) == "", "unlocked has no reason");
            level.ParentId = "missing";
            Check(GameCatalog.UnavailableReason(level, progress, true) == "Parent content is locked.", "parent reason");
            level.Status = 1;
            Check(GameCatalog.UnavailableReason(level, progress, true) == "In development.", "development reason");
            level.Status = 2;
            Check(GameCatalog.UnavailableReason(level, progress, true) == "Not published yet.", "publication reason");
        });

        run("catalog browser uses the exported catalog source groups", () =>
        {
            var browser = new CatalogBrowser();
            browser.Open(false);
            int render = GameCatalog.Entries.Count(e => e.Kind == "level" && e.Id.StartsWith("render.level.", StringComparison.Ordinal));
            int legacy = GameCatalog.Entries.Count(e => e.Kind == "level" && !e.Id.StartsWith("render.level.", StringComparison.Ordinal));
            Check(render == 847 && legacy == 4 && browser.Visible.All(r => r.Level.Id.StartsWith("render.level.", StringComparison.Ordinal)),
                "render catalog source");
            browser.ToggleSource();
            int found = 0;
            foreach (var category in browser.Categories.ToArray())
            {
                Check(browser.SelectCategory(category.Id), "legacy category");
                found += browser.MatchCount;
            }
            Check(found == legacy, "legacy catalog coverage");
        });

        run("engine demo is separate and available only when requested", () =>
        {
            var browser = new CatalogBrowser(false);
            browser.Open(false); browser.SetSearch("传送门实验场");
            Check(browser.Selected == null, "unregistered demo hidden");
            browser = new CatalogBrowser(true);
            browser.Open(false); browser.SetSearch("传送门实验场");
            Check(browser.Selected?.Level.Id == LuoGameModule.PortalLabLevel &&
                GameCatalog.CanEnter(browser.Selected.Level, new GameProgress()) &&
                browser.Category?.Id == "demo.category", "demo searchable and enterable");
            Check(browser.OpenAt(LuoGameModule.PortalLabLevel, false) && !browser.Legacy &&
                !GameCatalog.Entries.Any(e => e.Id == LuoGameModule.PortalLabLevel), "Unity catalog unchanged");
        });
    }
}
