using System.Numerics;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class JumpStatsSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("jump tiers and strafe statistics", () =>
        {
            Check(JumpStatistics.Tier(JumpKind.LongJump, MovementMode.Vanilla, 250) == JumpTier.Wrecker, "vanilla tier");
            Check(JumpStatistics.Tier(JumpKind.Bhop, MovementMode.KzTimer, 356.9f) == JumpTier.Ownage, "KZ tier");
            Check(JumpStatistics.Tier(JumpKind.Bhop, MovementMode.SimpleKz, 214.9f) == JumpTier.None, "tier floor");
            var stats = new JumpStatistics();
            float unit = SourcePlayer.UnitPerHu;
            Vector3 Speed(float hu) => Vector3.UnitZ * (hu * unit);
            var frame = new JumpFrame(1, Vector3.Zero, new(0, 1, 1), Speed(250), Speed(255),
                Vector3.UnitY, true, false, 250, true, true, 1, 1f / 128, MovementMode.SimpleKz);
            Check(stats.Observe(frame).Started, "takeoff");
            stats.Observe(frame with { Position = new(0, 1, 2), Velocity = Speed(260), WasGrounded = false, YawDeltaDegrees = -1 });
            stats.Observe(frame with { Position = new(2, 1, 3), Velocity = Speed(255), WasGrounded = false, YawDeltaDegrees = 0 });
            var done = stats.Observe(frame with { Position = new(3, 0, 4), Velocity = Speed(250),
                WasGrounded = false, Grounded = true, YawDeltaDegrees = 0 }).Completed;
            Check(done != null && done.Kind == JumpKind.LongJump && done.Perfect && done.Ducked, "result flags");
            Check(MathF.Abs(done!.DistanceHu - (5 * SourcePlayer.HuPerUnit + 32)) < .001f, "distance includes hull width");
            Check(MathF.Abs(done.Airtime - 4f / 128) < .00001f && MathF.Abs(done.SyncPercent - 50) < .01f, "time and sync");
            Check(done.Strafes == 2 && done.StrafeStats[0].Ticks == 1 && done.StrafeStats[1].Ticks == 3 &&
                MathF.Abs(done.StrafeStats[1].LossHu - 10) < .01f, "strafe accumulation");
            Check(MathF.Abs(done.MaxSpeedHu - 260) < .01f && MathF.Abs(done.LandingSpeedHu - 250) < .01f, "speed sampling");
            var suppressed = stats.Observe(frame with { Count = 2 }, enabled: false);
            Check(!suppressed.Started && suppressed.Completed == null, "suppression emitted a result");
            Check(ReferenceEquals(stats.Last, done), "suppression erased result");
            var resumed = stats.Observe(frame with { Count = 2, WasGrounded = false, Grounded = true });
            Check(resumed.Started && resumed.Completed == null, "count changed while observation was skipped");
        });
        run("jump statistics freeze while observation is disabled", () =>
        {
            var stats = new JumpStatistics();
            var frame = new JumpFrame(1, Vector3.Zero, new(0, 1, 0), Vector3.Zero, Vector3.UnitZ,
                Vector3.UnitY, true, false, 0, false, false, 1, 1f / 128, MovementMode.KzTimer);
            Check(stats.Observe(frame).Started, "start");
            Check(stats.Observe(frame with { WasGrounded = false }, false).Completed == null, "disabled air");
            Check(stats.Observe(frame with { WasGrounded = false, Grounded = true }, false).Completed == null, "disabled landing");
            var resumed = stats.Observe(frame with { WasGrounded = true, Grounded = true });
            Check(resumed.Completed != null && MathF.Abs(resumed.Completed.Airtime - 2f / 128) < 1e-6f,
                "observed landing after a skipped interval");
        });
        run("measure uses 3D player origins and HU", () =>
        {
            var measure = new MeasureTool();
            measure.SetSecond(new(1, 2, 3));
            Check(measure.HasFirstPoint && measure.DistanceHu == 0, "first point initialization");
            measure.SetFirst(Vector3.Zero);
            measure.SetSecond(new(3, 4, 0));
            Check(MathF.Abs(measure.DistanceHu - 5 * SourcePlayer.HuPerUnit) < .001f, "3D distance");
            bool rejected = false;
            try { measure.SetFirst(new(float.NaN, 0, 0)); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected && measure.FirstPoint == Vector3.Zero, "invalid point");
            measure.Clear();
            Check(!measure.HasFirstPoint && measure.DistanceHu == 0, "clear");
        });
    }
}
