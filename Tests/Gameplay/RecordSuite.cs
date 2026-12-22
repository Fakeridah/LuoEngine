using LUO.Game;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class RecordSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("run records retain signed zone courses", () =>
        {
            var book = new RunRecordBook("map");
            var record = new RunRecord { LevelId = "map", Course = -7, Seconds = 1, Mode = MovementMode.SimpleKz };
            Check(book.Add(record) == 1 && book.PersonalBest(-7, true) == record, "negative course rejected");
            var restored = new RunRecordBook("map", book.Snapshot());
            Check(restored.PersonalBest(-7, true)?.Seconds == 1, "negative course lost on reload");
        });
        run("local run records ranking, capacity and validation", () =>
        {
            var book = new RunRecordBook("map", new RunRecordData { Records =
            [
                new() { LevelId = "other", Seconds = 1 },
                new() { LevelId = "map", Seconds = double.NaN },
                new() { LevelId = "map", Seconds = -1 },
                null!
            ]});
            Check(book.Records.Count == 0, "invalid records loaded");
            for (int i = 0; i < 105; i++)
                book.Add(new() { LevelId = "map", Course = i % 2, Seconds = 200 - i,
                    Valid = i % 3 != 0, Mode = MovementMode.SimpleKz });
            Check(book.Records.Count == 100 && book.Records[0].Seconds == 96, "capacity or sorting");
            var test = new RunRecord { LevelId = "map", Course = 0, Seconds = 96, Valid = false };
            int expected = 1 + book.Records.Count(r => r.Course == 0 && r.Seconds < 96);
            Check(book.Add(test) == expected, "course rank");
            Check(book.PersonalBest(0, true) is { Valid: true }, "valid PB");
            var restored = new RunRecordBook("map", book.Snapshot());
            Check(restored.Records.Count == 100 && restored.Records[0].Seconds == 96, "snapshot");
            restored.Clear();
            Check(restored.Records.Count == 0 && new RunRecordBook("map", restored.Snapshot()).SuppressLegacyImport,
                "clear persists migration suppression");
        });
    }
}
