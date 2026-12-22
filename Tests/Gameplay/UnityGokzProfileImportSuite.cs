using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class UnityGokzProfileImportSuite
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("Unity GOKZ profile maps scene options without changing input", () =>
        {
            var settings = new GameSettings();
            var p = UnityGokzProfileImport.Parse("""
                {"showPlayers":false,"centerPanel":false,"showTimeType":false,"timerText":false,"speedText":true,
                 "deadStrafe":false,"showKeys":false,"showStrafeStats":false,"showControls":true,
                 "jumpstatsEnabled":false,"checkpointMessages":true,"tips":false,
                 "paintColor":{"r":0.545098,"g":0.270588,"b":0.07451,"a":1},"paintSize":4,
                 "checkpointSounds":false}
                """, settings);
            Check(!p.Draft.ShowPlayers && !p.Draft.ShowCenterPanel && !p.Draft.ShowTimeType && !p.Draft.ShowTimer && p.Draft.ShowSpeed &&
                !p.Draft.ShowDeadStrafe && !p.Draft.ShowKeys && !p.Draft.ShowStrafeStats &&
                p.Draft.ShowControls && !p.Draft.ShowJumpStats && p.Draft.ShowCheckpointMessages &&
                !p.Draft.ShowTips && p.Draft.PaintColor == "brown" && p.Draft.PaintSize == PaintSize.Medium,
                "mapped fields");
            Check(settings.ShowPlayers && settings.ShowCenterPanel && settings.ShowKeys && settings.PaintColor == "red" && !p.Draft.CheckpointSounds &&
                p.Imported.Contains("checkpointSounds") && p.Skipped.Length == 0, "input and imported fields");
        });
        run("Unity GOKZ profile rejects invalid data and imports custom paint", () =>
        {
            static void Reject(string json)
            {
                bool rejected = false;
                try { UnityGokzProfileImport.Parse(json, new GameSettings()); }
                catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException) { rejected = true; }
                Check(rejected, "accepted invalid profile " + json);
            }
            Reject("""{"speedText":true,"speedText":false}""");
            Reject("""{"showKeys":1}""");
            Reject("""{"showPlayers":1}""");
            Reject("""{"paintColor":{"r":1,"g":0}}""");
            Reject("""{"paintSize":"4"}""");
            Reject("""{"unknown":true}""");
            Reject(new string(' ', UnityGokzProfileImport.MaxBytes + 1));
            var p = UnityGokzProfileImport.Parse("""
                {"showKeys":false,"paintColor":{"r":0.1,"g":0.2,"b":0.3,"a":1},"paintSize":3}
                """, new GameSettings { PaintColor = "blue", PaintSize = PaintSize.Big });
            Check(!p.Draft.ShowKeys && p.Draft.PaintColor == "black" && p.Draft.PaintSize == PaintSize.Medium &&
                p.Draft.PaintDiameterHu == 3 &&
                p.Imported.SequenceEqual(new[] { "showKeys", "paintColor", "paintSize" }) && p.Skipped.Length == 0,
                "custom paint imported using the nearest source palette and size labels");
        });
        run("GOKZ paint size survives scene profile serialization and clamps to source limits", () =>
        {
            var original = new GameSettings { PaintColor = "blue", PaintSize = PaintSize.Big };
            var draft = UnityGokzProfileImport.Parse("""{"paintSize":3.25}""", original).Draft;
            Check(original.PaintSize == PaintSize.Big && original.PaintDiameterHu == null, "input unchanged");
            var json = JsonSerializer.Serialize(ScenePlayerProfile.From(draft), LuoJson.Options);
            var profile = JsonSerializer.Deserialize<ScenePlayerProfile>(json, LuoJson.Options)!;
            var restored = new GameSettings();
            profile.Apply(restored);
            Check(restored.PaintDiameterHu == 3.25f &&
                PaintTool.DiameterHu(restored.PaintSize, restored.PaintDiameterHu) == 3.25f, "scene round trip");
            foreach (var (input, expected) in new[] { ("-10", 1f), ("100", 32f) })
            {
                var clamped = UnityGokzProfileImport.Parse("{\"paintSize\":" + input + "}", restored).Draft;
                Check(clamped.PaintDiameterHu == expected, "clamp " + input);
            }
            var preset = UnityGokzProfileImport.Parse("""{"paintSize":4}""", restored).Draft;
            Check(preset.PaintSize == PaintSize.Medium && preset.PaintDiameterHu == null, "preset clears override");
            var old = JsonSerializer.Deserialize<ScenePlayerProfile>("""{"version":1,"paintSize":"Big"}""", LuoJson.Options)!;
            old.Apply(restored);
            Check(restored.PaintSize == PaintSize.Big && restored.PaintDiameterHu == null, "old profile");
            new ScenePlayerProfile { PaintDiameterHu = float.NaN }.Apply(restored);
            Check(restored.PaintDiameterHu == null, "invalid saved override");
        });
        run("GOKZ paint colors use nearest source palette entry", () =>
        {
            Check(PaintTool.ClosestPaletteColor(new Vector4(.1f, .2f, .3f, 1)) == "black", "nearest");
            Check(PaintTool.ClosestPaletteColor(new Vector4(0, 0, .5f, 1)) == "black", "first on tie");
            Check(PaintTool.ClosestPaletteColor(new Vector4(0, 0, 1, .2f)) == "blue", "alpha");
        });
    }
}
