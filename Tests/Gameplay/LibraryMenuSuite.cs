using System.Numerics;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

public static class LibraryMenuSuite
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(Action<string, Action> run)
    {
        run("library record filters preserve recent order and hierarchy", () =>
        {
            var rows = Enumerable.Range(0, 60).Select(i => new AtlasRow("l" + i, i.ToString(),
                i % 2 == 0 ? "a" : "b", 0, "", "", [],
                new CatalogEntry { Id = "l" + i, ParentId = i % 3 == 0 ? "c" : "d", Kind = "level" }, null)).ToArray();
            var progress = new GameProgress();
            var atlas = new AtlasState();
            for (int i = 0; i < rows.Length; i++)
            {
                progress.Level(rows[i].Id).LastPlayedUtcTicks = i + 1;
                if (i % 2 == 0) progress.CompletedIds.Add(rows[i].Id);
            }
            atlas.ToggleFavorite("l2"); atlas.ToggleFavorite("l59");
            var recent = LibraryRecords.Query(rows, progress, atlas, LibraryRecordFilter.Recent, LibraryRecordStatus.All).ToArray();
            Check(recent.Length == 50 && recent[0].Id == "l59" && recent[^1].Id == "l10", "recent limit and order");
            var filtered = LibraryRecords.Query(rows, progress, atlas, LibraryRecordFilter.All,
                LibraryRecordStatus.Completed, "a", "c").ToArray();
            Check(filtered.Length == 10 && filtered.All(r => r.CategoryId == "a" && r.Level!.ParentId == "c"),
                "category, chapter and completion");
            var favorites = LibraryRecords.Query(rows, progress, atlas, LibraryRecordFilter.Favorites,
                LibraryRecordStatus.InProgress).ToArray();
            Check(favorites.Length == 1 && favorites[0].Id == "l59", "favorite status");
        });
        run("library search, tabs and clipped rows use fitted coordinates", () =>
        {
            var items = Enumerable.Range(0, 30).Select(i => new SecondaryMenuItem(SecondaryMenuAction.None, "row " + i)).ToArray();
            var focus = new SecondaryMenuFocus(SecondaryMenuRegion.Rows, 29);
            float offset = SecondaryMenuView.EnsureRowVisible(29, items.Length, 0, true);
            var view = SecondaryMenuView.Create(SecondaryMenuKind.Atlas, "Atlas", "ATLAS", items,
                [new(SecondaryMenuAction.LibraryBack, "Back", Key: "ESC")], "", "", focus,
                (s, size) => s.Length * size / 2, offset, new("query", "Search", false)) with
            { Tabs = LibraryMenuTabs.Create(true, false, 1, focus, (s, size) => s.Length * 12) };
            Check(view.ListViewport == new Vector4(75, 306, 704, 450) && view.Rows[^1].Index == 29 &&
                view.Rows[^1].Focused && view.Tabs[1].Active, "search viewport and tabs");
            foreach (var (w, h) in new[] { (1672, 941), (1280, 960), (2560, 1080) })
            {
                var stage = MenuArtwork.FitStage(w, h);
                Vector2 Point(float x, float y) => new(stage.X + x / 1672 * stage.Z, stage.Y + y / 941 * stage.W);
                Check(view.HitTestFocus(Point(100, 250), w, h) == new SecondaryMenuFocus(SecondaryMenuRegion.Search, 0) &&
                    view.HitTestFocus(Point(350, 130), w, h) == new SecondaryMenuFocus(SecondaryMenuRegion.Tabs, 1) &&
                    view.HitTestFocus(Point(100, view.Rows[^1].Clip.Y + 1), w, h) == focus, "fitted hit testing");
            }
        });
    }
}
