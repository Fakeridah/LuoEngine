using System.Text;
using System.Text.Json;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class UnityBindingOverridesSuite
{
    private const string Paint = "c509bbf5-f835-47f0-9517-f4dc63850671";
    private const string Interact = "fee586a0-eaa8-4548-91c1-b51f74a192ca";
    private const string Gravity = "ecfbc81b-af2a-45cb-9fc9-901276fe020b";

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    private static string Json(params object[] bindings) => JsonSerializer.Serialize(new { bindings });
    private static object Entry(string id, string action, string path, string interactions = "null", string processors = "null") =>
        new { id, action = "FirstRoom/" + action, path, interactions, processors };
    private static void Invalid(string json)
    {
        try { UnityBindingOverrides.Parse(json, null); }
        catch (InvalidDataException) { return; }
        catch (JsonException) { return; }
        throw new Exception("invalid binding accepted");
    }

    public static void Run(Action<string, Action> run)
    {
        run("Unity binding overrides map known shortcuts and preserve others", () =>
        {
            var current = new Dictionary<string, string> { ["FreeView"] = "B" };
            var result = UnityBindingOverrides.Parse(Json(
                Entry(Interact, "Interact", "<Keyboard>/f"),
                Entry(Gravity, "GravityShift", "<Keyboard>/h"),
                Entry(Paint, "PaintHold", "<Keyboard>/j"),
                Entry("00000000-0000-0000-0000-000000000001", "Unknown", "<Keyboard>/z")), current);
            Check(result.Changes.Length == 3 && result.Skipped == 1 && !result.Conflict, "preview count");
            Check(ShortcutBindings.KeyFor(result.Keys, ShortcutAction.Interact) == "F" &&
                ShortcutBindings.KeyFor(result.Keys, ShortcutAction.Gravity) == "H" &&
                ShortcutBindings.KeyFor(result.Keys, ShortcutAction.Paint) == "J" &&
                ShortcutBindings.KeyFor(result.Keys, ShortcutAction.FreeView) == "B", "mapped keys");
            Check(current.Count == 1 && current["FreeView"] == "B", "source changed");
        });
        run("Unity binding overrides reject collisions and unsupported controls", () =>
        {
            var current = new Dictionary<string, string> { ["FreeView"] = "B" };
            var collision = UnityBindingOverrides.Parse(Json(Entry(Interact, "Interact", "<Keyboard>/b")), current);
            Check(collision.Conflict && collision.Changes.Length == 0 &&
                ShortcutBindings.KeyFor(collision.Keys, ShortcutAction.FreeView) == "B", "collision");
            var swap = UnityBindingOverrides.Parse(Json(Entry(Interact, "Interact", "<Keyboard>/q"),
                Entry(Gravity, "GravityShift", "<Keyboard>/f")), current);
            Check(!swap.Conflict && ShortcutBindings.KeyFor(swap.Keys, ShortcutAction.Interact) == "Q" &&
                ShortcutBindings.KeyFor(swap.Keys, ShortcutAction.Gravity) == "F", "swap");
            var skipped = UnityBindingOverrides.Parse(Json(
                Entry(Interact, "Wrong", "<Keyboard>/f"),
                Entry(Gravity, "GravityShift", "<Gamepad>/buttonNorth"),
                Entry(Paint, "PaintHold", "<Keyboard>/j", "hold")), current);
            Check(skipped.Skipped == 3 && skipped.Changes.Length == 0, "unsupported");
            var digit = UnityBindingOverrides.Parse(Json(Entry(Paint, "PaintHold", "<Keyboard>/1")), current);
            Check(ShortcutBindings.KeyFor(digit.Keys, ShortcutAction.Paint) == "D1", "digit key");
            Check(UnityBindingOverrides.Parse(Json(Entry(Paint, "PaintHold", "<Keyboard>/D1")), current).Skipped == 1,
                "invalid Unity key name");
        });
        run("Unity binding overrides validate input and embedded settings", () =>
        {
            string one = Json(Entry(Interact, "Interact", "<Keyboard>/f"));
            foreach (string bad in new[] { "{}", "[]", "{", """{"bindings":{},"bindings":[]}""",
                Json(Entry("bad", "Interact", "<Keyboard>/f")),
                Json(Entry(Interact, "Interact", "<Keyboard>/f"), Entry(Interact, "Interact", "<Keyboard>/g")) })
                Invalid(bad);
            string settings = JsonSerializer.Serialize(new { schemaVersion = 3, showSpeed = false, bindingOverridesJson = one });
            var result = UnitySettingsImport.Parse(settings, new());
            Check(!result.Draft.ShowSpeed && result.Bindings?.Changes.Length == 1 &&
                ShortcutBindings.KeyFor(result.Draft.ShortcutKeys, ShortcutAction.Interact) == "F", "embedded");
            try
            {
                UnitySettingsImport.Parse("""{"schemaVersion":3,"bindingOverridesJson":5}""", new());
                throw new Exception("invalid embedded field accepted");
            }
            catch (InvalidDataException) {}
        });
        run("Unity binding file is bounded and read only", () =>
        {
            string path = Path.GetTempFileName();
            try
            {
                string json = Json(Entry(Interact, "Interact", "<Keyboard>/f"));
                File.WriteAllText(path, json, new UTF8Encoding(true));
                Check(UnityBindingOverrides.Read(path, null).Changes.Length == 1 &&
                    File.ReadAllText(path) == json, "file read");
                File.WriteAllBytes(path, new byte[UnityBindingOverrides.MaxBytes + 1]);
                try { UnityBindingOverrides.Read(path, null); throw new Exception("oversize accepted"); }
                catch (InvalidDataException) {}
            }
            finally { File.Delete(path); }
        });
    }
}
