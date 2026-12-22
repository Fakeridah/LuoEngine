using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class RunClockSuite
{
    public static void Run(Action<string, Action> run)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        run("run clock source reset and course boundaries", () =>
        {
            var clock = new RunClock();
            clock.Start(-3);
            Check(clock.Course == 0, "StartRun clamps its argument");
            clock.EnterZone(-7);
            clock.CheckpointReached(9);
            clock.Teleported();
            clock.Tick(1f/128);
            clock.Reset();
            Check(clock.State == RunState.Stopped && clock.Course == -7 &&
                clock.Checkpoint == 0 && clock.Teleports == 0 && clock.Valid && clock.Seconds == 0,
                "ResetRun must preserve the zone course");
            clock.RestoreCourse(-2, 4);
            Check(clock.Course == -2 && clock.Checkpoint == 4, "saved course was clamped");
            clock.Start(-2);
            Check(clock.Course == 0 && clock.Checkpoint == 0, "restart must clamp and reset");
        });

        run("run clock pause, finish and stopped state", () =>
        {
            var clock = new RunClock();
            Check(!clock.Pause(false) && !clock.Resume() && !clock.Finish(), "stopped guards");
            clock.Start(3);
            clock.Tick(1f/128);
            Check(!clock.Pause(true) && clock.Pause(false) && !clock.Pause(false), "pause guards");
            clock.Tick(1);
            Check(clock.Seconds == 1f/128 && clock.Resume() && !clock.Resume(), "pause time");
            clock.Tick(2f/128);
            Check(clock.Pause(false) && clock.Finish() && !clock.Finish(), "finish while paused");
            clock.Tick(1);
            Check(clock.State == RunState.Finished && clock.Seconds == 3f/128, "finished time");
            clock.Stop();
            Check(clock.State == RunState.Stopped && clock.Seconds == 3f/128 && clock.Course == 3,
                "stop must retain result");
        });

        run("run clock source float accumulation", () =>
        {
            var clock = new RunClock();
            clock.Start(0);
            float expected = 0, dt = .6f / 128;
            for (int i = 0; i < 12000; i++) { expected += dt; clock.Tick(dt); }
            Check(clock.Seconds == (double)expected, "source float accumulation differs");
        });

        run("run clock rejects invalid tick intervals", () =>
        {
            var clock = new RunClock();
            clock.Start(1);
            foreach (float dt in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                bool threw = false;
                try { clock.Tick(dt); } catch (ArgumentOutOfRangeException) { threw = true; }
                Check(threw && clock.Seconds == 0 && clock.State == RunState.Running, "invalid tick mutated clock");
            }
        });
    }
}
