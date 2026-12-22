using System.Text;
using System.Text.Json;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class UnitySettingsImportSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Invalid(string json, GameSettings settings)
    {
        try { UnitySettingsImport.Parse(json, settings); }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return; }
        throw new Exception("Invalid settings were accepted: " + json);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("Unity settings import maps supported values without changing the draft", () =>
        {
            var source = new GameSettings { UiVolume = .25f, ShowControls = true };
            source.ShortcutKeys["Gravity"] = "B";
            var result = UnitySettingsImport.Parse("""
                {"schemaVersion":3,"showSpeed":false,"showTimer":false,"showMovementData":false,
                 "showTips":false,"showSubtitles":false,"autoSave":false,"english":true,
                 "sensitivity":0.8,"masterVolume":0.4,"musicVolume":0.3,"effectsVolume":0.2,
                 "antiAliasing":2,"bindingOverridesJson":"{\"bindings\":[]}","qualityLevel":2}
                """, source);
            var d = result.Draft;
            Check(result.SchemaVersion == 3 && result.Imported.Length == 12 &&
                result.Skipped.SequenceEqual(new[] { "bindingOverridesJson", "qualityLevel" }), "field accounting");
            Check(!d.ShowSpeed && !d.ShowTimer && !d.ShowJumpStats && !d.ShowStrafeStats &&
                !d.ShowTips && !d.ShowSubtitles && !d.AutoSave && d.AtlasEnglish, "boolean mapping");
            Check(d.Sensitivity == .8f && d.MasterVolume == .4f && d.MusicVolume == .3f &&
                d.EffectsVolume == .2f && d.MsaaSamples == 2, "numeric mapping");
            Check(d.UiVolume == .25f && d.ShowControls && d.ShortcutKeys["Gravity"] == "B", "unmapped values");
            d.ShortcutKeys["Gravity"] = "C";
            Check(source.ShowSpeed && source.ShowJumpStats && source.ShortcutKeys["Gravity"] == "B", "source mutated");
        });
        run("Unity accessibility settings import", () =>
        {
            var current = new GameSettings();
            var result = UnitySettingsImport.Parse(
                """{"schemaVersion":3,"reduceMotion":true,"highContrast":true}""", current);
            Check(result.Draft.ReduceMotion && result.Draft.HighContrast &&
                result.Imported.SequenceEqual(new[] { "reduceMotion", "highContrast" }) &&
                !current.ReduceMotion && !current.HighContrast, "accessibility preview");
            Invalid("""{"schemaVersion":3,"reduceMotion":1}""", current);
            Invalid("""{"schemaVersion":3,"highContrast":null}""", current);
        });
        run("Unity settings import version, bounds and invalid data", () =>
        {
            var settings = new GameSettings { ShowSubtitles = false, Sensitivity = 1 };
            var v1 = UnitySettingsImport.Parse("""
                {"schemaVersion":1,"showSubtitles":false,"sensitivity":9,"masterVolume":-2,
                 "musicVolume":5,"antiAliasing":1}
                """, settings).Draft;
            Check(v1.ShowSubtitles && v1.Sensitivity == 2 && v1.MasterVolume == 0 &&
                v1.MusicVolume == 1 && v1.MsaaSamples == 2, "source migration or bounds");
            Check(UnitySettingsImport.Parse("""{"schemaVersion":1,"showSpeed":false}""", settings).Draft.ShowSubtitles,
                "v1 subtitle default");
            var highSamples = UnitySettingsImport.Parse("""{"schemaVersion":3,"showSpeed":false,"antiAliasing":8}""", settings);
            Check(highSamples.Skipped.SequenceEqual(new[] { "antiAliasing" }) && highSamples.Draft.MsaaSamples == settings.MsaaSamples,
                "unverified device samples applied");
            Check(!UnitySettingsImport.Parse("""{"schemaVersion":2,"showSpeed":false}""", settings).Draft.ShowSubtitles,
                "v2 leaves absent values");
            foreach (string json in new[] { "{}", "[]", "{", """{"schemaVersion":4,"showSpeed":true}""",
                """{"schemaVersion":3,"showSpeed":true,"showSpeed":false}""",
                """{"schemaVersion":3,"showSpeed":1}""", """{"schemaVersion":3,"sensitivity":1e99}""",
                """{"schemaVersion":3,"antiAliasing":2.5}""", """{"schemaVersion":3,"qualityLevel":1}""" })
                Invalid(json, settings);
            Check(!settings.ShowSubtitles && settings.Sensitivity == 1, "failed parse changed source");
        });
        run("Unity settings import reads bounded UTF-8 files without modifying them", () =>
        {
            string path = Path.GetTempFileName();
            try
            {
                const string json = """{"schemaVersion":3,"showSpeed":false}""";
                File.WriteAllText(path, json, new UTF8Encoding(true));
                Check(!UnitySettingsImport.Read(path, new()).Draft.ShowSpeed && File.ReadAllText(path) == json, "read-only import");
                File.WriteAllBytes(path, new byte[UnitySettingsImport.MaxBytes + 1]);
                try { UnitySettingsImport.Read(path, new()); throw new Exception("oversize accepted"); }
                catch (InvalidDataException) { }
                File.WriteAllBytes(path, [0xff, 0xfe, 0xff]);
                try { UnitySettingsImport.Read(path, new()); throw new Exception("bad encoding accepted"); }
                catch (DecoderFallbackException) { }
            }
            finally { File.Delete(path); }
        });
    }
}
