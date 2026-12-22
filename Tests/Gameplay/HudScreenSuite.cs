using System.Numerics;
using LUO.Game;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class HudScreenSuite
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    // Fixed metrics validate placement independently of the host font rasterizer.
    private static Vector2 Measure(string text, float size) => new(text.Length * size * .5f, size * 1.2f);
    private static bool Near(float a, float b) => MathF.Abs(a - b) < .002f;

    internal static void Run(Action<string, Action> run)
    {
        run("HUD screen center, colors and checkpoint anchor", () =>
        {
            var clock = new RunClock(); clock.Start(0); clock.Tick(1.25f);
            var panel = CheckpointMenu.Build(clock, 0, true, true, true, true);
            var data = new GokzHudData(true, true, true, true, RunState.Running, 1.25f,
                250, 244, false, true, true, SpeedIndicator.DeadStrafe,
                new(true, true, false, false, true, false), .5f, "feedback", panel);
            var view = HudScreenPresentation.Build(data, 1920, 1080, Measure);
            var time = view.Texts.Single(t => t.Text == "Time: 00:01.25");
            var speed = view.Texts.Single(t => t.Text == "250");
            var takeoff = view.Texts.Single(t => t.Text == "244");
            var key = view.Texts.Single(t => t.Text.StartsWith("Keys:"));
            Check(speed.FontSize == 26 && speed.Color.X > speed.Color.Y &&
                takeoff.Color.Y > takeoff.Color.X && string.Concat(view.Texts.Where(t => Near(t.Pixels.Y, key.Pixels.Y))
                    .Select(t => t.Text)) == "Keys: A W _ _ C _", "styles and keys");
            Check(time.Pixels.Y < speed.Pixels.Y && speed.Pixels.Y < takeoff.Pixels.Y &&
                takeoff.Pixels.Y < key.Pixels.Y, "center line order");
            var bg = view.Backgrounds.Single().Pixels;
            Check(bg.X == 8 && Near(bg.Y + bg.W * .5f, 540) && bg.Z <= 388, "checkpoint anchor");
            var cp = view.Texts.Single(t => t.Text == "CP #1");
            var tp = view.Texts.Single(t => t.Text == "TP #0");
            Check(cp.Color.X > tp.Color.X && cp.Pixels.X >= 22 && tp.Pixels.Y > cp.Pixels.Y,
                "checkpoint enabled colors and position");
            var feedback = view.Texts.Single(t => t.Text == "feedback");
            Check(Near((time.Pixels.Y + feedback.Pixels.Y + feedback.Pixels.W) * .5f, 635),
                "center panel offset");
        });
        run("HUD screen bottom speed, flags and font bounds", () =>
        {
            var data = new GokzHudData(false, true, true, true, RunState.Paused, 2,
                250, 240, false, false, false, SpeedIndicator.Normal, default, 1, null, null);
            var view = HudScreenPresentation.Build(data, 800, 600, Measure);
            Check(view.Backgrounds.Count == 0 && view.Texts.Count == 2 &&
                view.Texts[0].Text == "250" && view.Texts[1].Text == "(240)" &&
                view.Texts[0].FontSize == 90, "bottom speed scale");
            var a = view.Texts[0].Pixels; var b = view.Texts[1].Pixels;
            Check(Near((a.Y + b.Y + b.W) * .5f, 475), "bottom anchor");
            Check(HudScreenPresentation.Build(data with { Speed = false }, 800, 600, Measure).Texts.Count == 0,
                "disabled speed");
            var stopped = HudScreenPresentation.Build(data with { CenterPanel = true, Speed = false, Keys = false,
                State = RunState.Stopped }, 800, 600, Measure);
            Check(stopped.Texts.Single().Text == "Time: Stopped", "stopped timer");
            var paused = HudScreenPresentation.Build(data with { CenterPanel = true, Speed = false, Keys = false },
                800, 600, Measure);
            Check(paused.Texts.Single().Text.EndsWith("(PAUSED)"), "paused timer");
            Check(SpeedFontPolicy.Normalize(float.NaN) == .5f && SpeedFontPolicy.Normalize(-1) == .1f &&
                SpeedFontPolicy.Adjust(.95f, .1f) == 1 && SpeedFontPolicy.Adjust(.1f, -.1f) == .1f,
                "font bounds");
            bool bad = false;
            try { HudScreenPresentation.Build(data, 800, 600, (_, _) => new(float.NaN, 1)); }
            catch (InvalidDataException) { bad = true; }
            Check(bad, "invalid metrics");
        });
        run("jump HUD summary and strafe rows", () =>
        {
            var strafes = Enumerable.Range(0, 4).Select(i => new StrafeStatistics(i % 2 == 0 ? -1 : 1, 10, 8, 1.25f, .5f, 80)).ToArray();
            var jump = new JumpResult(1, JumpKind.LongJump, JumpTier.Perfect, 250, 260, 255, .75f, 270,
                4, 80, strafes, true, false, false);
            var lines = JumpHudReport.Lines(jump, true);
            Check(lines.Count == 3 && lines[0] == "LongJump | 270.0 HU | Perfect | 4 strafes | Sync 80% | Pre 250 / Max 260 HU/s | 0.75s" &&
                lines[1].Contains("1L +1.25/-0.50 HU/s 80%   |   2R") && lines[2].StartsWith("4R"), "report format");
            Check(JumpHudReport.Lines(jump, false).Count == 1 && JumpHudReport.VisibleSeconds == 6, "report options");
            var data = new GokzHudData(false, false, false, false, RunState.Stopped, 0, 0, 0, true,
                false, false, SpeedIndicator.Normal, default, .5f, null, null, jump, true);
            var view = HudScreenPresentation.Build(data, 1920, 1080, Measure);
            Check(view.Texts.Count == 3 && view.Texts.All(t => t.FontSize == 18) &&
                Near((view.Texts[0].Pixels.Y + view.Texts[^1].Pixels.Y + view.Texts[^1].Pixels.W) * .5f, 790),
                "jump HUD anchor");
        });
        run("Unity speed font size import", () =>
        {
            var settings = new GameSettings();
            var preview = UnitySettingsImport.Parse("""{"schemaVersion":3,"speedFontSize":0.8}""", settings);
            Check(preview.Draft.SpeedFontSize == .8f && settings.SpeedFontSize == .5f &&
                preview.Imported.SequenceEqual(new[] { "speedFontSize" }), "draft import");
            Check(UnitySettingsImport.Parse("""{"schemaVersion":3,"speedFontSize":9}""", settings)
                .Draft.SpeedFontSize == 1, "import clamp");
        });
    }
}
