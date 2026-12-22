using System.Text.Json;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class UnityAtlasImportSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Invalid(string json, AtlasIndex index)
    {
        try { UnityAtlasImport.Merge(json, new(), index); }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return; }
        throw new Exception("Invalid atlas data was accepted: " + json);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("Unity atlas import merges flags and timestamps without downgrades", () =>
        {
            var index = new AtlasIndex();
            string topic = index.Rows.First(r => r.Topic != null).Id;
            string level = "test.coordinate.start";
            var local = new AtlasStateData { Entries =
            [
                new() { Id = topic, Favorite = true, LastViewedUtcTicks = 20 },
                new() { Id = "local-unknown", Read = true, LastViewedUtcTicks = 15 }
            ] };
            string json = JsonSerializer.Serialize(new { schemaVersion = 1, entries = new[]
            {
                new { entryId = topic.ToUpperInvariant(), isRead = true, isFavorite = false, lastViewedUtcTicks = 30L },
                new { entryId = level, isRead = false, isFavorite = true, lastViewedUtcTicks = 0L },
                new { entryId = "missing", isRead = true, isFavorite = true, lastViewedUtcTicks = 5L }
            } });
            var result = UnityAtlasImport.Merge(json, local, index);
            var state = new AtlasState(result.Merged);
            Check(result.Matched == 2 && result.Unknown == 1 && result.NewRead == 1 &&
                result.NewFavorites == 1 && result.UpdatedTimes == 1, "preview counts");
            Check(state.Get(topic) is { Read: true, Favorite: true, LastViewedUtcTicks: 30 } &&
                state.Get(level)?.Favorite == true && state.Get("local-unknown")?.Read == true, "merged values");
            Check(!local.Entries[0].Read && local.Entries[0].LastViewedUtcTicks == 20, "local state mutated");
            var again = UnityAtlasImport.Merge(json, result.Merged, index);
            Check(again.NewRead == 0 && again.NewFavorites == 0 && again.UpdatedTimes == 0, "repeated merge");
        });
        run("Unity progress favorites import without inventing view times", () =>
        {
            var index = new AtlasIndex();
            var result = UnityAtlasImport.Merge("""
                {"schemaVersion":1,"levels":[],"favorites":["TEST.COORDINATE.START","unknown"],"recent":["test.coordinate.start"]}
                """, new(), index);
            var state = new AtlasState(result.Merged).Get("test.coordinate.start");
            Check(result.Matched == 1 && result.Unknown == 1 && result.NewFavorites == 1 &&
                state is { Favorite: true, Read: false, LastViewedUtcTicks: 0 }, "favorite mapping");
        });
        run("Unity atlas import rejects invalid and ambiguous data", () =>
        {
            var index = new AtlasIndex();
            foreach (string json in new[] { "{}", "[]", "{", """{"schemaVersion":2,"entries":[]}""",
                """{"schemaVersion":1,"entries":[],"favorites":[]}""",
                """{"schemaVersion":1,"entries":null}""",
                """{"schemaVersion":1,"entries":[{"entryId":"test.coordinate.start","isRead":1}]}""",
                """{"schemaVersion":1,"entries":[{"entryId":"test.coordinate.start","lastViewedUtcTicks":-1}]}""",
                """{"schemaVersion":1,"entries":[{"entryId":"test.coordinate.start","lastViewedUtcTicks":9223372036854775807}]}""",
                """{"schemaVersion":1,"favorites":["test.coordinate.start","TEST.COORDINATE.START"]}""",
                """{"schemaVersion":1,"schemaVersion":1,"favorites":[]}""" })
                Invalid(json, index);
        });
    }
}
