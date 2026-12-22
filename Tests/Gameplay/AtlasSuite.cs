using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class AtlasSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("atlas sources, links, search and filters", () =>
        {
            var index = new AtlasIndex();
            Check(index.Rows.Count == GameCatalog.Entries.Count(e => e.Kind == "level") + 4, "row count");
            var topic = index.Find("atlas.topic.05.01");
            Check(topic?.Topic is { } article && article.RelatedLevelIds.Length == 2, "article export");
            foreach (var row in index.Rows.Where(r => r.Topic != null))
                foreach (string id in row.Topic!.RelatedLevelIds.Concat(row.Topic.RelatedEntryIds))
                    Check(index.Find(id) != null, "unresolved link " + id);
            var state = new AtlasState(); var progress = new GameProgress();
            Check(index.Query(AtlasFilter.All, state, progress, search: "points AND vectors").Single().Id == "atlas.topic.05.01",
                "English search");
            state.MarkViewed("atlas.topic.05.01", 100);
            state.ToggleFavorite("atlas.topic.05.01");
            progress.Level("test.coordinate.start").LastPlayedUtcTicks = 200;
            progress.CompletedIds.Add("test.coordinate.start");
            Check(index.Query(AtlasFilter.Recent, state, progress).Select(r => r.Id)
                .SequenceEqual(new[] { "test.coordinate.start", "atlas.topic.05.01" }), "recent order");
            Check(index.Query(AtlasFilter.Favorites, state, progress).Single().Id == "atlas.topic.05.01", "favorite");
            Check(!index.Query(AtlasFilter.Unfinished, state, progress).Any(r =>
                r.Id is "atlas.topic.05.01" or "test.coordinate.start"), "unfinished filter");
            var loaded = new AtlasState(state.Snapshot());
            Check(loaded.Get("ATLAS.TOPIC.05.01") is { Read: true, Favorite: true }, "state roundtrip");
            var snapshot = state.Snapshot();
            state.ToggleFavorite("atlas.topic.05.01");
            state.MarkViewed("atlas.topic.05.01", 300);
            Check(new AtlasState(snapshot).Get("atlas.topic.05.01") is
                { Favorite: true, LastViewedUtcTicks: 100 }, "snapshot aliases live state");
        });
    }
}
