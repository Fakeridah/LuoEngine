using System.Globalization;
using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public enum SpeedIndicator { Normal, Perfect, DeadStrafe }

public readonly record struct HudKeys(bool Left, bool Forward, bool Back, bool Right, bool Crouch, bool Jump)
{
    public static HudKeys From(InputState input, IReadOnlyDictionary<string, string>? controls = null)
    {
        bool jump = input.JumpPressed || input.JumpHeld || input.Pressed.Contains("WheelUp");
        if (input.Held is not { } held)
            return new(input.Move.X < 0, input.Move.Y > 0, input.Move.Y < 0, input.Move.X > 0,
                input.Crouch, jump);

        bool Down(PlayerControlAction action) => PlayerControlBindings.IsHeld(held, controls, action);
        bool left = Down(PlayerControlAction.Left), right = Down(PlayerControlAction.Right);
        bool forward = Down(PlayerControlAction.Forward), back = Down(PlayerControlAction.Back);
        // A host may also supply an analog axis without matching keyboard keys.
        if (!left && !right) { left = input.Move.X < 0; right = input.Move.X > 0; }
        if (!forward && !back) { forward = input.Move.Y > 0; back = input.Move.Y < 0; }
        return new(left, forward, back, right, input.Crouch, jump);
    }

    public override string ToString() => "Keys: " + string.Join(" ", new[]
    {
        Left ? "A" : "_", Forward ? "W" : "_", Back ? "S" : "_",
        Right ? "D" : "_", Crouch ? "C" : "_", Jump ? "J" : "_"
    });
}

public static class PlayerHud
{
    // GokzHud.FormatSeconds truncates float milliseconds before formatting.
    // Saturate exceptionally long sessions outside the source's uint range.
    public static string FormatRunTime(float seconds, bool precise = false)
    {
        if (!float.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        float milliseconds = MathF.Max(0, seconds) * 1000f;
        uint total = milliseconds >= uint.MaxValue ? uint.MaxValue : (uint)milliseconds;
        uint ms = total % 1000, whole = total / 1000;
        uint s = whole % 60, m = (whole / 60) % 60, h = whole / 3600;
        if (h > 0)
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}.{3:000}", h, m, s, ms);
        return precise
            ? string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}.{2:000}", m, s, ms)
            : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}.{2:00}", m, s, ms / 10);
    }

    public static string FormatHudTimer(RunState state, float seconds, bool precise, bool showStopped)
    {
        if (state == RunState.Stopped) return showStopped ? "Time: Stopped" : string.Empty;
        string suffix = state == RunState.Paused ? " (PAUSED)" : state == RunState.Finished ? " (FINISHED)" : "";
        return "Time: " + FormatRunTime(seconds, precise) + suffix;
    }

    public static SpeedIndicator SpeedStyle(bool grounded, WaterLevel water, Vector3 velocity,
        Vector3 up, bool perfect, bool showDeadStrafe)
    {
        if (grounded || water >= WaterLevel.Waist) return SpeedIndicator.Normal;
        float verticalHu = Vector3.Dot(velocity, up) * SourcePlayer.HuPerUnit;
        if (showDeadStrafe && verticalHu > 0 && verticalHu < 140) return SpeedIndicator.DeadStrafe;
        return perfect ? SpeedIndicator.Perfect : SpeedIndicator.Normal;
    }
}

// The source sends one tip when the unscaled interval is due.
public sealed class TipScheduler
{
    public const float Interval = 45;
    private readonly PlayerTipsSettings settings;
    private double elapsed, next;
    private int index;

    public TipScheduler() : this(PlayerTipsSettings.FirstLevel) { }
    public TipScheduler(PlayerTipsSettings settings) { this.settings = settings.Validate(); Reset(); }
    public string ChatPrefix => settings.ChatPrefix;
    public void Reset() { elapsed = 0; next = settings.IntervalSeconds; index = 0; }

    public string? Tick(float dt, bool enabled)
    {
        if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        elapsed += dt;
        if (!enabled || settings.Tips.Length == 0 || elapsed < next) return null;
        next = elapsed + settings.IntervalSeconds;
        string tip = settings.Tips[index]; index = (index + 1) % settings.Tips.Length;
        return tip;
    }
}
