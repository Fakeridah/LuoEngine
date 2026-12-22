using System.Numerics;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class RaceDiagnosticsSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("local race participants and finish order", () =>
        {
            var race = new RaceSession();
            var events = new List<string>();
            race.Started += () => events.Add("start");
            race.RacerFinished += r => events.Add(r.Racer + ":" + r.Placement);
            race.Ended += () => events.Add("end");
            Check(race.Register(RaceSession.LocalRacer) && race.Register("second") && !race.Register("second"), "registration");
            race.Begin(); race.Tick(.25f);
            Check(race.Finish("second") && !race.Finish("second"), "finish guard");
            race.Tick(.5f);
            Check(race.Finish(RaceSession.LocalRacer) && !race.Active, "race end");
            Check(events.SequenceEqual(new[] { "start", "second:1", "local:2", "end" }) &&
                race.Finishes.Single(f => f.Racer == RaceSession.LocalRacer).Seconds == .75, "events and time");
            race.Tick(1); Check(race.Seconds == .75, "stopped timer");
            race.Begin(); Check(race.Seconds == 0 && race.Finishes.Count == 0, "restart");
            race.Finish(RaceSession.LocalRacer); race.Unregister("second");
            Check(race.Active && race.Finishes.Count == 1, "unregister preserves result and active state");
            Check(race.Finish("second") && !race.Active, "unregistered finisher");
        });
        run("movement diagnostic thresholds and sampling", () =>
        {
            var diagnostics = new MovementDiagnostics();
            float unit = SourcePlayer.UnitPerHu;
            Check(MathF.Abs(MovementDiagnostics.Threshold(MovementMode.SimpleKz) - 35.34375f) < .001f &&
                MathF.Abs(MovementDiagnostics.Threshold(MovementMode.KzTimer) - 23.625f) < .001f, "mode thresholds");
            diagnostics.Reset(Vector3.Zero);
            Check(diagnostics.Sample(new(0, 0, 30 * unit), MovementMode.SimpleKz, true) == null, "simple threshold");
            diagnostics.Reset(Vector3.Zero);
            Check(diagnostics.Sample(new(0, 0, 30 * unit), MovementMode.KzTimer, true) is { }, "KZ violation");
            diagnostics.Sample(new(0, 0, 1000 * unit), MovementMode.KzTimer, false);
            Check(diagnostics.Sample(new(0, 0, 1001 * unit), MovementMode.KzTimer, true) == null &&
                diagnostics.Violations == 1, "disabled sampling baseline");
        });
    }
}
