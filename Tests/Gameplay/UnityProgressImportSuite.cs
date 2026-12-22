using System.Numerics;
using System.Text.Json;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class UnityProgressImportSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Invalid(string json)
    {
        try { UnityProgressImport.Merge(json, new()); }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return; }
        throw new Exception("Invalid progress was accepted: " + json);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("Unity progress merge preserves local records and resume", () =>
        {
            var local = new GameProgress { LastLevelId = "test.coordinate.checkpoint", ResumeEligible = true };
            local.CompletedIds.Add("test.coordinate.start");
            local.Levels["test.coordinate.start"] = new()
            {
                Completed = true, Attempts = 5, CheckpointUses = 3, BestSeconds = 20, LastSeconds = 25,
                LastPlayedUtcTicks = 200, CheckpointId = "checkpoint-a", Checkpoint = new() { Feet = new Vector3(1, 2, 3) }
            };
            const string json = """
                {"schemaVersion":1,"lastLevelId":"test.coordinate.start","currentCheckpointId":"checkpoint-a",
                 "levels":[
                   {"levelId":"TEST.COORDINATE.START","status":1,"attempts":3,"checkpointUses":1,
                    "bestTimeSeconds":18,"lastTimeSeconds":30,"lastPlayedUtcTicks":100},
                   {"levelId":"test.coordinate.checkpoint","status":1,"attempts":2,"bestTimeSeconds":12},
                   {"levelId":"legacy:unknown","status":1}
                 ],"favorites":["test.coordinate.start"],"recent":[]}
                """;
            var result = UnityProgressImport.Merge(json, local);
            var merged = result.Merged;
            Check(result.Matched == 2 && result.Unknown == 1 && result.NewlyCompleted == 1 &&
                !result.ResumeAdopted && !result.CheckpointAdopted, "preview counts");
            var a = merged.Levels["test.coordinate.start"];
            Check(a.Completed && a.Attempts == 5 && a.CheckpointUses == 3 && a.BestSeconds == 18 &&
                a.LastSeconds == 25 && a.LastPlayedUtcTicks == 200 && merged.LastLevelId == local.LastLevelId,
                "local precedence");
            Check(merged.CompletedIds.Contains("test.coordinate.checkpoint") &&
                !local.CompletedIds.Contains("test.coordinate.checkpoint") && local.Levels["test.coordinate.start"].BestSeconds == 20,
                "source mutated");
            a.Checkpoint!.Feet = Vector3.Zero;
            Check(local.Levels["test.coordinate.start"].Checkpoint!.Feet == new Vector3(1, 2, 3), "shared checkpoint");
            var again = UnityProgressImport.Merge(json, merged);
            Check(again.NewlyCompleted == 0 && again.Merged.Levels["test.coordinate.start"].Attempts == 5 &&
                again.Merged.Levels["test.coordinate.start"].BestSeconds == 18, "repeated merge");
        });
        run("Unity legacy completion preserves separate records and unlocks content", () =>
        {
            const string json = """
                {"schemaVersion":1,"levels":[
                  {"levelId":"LEGACY:TEST.COORDINATE.START","status":1,"attempts":7},
                  {"levelId":"legacy:unknown","status":1}]}
                """;
            var result = UnityProgressImport.Merge(json, new());
            var progress = result.Merged;
            Check(result.Matched == 1 && result.Unknown == 1 && result.NewlyCompleted == 1,
                "legacy preview counts");
            Check(progress.IsContentComplete("test.coordinate.start") &&
                !progress.Levels.ContainsKey("test.coordinate.start") &&
                progress.Levels["legacy:test.coordinate.start"].Attempts == 7, "legacy record was conflated");

            var next = GameCatalog.Find("test.coordinate.checkpoint")!;
            var prerequisites = next.Prerequisites;
            try
            {
                next.Prerequisites = ["test.coordinate.start"];
                Check(GameCatalog.CanEnter(next, progress) &&
                    GameCatalog.UnavailableReason(next, progress, true) == "", "legacy prerequisite");
            }
            finally { next.Prerequisites = prerequisites; }

            const string both = """
                {"schemaVersion":1,"levels":[
                  {"levelId":"test.coordinate.start","status":1,"attempts":2,"bestTimeSeconds":12},
                  {"levelId":"legacy:test.coordinate.start","status":1,"attempts":7}]}
                """;
            var merged = UnityProgressImport.Merge(both, new());
            Check(merged.NewlyCompleted == 1 &&
                merged.Merged.Levels["test.coordinate.start"].Attempts == 2 &&
                merged.Merged.Levels["test.coordinate.start"].BestSeconds == 12 &&
                merged.Merged.Levels["legacy:test.coordinate.start"].Attempts == 7,
                "separate direct and legacy records");
            Check(UnityProgressImport.Merge(both, merged.Merged).NewlyCompleted == 0, "repeat merge");
            Invalid("""{"schemaVersion":1,"levels":[{"levelId":"legacy:test.coordinate.start","status":2}]}""");
        });
        run("Unity progress import restores only valid catalog anchors", () =>
        {
            const string json = """
                {"schemaVersion":1,"lastLevelId":"TEST.COORDINATE.START","currentCheckpointId":"CHECKPOINT-A",
                 "levels":[{"levelId":"test.coordinate.start","status":0,"attempts":2}]}
                """;
            var result = UnityProgressImport.Merge(json, new());
            Check(result.ResumeAdopted && result.CheckpointAdopted && result.Merged.ResumeEligible &&
                result.Merged.LastLevelId == "test.coordinate.start", "resume target");
            var record = result.Merged.Levels["test.coordinate.start"];
            Check(record.CheckpointId == "checkpoint-a" && record.Checkpoint == null &&
                record.CheckpointSeconds == 0 && record.CheckpointJumps == 0, "anchor values");
            var invalid = UnityProgressImport.Merge(json.Replace("CHECKPOINT-A", "unknown"), new());
            Check(invalid.ResumeAdopted && !invalid.CheckpointAdopted &&
                invalid.Merged.Levels["test.coordinate.start"].CheckpointId == "", "invalid anchor");
            var notPlayable = UnityProgressImport.Merge(json.Replace("TEST.COORDINATE.START", "render.space"), new());
            Check(!notPlayable.ResumeAdopted, "unplayable resume");
        });
        run("Unity progress import bounds UTF-8 input", () =>
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, new string(' ', UnityProgressImport.MaxBytes + 1));
                try { UnityProgressImport.Read(path, new()); throw new Exception("oversized input accepted"); }
                catch (InvalidDataException) { }
            }
            finally { File.Delete(path); }
        });
        run("Unity progress import rejects malformed data without changing local state", () =>
        {
            foreach (string json in new[] { "{}", "[]", "{", """{"schemaVersion":2,"levels":[]}""",
                """{"schemaVersion":1,"levels":null}""",
                """{"schemaVersion":1,"levels":[{"levelId":"unknown"}]}""",
                """{"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start","status":2}]}""",
                """{"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start","attempts":-1}]}""",
                """{"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start","bestTimeSeconds":-2}]}""",
                """{"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start","lastPlayedUtcTicks":9223372036854775807}]}""",
                """{"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start"},{"levelId":"TEST.COORDINATE.START"}]}""",
                """{"schemaVersion":1,"schemaVersion":1,"levels":[]}""" })
                Invalid(json);
            var local = new GameProgress();
            try
            {
                UnityProgressImport.Merge("""
                    {"schemaVersion":1,"levels":[{"levelId":"test.coordinate.start","status":1},
                    {"levelId":"test.coordinate.checkpoint","attempts":-1}]}
                    """, local);
                throw new Exception("invalid later entry accepted");
            }
            catch (InvalidDataException) { }
            Check(local.Levels.Count == 0 && local.CompletedIds.Count == 0, "partial mutation");
        });
    }
}
