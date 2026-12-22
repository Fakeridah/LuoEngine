using System.Numerics;
using LUO.Game.Gameplay;

int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name);
    passed++;
}
static Vector2 Measure(string text, float size) => new(text.Length * size * .5f, size);

var options = HudTimerSettings.FirstLevel;
Check(options.Version == 1 && !options.PreciseTimer && options.ShowStoppedTimer, "embedded first-level values");
Check(PlayerHud.FormatHudTimer(RunState.Stopped, 0, false, true) == "Time: Stopped" &&
    PlayerHud.FormatHudTimer(RunState.Stopped, 0, true, false) == "", "stopped timer visibility");
Check(PlayerHud.FormatHudTimer(RunState.Running, 1.125f, true, false) == "Time: 00:01.125" &&
    PlayerHud.FormatHudTimer(RunState.Paused, 1.125f, false, false) == "Time: 00:01.12 (PAUSED)" &&
    PlayerHud.FormatHudTimer(RunState.Finished, 1.125f, true, false) == "Time: 00:01.125 (FINISHED)",
    "precision and run state");
Check(PlayerHud.FormatHudTimer(RunState.Running, 3600.125f, false, true) == "Time: 01:00:00.125",
    "hour display retains milliseconds");

var data = new GokzHudData(true, true, true, false, RunState.Stopped, 0, 250, 0, true,
    false, false, SpeedIndicator.Normal, default, .5f, null, null);
var shown = HudScreenPresentation.Build(data, 800, 600, Measure);
var hidden = HudScreenPresentation.Build(data with { ShowStoppedTimer = false }, 800, 600, Measure);
Check(shown.Texts.Any(t => t.Text == "Time: Stopped") && !hidden.Texts.Any(t => t.Text.StartsWith("Time:")),
    "stopped timer visibility in positioned HUD");
Check(shown.Texts.Single(t => t.Text == "250").Pixels.Y == hidden.Texts.Single(t => t.Text == "250").Pixels.Y,
    "empty timer retains its line advance");
var precise = HudScreenPresentation.Build(data with { State = RunState.Running, Seconds = 1.125f, PreciseTimer = true },
    800, 600, Measure);
Check(precise.Texts.Any(t => t.Text == "Time: 00:01.125"), "positioned HUD precision");
var clock = new RunClock(); clock.Start(0); clock.Tick(.125f);
Check(CheckpointMenu.Build(clock, 0, true, true, true, true, true).Time == "00:00.125" &&
    CheckpointMenu.Build(clock, 0, true, true, true, true).Time == "00:00.12", "checkpoint timer precision");
Console.WriteLine($"{passed} checks passed");
