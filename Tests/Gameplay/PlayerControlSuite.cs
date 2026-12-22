using System.Numerics;
using Luo.Engine;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

public static class PlayerControlSuite
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static HashSet<string> Keys(params string[] keys) => new(keys, StringComparer.Ordinal);

    public static void Run(Action<string, Action> run)
    {
        run("player keyboard remapping preserves edges, axes and fallback", () =>
        {
            var controls = new Dictionary<string, string>(StringComparer.Ordinal);
            Check(PlayerControlBindings.TrySet(controls, PlayerControlAction.Forward, "I") &&
                PlayerControlBindings.TrySet(controls, PlayerControlAction.Jump, "J"), "set controls");
            Check(!PlayerControlBindings.TrySet(controls, PlayerControlAction.Back, "I") &&
                !PlayerControlBindings.TrySet(controls, PlayerControlAction.Crouch, "F"), "control and shortcut conflicts");
            var input = new InputState { Move = new(.25f, 1), Look = new(.1f, .2f), JumpPressed = true,
                JumpHeld = true, Crouch = true, Pressed = Keys("J") };
            Check(ReferenceEquals(PlayerControlBindings.Resolve(input, null, controls), input), "legacy fallback");
            var resolved = PlayerControlBindings.Resolve(input, Keys("W", "J"), controls);
            Check(resolved.Move == new Vector2(.25f, 0) && resolved.JumpPressed && resolved.JumpHeld &&
                resolved.Crouch && resolved.Look == input.Look && ReferenceEquals(resolved.Pressed, input.Pressed),
                "remapped input");
            resolved = PlayerControlBindings.Resolve(input, Keys("I", "S"), controls);
            Check(resolved.Move.Y == 0 && !resolved.JumpHeld && resolved.JumpPressed, "opposing keys and edge");
            Check(PlayerControlBindings.Pressed(Keys("Escape"), controls, PlayerControlAction.Pause), "pause edge");
            Check(!PlayerControlBindings.Pressed(Keys("W"), controls, PlayerControlAction.Forward), "old binding inactive");
        });
        run("control and shortcut edits share a single conflict check", () =>
        {
            var controls = new Dictionary<string, string>(StringComparer.Ordinal);
            var shortcuts = new Dictionary<string, string>(StringComparer.Ordinal);
            Check(PlayerControlBindings.TrySet(controls, PlayerControlAction.Forward, "I", shortcuts), "set forward");
            Check(!PlayerControlBindings.TrySetShortcut(shortcuts, controls, ShortcutAction.Gravity, "I") &&
                shortcuts.Count == 0 && controls["Forward"] == "I", "shortcut conflict preserves state");
            Check(PlayerControlBindings.TrySetShortcut(shortcuts, controls, ShortcutAction.Gravity, "H"), "set gravity");
            Check(!PlayerControlBindings.TrySet(controls, PlayerControlAction.Back, "H", shortcuts) &&
                !controls.ContainsKey("Back") && shortcuts["Gravity"] == "H", "control conflict preserves state");
            var input = new InputState { Move = new(1, 1), JumpPressed = true, JumpHeld = true,
                Pressed = Keys("J"), Held = Keys("I", "J") };
            Check(PlayerControlBindings.TrySet(controls, PlayerControlAction.Jump, "J", shortcuts), "set jump");
            var result = PlayerControlBindings.Resolve(input, input.Held, controls);
            Check(result.Move == new Vector2(1, 1) && result.JumpPressed && result.JumpHeld &&
                ReferenceEquals(result.Held, input.Held), "held snapshot and edge");
            result = PlayerControlBindings.Resolve(input, Keys("W", "Space"), controls);
            Check(result.Move.Y == 0 && !result.JumpHeld, "old keys do not remain active");
        });
        run("Unity combined bindings import swaps or rejects both groups together", () =>
        {
            const string json = """
                {"bindings":[
                  {"id":"ecfbc81b-af2a-45cb-9fc9-901276fe020b","action":"FirstRoom/GravityShift","path":"<Keyboard>/i"},
                  {"id":"9c705af6-aa08-45fd-aefc-80adadb12e34","action":"FirstRoom/Forward","path":"<Keyboard>/h"},
                  {"id":"54b630f2-61e5-4c66-85b0-c81db164b595","action":"FirstRoom/Pause","path":"<Keyboard>/j"},
                  {"id":"aa5453b5-fc5f-4dd2-b2db-e23efa0ba2ec","action":"FirstRoom/Jump","path":"<Gamepad>/buttonSouth"}
                ]}
                """;
            var current = new GameSettings();
            current.ShortcutKeys["Gravity"] = "H";
            current.ControlKeys["Forward"] = "I";
            var preview = UnityInputBindingsImport.Parse(json, current);
            Check(!preview.Conflict && preview.Changes.Length == 3 && preview.Skipped == 1 &&
                preview.ShortcutKeys["Gravity"] == "I" && preview.ControlKeys["Forward"] == "H" &&
                preview.ControlKeys["Pause"] == "J", "cross-group swap");
            var conflict = UnityInputBindingsImport.Parse(json.Replace("<Keyboard>/h", "<Keyboard>/i"), current);
            Check(conflict.Conflict && conflict.Changes.Length == 0 && conflict.ShortcutKeys["Gravity"] == "H" &&
                conflict.ControlKeys["Forward"] == "I" && !conflict.ControlKeys.ContainsKey("Pause"), "atomic rejection");
            string settings = System.Text.Json.JsonSerializer.Serialize(new { schemaVersion = 3, bindingOverridesJson = json });
            var imported = UnitySettingsImport.Parse(settings, current);
            Check(imported.Draft.ShortcutKeys["Gravity"] == "I" && imported.Draft.ControlKeys["Forward"] == "H" &&
                current.ShortcutKeys["Gravity"] == "H" && current.ControlKeys["Forward"] == "I", "settings draft");
        });
        run("Unity player keyboard overrides validate identity and merge atomically", () =>
        {
            const string json = """
                {"bindings":[
                  {"id":"9c705af6-aa08-45fd-aefc-80adadb12e34","action":"FirstRoom/Forward","path":"<Keyboard>/s","interactions":"","processors":""},
                  {"id":"a11b3bfd-1a73-4906-ba79-ad29f89b7902","action":"FirstRoom/Back","path":"<Keyboard>/w","interactions":"","processors":""},
                  {"id":"aa5453b5-fc5f-4dd2-b2db-e23efa0ba2ec","action":"FirstRoom/Jump","path":"<Gamepad>/buttonSouth","interactions":"","processors":""}
                ]}
                """;
            var preview = UnityPlayerControlOverrides.Parse(json, null);
            Check(!preview.Conflict && preview.Changes.Length == 2 && preview.Skipped == 1 &&
                PlayerControlBindings.KeyFor(preview.Keys, PlayerControlAction.Forward) == "S" &&
                PlayerControlBindings.KeyFor(preview.Keys, PlayerControlAction.Back) == "W", "swap and unsupported device");
            var conflict = UnityPlayerControlOverrides.Parse(json.Replace("<Keyboard>/s", "<Keyboard>/f"), null);
            Check(conflict.Conflict && conflict.Changes.Length == 0 && conflict.Keys.Count == 0, "shortcut conflict");
            bool rejected = false;
            try { UnityPlayerControlOverrides.Parse("""{"bindings":[{"id":"bad","action":"FirstRoom/Forward","path":"<Keyboard>/i"}]}""", null); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "invalid identity");
        });
    }
}
