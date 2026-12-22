using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class SubtitleSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("subtitle timeline ordering, replacement and hide", () =>
        {
            var timeline = new SubtitleTimeline();
            timeline.Start([new(2, ""), new(1, "first"), new(1, "second"), new(0, "start")]);
            Check(timeline.Current == "start", "initial line");
            timeline.Advance(.5f); Check(timeline.Current == "start", "wait");
            timeline.Advance(.5f); Check(timeline.Current == "second", "stable order");
            timeline.Advance(1); Check(timeline.Current == "", "hide");
            timeline.Start([new(0, "replacement"), new(5, "later")]);
            timeline.Stop(); timeline.Advance(10);
            Check(timeline.Current == "" && timeline.Elapsed == 0, "stop cancels pending cues");
            bool rejected = false;
            try { timeline.Start([new(float.NaN, "invalid")]); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid time");
        });
    }
}
