using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

// D33 role check: GOKZ IsHitPerfJump timing.
// Reference: GokzKzTimerMovement.cs:1531,2262-2277
//   _landedThisTick = _landingTick == _movementTick - 1
//   KZTimer/Vanilla: perf requires landing on the PREVIOUS tick.
// A jump in the SAME tick as landing must NOT be a perfect jump.
static class PerfectJumpCheck
{
    static int failures;
    static void Check(bool ok, string name, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " :: " + detail : "")}");
        if (!ok) failures++;
    }

    // Deterministic world: any downward hull sweep hits a flat floor, so the
    // player is always grounded. This isolates the perf-jump timing rule.
    sealed class FloorWorld : IPhysicsWorld
    {
        public void Dispose() { }
        public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) { }
        public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) => 1;
        public void Remove(uint body) { }
        public void SetPose(uint body, Vector3 position, Quaternion rotation) { }
        public BodyPose GetPose(uint body) => new(Vector3.Zero, Quaternion.Identity);
        public void SetVelocity(uint body, Vector3 velocity) { }
        public Vector3 GetVelocity(uint body) => Vector3.Zero;
        public void SetGravity(Vector3 gravity) { }
        public void Step(float dt) { }
        public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
        public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
        public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        {
            if (displacement.Y < -1e-6f)
                return new[] { new PhysicsHit(1, 1, 1f, 0f, Vector3.UnitY, center + displacement) };
            return Array.Empty<PhysicsHit>();
        }
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => Array.Empty<PhysicsHit>();
    }

    public static int Run()
    {
        var lastLandingField = typeof(SourcePlayer).GetField("lastLanding",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var jumpInput = new InputState { JumpPressed = true };
        var idle = new InputState();

        // Scenario A: landing in the SAME tick as jump.
        // Simulate by forcing lastLanding to the current tick right before jump.
        // With FloorWorld the player is grounded; Land() would also set lastLanding=Tick,
        // so we set it explicitly to mirror the same-tick landing+jump condition.
        foreach (var mode in new[] { MovementMode.KzTimer, MovementMode.SimpleKz, MovementMode.Vanilla })
        {
            var player = new SourcePlayer(new FloorWorld(), Vector3.Zero, Quaternion.Identity, mode);
            // One idle step to establish ground state (Tick=1).
            player.Step(idle, SourcePlayer.TickInterval);
            // Force "landed this tick": set lastLanding to the tick that the jump step will use.
            // Step() increments Tick, so next jump step is Tick+1; set lastLanding = Tick+1 to
            // reproduce a same-tick landing.
            lastLandingField.SetValue(player, player.Tick + 1);
            player.Step(jumpInput, SourcePlayer.TickInterval);
            bool perf = player.PerfectJump;
            if (mode == MovementMode.SimpleKz)
            {
                // SimpleKZ second window (<=3) can still grant perf within 3 ticks;
                // report but do not fail on the window, only assert no same-tick grant.
                Check(!perf, $"{mode}: same-tick landing+jump is NOT perf", $"perf={perf}");
            }
            else
            {
                Check(!perf, $"{mode}: same-tick landing+jump is NOT perf", $"perf={perf}");
            }
        }

        // Scenario B: landing on the PREVIOUS tick -> KZTimer perf = true.
        // Vanilla intentionally never grants PerfectJump (Mode != Vanilla gate).
        foreach (var mode in new[] { MovementMode.KzTimer })
        {
            var player = new SourcePlayer(new FloorWorld(), Vector3.Zero, Quaternion.Identity, mode);
            player.Step(idle, SourcePlayer.TickInterval);
            // jump step will be Tick+1; landing on Tick => gap=1 => perf.
            lastLandingField.SetValue(player, player.Tick);
            player.Step(jumpInput, SourcePlayer.TickInterval);
            Check(player.PerfectJump, $"{mode}: landing previous tick IS perf", $"perf={player.PerfectJump}");
        }

        Console.WriteLine(failures == 0 ? "PERFJUMP ALL PASS" : $"PERFJUMP {failures} FAILED");
        return failures;
    }
}
