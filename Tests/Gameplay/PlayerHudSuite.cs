using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class PlayerHudSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("player HUD input and speed indicators", () =>
        {
            var keys = HudKeys.From(new InputState { Move = new(-1, 1), Crouch = true, JumpHeld = true });
            Check(keys.ToString() == "Keys: A W _ _ C J", "key order");
            var wheel = HudKeys.From(new InputState { Pressed = new HashSet<string> { "WheelUp" } });
            Check(wheel.Jump, "wheel jump request is visible");
            float unit = SourcePlayer.UnitPerHu;
            Check(PlayerHud.SpeedStyle(false, WaterLevel.None, Vector3.UnitY * (139 * unit), Vector3.UnitY, true, true)
                == SpeedIndicator.DeadStrafe, "dead strafe priority");
            Check(PlayerHud.SpeedStyle(false, WaterLevel.None, -Vector3.UnitY * (141 * unit), -Vector3.UnitY, true, true)
                == SpeedIndicator.Perfect, "threshold and gravity");
            Check(PlayerHud.SpeedStyle(false, WaterLevel.Waist, Vector3.UnitY * unit, Vector3.UnitY, true, true)
                == SpeedIndicator.Normal, "water");
            Check(PlayerHud.SpeedStyle(true, WaterLevel.None, Vector3.UnitY * unit, Vector3.UnitY, true, true)
                == SpeedIndicator.Normal, "ground");
        });
        run("HUD independent direction keys and bindings", () =>
        {
            var input = new InputState { Held = new HashSet<string> { "A", "D", "W", "S" } };
            var keys = HudKeys.From(input);
            Check(keys.Left && keys.Right && keys.Forward && keys.Back, "opposing directions remain visible");
            var data = new GokzHudData(true, false, false, true, RunState.Running, 0, 0, 0,
                true, false, false, SpeedIndicator.Normal, keys, .5f, null, null);
            var view = HudScreenPresentation.Build(data, 800, 600, (text, size) => new(text.Length * size * .5f, size));
            Check(view.Texts.Single(t => t.Text == "A").Color == new Vector4(1, 0, 0, 1) &&
                view.Texts.Single(t => t.Text == "D").Color == new Vector4(1, 0, 0, 1), "overlap colors");
            var controls = new Dictionary<string, string> { ["Left"] = "J", ["Right"] = "L",
                ["Forward"] = "I", ["Back"] = "K" };
            var rebound = HudKeys.From(new InputState { Held = new HashSet<string> { "J", "L", "I", "K" } }, controls);
            Check(rebound.Left && rebound.Right && rebound.Forward && rebound.Back, "rebound directions");
            var analog = HudKeys.From(new InputState { Move = new(-1, 1), Held = new HashSet<string>() });
            Check(analog.Left && analog.Forward && !analog.Right && !analog.Back, "analog fallback");
        });
        run("HUD timer uses source millisecond truncation and hour format", () =>
        {
            Check(PlayerHud.FormatRunTime(-2) == "00:00.00", "negative");
            Check(PlayerHud.FormatRunTime(.999f) == "00:00.99", "centiseconds");
            Check(PlayerHud.FormatRunTime(.999f, true) == "00:00.999", "precise");
            Check(PlayerHud.FormatRunTime(59.999f) == "00:59.99", "minute boundary");
            Check(PlayerHud.FormatRunTime(60) == "01:00.00", "minute");
            Check(PlayerHud.FormatRunTime(3600.125f) == "01:00:00.125", "hour precision");
            bool rejected = false;
            try { PlayerHud.FormatRunTime(float.NaN); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, "nonfinite time");
            Check(PlayerHud.FormatRunTime(float.MaxValue) == "1193:02:47.295", "long-session saturation");
        });
        run("HUD keeps perfect jump style until the next jump", () =>
        {
            using var world = new BoxTestWorld();
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(15, .2f, 20) },
                new(0, -.2f, 3), Quaternion.Identity, Vector3.One, 1);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            p.Step(new InputState(), SourcePlayer.TickInterval);
            Check(p.Grounded, "initial ground");
            p.Step(new InputState { JumpPressed = true, JumpHeld = true }, SourcePlayer.TickInterval);
            Check(p.PerfectJump && p.LastJumpWasPerfect && p.JumpCount == 1, "perfect takeoff");
            p.Step(new InputState(), SourcePlayer.TickInterval);
            Check(!p.PerfectJump && p.LastJumpWasPerfect, "pulse and retained state");
            Check(PlayerHud.SpeedStyle(p.Grounded, p.Water, p.Velocity, p.Up, p.LastJumpWasPerfect, false)
                == SpeedIndicator.Perfect, "airborne indicator");
            for (int i = 0; i < 200 && !p.Grounded; i++) p.Step(new InputState(), SourcePlayer.TickInterval);
            Check(p.Grounded && PlayerHud.SpeedStyle(p.Grounded, p.Water, p.Velocity, p.Up,
                p.LastJumpWasPerfect, false) == SpeedIndicator.Normal, "landing");
            for (int i = 0; i < 5; i++) p.Step(new InputState(), SourcePlayer.TickInterval);
            p.Step(new InputState { JumpPressed = true, JumpHeld = true }, SourcePlayer.TickInterval);
            Check(p.JumpCount == 2 && !p.LastJumpWasPerfect, "ordinary jump replaces indicator");
            p.Reset(Vector3.Zero, Quaternion.Identity);
            Check(!p.PerfectJump && !p.LastJumpWasPerfect && p.JumpCount == 0, "reset");
        });
        run("periodic tips and disabled interval", () =>
        {
            var tips = new TipScheduler(); tips.Reset();
            Check(tips.Tick(44, true) == null, "early");
            Check(tips.Tick(2, false) == null, "disabled");
            string? first = tips.Tick(0, true);
            Check(first != null && tips.Tick(44, true) == null, "reenabled");
            string? second = tips.Tick(1, true);
            Check(second != null && second != first, "rotation");
            tips.Reset(); Check(tips.Tick(45, true) == first, "reset");
        });
    }
}
