using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public enum PlayerControlAction { Forward, Back, Left, Right, Jump, Crouch, Pause, Walk, Choose }

// Resolves keyboard snapshots when supplied, with legacy input as a fallback.
public static class PlayerControlBindings
{
    private static readonly string[] Defaults = ["W", "S", "A", "D", "Space", "ControlKey", "Escape", "ShiftKey", "Tab"];
    // Unity FirstRoom crouch is leftCtrl only; C is reserved for NoClip.
    private static readonly string[][] DefaultAliases = [["Up"], ["Down"], ["Left"], ["Right"], [], [], [], [], []];
    private static readonly string[] Keys = ShortcutBindings.AvailableKeys
        .Concat(["W", "A", "S", "D", "C", "Space", "ControlKey", "Escape", "ShiftKey", "Up", "Down", "Left", "Right", "Tab"])
        .Distinct(StringComparer.Ordinal).ToArray();
    public static IReadOnlyList<string> AvailableKeys { get; } = Array.AsReadOnly(Keys);

    public static string KeyFor(IReadOnlyDictionary<string, string>? overrides, PlayerControlAction action) =>
        overrides != null && overrides.TryGetValue(action.ToString(), out string? key) && Keys.Contains(key, StringComparer.Ordinal)
            ? key : Defaults[(int)action];

    private static IEnumerable<string> KeysFor(IReadOnlyDictionary<string, string>? overrides, PlayerControlAction action)
    {
        string key = KeyFor(overrides, action);
        yield return key;
        if (key == Defaults[(int)action])
            foreach (string alias in DefaultAliases[(int)action]) yield return alias;
    }

    public static bool Valid(IReadOnlyDictionary<string, string>? controls, IReadOnlyDictionary<string, string>? shortcuts = null)
    {
        if (KeyFor(controls, PlayerControlAction.Choose) is "Escape" or "Up" or "Down" or "Left" or "Right" or "Space") return false;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in Enum.GetValues<PlayerControlAction>())
            foreach (string key in KeysFor(controls, action))
                if (!used.Add(key)) return false;
        foreach (var action in Enum.GetValues<ShortcutAction>())
            if (!used.Add(ShortcutBindings.KeyFor(shortcuts, action))) return false;
        return true;
    }

    public static Dictionary<string, string> Normalize(IReadOnlyDictionary<string, string>? controls,
        IReadOnlyDictionary<string, string>? shortcuts = null)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (controls != null)
            foreach (var action in Enum.GetValues<PlayerControlAction>())
                if (controls.TryGetValue(action.ToString(), out string? key) && Keys.Contains(key, StringComparer.Ordinal) &&
                    key != Defaults[(int)action]) result[action.ToString()] = key;
        return Valid(result, shortcuts) ? result : new(StringComparer.Ordinal);
    }

    public static bool TrySet(Dictionary<string, string> controls, PlayerControlAction action, string key,
        IReadOnlyDictionary<string, string>? shortcuts = null)
    {
        if (!Enum.IsDefined(action) || !Keys.Contains(key, StringComparer.Ordinal) ||
            action == PlayerControlAction.Choose && key == "Escape") return false;
        var next = new Dictionary<string, string>(controls, StringComparer.Ordinal);
        if (key == Defaults[(int)action]) next.Remove(action.ToString()); else next[action.ToString()] = key;
        if (!Valid(next, shortcuts)) return false;
        controls.Clear();
        foreach (var pair in next) controls.Add(pair.Key, pair.Value);
        return true;
    }

    public static bool TrySetShortcut(Dictionary<string, string> shortcuts, IReadOnlyDictionary<string, string>? controls,
        ShortcutAction action, string key)
    {
        var next = new Dictionary<string, string>(shortcuts, StringComparer.Ordinal);
        if (!ShortcutBindings.TrySet(next, action, key) || !Valid(controls, next)) return false;
        shortcuts.Clear();
        foreach (var pair in next) shortcuts.Add(pair.Key, pair.Value);
        return true;
    }

    public static bool Pressed(IReadOnlySet<string> pressed, IReadOnlyDictionary<string, string>? controls,
        PlayerControlAction action) => KeysFor(controls, action).Any(pressed.Contains);

    public static bool IsHeld(IReadOnlySet<string> held, IReadOnlyDictionary<string, string>? controls,
        PlayerControlAction action) => KeysFor(controls, action).Any(held.Contains);

    public static InputState Resolve(InputState input, IReadOnlySet<string>? held,
        IReadOnlyDictionary<string, string>? controls)
    {
        if (held == null || controls == null || controls.Count == 0) return input;
        bool Changed(PlayerControlAction action) => controls.ContainsKey(action.ToString());
        bool Down(PlayerControlAction action) => IsHeld(held, controls, action);
        float Axis(PlayerControlAction positive, PlayerControlAction negative) =>
            (Down(positive) ? 1 : 0) - (Down(negative) ? 1 : 0);
        return new InputState
        {
            Move = new Vector2(Changed(PlayerControlAction.Right) || Changed(PlayerControlAction.Left)
                    ? Axis(PlayerControlAction.Right, PlayerControlAction.Left) : input.Move.X,
                Changed(PlayerControlAction.Forward) || Changed(PlayerControlAction.Back)
                    ? Axis(PlayerControlAction.Forward, PlayerControlAction.Back) : input.Move.Y),
            MoveLeftHeld = Changed(PlayerControlAction.Left) ? Down(PlayerControlAction.Left) : input.MoveLeftHeld,
            MoveRightHeld = Changed(PlayerControlAction.Right) ? Down(PlayerControlAction.Right) : input.MoveRightHeld,
            MoveForwardHeld = Changed(PlayerControlAction.Forward) ? Down(PlayerControlAction.Forward) : input.MoveForwardHeld,
            MoveBackHeld = Changed(PlayerControlAction.Back) ? Down(PlayerControlAction.Back) : input.MoveBackHeld,
            Look = input.Look, Pressed = input.Pressed, Held = input.Held,
            JumpPressed = Changed(PlayerControlAction.Jump) ? Pressed(input.Pressed, controls, PlayerControlAction.Jump) : input.JumpPressed,
            JumpHeld = Changed(PlayerControlAction.Jump) ? Down(PlayerControlAction.Jump) : input.JumpHeld,
            Crouch = Changed(PlayerControlAction.Crouch) ? Down(PlayerControlAction.Crouch) : input.Crouch,
            Sprint = Changed(PlayerControlAction.Walk) ? Down(PlayerControlAction.Walk) : input.Sprint
        };
    }
}
