using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using LUO.Game;
using LUO.Game.Gameplay;
using LUO.Game.Movement;
using Luo.Gameplay.Tests;

static class Program
{
    private static int passed, failed;
    private static readonly float Dt = SourcePlayer.TickInterval;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    private static void Run(string name, Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e); }
    }
    private static uint Box(IPhysicsWorld world, Vector3 pos, Vector3 half, uint id, bool sensor = false) =>
        world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half, Sensor = sensor },
            pos, Quaternion.Identity, Vector3.One, id);
    private static void Floor(IPhysicsWorld world) =>
        Box(world, new(0, -.2f, 3), new(15, .2f, 20), 1);
    private static InputState Move(float x, float z, bool jump = false, bool held = false, bool duck = false) =>
        new() { Move = new Vector2(x, z), JumpPressed = jump, JumpHeld = held, Crouch = duck };

    private static void MovementSuite(string name, Func<IPhysicsWorld> create)
    {
        PlayerCameraSettingsSuite.Run(Run, name, create);
        PlayerCollisionLayerSuite.Run(Run, name, create);
        Run(name + " acceleration and speed sampling", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 1), Dt);
            Console.WriteLine($"  tick={p.Tick} grounded={p.Grounded} speed={p.HorizontalSpeedHu:F4} HU/s");
            Check(p.Grounded && MathF.Abs(p.HorizontalSpeedHu - 6.5f * 250f / 128f) < .1f, "first ground acceleration");
            for (int i = 1; i < 128; i++) p.Step(Move(0, 1), Dt);
            Console.WriteLine($"  tick={p.Tick} speed={p.HorizontalSpeedHu:F4} HU/s z={p.Feet.Z:F4}");
            Check(MathF.Abs(p.HorizontalSpeedHu - 250) < .2f, "ground wish-speed limit");
            Check(p.Feet.Z > 3, "forward motion");
        });
        Run(name + " KZTimer W+A+D ground prestrafe cap", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            float peak = 0;
            for (int i = 0; i < 1200; i++)
            {
                // W+A+D: merged Move.X cancels to 0, but both strafe keys are down.
                var input = new InputState
                {
                    Move = new Vector2(0, 1), Look = new Vector2(.02f, 0),
                    MoveForwardHeld = true, MoveLeftHeld = true, MoveRightHeld = true
                };
                p.Step(input, Dt);
                peak = MathF.Max(peak, p.HorizontalSpeedHu);
            }
            Console.WriteLine($"  tick={p.Tick} peak={peak:F2} HU/s pre={p.PrestrafeMultiplier:F4} grounded={p.Grounded}");
            Check(peak > 250f && peak <= 276.5f, $"prestrafe cap {peak:F2}");
        });
        Run(name + " Source duck walk and analog acceleration", () =>
        {
            using var world = create(); Floor(world);
            var duck = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            duck.Step(Move(0, 1, duck: true), Dt);
            float duckSpeed = duck.HorizontalSpeedHu;
            Check(!duck.Crouched && MathF.Abs(duckSpeed - 6.5f * 250f * .34f / 128f) < .03f,
                $"duck transition acceleration {duckSpeed}");
            var walk = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            walk.Step(new InputState { Move = new(0, 1), Sprint = true }, Dt);
            Check(MathF.Abs(walk.HorizontalSpeedHu - 6.5f * 250f * .52f / 128f) < .03f,
                $"walk acceleration {walk.HorizontalSpeedHu}");
            walk.SetVelocity(Vector3.UnitZ * (220f * SourcePlayer.UnitPerHu));
            walk.Step(new InputState { Move = new(0, 1), Sprint = true }, Dt);
            Check(MathF.Abs(walk.HorizontalSpeedHu - 220f * (1 - 5f / 128f)) < .05f,
                $"walk deceleration {walk.HorizontalSpeedHu}");
            var analog = new SourcePlayer(world, new(0, 100, 0), Quaternion.Identity, MovementMode.KzTimer);
            analog.Step(Move(0, .01f), Dt);
            Check(MathF.Abs(analog.HorizontalSpeedHu - 100f * 4.5f / 128f) < .03f,
                $"analog air acceleration {analog.HorizontalSpeedHu}");
            Console.WriteLine($"  {name} tick=1 duck={duckSpeed:F4} walk={6.5f * 250f * .52f / 128f:F4} analogAir={analog.HorizontalSpeedHu:F4} HU/s");
        });
        Run(name + " Source step with limited headroom", () =>
        {
            foreach (float ceilingBottom in new[] { 1.60f, 1.49f })
            {
                using var world = create(); Floor(world);
                Box(world, new(0, .09f, 2), new(2, .09f, 1), 2);
                Box(world, new(0, ceilingBottom + .05f, 2), new(2, .05f, 2), 3);
                var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
                for (int i = 0; i < 55; i++) p.Step(Move(0, 1), Dt);
                Console.WriteLine($"  {name} ceiling={ceilingBottom:F2} tick={p.Tick} feet={p.Feet} speed={p.HorizontalSpeedHu:F4} HU/s");
                if (ceilingBottom > 1.5f)
                    Check(p.Feet.Z > 1.15f && p.Feet.Y > .17f, "failed to step within available headroom");
                else
                    Check(p.Feet.Z < .72f && p.Feet.Y < .02f, "stepped through insufficient headroom");
            }
        });
        if (name == "boxes") Run("Source ground quadrant fallback", () =>
        {
            using var world = new BoxTestWorld();
            Floor(world);
            var probes = new List<Vector3>();
            bool allowLast = true, fullHasFloor = false;
            world.SweepOverride = (center, half, delta) =>
            {
                if (delta.Y >= -.01f || delta.Length() > .5f || half.Y < .6f) return null;
                probes.Add(center);
                bool last = half.X < SourcePlayer.Radius * .75f && center.X > 0 && center.Z < 0;
                Vector3 normal = allowLast && last ? Vector3.UnitY : new Vector3(0, .5f, .8660254f);
                float fraction = Math.Clamp((center.Y - half.Y) / -delta.Y, 0, 1);
                if (fullHasFloor && half.X >= SourcePlayer.Radius * .75f)
                    return new[] {
                        new PhysicsHit(2, 2, .0001f, 0, new(0, .5f, .8660254f), Vector3.Zero),
                        new PhysicsHit(1, 1, fraction, 0, Vector3.UnitY, Vector3.Zero)
                    };
                return new[] { new PhysicsHit(1, 1, fraction, 0, normal, Vector3.Zero) };
            };
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            p.Step(Move(0, 0), Dt);
            Check(p.Grounded && p.GroundBody == 1, "standable last quadrant was missed");
            var quadrants = probes.Where(v => MathF.Abs(v.X) > .05f).ToArray();
            Check(quadrants.Length >= 4 && quadrants[0].X < 0 && quadrants[0].Z < 0 &&
                quadrants[1].X > 0 && quadrants[1].Z > 0 && quadrants[2].X < 0 && quadrants[2].Z > 0 &&
                quadrants[3].X > 0 && quadrants[3].Z < 0, "quadrant order");
            allowLast = false;
            p.Step(Move(0, 0), Dt);
            Check(!p.Grounded, "steep quadrants counted as ground");
            fullHasFloor = true;
            var multi = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            multi.Step(Move(0, 0), Dt);
            Check(multi.Grounded && multi.GroundBody == 1, "full-hull standable hit behind steep contact");
        });
        Run(name + " wall slide", () =>
        {
            using var world = create(); Floor(world);
            Box(world, new(1.5f, 1.5f, 3), new(.1f, 1.5f, 12), 2);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            for (int i = 0; i < 256; i++) p.Step(Move(1, 1), Dt);
            Console.WriteLine($"  tick={p.Tick} feet={p.Feet} velocity={p.Velocity}");
            Check(p.Feet.X <= 1.4f - SourcePlayer.Radius + .008f, "penetrated wall");
            Check(p.Feet.Z > 3, "failed to slide along wall");
        });
        Run(name + " two-plane corner and escape", () =>
        {
            using var world = create(); Floor(world);
            Box(world, new(1.5f, 1.5f, 3), new(.1f, 1.5f, 8), 2);
            Box(world, new(3, 1.5f, 1.5f), new(8, 1.5f, .1f), 3);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            for (int i = 0; i < 128; i++) p.Step(Move(1, 1), Dt);
            Vector3 corner = p.Feet;
            Check(corner.X <= 1.4f - SourcePlayer.Radius + .008f &&
                  corner.Z <= 1.4f - SourcePlayer.Radius + .008f, $"corner penetration {corner}");
            Check(MathF.Abs(p.HorizontalSpeedHu) < 1, $"corner velocity {p.Velocity}");
            for (int i = 0; i < 32; i++) p.Step(Move(-1, -1), Dt);
            Check(p.Feet.X < corner.X - .4f && p.Feet.Z < corner.Z - .4f, $"cannot escape {p.Feet}");
            Console.WriteLine($"  {name} corner={corner} escape tick={p.Tick} feet={p.Feet} speed={p.HorizontalSpeedHu:F4} HU/s");
        });
        Run(name + " crouch and blocked stand", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            for (int i = 0; i < 40; i++) p.Step(Move(0, 0, duck: true), Dt);
            Check(p.Crouched && p.DuckAmount == 1, "did not crouch");
            uint ceiling = Box(world, new(0, 1.2f, 0), new(2, .1f, 2), 2);
            for (int i = 0; i < 40; i++) p.Step(Move(0, 0), Dt);
            Check(p.Crouched, "stood through ceiling");
            world.Remove(ceiling);
            for (int i = 0; i < 40; i++) p.Step(Move(0, 0), Dt);
            Check(!p.Crouched && p.DuckAmount == 0, "failed to stand after clearing ceiling");
        });
        Run(name + " Source duck timing and mode rules", () =>
        {
            using var world = create(); Floor(world);
            foreach (var mode in Enum.GetValues<MovementMode>())
            {
                var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                p.Step(Move(0, 0), Dt);
                p.Step(Move(0, 0, duck: true), Dt);
                float first = p.DuckAmount;
                Check(MathF.Abs(first - 6.0234375f * .8f * Dt) < 1e-5f &&
                    p.EyeDuckAmount < first, mode + " initial duck and eye spline");
                for (int i = 0; i < 80 && !p.Crouched; i++) p.Step(Move(0, 0, duck: true), Dt);
                Check(p.Crouched, mode + " failed to crouch");
                long fullTick = p.Tick;
                for (int i = 0; i < 80 && p.Crouched; i++) p.Step(Move(0, 0), Dt);
                float before = p.DuckAmount;
                p.Step(Move(0, 0, duck: true), Dt);
                Check(mode == MovementMode.Vanilla ? p.DuckAmount < before : p.DuckAmount > before,
                    mode + " consecutive duck interval");
                Console.WriteLine($"  {name} {mode} first={first:F6} fullTick={fullTick} re-press={p.DuckAmount:F6} duckSpeed={p.DuckSpeed:F4}");

                var falling = new SourcePlayer(world, new(0, .3f, 0), Quaternion.Identity, mode);
                falling.Step(Move(0, 0, duck: true), Dt);
                Check(falling.Crouched && falling.DuckAmount == 1, mode + " air duck");
                for (int i = 0; i < 120 && !falling.Grounded; i++) falling.Step(Move(0, 0, duck: true), Dt);
                Check(falling.Grounded, mode + " duck landing");
                falling.Step(Move(0, 0), Dt);
                Check(mode == MovementMode.Vanilla ? falling.DuckAmount < 1 : falling.DuckAmount == 1,
                    mode + " landing unduck delay");
            }
        });
        Run(name + " bounded crouch overlap recovery", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, new(0, -.04f, 0), Quaternion.Identity, MovementMode.KzTimer);
            for (int i = 0; i < 45 && !p.Crouched; i++) p.Step(Move(0, 0, duck: true), Dt);
            Check(p.Crouched && p.Feet.Y >= -.002f && p.Feet.Y < .04f,
                $"crouch overlap recovery {p.Feet}");
            Console.WriteLine($"  {name} crouch overlap tick={p.Tick} feet={p.Feet}");
        });
        Run(name + " jump and held jump", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            float initial = Vector3.Dot(p.Velocity, p.Up) * SourcePlayer.HuPerUnit;
            Check(!p.Grounded && initial > 290 && initial < 303, "jump impulse");
            float peak = p.Feet.Y;
            bool landed = false, jumpedAgain = false;
            for (int i = 0; i < 150; i++)
            {
                p.Step(Move(0, 0, held: true), Dt);
                peak = MathF.Max(peak, p.Feet.Y);
                if (landed && !p.Grounded) jumpedAgain = true;
                landed |= p.Grounded;
            }
            Console.WriteLine($"  initial post-step={initial:F3} HU/s peak={peak:F4} landed={landed}");
            Check(landed && !jumpedAgain && peak > 1 && peak < 1.2f, "jump arc or held jump");
        });
        Run(name + " step", () =>
        {
            using var world = create(); Floor(world);
            Box(world, new(0, .1f, 1.8f), new(2, .1f, .5f), 2);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            float peak = 0;
            for (int i = 0; i < 100; i++) { p.Step(Move(0, 1), Dt); peak = MathF.Max(peak, p.Feet.Y); }
            Check(p.Feet.Z > 2.5f && peak >= .19f, $"step failed: feet={p.Feet} peak={peak}");
        });
        Run(name + " reverse gravity and noclip", () =>
        {
            using var world = create(); Floor(world);
            Box(world, new(0, 3.2f, 0), new(3, .2f, 3), 2);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            var center = p.Feet + p.Up * (p.Height / 2);
            p.SetGravity(-1);
            Check(Vector3.Distance(center, p.Feet + p.Up * (p.Height / 2)) < 1e-5f, "gravity moved hull center");
            for (int i = 0; i < 150; i++) p.Step(Move(0, 0), Dt);
            Check(p.Grounded && MathF.Abs(p.Feet.Y - 3) < .015f, $"ceiling ground {p.Feet}");
            p.SetNoclip(true);
            for (int i = 0; i < 32; i++) p.Step(Move(0, 1), Dt);
            Check(p.Noclip && p.Feet.Z > 1, "noclip did not move");
        });
        Run(name + " Source component velocity bounds", () =>
        {
            using var world = create();
            foreach (var mode in Enum.GetValues<MovementMode>())
            {
                float limit = mode == MovementMode.KzTimer ? 2000 : 3500;
                var p = new SourcePlayer(world, new(0, 10000, 0), Quaternion.Identity, mode);
                p.SetVelocity(new Vector3(limit + 500, 0, limit + 500) * SourcePlayer.UnitPerHu);
                p.Step(Move(0, 0), Dt);
                Vector3 hu = p.Velocity * SourcePlayer.HuPerUnit;
                Check(MathF.Abs(hu.X - limit) < .02f && MathF.Abs(hu.Z - limit) < .02f &&
                    p.HorizontalSpeedHu > limit * 1.4f, mode + " component bound");
                Console.WriteLine($"  {name} {mode} tick={p.Tick} velocity={hu} HU/s speed={p.HorizontalSpeedHu:F4} HU/s");
            }
            var invalid = new SourcePlayer(world, new(float.NaN, 10000, 0), Quaternion.Identity);
            invalid.SetVelocity(new(float.PositiveInfinity, float.NaN, 1));
            invalid.Step(Move(0, 0), Dt);
            Check(float.IsFinite(invalid.Feet.X) && float.IsFinite(invalid.Velocity.LengthSquared()),
                "non-finite state");
        });
        Run(name + " no global speed clamp", () =>
        {
            using var world = create();
            var p = new SourcePlayer(world, new(0, 5, 0), Quaternion.Identity, MovementMode.KzTimer);
            p.SetVelocity(new(0, 0, 15));
            p.Step(Move(0, 0), Dt);
            Check(p.HorizontalSpeedHu > 780, "unconditional speed cap");
        });
    }

    private static void KzTimerSlopeFixTest()
    {
        float angle = 20 * MathF.PI / 180;
        Vector3 up = Vector3.UnitY, normal = new(0, MathF.Cos(angle), MathF.Sin(angle));
        Vector3 downhill = new(0, -4, 4), uphill = new(0, -4, -4);
        Vector3 boosted = GokzSlopeFix.Apply(downhill, normal, up);
        Check(boosted.Y == 0 && boosted.Z > downhill.Z + .8f, $"downhill boost {boosted}");
        Check(GokzSlopeFix.Apply(uphill, normal, up) == uphill, "uphill changed");
        Check(GokzSlopeFix.Apply(downhill, up, up) == downhill, "flat changed");
        Check(GokzSlopeFix.Apply(downhill, new(0, .6f, .8f), up) == downhill, "surf slope changed");
        Vector3 reverse = GokzSlopeFix.Apply(new(0, 4, 4), new(0, -normal.Y, normal.Z), -up);
        Check(Vector3.Distance(reverse, boosted) < 1e-5f, "reverse gravity slope");
        Console.WriteLine($"  KZTimer slope 20deg incoming={downhill} corrected={boosted}");
    }

    private static void NativeSlopeLandingTest()
    {
        using var world = new NativePhysicsWorld();
        float angle = 20 * MathF.PI / 180;
        Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
        Vector3 normal = Vector3.Transform(Vector3.UnitY, rotation);
        world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(6, .2f, 8) },
            new(0, -.2f, 0), rotation, Vector3.One, 1);
        float z = -3;
        float y = -.2f + (.2f - normal.Z * (z - SourcePlayer.Radius + .001f)) / normal.Y + .01f;
        var p = new SourcePlayer(world, new(0, y, z), Quaternion.Identity, MovementMode.KzTimer);
        p.SetVelocity(new(0, -4, 4));
        p.Step(Move(0, 0), Dt);
        Console.WriteLine($"  Jolt slope tick={p.Tick} grounded={p.Grounded} feet={p.Feet} velocity={p.Velocity} speed={p.HorizontalSpeedHu:F4} HU/s");
        Check(p.Grounded && p.HorizontalSpeedHu > 225, "downhill landing did not retain slope boost");
        foreach (var mode in new[] { MovementMode.KzTimer, MovementMode.SimpleKz, MovementMode.Vanilla })
        {
            var falling = new SourcePlayer(world, new(0, y + .8f, z), Quaternion.Identity, mode);
            falling.SetVelocity(new(0, -4, 4));
            for (int i = 0; i < 120 && !falling.Grounded; i++) falling.Step(Move(0, 0), Dt);
            Console.WriteLine($"  Jolt {mode} slope landing tick={falling.Tick} feet={falling.Feet} velocity={falling.Velocity} speed={falling.HorizontalSpeedHu:F4} HU/s");
            Check(falling.Grounded && float.IsFinite(falling.HorizontalSpeedHu), mode + " fall did not land");
            Check(mode == MovementMode.Vanilla ? MathF.Abs(falling.HorizontalSpeedHu - 209.9738f) < 1 :
                falling.HorizontalSpeedHu > 280, mode + " downhill landing speed");
        }
    }

    private static void KzTimerPrestrafeTest()
    {
        var pre = new KzTimerPrestrafe();
        float t = Dt;
        Check(pre.Update(true, true, false, false, true, 248.9f, true, t) == 1, "speed threshold");
        float first = pre.Update(true, true, false, false, true, 250, true, t);
        Check(MathF.Abs(first - 1.0018f) < 1e-6f && pre.TurnTicks == 1, "first increment");
        Check(pre.Update(true, true, false, false, false, 250, true, t + Dt) == 1 &&
              MathF.Abs(pre.StoredMultiplier - first) < 1e-6f && pre.TurnTicks == 0, "temporary return");
        Check(MathF.Abs(pre.Update(false, false, false, false, false, 0, false, t + 1) - first) < 1e-6f,
            "airborne stored value");
        Check(pre.Update(true, false, false, false, false, 250, true, t + .201f) == 1 &&
              pre.StoredMultiplier == 1, "idle reset");
        pre.Reset();
        float value = 0;
        for (int i = 1; i <= 74; i++)
            value = pre.Update(true, true, false, false, true, 250, true, i * Dt);
        int ticks = pre.TurnTicks;
        float decayed = pre.Update(true, true, false, false, true, 250, true, 75 * Dt);
        Check(ticks == 74 && pre.TurnTicks == 73 && MathF.Abs(decayed - (value - .0045f)) < 1e-6f,
            "turn window decay");
        pre.Reset();
        Check(pre.Update(true, true, true, false, true, 250, false, Dt) > 1, "backward velocity turn");
        Console.WriteLine($"  KZTimer tick=74 multiplier={value:F6} tick=75 multiplier={decayed:F6}");
    }

    private static void ModeSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " KZTimer temporary prestrafe return", () =>
        {
            using var world = create(); Floor(world);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            p.Step(Move(0, 0), Dt);
            p.SetVelocity(Vector3.UnitZ * (250f * SourcePlayer.UnitPerHu));
            p.Step(new InputState { Move = new(1, 1), Look = new(.002f, 0) }, Dt);
            float stored = p.PrestrafeMultiplier;
            Check(MathF.Abs(stored - 1.0018f) < 1e-6f, "valid turn multiplier");
            p.Step(new InputState { Move = new(0, 1), Look = new(.002f, 0) }, Dt);
            Check(p.PrestrafeMultiplier == 1, "turn without strafe must return 1");
            p.Step(Move(0, 1, jump: true, held: true), Dt);
            p.Step(Move(0, 1), Dt);
            Check(!p.Grounded && MathF.Abs(p.PrestrafeMultiplier - stored) < 1e-6f,
                "stored multiplier lost in air");
            Console.WriteLine($"  {name} tick={p.Tick} multiplier={p.PrestrafeMultiplier:F6} speed={p.HorizontalSpeedHu:F4} HU/s");
        });
        Run(name + " mode-specific ground prestrafe", () =>
        {
            var speeds = new Dictionary<MovementMode, float>();
            foreach (var mode in Enum.GetValues<MovementMode>())
            {
                using var world = create(); Floor(world);
                var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                for (int i = 0; i < 128; i++) p.Step(Move(0, 1), Dt);
                for (int i = 0; i < 60; i++)
                    p.Step(new InputState { Move = new(.7f, .7f), Look = new(.002f, 0) }, Dt);
                speeds[mode] = p.HorizontalSpeedHu;
                Console.WriteLine($"  {mode} tick={p.Tick} speed={p.HorizontalSpeedHu:F4} HU/s");
            }
            Check(speeds[MovementMode.Vanilla] <= 250.1f, "vanilla prestrafe");
            Check(speeds[MovementMode.SimpleKz] > 250 && speeds[MovementMode.KzTimer] > 250,
                "KZ prestrafe did not increase speed");
        });
    }
    private static void EnvironmentSuite(string name, Func<IPhysicsWorld> create)
    {
        static SceneObject Volume(uint id, Vector3 pos, Vector3 half, string role, bool sensor) => new()
        {
            Id = id, Position = pos, Role = role,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half, Sensor = sensor }
        };
        static void Add(IPhysicsWorld world, SceneObject obj) =>
            world.AddBody(obj.Collider!, obj.Position, obj.Rotation, obj.Scale, obj.Id);
        Run(name + " water levels and swim", () =>
        {
            using var world = create();
            var water = Volume(41, new(0, 0, 0), new(8, 1, 8), "water", true);
            Add(world, water);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: [water]);
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            Check(p.Water == WaterLevel.Waist && p.Velocity.Y > 90 * SourcePlayer.UnitPerHu, "waist swim impulse");
            p.Reset(new(0, -1, 0), Quaternion.Identity);
            p.Step(Move(0, 1), Dt);
            Check(p.Water == WaterLevel.Eyes && p.Velocity.Z > 0, "submerged acceleration");
            p.Reset(new(0, 2, 0), Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Check(p.Water == WaterLevel.None, "water exit");
        });
        Run(name + " slime swim and water jump", () =>
        {
            using var world = create();
            var water = Volume(51, new(0, 0, 0), new(8, 1, 8), "water", true);
            water.Properties["waterType"] = "slime";
            Add(world, water);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: [water]);
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            Check(p.Velocity.Y * SourcePlayer.HuPerUnit is > 90 and < 95, "slime swim impulse after friction and acceleration");
            p.Reset(Vector3.Zero, Quaternion.Identity);
            var ledge = Volume(52, new(0, .25f, .5f), new(1, .25f, .1f), "", false);
            Add(world, ledge);
            p.SetVelocity(new(0, 0, 2));
            p.Step(Move(0, 1), Dt);
            Check(p.Velocity.Y * SourcePlayer.HuPerUnit > 200, $"water jump did not start: {p.Velocity}");
        });
        Run(name + " moving platform carry", () =>
        {
            using var world = create();
            var platform = Volume(53, new(0, -.2f, 0), new(3, .2f, 3), "", false);
            platform.Collider!.Motion = MotionKind.Kinematic;
            uint body = world.AddBody(platform.Collider, platform.Position, platform.Rotation, platform.Scale, platform.Id);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Check(p.Grounded, "platform not grounded");
            world.SetPose(body, new(.1f, -.2f, 0), Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Check(MathF.Abs(p.Feet.X - .1f) < .01f, $"platform carry {p.Feet}");
        });
        Run(name + " moving platform wall slide and jump", () =>
        {
            using var world = create();
            var platform = Volume(53, new(0, -.2f, 0), new(3, .2f, 3), "", false);
            platform.Collider!.Motion = MotionKind.Kinematic;
            uint body = world.AddBody(platform.Collider, platform.Position, platform.Rotation, platform.Scale, platform.Id);
            Box(world, new(.8f, 1, 0), new(.2f, 1, 4), 54);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Check(p.Grounded, "platform not grounded");
            world.SetPose(body, new(.5f, -.2f, .5f), Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Console.WriteLine($"  {name} wall carry feet={p.Feet}");
            Check(p.Feet.X > .27f && p.Feet.X < .31f && p.Feet.Z > .48f,
                  "platform carry did not slide along wall");
            Check(p.Grounded, "platform wall slide detached");
            world.SetPose(body, new(.51f, -.2f, .51f), Quaternion.Identity);
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            Check(!p.Grounded && p.Velocity.Z > 1.2f && p.Velocity.Y > 5f,
                  "platform jump did not inherit ground velocity");
        });
        Run(name + " moving platform two-wall corner", () =>
        {
            using var world = create();
            var platform = Volume(53, new(0, -.2f, 0), new(3, .2f, 3), "", false);
            platform.Collider!.Motion = MotionKind.Kinematic;
            uint body = world.AddBody(platform.Collider, platform.Position, platform.Rotation, platform.Scale, platform.Id);
            Box(world, new(.8f, 1, 0), new(.2f, 1, 4), 54);
            Box(world, new(0, 1, .8f), new(4, 1, .2f), 55);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            world.SetPose(body, new(.5f, -.2f, .5f), Quaternion.Identity);
            p.Step(Move(0, 0), Dt);
            Check(p.Grounded && p.Feet.X > .27f && p.Feet.X < .31f &&
                  p.Feet.Z > .27f && p.Feet.Z < .31f, $"platform corner {p.Feet}");
        });
        Run(name + " ladder climb and delayed jump", () =>
        {
            using var world = create(); Floor(world);
            var ladder = Volume(42, new(0, 2, 1), new(3, 2, .1f), "ladder", false);
            Add(world, ladder);
            var p = new SourcePlayer(world, new(0, 0, .59f), Quaternion.Identity, environment: [ladder]);
            p.Step(Move(0, 1), Dt);
            Check(p.OnLadder, "ladder not acquired");
            for (int i = 0; i < 15; i++) p.Step(Move(0, 1, held: true), Dt);
            Check(p.OnLadder, "jump launched before ladder delay");
            for (int i = 0; i < 10; i++) p.Step(Move(0, 1), Dt);
            Check(p.OnLadder && p.Feet.Y > .15f, "ladder did not climb");
            var savedFeet = p.Feet;
            var savedNormal = p.LadderNormal;
            p.Step(Move(0, 1, jump: true, held: true), Dt);
            Check(!p.OnLadder && p.Velocity.Z < 0, "ladder jump did not launch away");
            p.RestorePose(savedFeet, Quaternion.Identity, Vector3.Zero, 1, false, 0, savedNormal);
            Check(p.OnLadder && Vector3.Distance(p.LadderNormal, savedNormal) < .001f, "ladder pose not restored");
        });
        Run(name + " ladder unduck transition", () =>
        {
            using var world = create(); Floor(world);
            var ladder = Volume(43, new(0, 2, 1), new(3, 2, .1f), "ladder", false);
            Add(world, ladder);
            var p = new SourcePlayer(world, new(0, 0, .59f), Quaternion.Identity, environment: [ladder]);
            p.Step(Move(0, 1), Dt);
            p.Step(Move(0, 1, duck: true), Dt);
            Check(p.OnLadder && !p.Grounded && p.Crouched && p.DuckAmount == 1,
                "ladder crouch not established");
            p.Step(Move(0, 1), Dt);
            Check(p.OnLadder && p.Crouched && p.DuckAmount is > .75f and < 1f,
                $"ladder unduck completed too early: {p.DuckAmount}");
        });
    }
    private sealed class MemoryStore : ISaveStore
    {
        private readonly Dictionary<string, string> data = [];
        public int Writes { get; private set; }
        public string? FailNextKey { get; set; }
        public void SetRaw(string key, string value) => data[key] = value;
        public string? Raw(string key) => data.GetValueOrDefault(key);
        public T? Read<T>(string key) => data.TryGetValue(key, out var value)
            ? JsonSerializer.Deserialize<T>(value, LuoJson.Options) : default;
        public void Write<T>(string key, T value)
        {
            if (key == FailNextKey) { FailNextKey = null; throw new IOException("Test write failure"); }
            data[key] = JsonSerializer.Serialize(value, LuoJson.Options); Writes++;
        }
    }
    private sealed class RecordingAudio : IAudioSystem
    {
        public readonly Dictionary<AudioBus, float> Volumes = new();
        public int Plays;
        public float LastVolume;
        public string? LastAsset;
        public AudioBus LastBus;
        public readonly List<uint> Stops = [];
        public uint Load(string asset) { LastAsset = asset; return 1; }
        public void Unload(uint sound) { }
        public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
            float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1)
        { LastVolume = volume; LastBus = bus; return (uint)++Plays; }
        public void Stop(uint voice) => Stops.Add(voice);
        public void SetVoicePosition(uint voice, Vector3 position) { }
        public void SetVoiceVolume(uint voice, float volume) { }
        public void SetListener(Vector3 position, Vector3 right) { }
        public void SetBusVolume(AudioBus bus, float volume) => Volumes[bus] = volume;
        public void Update() { }
        public void Dispose() { }
    }

    private sealed class UnavailableAudio(int failure) : IAudioSystem
    {
        internal readonly Dictionary<string, int> Loads = [];
        internal int Plays;
        public uint Load(string asset)
        {
            Loads[asset] = Loads.GetValueOrDefault(asset) + 1;
            return failure switch
            {
                0 => throw new InvalidOperationException("Audio device unavailable"),
                1 => throw new DllNotFoundException("Audio library unavailable"),
                2 => 1,
                _ => 0
            };
        }
        public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
            float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1)
        {
            Plays++;
            throw new InvalidOperationException("Playback unavailable");
        }
        public void Unload(uint sound) { }
        public void Stop(uint voice) { }
        public void SetVoicePosition(uint voice, Vector3 position) { }
        public void SetVoiceVolume(uint voice, float volume) { }
        public void SetListener(Vector3 position, Vector3 right) { }
        public void SetBusVolume(AudioBus bus, float volume) { }
        public void Update() { }
        public void Dispose() { }
    }

    private static void SettingsRemainingOptions()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
        void Tab(SettingsMenuTab tab)
        {
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)tab)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "select " + tab);
        }
        Tab(SettingsMenuTab.Controls);
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsMode), "mode choice");
        Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "select current mode");
        Tab(SettingsMenuTab.Interface);
        var options = new (SecondaryMenuAction Action, Func<GameSettings, bool> Read)[]
        {
            (SecondaryMenuAction.SettingsCenter, s => s.ShowCenterPanel),
            (SecondaryMenuAction.SettingsKeys, s => s.ShowKeys),
            (SecondaryMenuAction.SettingsDeadStrafe, s => s.ShowDeadStrafe),
            (SecondaryMenuAction.SettingsCheckpointMessages, s => s.ShowCheckpointMessages),
            (SecondaryMenuAction.SettingsTimeType, s => s.ShowTimeType),
            (SecondaryMenuAction.SettingsControls, s => s.ShowControls),
            (SecondaryMenuAction.SettingsShowPlayers, s => s.ShowPlayers),
            (SecondaryMenuAction.SettingsStrafes, s => s.ShowStrafeStats)
        };
        var before = options.Select(o => o.Read(f.Game.Settings)).ToArray();
        foreach (var option in options)
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, option.Action), "toggle " + option.Action);
        Tab(SettingsMenuTab.Accessibility);
        bool diagnostics = f.Game.Settings.DiagnosticsEnabled, invalidate = f.Game.Settings.InvalidateOnViolation;
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsDiagnostics) &&
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsInvalidate), "diagnostic toggles");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply settings");
        for (int i = 0; i < options.Length; i++)
            Check(options[i].Read(f.Game.Settings) != before[i], "applied " + options[i].Action);
        Check(f.Game.Settings.DiagnosticsEnabled != diagnostics && f.Game.Settings.InvalidateOnViolation != invalidate,
            "applied diagnostics");
        Console.WriteLine("  interface, character and diagnostic settings applied");
    }

    private static void SettingsAudioUi()
    {
        var audio = new RecordingAudio();
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic(), audio);
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Audio)) &&
            f.Game.ActivateSecondaryMenuFocus(f.Context), "open audio");
        Check(f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsUi, .25f), "set UI volume");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply UI volume");
        var settings = f.Game.Settings;
        Check(settings.UiVolume == .25f &&
            MathF.Abs(audio.Volumes[AudioBus.Ui] - settings.MasterVolume * .25f) < 1e-6f &&
            MathF.Abs(audio.Volumes[AudioBus.Music] - settings.MasterVolume * settings.MusicVolume) < 1e-6f &&
            MathF.Abs(audio.Volumes[AudioBus.Effects] - settings.MasterVolume * settings.EffectsVolume) < 1e-6f,
            "UI volume applied to correct bus");
        Console.WriteLine("  UI audio bus volume applied independently");
    }

    private static void SettingsBindingsEntry()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Controls)) &&
            f.Game.ActivateSecondaryMenuFocus(f.Context), "open controls");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsBindings), "open all bindings");
        SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
        Check(View().Kind == SecondaryMenuKind.Bindings, "bindings screen");
        int shortcuts = Enum.GetValues<ShortcutAction>().Length;
        string Change(int index)
        {
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, index)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "open binding choice");
            var option = View().Choice!.Options.First(o => !o.Checked && o.Enabled);
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, option.Index)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "select binding");
            return option.Label;
        }
        string pause = Change(shortcuts + (int)PlayerControlAction.Pause);
        string walk = Change(shortcuts + (int)PlayerControlAction.Walk);
        string gravity = Change((int)ShortcutAction.Gravity);
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.BindingsBack) &&
            View().Kind == SecondaryMenuKind.Settings, "return to settings");
        Check(PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Pause) != pause,
            "binding applied before settings");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply bindings");
        Check(PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Pause) == pause &&
            PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Walk) == walk &&
            ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == gravity,
            "complete binding draft not applied");
        Console.WriteLine("  pause, walk and gravity binding drafts applied");
    }

    private static void SettingsSliderDrag()
    {
        foreach (var (width, height) in new[] { (1280, 720), (1024, 768) })
        {
            using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
            var host = new ScreenPresentation { Width = width, Height = height,
                MeasureText = (text, size, _, _) => text.Length * size * .6f };
            f.Context.Presentation = host;
            f.Game.Command(f.Context, "pause");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Audio)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "audio tab");
            void Draw() { host.Reset(); f.Game.Update(f.Context, 0); }
            SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
            Vector2 Point(SecondaryMenuAction action, float fraction)
            {
                var track = View().Rows.Single(row => row.Item.Action == action).TrackBounds!.Value;
                var stage = MenuArtwork.FitStage(width, height);
                var r = MenuArtwork.StageRect(stage, track);
                return new(r.X + r.Z * fraction, r.Y + r.W * .5f);
            }
            string Value(SecondaryMenuAction action) => View().Rows.Single(row => row.Item.Action == action).Item.Value!;
            Draw();
            string initial = Value(SecondaryMenuAction.SettingsMaster);
            var label = View().Rows.Single(row => row.Item.Action == SecondaryMenuAction.SettingsMaster).LabelBounds;
            var labelRect = MenuArtwork.StageRect(MenuArtwork.FitStage(width, height), label);
            host.PointerClick!(new(labelRect.X + labelRect.Z * .5f, labelRect.Y + labelRect.W * .5f));
            host.PointerDrag!(Point(SecondaryMenuAction.SettingsMaster, .75f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == initial, "label click does not change slider");
            host.PointerClick!(Point(SecondaryMenuAction.SettingsMaster, .25f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == "25%", "slider click");
            host.PointerDrag!(Point(SecondaryMenuAction.SettingsMaster, .75f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == "75%", "slider drag");
            host.PointerDrag!(new(1, .99f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == "100%", "drag clamps right");
            host.PointerDrag!(new(0, .99f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == "0%", "drag clamps left");
            host.PointerClick!(Point(SecondaryMenuAction.SettingsMusic, .2f));
            host.PointerDrag!(Point(SecondaryMenuAction.SettingsMusic, .8f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMaster) == "0%" && Value(SecondaryMenuAction.SettingsMusic) == "80%",
                "drag follows the selected slider");
            var tab = View().Tabs.Single(t => t.Index == (int)SettingsMenuTab.Audio);
            var bounds = MenuArtwork.StageRect(MenuArtwork.FitStage(width, height), tab.Bounds);
            host.PointerClick!(new(bounds.X + bounds.Z * .5f, bounds.Y + bounds.W * .5f));
            Draw();
            host.PointerDrag!(Point(SecondaryMenuAction.SettingsMusic, .4f));
            Draw();
            Check(Value(SecondaryMenuAction.SettingsMusic) == "80%", "non-slider click clears drag");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
                MathF.Abs(f.Game.Settings.MasterVolume) < 1e-5f &&
                MathF.Abs(f.Game.Settings.MusicVolume - .8f) < 1e-5f, "apply dragged values");
            Console.WriteLine($"  viewport={width}x{height} drag values applied");
        }
    }

    private static void MovementSettingsToggle()
    {
        foreach (bool jump in new[] { false, true })
        foreach (bool strafe in new[] { false, true })
        {
            using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
            f.Game.Command(f.Context, "sm_jso jumpstats " + (jump ? "on" : "off"));
            f.Game.Command(f.Context, "sm_jso strafe " + (strafe ? "on" : "off"));
            Check(f.Game.Settings.ShowJumpStats == jump && f.Game.Settings.ShowStrafeStats == strafe, "HUD setup");
            f.Game.Command(f.Context, "pause");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Interface)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "interface tab");
            string Value()
            {
                for (int index = 0; ; index++)
                {
                    var view = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
                    var row = view.Rows.FirstOrDefault(r => r.Item.Action == SecondaryMenuAction.SettingsMovement);
                    if (row != null) return row.Item.Value!;
                    Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, index)), "find movement setting");
                }
            }
            Check(Value() == (jump ? "开启" : "关闭"), "displayed movement state");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsMovement), "toggle movement");
            Check(Value() == (jump ? "关闭" : "开启"), "draft movement state");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply movement");
            Check(f.Game.Settings.ShowJumpStats == !jump && f.Game.Settings.ShowStrafeStats == strafe,
                "movement toggle changed strafe preference");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsMovement) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "restore movement");
            Check(f.Game.Settings.ShowJumpStats == jump && f.Game.Settings.ShowStrafeStats == strafe, "restored preferences");
            Console.WriteLine($"  jumpstats={jump} strafe={strafe} preserved");
        }
    }

    private static void UnavailableAudioFlow()
    {
        for (int failure = 0; failure < 4; failure++)
        {
            using var audio = new UnavailableAudio(failure);
            using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic(), audio);
            f.Game.Command(f.Context, "pause");
            Check(f.Context.Paused, "pause with unavailable audio");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Back), "return from settings");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Resume) && !f.Context.Paused,
                "resume with unavailable audio");
            f.Game.PlaySubtitledCue(f.Context, "Audio/test-fallback.wav", [new(0, "caption"), new(1, "")]);
            Check(f.Game.Subtitles.Current == "caption", "subtitle survives unavailable audio");
            f.Game.Update(f.Context, .1f);
            Check(f.Game.Subtitles.Current == "caption", "subtitle update survives unavailable audio");
            if (failure != 3)
            {
                Check(audio.Loads.GetValueOrDefault("Audio/ui.wav") == 1, "failed UI sound retried");
                Check(audio.Loads.GetValueOrDefault("Audio/test-fallback.wav") == 1, "failed cue load count");
            }
            Check(failure == 2 ? audio.Plays == 2 : audio.Plays == 0, "unexpected playback calls");
            Console.WriteLine($"  unavailable audio mode={failure} loads={audio.Loads.Count} plays={audio.Plays}");
        }
    }

    private sealed class Fixture : IDisposable
    {
        public readonly IPhysicsWorld World;
        public readonly GameContext Context;
        public readonly LuoGameModule Game = new();
        public string? Requested;
        public bool Exit;
        public Fixture(Func<IPhysicsWorld> create, MemoryStore saves, LevelData level, IAudioSystem? audio = null, IDisplayControl? display = null)
        {
            World = create();
            Dictionary<uint, uint> bodies = [];
            foreach (var obj in level.Objects)
                if (obj.Collider is { Kind: not ShapeKind.None } col)
                    bodies.Add(obj.Id, World.AddBody(col, obj.Position, obj.Rotation, obj.Scale, obj.Id));
            Context = new GameContext { Physics = World, Audio = audio ?? SilentAudioSystem.Instance, Display = display, Level = level, Bodies = bodies, Saves = saves,
                RequestLevel = id => Requested = id, RequestExit = () => Exit = true, Log = _ => {} };
            Game.Initialize(Context);
        }
        public void Step(InputState input) { Game.FixedUpdate(Context, input, Dt); World.Step(Dt); Game.Update(Context, Dt); }
        public void Dispose() { Game.Shutdown(Context); World.Dispose(); }
    }
    private static LevelData Synthetic()
    {
        static SceneObject Obj(uint id, Vector3 pos, Vector3 half, string role, bool sensor) => new()
        {
            Id = id, Name = role, Position = pos, Role = role, Visible = false,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half, Sensor = sensor },
            Properties = role == "checkpoint" ? new() { ["checkpointId"] = "checkpoint-a" } : new()
        };
        return new LevelData { Id = "test.coordinate.start", Name = "Synthetic", Objects =
        [
            Obj(10, new(0, -.2f, 3), new(5, .2f, 10), "", false),
            Obj(11, new(0, 1, 1.5f), new(1, 1, .15f), "checkpoint", true),
            Obj(12, new(0, 1, 3.5f), new(1, 1, .15f), "finish", true)
        ]};
    }
    private static void UnityReplayImportFlow(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " Unity replay preview, save and playback", () =>
        {
            string path = Path.GetTempFileName();
            string json = UnityReplayImportSuite.Sample();
            try
            {
                File.WriteAllText(path, json);
                var store = new MemoryStore();
                using var f = new Fixture(create, store, Synthetic());
                f.Game.Command(f.Context, "replay start");
                f.Step(Move(0, 1)); f.Step(Move(0, 1));
                f.Game.Command(f.Context, "replay stop");
                f.Game.Command(f.Context, "replay save");
                const string key = "luo.replay.manual.v1.test.coordinate.start";
                var live = f.Game.Player!;
                string command = "import-replay \"" + path + "\"";
                f.Game.Command(f.Context, command);
                Check(f.Context.Overlay.Title == "Unity 回放预览", "preview");
                f.Game.Command(f.Context, "pause");
                Check(f.Context.Overlay.Title == "回放", "cancel navigation");
                f.Game.Command(f.Context, "replay save");
                Check(store.Read<ReplayData>(key)!.Frames[0].Feet != new Vector3(1, 2, 3), "cancel changed recording");
                f.Game.Command(f.Context, command);
                f.Context.Overlay.Buttons.Single(b => b.Text == "反向重力并采用").Action();
                f.Game.Command(f.Context, "replay save");
                var clip = store.Read<ReplayData>(key)!;
                Check(clip.Frames.Count == 2 && clip.Frames[0].Feet == new Vector3(1, 2, 3) &&
                    clip.Frames[1].Crouched && clip.Frames[1].GravitySign == -1, "save imported poses");
                f.Game.Command(f.Context, "replay play");
                f.Step(Move(0, 0));
                Check(f.Game.Player!.Feet == new Vector3(1, 2, 3) && f.Game.Player.GravitySign == -1, "playback pose");
                f.Step(Move(0, 0)); f.Step(Move(0, 0));
                Check(ReferenceEquals(f.Game.Player, live) && File.ReadAllText(path) == json, "restore or source changed");
            }
            finally { File.Delete(path); }
        });
    }

    private static void ManualReplaySuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " manual replay recording, persistence and restore", () =>
        {
            var store = new MemoryStore();
            using (var f = new Fixture(create, store, Synthetic()))
            {
                var events = new List<GameEvent>(); f.Game.Event += events.Add;
                f.Game.Command(f.Context, "replay start");
                for (int i = 0; i < 12; i++) f.Step(Move(0, 1));
                f.Game.Command(f.Context, "replay stop");
                f.Game.Command(f.Context, "replay save");
                var saved = store.Read<ReplayData>("luo.replay.manual.v1.test.coordinate.start");
                Check(saved?.Frames.Count == 12 && saved.LevelId == "test.coordinate.start", "manual save");
                for (int i = 0; i < 8; i++) f.Step(Move(0, 1));
                f.Game.Command(f.Context, "replay save");
                Check(store.Read<ReplayData>("luo.replay.manual.v1.test.coordinate.start")!.Frames.Count == 12,
                    "stopped recording advanced");
                var livePlayer = f.Game.Player!;
                Vector3 liveFeet = livePlayer.Feet, liveVelocity = livePlayer.Velocity;
                long liveTick = livePlayer.Tick;
                double liveTime = f.Game.Run.Seconds;
                f.Game.Command(f.Context, "replay play");
                Check(!f.Context.Paused && events.Count(e => e.Kind == "replay-start") == 1, "play did not start");
                f.Step(new InputState { Move = new(1, 0), Pressed = new HashSet<string>
                    { "Q", "K", "L", "F5", "F9", "F", "N" } });
                var replayPlayer = f.Game.Player!;
                Check(Vector3.Distance(replayPlayer.Feet, saved!.Frames[0].Feet) < 1e-4f &&
                    replayPlayer.GravitySign == saved.Frames[0].GravitySign &&
                    f.Game.SavedLocation == null && f.Game.Run.Valid, "replay accepted live actions");
                for (int i = 0; i < 12; i++) f.Step(Move(1, 0));
                Check(!f.Context.Paused && ReferenceEquals(f.Game.Player, livePlayer) &&
                    livePlayer.Tick == liveTick && Vector3.Distance(livePlayer.Feet, liveFeet) < 1e-4f &&
                    Vector3.Distance(livePlayer.Velocity, liveVelocity) < 1e-4f &&
                    f.Game.Run.Seconds == liveTime && events.Count(e => e.Kind == "replay-stop") == 1,
                    "live state not restored");
                f.Game.Command(f.Context, "pause");
                f.Context.Overlay.Buttons.Single(b => b.Text == "回放").Action();
                f.Context.Overlay.Buttons.Single(b => b.Text == "播放录制").Action();
                for (int i = 0; i < 13; i++) f.Step(Move(0, 0));
                Check(f.Context.Paused && f.Context.Overlay.Title == "已暂停", "paused state not restored");
            }
            using (var f = new Fixture(create, store, Synthetic()))
            {
                var events = new List<GameEvent>(); f.Game.Event += events.Add;
                f.Game.Command(f.Context, "replay load");
                Check(events.Any(e => e.Kind == "replay-start"), "cross-session manual load");
                f.Game.Command(f.Context, "stopreplay");
                Check(!f.Context.Paused && events.Any(e => e.Kind == "replay-stop"), "early stop");
            }
            var resultsStore = new MemoryStore();
            using (var f = new Fixture(create, resultsStore, Synthetic()))
            {
                f.Game.Command(f.Context, "replay start");
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(f.Game.Finished, "finish for replay tools");
                f.Context.Overlay.Buttons.Single(b => b.Text == "回放工具").Action();
                Check(!f.Context.Overlay.Buttons.Any(b => b.Text == "开始录制并继续"), "finished recording action");
                f.Context.Overlay.Buttons.Single(b => b.Text == "保存录制").Action();
                Check(resultsStore.Read<ReplayData>("luo.replay.manual.v1.test.coordinate.start")?.Frames.Count > 0,
                    "finished recording not saved");
                f.Game.Command(f.Context, "pause");
                Check(f.Context.Overlay.Title == "关卡完成", "return from results replay tools");
            }
            var platformLevel = new LevelData { Id = "test.coordinate.start", Objects =
            [
                new() { Id = 20, Position = new(0, -.2f, 0), Collider = new()
                    { Kind = ShapeKind.Box, HalfExtents = new(3, .2f, 3), Motion = MotionKind.Kinematic } }
            ] };
            using (var f = new Fixture(create, new MemoryStore(), platformLevel))
            {
                f.Step(Move(0, 0));
                Check(f.Game.Player!.Grounded, "replay platform not grounded");
                f.Game.Command(f.Context, "replay start");
                for (int i = 0; i < 2; i++) f.Step(Move(0, 0));
                f.Game.Command(f.Context, "replay stop");
                f.Game.Command(f.Context, "replay play");
                f.World.SetPose(f.Context.Bodies[20], new(10, -.2f, 0), Quaternion.Identity);
                for (int i = 0; i < 3; i++) f.Step(Move(0, 0));
                Check(!f.Game.Player!.Grounded, "moved platform retained ground attachment");
                f.Step(Move(0, 0));
                Check(MathF.Abs(f.Game.Player.Feet.X) < .01f, "replay carried player across moved platform");
            }
        });
    }

    private static void ReplayValidationTest()
    {
        var clip = new ReplayData { LevelId = "level", Frames = [new PlayerLocation()] };
        Check(ReplayValidation.IsValid(clip, "level", 2), "valid clip");
        Check(!ReplayValidation.IsValid(clip, "other", 2) && !ReplayValidation.IsValid(clip, "level", 0),
            "level or length validation");
        var frame = clip.Frames[0];
        frame.Feet = new(float.NaN, 0, 0);
        Check(!ReplayValidation.IsValid(clip, "level", 2), "nonfinite position");
        frame.Feet = Vector3.Zero; frame.GravitySign = 0;
        Check(!ReplayValidation.IsValid(clip, "level", 2), "invalid gravity");
        frame.GravitySign = 1; frame.DuckAmount = 2;
        Check(!ReplayValidation.IsValid(clip, "level", 2), "invalid duck");
        clip.Frames[0] = null!;
        Check(!ReplayValidation.IsValid(clip, "level", 2), "null frame");
    }

    private static void FlowSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " checkpoint, pause, finish and persistence", () =>
        {
            var saves = new MemoryStore();
            using (var f = new Fixture(create, saves, Synthetic()))
            {
                for (int i = 0; i < 100 && f.Game.Progress.Level("test.coordinate.start").Checkpoint == null; i++)
                    f.Step(Move(0, 1));
                var rec = f.Game.Progress.Level("test.coordinate.start");
                Check(rec.Checkpoint != null && rec.CheckpointSeconds == 0 && rec.CheckpointJumps == 0, "checkpoint not saved");
                var anchor = f.Context.Level.Objects.Single(o => o.Role == "checkpoint");
                Check(rec.Checkpoint!.Velocity == Vector3.Zero && rec.Checkpoint.Feet == anchor.Position &&
                    rec.Checkpoint.Rotation == anchor.Rotation, "checkpoint anchor transform");
                Check(f.Game.SavedLocation != null && f.Game.SavedLocation.Velocity != Vector3.Zero, "entering pose not saved");
                f.Game.Command(f.Context, "pause");
                double time = f.Game.Elapsed;
                for (int i = 0; i < 20; i++) f.Step(Move(0, 1));
                Check(f.Context.Paused && f.Game.Elapsed == time, "pause advanced time");
                f.Game.Command(f.Context, "pause");
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(f.Game.Finished && f.Context.Paused && f.Game.Run.State == RunState.Stopped &&
                    rec.LastSeconds == f.Game.Run.Seconds, "finish did not stop the level clock");
                Check(rec.Completed && rec.BestSeconds > 0 && f.Game.Progress.CompletedIds.Contains("test.coordinate.start"),
                    "completion not recorded");
                int writes = saves.Writes;
                for (int i = 0; i < 10; i++) f.Step(Move(0, 1));
                Check(saves.Writes == writes, "finish repeated");
                var finalPose = f.Game.Player!.Feet;
                double finalTime = f.Game.Elapsed;
                f.Game.Command(f.Context, "replay");
                Check(!f.Context.Paused && !f.Game.Finished, "replay did not start");
                for (int i = 0; i < 600 && !f.Context.Paused; i++) f.Step(Move(0, 0));
                Check(f.Game.Finished && f.Context.Overlay.Title == "关卡完成", "replay did not return to results");
                Check(f.Game.Elapsed == finalTime && Vector3.Distance(f.Game.Player!.Feet, finalPose) < 1e-4f,
                    "replay changed final state");
                Check(saves.Writes == writes, "replay wrote progress");
            }
            using var menu = new Fixture(create, saves, new LevelData { Id = LuoGameModule.MenuLevel });
            menu.Game.Command(menu.Context, "continue");
            Check(menu.Requested == "test.coordinate.start", "completed level should continue from its start");
            using var restarted = new Fixture(create, saves, Synthetic());
            Check(restarted.Game.Player!.Feet == restarted.Context.Level.SpawnPosition &&
                restarted.Game.Progress.Level("test.coordinate.start").CheckpointId == "", "completed level resumed an old anchor");
        });
        Run(name + " continue from saved checkpoint", () =>
        {
            var saves = new MemoryStore();
            float expectedZ;
            using (var f = new Fixture(create, saves, Synthetic()))
            {
                for (int i = 0; i < 100 && f.Game.Progress.Level("test.coordinate.start").Checkpoint == null; i++)
                    f.Step(Move(0, 1));
                var rec = f.Game.Progress.Level("test.coordinate.start");
                Check(rec.Checkpoint != null, "no checkpoint");
                expectedZ = rec.Checkpoint!.Feet.Z;
                // Earlier independent saves stored these values. They must not resume the clock.
                rec.CheckpointSeconds = 123; rec.CheckpointJumps = 42;
                saves.Write("luo.progress.v1", f.Game.Progress);
            }
            using (var menu = new Fixture(create, saves, new LevelData { Id = LuoGameModule.MenuLevel }))
            {
                menu.Game.Command(menu.Context, "continue");
                Check(menu.Requested == "test.coordinate.start", "continue request");
            }
            using var resumed = new Fixture(create, saves, Synthetic());
            Check(MathF.Abs(resumed.Game.Player!.Feet.Z - expectedZ) < 1e-4f, "wrong resume position");
            Check(resumed.Game.Player.Velocity == Vector3.Zero && resumed.Game.Elapsed == 0 &&
                resumed.Game.Run.Seconds == 0, "resume state");
            resumed.Game.Command(resumed.Context, "saveloc");
            resumed.Game.Player.SetVelocity(new(3, 2, 1));
            resumed.Game.Command(resumed.Context, "saveloc");
            resumed.Game.Player.SetVelocity(Vector3.Zero);
            resumed.Game.Command(resumed.Context, "loadloc");
            Check(resumed.Game.Player.Velocity == new Vector3(3, 2, 1), "saveloc velocity");
            resumed.Game.Command(resumed.Context, "loadlevelcheckpoint");
            Check(resumed.Game.Player.Velocity == Vector3.Zero &&
                Vector3.Distance(resumed.Game.Player.Feet, resumed.Context.Level.Objects.Single(o => o.Role == "checkpoint").Position) < .0001f,
                "level checkpoint transform or velocity");
        });
        Run(name + " checkpoint list navigation", () =>
        {
            using var f = new Fixture(create, new MemoryStore(), Synthetic());
            f.Step(Move(0, 0));
            f.Game.Command(f.Context, "checkpoint");
            float first = f.Game.Player!.Feet.Z;
            for (int i = 0; i < 20; i++) f.Step(Move(0, 1));
            f.Game.Command(f.Context, "checkpoint");
            float second = f.Game.Player.Feet.Z;
            Check(second > first + .1f, "second checkpoint position");
            f.Game.Command(f.Context, "prevcheckpoint");
            Check(MathF.Abs(f.Game.Player.Feet.Z - first) < 1e-4f, "previous checkpoint");
            f.Game.Command(f.Context, "nextcheckpoint");
            Check(MathF.Abs(f.Game.Player.Feet.Z - second) < 1e-4f && f.Game.Player.Velocity == Vector3.Zero,
                "next checkpoint or velocity");
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(b => b.Text == "跑图检查点").Action();
            Check(f.Context.Overlay.Title == "跑图检查点" && f.Context.Overlay.Buttons.Any(b => b.Text == "上一个检查点"),
                "checkpoint menu");
        });        Run(name + " autosave disabled", () =>
        {
            var saves = new MemoryStore();
            saves.Write("luo.settings.v1", new GameSettings { AutoSave = false });
            using var f = new Fixture(create, saves, Synthetic());
            for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
            Check(f.Game.Finished && f.Game.Progress.Level("test.coordinate.start").Checkpoint == null,
                "autosave off wrote checkpoint");
        });
    }

    private static void ZoneSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " run zone raw course and reset", () =>
        {
            var level = Synthetic();
            level.Objects.Add(new SceneObject
            {
                Id = 30, Name = "negative course", Role = "run-checkpoint", Position = new(0, 1, 0),
                Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(1, 1, 1), Sensor = true },
                Properties = new() { ["course"] = "-7", ["checkpoint"] = "3" }
            });
            using var f = new Fixture(create, new MemoryStore(), level);
            f.Step(Move(0, 0));
            Check(f.Game.Run.Course == -7 && f.Game.Run.Checkpoint == 3, "zone course was clamped");
            f.Game.Command(f.Context, "saveloc");
            f.Game.Command(f.Context, "runreset");
            Check(f.Game.Run.Course == -7 && f.Game.Run.Checkpoint == 0 && f.Game.SavedLocation == null,
                "reset lost the zone course or retained the saved location");
            f.Game.Command(f.Context, "loadloc");
            Check(f.Game.Run.Teleports == 0 && f.Game.Run.Valid, "old location loaded after reset");
        });
        Run(name + " level anchor and clock lifecycle", () =>
        {
            var saves = new MemoryStore();
            using (var f = new Fixture(create, saves, Synthetic()))
            {
                Check(f.Game.Run.State == RunState.Running && f.Game.Run.Seconds == 0, "level clock start");
                for (int i = 0; i < 100 && f.Game.Progress.Level("test.coordinate.start").Checkpoint == null; i++)
                    f.Step(Move(0, 1));
                Check(f.Game.Progress.Level("test.coordinate.start").Checkpoint != null, "anchor not saved");
            }
            using (var menu = new Fixture(create, saves, new LevelData { Id = LuoGameModule.MenuLevel }))
                menu.Game.Command(menu.Context, "continue");
            var changed = Synthetic();
            var anchor = changed.Objects.Single(o => o.Role == "checkpoint");
            anchor.Position += new Vector3(1, 0, .3f);
            using (var resumed = new Fixture(create, saves, changed))
            {
                Check(Vector3.Distance(resumed.Game.Player!.Feet, anchor.Position) < 1e-4f &&
                    resumed.Game.Player.Velocity == Vector3.Zero, "did not resolve current anchor transform");
                Check(resumed.Game.Run.State == RunState.Running && resumed.Game.Run.Seconds == 0 &&
                    resumed.Game.Progress.Level(changed.Id).CheckpointUses == 1, "resume clock or use count");
            }
            using (var menu = new Fixture(create, saves, new LevelData { Id = LuoGameModule.MenuLevel }))
                menu.Game.Command(menu.Context, "continue");
            var missing = Synthetic();
            missing.Objects.RemoveAll(o => o.Role == "checkpoint");
            using (var resumed = new Fixture(create, saves, missing))
            {
                Check(resumed.Game.Player!.Feet == missing.SpawnPosition &&
                    resumed.Game.Progress.Level(missing.Id).CheckpointId == "", "missing anchor fallback");
            }
            using (var f = new Fixture(create, new MemoryStore(), Synthetic()))
            {
                for (int i = 0; i < 10; i++) f.Step(Move(0, 1));
                f.Game.Command(f.Context, "runstop");
                double stopped = f.Game.Run.Seconds;
                for (int i = 0; i < 250 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                var record = f.Game.Progress.Level("test.coordinate.start");
                Check(f.Game.Finished && record.LastSeconds == stopped && f.Game.Elapsed > stopped,
                    "level result ignored stopped clock");
            }
        });
        Run(name + " bounded anchor overlap recovery", () =>
        {
            using var world = create(); Floor(world);
            Box(world, new(0, .1f, 0), new(.4f, .1f, .4f), 2);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
            Check(player.TryRecoverPosition(Vector3.Zero, 1, false, out var point) &&
                player.IsClear(point, 1) && point.Y > .19f && point.Y < .23f, "bounded anchor recovery");
        });
        Run(name + " player camera projection", () =>
        {
            using var f = new Fixture(create, new MemoryStore(), Synthetic());
            Check(MathF.Abs(f.Context.Camera.VerticalFov - 73.73979f) < .00001f &&
                MathF.Abs(f.Context.Camera.Near - .01f) < .000001f && f.Context.Camera.Far == 1000,
                "player projection without portals");
            f.Context.Camera.VerticalFov = 40; f.Context.Camera.Near = .5f;
            f.Step(Move(0, 0));
            Check(MathF.Abs(f.Context.Camera.VerticalFov - 73.73979f) < .00001f &&
                MathF.Abs(f.Context.Camera.Near - .01f) < .000001f, "player projection update");
        });
        Run(name + " zone teleport options and checkpoint lockout", () =>
        {
            static LevelData Level(string type, string delay = "0", bool relative = false)
            {
                var zone = new SceneObject
                {
                    Id = 31, Name = "teleport", Role = "teleport", Position = Vector3.Zero, Visible = false,
                    Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(2, 2, 2), Sensor = true },
                    Properties = new() { ["targetId"] = "32", ["teleportType"] = type,
                        ["teleportDelay"] = delay, ["relativeDestination"] = relative.ToString(),
                        ["useDestinationAngles"] = "false", ["resetVelocity"] = "false" }
                };
                return new LevelData { Id = "test.coordinate.start", Objects =
                [
                    new() { Id = 30, Position = new(0, -.2f, 3), Collider = new()
                        { Kind = ShapeKind.Box, HalfExtents = new(8, .2f, 16) } },
                    zone, new() { Id = 32, Name = "destination", Position = new(0, 0, 4),
                        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), Visible = false }
                ]};
            }
            using (var f = new Fixture(create, new MemoryStore(), Level("Normal", relative: true)))
            {
                List<GameEvent> events = [];
                f.Game.Event += events.Add;
                f.Game.Player!.SetVelocity(new(2, 0, 0));
                f.Step(Move(0, 0));
                var player = f.Game.Player;
                Check(events.Count(e => e.Kind == "teleport") == 1 && MathF.Abs(player.Feet.Z - 4) < .01f &&
                    player.HorizontalSpeedHu > 50 && Vector3.Dot(Vector3.Transform(Vector3.UnitZ, player.ViewRotation), Vector3.UnitZ) > .99f,
                    "relative destination, velocity or view");
                int messages = events.Count(e => e.Kind == "message");
                f.Game.Command(f.Context, "checkpoint");
                Check(events.Count(e => e.Kind == "message") == messages, "teleport lockout missing");
                for (int i = 0; i < 20; i++) f.Step(Move(0, 0));
                f.Game.Command(f.Context, "checkpoint");
                Check(events.Count(e => e.Kind == "message") == messages + 1, "teleport lockout did not expire");
            }
            using (var f = new Fixture(create, new MemoryStore(), Level("MultiBhop", "0.5")))
            {
                List<GameEvent> events = [];
                f.Game.Event += events.Add;
                f.Step(Move(0, 0));
                for (int i = 0; i < 24; i++) f.Step(Move(0, 0));
                int messages = events.Count(e => e.Kind == "message");
                f.Game.Command(f.Context, "checkpoint");
                Check(events.Count(e => e.Kind == "message") == messages &&
                    !events.Any(e => e.Kind == "teleport"), "bhop zone lockout or delay");
                for (int i = 0; i < 40; i++) f.Step(Move(0, 0));
                Check(events.Count(e => e.Kind == "teleport") == 1 && MathF.Abs(f.Game.Player!.Feet.Z - 4) < .01f,
                    "delayed teleport");
            }
            using (var f = new Fixture(create, new MemoryStore(), Level("Normal", "1.5")))
            {
                List<GameEvent> events = [];
                f.Game.Event += events.Add;
                f.Step(Move(0, 0));
                for (int i = 0; i < 110 && !events.Any(e => e.Kind == "zone-exit"); i++) f.Step(Move(0, 1));
                Check(events.Any(e => e.Kind == "zone-exit") && !events.Any(e => e.Kind == "teleport"),
                    "did not exit before delay");
                for (int i = 0; i < 200; i++) f.Step(Move(0, 0));
                Check(events.Count(e => e.Kind == "teleport") == 1, "delayed teleport cancelled after exit");
            }
        });
        Run(name + " checkpoint restores course", () =>
        {
            using var f = new Fixture(create, new MemoryStore(), Synthetic());
            f.Step(Move(0, 0));
            f.Game.Run.Start(2); f.Game.Run.CheckpointReached(3);
            f.Game.Command(f.Context, "checkpoint");
            Check(f.Game.Run.Checkpoint == 1, "manual checkpoint index");
            f.Game.Run.RestoreCourse(7, 9);
            f.Game.Command(f.Context, "loadcheckpoint");
            Check(f.Game.Run.Course == 2 && f.Game.Run.Checkpoint == 1 &&
                f.Game.Run.Teleports == 1 && !f.Game.Run.Valid, "checkpoint course not restored");
            f.Step(Move(0, 0));
            f.Game.Command(f.Context, "runstart 4");
            f.Game.Command(f.Context, "checkpoint");
            Check(f.Game.Run.Checkpoint == 1 && f.Game.Run.Course == 4, "start did not clear checkpoints");
            f.Game.Command(f.Context, "runreset");
            f.Game.Command(f.Context, "checkpoint");
            Check(f.Game.Run.Checkpoint == 1 && f.Game.Run.State == RunState.Stopped &&
                f.Game.Run.Course == 4, "reset did not clear checkpoints or retain course");
        });
        Run(name + " saved location cleared on timer reset", () =>
        {
            using var f = new Fixture(create, new MemoryStore(), Synthetic());
            f.Step(Move(0, 0));
            f.Game.Run.Start(4);
            f.Game.Command(f.Context, "checkpoint");
            f.Game.Player!.SetVelocity(new(1, 2, 3));
            f.Game.Command(f.Context, "saveloc");
            f.Game.Command(f.Context, "runreset");
            Check(f.Game.Run.State == RunState.Stopped && f.Game.Run.Course == 4 &&
                f.Game.Run.Checkpoint == 0 && f.Game.SavedLocation == null, "reset clears saved location");
            f.Game.Player.SetVelocity(Vector3.Zero);
            f.Game.Command(f.Context, "loadloc");
            Check(f.Game.Player.Velocity == Vector3.Zero && f.Game.Run.Course == 4 &&
                f.Game.Run.Checkpoint == 0 && f.Game.Run.Teleports == 0 && f.Game.Run.Valid,
                "load after reset must leave state unchanged");
        });
        Run(name + " run zones and restrictions", () =>
        {
            static SceneObject Zone(uint id, string role, float z, float depth) => new()
            {
                Id = id, Name = role, Role = role, Position = new(0, 1, z), Visible = false,
                Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(2, 1, depth), Sensor = true }
            };
            var start = Zone(21, "run-start", .6f, .1f);
            start.Properties["course"] = "2";
            var cp = Zone(22, "run-checkpoint", 1.6f, .1f);
            cp.Properties["checkpoint"] = "3";
            cp.Properties["course"] = "4";
            var end = Zone(24, "run-end", 5, .1f);
            end.Properties["course"] = "7";
            var restrict = Zone(23, "anti-pause", 2.8f, .4f);
            restrict.Properties["course"] = "4";
            var checkpointRestriction = Zone(25, "anti-checkpoint", 2.8f, .4f);
            checkpointRestriction.Properties["course"] = "4";
            var level = new LevelData { Id = "test.coordinate.start", Objects =
            [
                new() { Id = 20, Position = new(0, -.2f, 3), Collider = new()
                    { Kind = ShapeKind.Box, HalfExtents = new(4, .2f, 12) } },
                start, cp, restrict, checkpointRestriction, end
            ]};
            var store = new MemoryStore();
            using var f = new Fixture(create, store, level);
            List<GameEvent> events = [];
            f.Game.Event += events.Add;
            bool Entered(string role) => events.Any(e => e.Kind == "zone-enter" && e.Detail == role);
            bool Exited(string role) => events.Any(e => e.Kind == "zone-exit" && e.Detail == role);
            for (int i = 0; i < 200 && !Entered("anti-pause"); i++) f.Step(Move(0, 1));
            Check(f.Game.Run.State == RunState.Running && f.Game.Run.Course == 4 &&
                f.Game.Run.Checkpoint == 3, "zone course or checkpoint");
            int messages = events.Count(e => e.Kind == "message");
            f.Game.Command(f.Context, "checkpoint");
            Check(events.Count(e => e.Kind == "message") == messages, "anti-checkpoint ignored");
            f.Game.Command(f.Context, "runpause");
            Check(!f.Context.Paused && f.Game.Run.State == RunState.Running, "anti-pause ignored");
            for (int i = 0; i < 200 && !Exited("anti-pause"); i++) f.Step(Move(0, 1));
            Check(Exited("anti-pause"), "zone exit missing");
            f.Game.Command(f.Context, "runpause");
            Check(f.Context.Paused && f.Game.Run.State == RunState.Paused, "run pause");
            double seconds = f.Game.Run.Seconds;
            for (int i = 0; i < 20; i++) f.Step(Move(0, 1));
            Check(f.Game.Run.Seconds == seconds, "paused run advanced");
            f.Game.Command(f.Context, "runresume");
            Check(!f.Context.Paused && f.Game.Run.State == RunState.Running, "run resume");
            for (int i = 0; i < 300 && !f.Game.Finished; i++) f.Step(Move(0, 1));
            Check(f.Game.Finished && f.Context.Paused && f.Game.Run.State == RunState.Stopped && f.Game.Run.Course == 7, "run end completes level");
            double finishedSeconds = f.Game.Run.Seconds;
            for (int i = 0; i < 20; i++) f.Step(Move(0, 1));
            Check(f.Game.Run.Seconds == finishedSeconds, "completed run advanced");
            var best = store.Read<RunRecord>("luo.runbest.test.coordinate.start.7.SimpleKz");
            Check(best != null && best.Seconds == f.Game.Run.Seconds, "run best");
        });
        Run(name + " anti-bhop and invalid run", () =>
        {
            using var world = create(); Floor(world);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity) { AntiBhop = true };
            player.Step(Move(0, 0), Dt);
            player.Step(Move(0, 0, jump: true, held: true), Dt);
            Check(player.Grounded, "anti-bhop allowed jump");
            var clock = new RunClock(); clock.Start(1); clock.Tick(Dt);
            clock.Teleported(); clock.RestoreCourse(2, 4);
            Check(!clock.Valid && clock.Teleports == 1 && clock.Course == 2 && clock.Checkpoint == 4, "teleport validity");
            Check(clock.Finish() && !clock.Finish(), "duplicate finish");
        });
    }
    private static void MenuArtworkTest()
    {
        string root = AppContext.BaseDirectory;
        using var audit = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Content", "menu-audit.json")));
        string hash = audit.RootElement.GetProperty("sources").GetProperty("artwork").GetProperty("sha256").GetString()!;
        string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(Path.Combine(root, MenuArtwork.ImagePath)))).ToLowerInvariant();
        Check(actual == hash, "menu artwork hash");
        foreach (var asset in audit.RootElement.GetProperty("uiResources").EnumerateArray())
        {
            string path = asset.GetString()!;
            string sourceHash = audit.RootElement.GetProperty("sources").GetProperty("resource:" + Path.GetFileName(path))
                .GetProperty("sha256").GetString()!;
            string assetHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(Path.Combine(root, path)))).ToLowerInvariant();
            Check(assetHash == sourceHash, "menu resource hash: " + path);
        }
        string AssetHash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            File.ReadAllBytes(Path.Combine(root, path)))).ToLowerInvariant();
        Check(AssetHash(MenuArtwork.BrandPath) == "034f9a88400159cb2d010eac1ab0d5d8565f4310bf827db1e2d56ab5f875cc18" &&
            AssetHash(MenuArtwork.WhitePixelPath) == "8d6a5297038c59e6e1243a7f7614a6bee5ef2d3525775761dacbfde3f39bd4db",
            "home brand and pixel assets");
        var sprites = MenuArtwork.HomeSprites();
        var texts = MenuArtwork.HomeTexts(false);
        Check(sprites.Count == 19 && sprites[0].FadeOutsideDesign && sprites.Skip(1).All(s => !s.FadeOutsideDesign) &&
            sprites[1].Texture == MenuArtwork.BrandPath && sprites[1].Tint != null,
            "home artwork layers");
        Check(texts.Count == 15 && texts[0].FontSize == 32 && texts[1].FontSize == 67 && texts[1].Bold &&
            texts[1].FontFile == MenuArtwork.BoldFont && texts[7].Center, "home text layout");
        Check(MathF.Abs(texts[0].Color.X - .2541521f) < 1e-6f &&
            MathF.Abs(texts[1].Color.Y - .1470273f) < 1e-6f && texts[1].Color.W == 1 &&
            texts[7].BaselineOffsetEm == .056f && texts[1].BaselineOffsetEm == 0 &&
            texts[1].Layout == MenuTextLayout.Midline && texts[7].Layout == MenuTextLayout.Default,
            "menu linear tint and measured centered baseline");
        Check(MenuArtwork.HomeTexts(true, 0, true)[0].Text == "Continue" &&
            MenuArtwork.HomeTexts(true, 0)[0].Bold, "home language and focus");
        foreach (var (width, height) in new[] { (2560, 1080), (1024, 768), (1672, 941) })
        for (int i = 0; i < MenuArtwork.HomeItemCount; i++)
        {
            var rect = MenuArtwork.HomeItemRect(MenuArtwork.FitStage(width, height), i);
            var point = new Vector2(rect.X + rect.Z / 2, rect.Y + rect.W / 2);
            Check(MenuArtwork.HitHomeItem(point, width, height, true) == i, "home hit " + i);
            Check(MenuArtwork.HitHomeItem(point, width, height, false) == (i == 0 ? -1 : i), "disabled home hit " + i);
        }
        Check(MenuArtwork.HitHomeItem(new(float.NaN, 0), 1920, 1080, true) == -1 &&
            MenuArtwork.HitHomeItem(new(0, 0), 2560, 1080, true) == -1, "outside home hit");
        Vector4 wide = MenuArtwork.FitStage(2560, 1080), narrow = MenuArtwork.FitStage(1024, 768);
        Check(wide.X > 0 && MathF.Abs(wide.Y) < 1e-5f && narrow.Y > 0 && MathF.Abs(narrow.X) < 1e-5f,
            "menu stage fit");
        Vector4 first = MenuArtwork.HomeItemRect(wide, 0), last = MenuArtwork.HomeItemRect(wide, 6);
        Check(first.X > wide.X && last.Y > first.Y && last.Y + last.W <= wide.Y + wide.W, "menu row layout");
        Check(MathF.Abs(wide.Z * 2560 / (wide.W * 1080) - MenuArtwork.DesignWidth / MenuArtwork.DesignHeight) < .0001f,
            "menu stage aspect");
    }

    private static void HomeMenuPresentationTest()
    {
        var menu = new HomeMenuPresentation();
        Check(menu.FocusedIndex == 1 && !menu.CanActivate(0), "initial home selection");
        Check(menu.Row(1) == new Vector4(73, 252.5f, 360, 57.5f), "initial row template");
        menu.Tick(.03f);
        float blend = 1 - MathF.Exp(-.03f * 24);
        Check(MathF.Abs(menu.Row(1).W - (57.5f + 56.5f * blend)) < .0001f &&
            MathF.Abs(menu.Row(2).Y - (310 + 54 * blend)) < .0001f, "home layout easing");
        Check(MathF.Abs(menu.Highlight(1) - (1 - MathF.Pow(1 - .03f / .18f, 3))) < .0001f,
            "home focus easing");
        menu.Move(1); menu.Tick(.01f);
        Check(menu.FocusedIndex == 2 && menu.Highlight(1) > 0 && menu.Highlight(2) > 0,
            "old and new highlights overlap");
        Check(MathF.Abs(menu.Highlight(1) - (1 - MathF.Pow(1 - (.03f / .18f - .01f / .14f), 3))) < .0001f
            || menu.Highlight(1) == 0, "home unfocus timing");
        menu.Tick(0, reducedMotion: true);
        Check(menu.Row(2) == new Vector4(73, 310, 360, 114) &&
            menu.Row(3) == new Vector4(73, 421.5f, 360, 57.5f) &&
            menu.Highlight(1) == 0 && menu.Highlight(2) == 1, "reduced motion snaps");
        var texts = menu.Texts(measure: t => t.FontSize * 6);
        Check(texts[2].Bold && MathF.Abs(texts[2].FontSize - 50) < .0001f &&
            texts[2].Rect.Z == 350 / MenuArtwork.DesignWidth, "selected label width limit");
        var trails = menu.TrailSprites(false, t => t.FontSize * 6);
        Check(trails.Count > 0 && trails.All(t => t.Texture == MenuArtwork.WhitePixelPath &&
            t.Tint is { W: > 0 and <= 1 }), "home trail sprites");
        menu.Select(0); menu.Tick(0, reducedMotion: true);
        Check(menu.Texts()[0].FontSize == 67 && menu.Texts()[0].Bold &&
            MathF.Abs(menu.Texts()[0].Color.X - .2541521f) < .000001f, "disabled focus typography");
        foreach (var (w, h) in new[] { (1920, 1080), (1024, 768), (2560, 1080) })
        {
            var stage = MenuArtwork.FitStage(w, h);
            Vector2 Center(int i)
            {
                var r = MenuArtwork.StageRect(stage, menu.Row(i));
                return new(r.X + r.Z / 2, r.Y + r.W / 2);
            }
            Check(menu.Click(Center(0), w, h) == -1 && menu.FocusedIndex == 0, "disabled click");
            menu.ResetPointer(Center(0), w, h);
            menu.Select(4);
            menu.PointerMove(Center(0), w, h);
            Check(menu.FocusedIndex == 4, "stationary pointer preserves keyboard focus");
            menu.PointerMove(Center(3), w, h);
            Check(menu.FocusedIndex == 3 && menu.Click(Center(3), w, h) == 3, "pointer entry and click");
        }
        menu.Select(6); menu.Move(1);
        Check(menu.FocusedIndex == 0 && !menu.CanActivate(0), "navigation wraps across disabled item");
        menu.Open(false);
        Check(menu.FocusedIndex == 1, "reopen avoids disabled continuation");
        menu.Open(true); menu.Select(0);
        Check(menu.CanActivate(0) && !menu.Select(7), "continuation and invalid selection");
        bool badTime = false, badMeasure = false;
        try { menu.Tick(float.NaN); } catch (ArgumentOutOfRangeException) { badTime = true; }
        try { menu.Texts(measure: _ => float.NaN); } catch (ArgumentException) { badMeasure = true; }
        Check(badTime && badMeasure, "invalid presentation inputs");
        using var fixture = new Fixture(() => new BoxTestWorld(), new MemoryStore(),
            new LevelData { Id = LuoGameModule.MenuLevel });
        Check(!fixture.Game.ActivateHomeMenu(fixture.Context, 0) &&
            fixture.Game.ActivateHomeMenu(fixture.Context, 5) &&
            fixture.Context.Overlay.Title == "关于游戏" &&
            !fixture.Game.ActivateHomeMenu(fixture.Context, 6), "home actions respect screen and enabled state");
        fixture.Game.Command(fixture.Context, "pause");
        Check(fixture.Game.HomeMenu.FocusedIndex == 5, "home selection preserved on return");
    }

    private static void CatalogBrowserFlowTest()
    {
        var store = new MemoryStore();
        using var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel });
        void Click(string label) => f.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
        Check(f.Game.BuildCatalogBrowserView((s, size) => s.Length * size) == null, "closed catalog layout");
        Click("章节选择");
        var catalogView = f.Game.BuildCatalogBrowserView((s, size) => s.Length * size);
        Check(catalogView != null && catalogView.Levels.Count > 0 && catalogView.Footer.Count > 0,
            "game catalog layout");
        Check(f.Context.Overlay.Title == "关卡选择" && !f.Game.Browser.Legacy &&
            f.Game.Browser.Selected != null && f.Game.Browser.Visible.Count > 0, "open original render catalog");
        Click("原有目录");
        Check(f.Game.Browser.Legacy && f.Game.Browser.Visible.Any(r => r.Level.Playable),
            "published scenes accessible in legacy catalog");
        f.Game.Command(f.Context, "search 05.01a");
        Check(f.Game.Browser.Legacy && f.Game.Browser.Selected?.Level.Id == "test.coordinate.start" &&
            f.Game.Browser.MatchCount == 1, "search legacy levels");
        Click("收藏");
        Check(f.Game.Atlas.Get("test.coordinate.start")?.Favorite == true, "browser favorite");
        Click("进入设置");
        Check(f.Context.Overlay.Title == "进入设置", "browser entry settings");
        f.Game.Command(f.Context, "pause");
        Check(f.Context.Overlay.Title == "关卡选择" && f.Game.Browser.Selected?.Level.Id == "test.coordinate.start",
            "entry escape returns to browser");
        Click("进入设置"); Click("返回");
        Check(f.Context.Overlay.Title == "关卡选择", "entry back returns to browser");
        Check(f.Game.Browser.Focus(CatalogFocusRegion.Levels, 0) && f.Game.MoveCatalogFocus(f.Context, 1),
            "browser keyboard navigation");
        var footer = f.Game.Browser.FooterActions(true);
        int start = footer.ToList().FindIndex(a => a.Action == CatalogFooterAction.Start);
        Check(f.Game.Browser.Focus(CatalogFocusRegion.Footer, start) && f.Game.ActivateCatalogFocus(f.Context) &&
            f.Requested == "test.coordinate.start", "browser keyboard launch");
        f.Game.Command(f.Context, "search 30.01a");
        Check(f.Game.Browser.Selected?.Level.Id == "test.progress.finish", "global search changes category");
        f.Game.Command(f.Context, "search no-matching-level");
        Check(f.Game.Browser.Selected == null && !f.Context.Overlay.Buttons.Any(b => b.Text == "开始"),
            "empty results cannot launch");
        Click("渲染目录");
        Check(!f.Game.Browser.Legacy && f.Game.Browser.Search == "", "source toggle resets query");
        f.Game.Command(f.Context, "pause");
        Check(f.Context.Overlay.Title == "LUO", "browser return");
    }

    private static void HomeAccessibilityTest()
    {
        var store = new MemoryStore();
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            void Click(string label) => menu.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
            Click("游戏设置");
            Click("减少动态效果 关"); Click("高对比度 关");
            Click("取消并返回");
            Check(!menu.Game.Settings.ReduceMotion && !menu.Game.HomeMenu.HighContrast, "cancel accessibility draft");
            Click("游戏设置");
            Click("减少动态效果 关"); Click("高对比度 关"); Click("应用更改"); Click("取消并返回");
            Check(menu.Game.Settings.ReduceMotion && menu.Game.Settings.HighContrast &&
                menu.Game.HomeMenu.ReducedMotion && menu.Game.HomeMenu.HighContrast, "apply accessibility");
            menu.Game.Update(menu.Context, 0);
            int selected = menu.Game.HomeMenu.FocusedIndex;
            Check(selected == 4 && menu.Game.HomeMenu.Row(selected).W == 114 &&
                menu.Game.HomeMenu.Highlight(selected) == 1 && menu.Game.HomeMenu.Texts()[0].Color.X > .6f,
                "accessibility layout and contrast");
        }
        using var reopened = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel });
        Check(reopened.Game.Settings.ReduceMotion && reopened.Game.Settings.HighContrast &&
            reopened.Game.HomeMenu.ReducedMotion, "accessibility persisted");
    }

    private static void UnityEnvironmentTest()
    {
        var plan = new SceneRenderPlan();
        foreach (string id in new[] { "test.coordinate.start", "test.coordinate.checkpoint", "test.progress.finish" })
        {
            SceneLighting.Apply(new LevelData { Id = id }, plan);
            Check(plan.Skybox?.Texture == UnityTestEnvironment.SkyTexture, id + " sky");
            Check(plan.ImageBasedLighting?.Texture == UnityTestEnvironment.SkyTexture &&
                plan.ImageBasedLighting.PreserveSceneAmbient == false, id + " image lighting");
        }
        SceneLighting.Apply(new LevelData { Id = LuoGameModule.FirstLevel }, plan);
        Check(plan.Skybox?.Texture == UnityTestEnvironment.SkyTexture &&
            plan.ImageBasedLighting?.Texture == UnityTestEnvironment.SkyTexture &&
            plan.ImageBasedLighting.PreserveSceneAmbient == false &&
            plan.Main.AmbientProbe?.Length == 9 && plan.PostProcess == null,
            "first-level procedural sky and ambient without test-scene post processing");
        var probe = UnityTestEnvironment.CreateProbe();
        Check(probe.Length == 9 && probe.All(v => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)),
            "nine finite linear probe coefficients");
        var constant = probe[3];
        Check(MathF.Abs(constant.X - .1699536f) < .00001f && MathF.Abs(constant.Z - .2892073f) < .00001f,
            "probe basis constant");
        probe[3] = Vector3.Zero;
        Check(UnityTestEnvironment.CreateProbe()[3] == constant, "probe copy is independent");
        foreach (string id in new[] { LuoGameModule.MenuLevel, LuoGameModule.PortalLabLevel, "unrecognized" })
        {
            SceneLighting.Apply(new LevelData { Id = id }, plan);
            Check(plan.Skybox == null && plan.ImageBasedLighting == null, id + " clears environment");
        }
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        Check(f.Context.Rendering.Skybox?.Texture == UnityTestEnvironment.SkyTexture, "module environment");
    }

    private static void SceneLightingTest()
    {
        var menu = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", "MainMenu.json"));
        Check(menu.Objects.Count == 0 && menu.ClearColor == new Vector4(0, 0, 0, 1), "menu clear color");
        foreach (string name in new[] { "Test_A", "Test_B", "Test_C" })
        {
            var level = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", name + ".json"));
            var flags = new SceneRenderFeatures();
            flags.NonShadowCasters.Add(999);
            SceneLighting.Apply(level.Objects, flags);
            Check(level.Objects.Where(o => o.Visible).All(o => flags.NonShadowCasters.Contains(o.Id)) &&
                flags.NonShadowCasters.Contains(999), name + " main light shadow flags");
        }
        var portal = PortalFixture.Level();
        portal.Objects.Add(new SceneObject { Id = 100, Visible = true,
            Properties = new() { ["castsMainShadow"] = "false" } });
        portal.Objects.Add(new SceneObject { Id = 101, Visible = true });
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), portal);
        var plan = f.Context.Rendering;
        Check(plan.Main.NonShadowCasters.Contains(100) && !plan.Main.NonShadowCasters.Contains(101), "main flags");
        foreach (var view in plan.Views)
            Check(view.Features.NonShadowCasters.Contains(100) && !view.Features.NonShadowCasters.Contains(101) &&
                view.Features.UnlitObjects.All(view.Features.NonShadowCasters.Contains), "view flags");
    }
    private static void PortalViewTest()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), PortalFixture.Level());
        var plan = f.Context.Rendering;
        Check(MathF.Abs(f.Context.Camera.VerticalFov - 73.73979f) < .00001f &&
            MathF.Abs(f.Context.Camera.Near - .01905f) < .000001f && f.Context.Camera.Far == 1000,
            "portal player projection");
        Check(plan.Views.All(v => v.Camera.VerticalFov == f.Context.Camera.VerticalFov &&
            v.Camera.Near == f.Context.Camera.Near && v.Camera.Far == f.Context.Camera.Far),
            "portal projection propagation");
        Check(plan.Targets.Count == 6 && plan.Views.Count == 6, "portal view count");
        Check(plan.Main.UnlitObjects.Count == 2 && plan.Main.NonShadowCasters.Count == 2, "portal surface flags");
        var positions = plan.Views.Select((v, i) => (v.Target, i)).ToDictionary(x => x.Target, x => x.i);
        foreach (var view in plan.Views)
        {
            Check(view.Level != null && view.ClipPlane.LengthSquared() > 0, "view level or clip");
            foreach (var obj in view.Level!.Objects.Where(o => o.Material.BaseTexture.StartsWith("luo.portal.")))
                Check(positions[obj.Material.BaseTexture] < positions[view.Target], "view samples an unfinished target");
        }
        var root = plan.Views.Single(v => v.Target == "luo.portal.11");
        var passage = f.Game.Player!.Portals.Passages.Single(p => p.Entry.Id == 11);
        Check(Vector3.Distance(root.Camera.Position, passage.Link.MapPoint(f.Context.Camera.Position)) < 1e-4f,
            "portal camera position");
        Check(MathF.Abs(Quaternion.Dot(root.Camera.Rotation, passage.Link.MapRotation(f.Context.Camera.Rotation))) > .9999f,
            "portal camera orientation");
        Vector3 normal = passage.Exit.Frame.Normal;
        Check(Vector4.Dot(root.ClipPlane, new Vector4(passage.Exit.Frame.Position + normal, 1)) > 0 &&
            Vector4.Dot(root.ClipPlane, new Vector4(passage.Exit.Frame.Position - normal, 1)) < 0, "exit clip plane");
        f.Game.Run.Start(0);
        List<GameEvent> events = [];
        f.Game.Event += events.Add;
        for (int i = 0; i < 100 && !events.Any(e => e.Kind == "portal-traversal"); i++) f.Step(Move(0, 1));
        Check(events.Any(e => e.Kind == "portal-traversal") && !f.Game.Run.Valid, "game portal event");
        f.Game.Shutdown(f.Context);
        Check(plan.Targets.Count == 0 && plan.Views.Count == 0 && plan.Main.UnlitObjects.Count == 0 &&
            f.Context.Level.Objects.Count == 5, "portal plan cleanup");
    }

    private static void PortalValidationTest()
    {
        var level = PortalFixture.Level();
        level.Objects.Single(o => o.Id == 11).Properties["targetId"] = "99";
        bool rejected = false;
        try { _ = new PortalNetwork(level.Objects); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "invalid portal pair accepted");
        level = PortalFixture.Level();
        level.Objects.Single(o => o.Id == 2).Collider!.Motion = MotionKind.Dynamic;
        rejected = false;
        try { _ = new PortalNetwork(level.Objects); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "moving portal surface accepted");
    }
    private static void PortalTraversalSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " portal traversal and return", () =>
        {
            using var world = create();
            var level = PortalFixture.Level(); PortalFixture.Populate(world, level);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: level.Objects);
            List<PortalPassage> hops = [];
            player.PortalTraversed += hops.Add;
            for (int i = 0; i < 180 && hops.Count == 0; i++) player.Step(Move(0, 1), Dt);
            Console.WriteLine($"  first tick={player.Tick} feet={player.Feet} velocity={player.Velocity} hops={hops.Count}");
            Check(hops.Count == 1 && MathF.Abs(player.Feet.X - 10) < .01f && player.Velocity.Z < 0,
                "portal did not map position and velocity");
            player.Step(new InputState { Move = new(0, 1), Look = new(MathF.PI, 0) }, Dt);
            for (int i = 0; i < 180 && hops.Count < 2; i++) player.Step(Move(0, 1), Dt);
            Check(hops.Count == 2 && MathF.Abs(player.Feet.X) < .01f && player.Velocity.Z < 0,
                "reverse portal did not return");
        });
        Run(name + " portal hides obstacles behind the exit plane", () =>
        {
            using var world = create();
            var level = PortalFixture.Level();
            level.Objects.Add(new SceneObject { Id = 4, Position = new(10, 1, 1.25f),
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.4f, .8f, .03f) } });
            PortalFixture.Populate(world, level);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: level.Objects);
            int hops = 0; player.PortalTraversed += _ => hops++;
            for (int i = 0; i < 120; i++) player.Step(Move(0, 1), Dt);
            Check(hops == 1 && player.Feet.X > 9.9f && player.Feet.Z < .5f,
                $"hidden obstacle {player.Feet} velocity={player.Velocity} hops={hops}");
            Check(player.IsClear(new(10, 0, .997f), 1), "hidden obstacle in clearance query");
        });
        Run(name + " portal exit collision after crossing", () =>
        {
            using var world = create();
            var level = PortalFixture.Level();
            level.Objects.Add(new SceneObject { Id = 4, Position = new(10, 1, .3f),
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.4f, .8f, .1f) } });
            PortalFixture.Populate(world, level);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: level.Objects);
            int hops = 0; player.PortalTraversed += _ => hops++;
            for (int i = 0; i < 140; i++) player.Step(Move(0, 1), Dt);
            Check(hops == 1 && MathF.Abs(player.Feet.X - 10) < .01f &&
                MathF.Abs(player.Feet.Z - .7048f) < .008f && MathF.Abs(player.Velocity.Z) < .01f,
                $"exit collision {player.Feet} velocity={player.Velocity} hops={hops}");
        });
        Run(name + " remote side contacts before crossing", () =>
        {
            using var world = create();
            var level = PortalFixture.Level();
            level.Objects.Add(new SceneObject { Id = 4, Position = new(9.55f, 1, .75f),
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.05f, .8f, .1f) } });
            PortalFixture.Populate(world, level);
            var network = new PortalNetwork(level.Objects);
            var half = new Vector3(SourcePlayer.Radius - .001f, SourcePlayer.StandingHeight * .5f - .001f,
                SourcePlayer.Radius - .001f);
            var hit = network.TraceRemote(world, new(0, 1, .9f), half, new(.2f, 0, 0));
            Check(hit is { } h && h.Entity == 4 && h.Fraction > .4f && h.Fraction < .55f && h.Normal.X < -.99f,
                $"remote lateral contact {hit}");
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: level.Objects);
            Check(player.IsClear(new(0, 0, .8f), 1) && !player.IsClear(new(.15f, 0, .9f), 1),
                "remote occupancy");
        });
        Run(name + " blocked exit and aperture bounds", () =>
        {
            foreach (bool blocked in new[] { true, false })
            {
                using var world = create();
                var level = PortalFixture.Level(blocked); PortalFixture.Populate(world, level);
                var player = new SourcePlayer(world, new(blocked ? 0 : 1.2f, 0, 0),
                    Quaternion.Identity, environment: level.Objects);
                int hops = 0; player.PortalTraversed += _ => hops++;
                long contactTick = 0; Vector3 contactVelocity = default;
                for (int i = 0; i < 100; i++)
                {
                    player.Step(Move(0, 1), Dt);
                    if (blocked && contactTick == 0 && player.Feet.Z > .7f && MathF.Abs(player.Velocity.Z) < .001f)
                    { contactTick = player.Tick; contactVelocity = player.Velocity; }
                }
                if (blocked) Console.WriteLine($"  remote contact tick={contactTick} post-step velocity={contactVelocity} feet={player.Feet}");
                Check((!blocked || contactTick > 0) && hops == 0 && (blocked ? MathF.Abs(player.Feet.Z - .8452f) < .005f : player.Feet.Z < .72f),
                    $"wall should block, blocked={blocked} feet={player.Feet}");
            }
        });
    }
    private static void AngledPortalTest()
    {
        using var world = new NativePhysicsWorld();
        var level = PortalFixture.Level();
        var exit = level.Objects.Single(o => o.Id == 12);
        exit.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3 * MathF.PI / 4);
        Vector3 normal = Vector3.Transform(Vector3.UnitZ, exit.Rotation);
        var wall = level.Objects.Single(o => o.Id == 3);
        wall.Rotation = exit.Rotation;
        wall.Position = exit.Position - normal * .1f + Vector3.UnitY;
        level.Objects.Add(new SceneObject { Id = 4, Position = exit.Position + normal * .25f, Rotation = exit.Rotation,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.4f, .8f, .1f) } });
        PortalFixture.Populate(world, level);
        var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: level.Objects);
        int hops = 0; player.PortalTraversed += _ => hops++;
        for (int i = 0; i < 100; i++) player.Step(Move(0, 1), Dt);
        Console.WriteLine($"  angled tick={player.Tick} feet={player.Feet} velocity={player.Velocity}");
        Check(hops == 0 && MathF.Abs(player.Feet.Z - .8452f) < .008f, "angled exit contact");
    }

    private static void PortalTest()
    {
        var a = new Luo.Engine.PortalFrame(new(2, 1, -4), Quaternion.CreateFromYawPitchRoll(.6f, .1f, 0), new(1, 2));
        var b = new Luo.Engine.PortalFrame(new(-5, 3, 8), Quaternion.CreateFromYawPitchRoll(-1, .4f, .2f), new(1, 2));
        var link = new PortalLink(a, b);
        var reverse = link.Reverse();
        var point = new Vector3(1, 2, 3);
        Check(Vector3.Distance(point, reverse.MapPoint(link.MapPoint(point))) < 1e-4f, "point round trip");
        var dir = Vector3.Normalize(new(1, 2, -1));
        Check(Vector3.Distance(dir, reverse.MapDirection(link.MapDirection(dir))) < 1e-4f, "direction round trip");
        var front = a.ToWorld(Vector3.UnitZ);
        var back = a.ToWorld(-Vector3.UnitZ);
        Check(PortalSpace.TryCross(link, front, back, new(.3f, .7f, .3f), out var hit) &&
            Vector3.Distance(hit.EntryPoint, a.Position) < 1e-4f, "aperture crossing");
        Check(!PortalSpace.TryCross(link, front, back, new(3, 3, 3), out _), "aperture margin");
        Check(!PortalSpace.TryCross(link, back, front, Vector3.Zero, out _), "back-face crossing");
    }
    private static void ExportTest()
    {
        var a = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", "Test_A.json"));
        var b = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", "Test_B.json"));
        Check(a.Id == "test.coordinate.start" && b.Id == "test.coordinate.checkpoint", "level IDs");
        Check(a.Objects.Count(x => x.Visible) == 7 && a.Objects.Count(x => x.Collider?.Kind == ShapeKind.Capsule) == 1,
            "A geometry");
        Check(a.Objects.Count(x => x.Collider?.Sensor == true) == 2 &&
            b.Objects.Count(x => x.Collider?.Sensor == true) == 1, "trigger counts");
        Check(GameCatalog.Entries.Count > 1000 && GameCatalog.Entries.Count(x => x.Playable) == 3, "catalog export");
        Check(!GameCatalog.CanEnter(GameCatalog.Entries.First(x => x.Kind == "level" && !x.Playable), new()), "unmapped level enabled");
    }

    private static void DiskResumeTest()
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        string root = Path.GetFullPath(Path.Combine(temp, "LuoGameplayTests-" + Guid.NewGuid().ToString("N")));
        Check(root.StartsWith(Path.TrimEndingDirectorySeparator(temp) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase) && !Directory.Exists(root), "temporary save path");
        try
        {
            var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
            var store = new Luo.Runtime.SaveStore("luo-test", root);
            store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
            float checkpointZ;
            using (var session = new Luo.Runtime.GameSession(project, "test.coordinate.start", store, _ => {}))
            {
                for (int i = 0; i < 700; i++)
                {
                    var pos = session.Context.Camera.Position;
                    float dx = (pos.Z < 5.8f ? 1.65f : 0) - pos.X;
                    float forward = pos.Z < 1.5f && MathF.Abs(dx) > .10f ? 0 : 1;
                    session.FixedUpdate(Move(Math.Clamp(dx * 3, -1, 1), forward), Dt);
                    var record = store.Read<GameProgress>("luo.progress.v1")?.Level("test.coordinate.start");
                    if (record?.Checkpoint == null) continue;
                    break;
                }
                var cp = store.Read<GameProgress>("luo.progress.v1")?.Level("test.coordinate.start").Checkpoint;
                Check(cp != null, "disk checkpoint not written");
                checkpointZ = cp!.Feet.Z;
            }
            using var resumed = new Luo.Runtime.GameSession(project, saves: new Luo.Runtime.SaveStore("luo-test", root), log: _ => {});
            resumed.Command("continue");
            Check(resumed.ApplyPendingLevel() && resumed.Context.Level.Id == "test.coordinate.start", "disk continue");
            var anchor = resumed.Context.Level.Objects.Single(o => o.Role == "checkpoint");
            var camera = resumed.Context.Camera.Position;
            Check(MathF.Abs(camera.Z - checkpointZ) < 1e-4f &&
                camera.Y > anchor.Position.Y + 64f * SourcePlayer.UnitPerHu + .1f &&
                store.Read<GameProgress>("luo.progress.v1")?.Level("test.coordinate.start").CheckpointUses == 1,
                $"disk resume position expected={checkpointZ} actual={camera}");
            for (int i = 0; i < 64; i++) resumed.FixedUpdate(Move(1, 0), Dt);
            Check(resumed.Context.Camera.Position.X > .5f, "could not leave recovered checkpoint");
            resumed.Command("replay start");
            for (int i = 0; i < 8; i++) resumed.FixedUpdate(Move(1, 0), Dt);
            resumed.Command("replay stop"); resumed.Command("replay save");
            var diskClip = new Luo.Runtime.SaveStore("luo-test", root)
                .Read<ReplayData>("luo.replay.manual.v1.test.coordinate.start");
            Check(ReplayValidation.IsValid(diskClip, "test.coordinate.start", 128 * 300) &&
                diskClip!.Frames.Count == 8 && diskClip.Frames[7].Feet.X > diskClip.Frames[0].Feet.X,
                "disk replay frames");
            resumed.Command("replay load");
            for (int i = 0; i < 9; i++) resumed.FixedUpdate(Move(0, 0), Dt);
            Console.WriteLine($"  checkpoint anchor={anchor.Position} recovered eye={camera} exit={resumed.Context.Camera.Position}");
        }
        finally
        {
            // Delete only files created in this unique temporary test directory.
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    foreach (string file in Directory.GetFiles(dir, "*.json")) File.Delete(file);
                    Directory.Delete(dir);
                }
                Directory.Delete(root);
            }
        }
    }
    private static void MenuConfirmationTest()
    {
        var saves = new MemoryStore();
        using (var menu = new Fixture(() => new BoxTestWorld(), saves, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            Click("关于游戏");
            Check(menu.Context.Overlay.Title == "关于游戏" && menu.Context.Overlay.Lines.Any(s => s.Contains("A / B / C")), "about");
            Check(string.Join("\n", menu.Context.Overlay.Lines.Skip(1)) ==
                "空间、渲染与运动系统的测试框架。\n\n当前内容包含测试场景 A / B / C。\n版本 0.1 · Unity 6.6", "about Chinese body");
            menu.Game.Settings.AtlasEnglish = true;
            menu.Game.Command(menu.Context, "pause");
            Check(menu.Context.Overlay.Title == "LUO", "about back");
            Click("About");
            Check(string.Join("\n", menu.Context.Overlay.Lines.Skip(1)) ==
                "A framework for spatial, rendering and movement experiments.\n\nCurrent content: Test A / B / C.\nVersion 0.1 · Unity 6.6", "about English body");
            menu.Game.Settings.AtlasEnglish = false;
            menu.Game.Command(menu.Context, "pause");
            Click("退出游戏");
            Check(!menu.Exit && menu.Context.Overlay.Title == "退出游戏", "quit must confirm");
            menu.Game.Command(menu.Context, "pause");
            Check(!menu.Exit && menu.Context.Overlay.Title == "LUO", "quit escape");
            Click("退出游戏"); Click("取消");
            Check(!menu.Exit && menu.Context.Overlay.Title == "LUO", "quit cancel");
            Click("退出游戏"); Click("确认");
            Check(menu.Exit && saves.Writes == 0, "quit should not rewrite unchanged progress");
        }
        using (var level = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            void Click(string text) => level.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            level.Game.Command(level.Context, "pause");
            Click("重新开始");
            Check(level.Requested == null && level.Context.Overlay.Title == "重新开始", "restart must confirm");
            Click("取消");
            Check(level.Context.Overlay.Title == "已暂停", "restart cancel");
            Click("主菜单");
            Check(level.Requested == null, "menu must confirm");
            level.Game.Command(level.Context, "pause");
            Check(level.Context.Overlay.Title == "已暂停", "menu escape");
            Click("退出"); Click("取消");
            Check(!level.Exit && level.Context.Overlay.Title == "已暂停", "pause quit cancel");
            Click("主菜单"); Click("确认");
            Check(level.Requested == LuoGameModule.MenuLevel, "menu confirm");
        }
        using (var level = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            level.Game.Command(level.Context, "pause");
            level.Context.Overlay.Buttons.Single(b => b.Text == "重新开始").Action();
            level.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
            Check(level.Requested == "test.coordinate.start", "restart confirm");
        }
        using (var level = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            level.Game.Command(level.Context, "pause");
            level.Context.Overlay.Buttons.Single(b => b.Text == "退出").Action();
            level.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
            Check(level.Exit, "pause quit");
        }
    }

    private static void DisplayMenuFlowTest()
    {
        var host = new TestDisplayControl();
        var original = host.Current;
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }, display: host))
        {
            SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
            void Focus(SecondaryMenuRegion region, int index) =>
                Check(f.Game.FocusSecondaryMenu(new(region, index)), "display focus " + region + index);
            void Activate() => Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "display activate");
            void Choose(SecondaryMenuAction action, string label)
            {
                var row = View().Rows.Single(r => r.Item.Action == action);
                Focus(SecondaryMenuRegion.Rows, row.Index); Activate();
                var choice = View().Choice!;
                int index = choice.Options.Single(o => o.Label == label).Index;
                Focus(SecondaryMenuRegion.Choice, index); Activate();
            }
            Check(f.Game.ActivateHomeMenu(f.Context, 4), "settings");
            Focus(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Display); Activate();
            Check(View().Rows.Any(r => r.Item.Action == SecondaryMenuAction.SettingsVSync), "display controls");
            Choose(SecondaryMenuAction.SettingsResolution, "1280 × 720");
            Check(host.Current == original && f.Game.Settings.Display == null, "draft only");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "preview");
            Check(host.Current.Resolution.Width == 1280 && f.Context.Overlay.Title == "确认显示设置" && store.Writes == 0, "live preview");
            f.Game.Update(f.Context, 14.1f);
            Check(f.Context.Overlay.Lines[0].Contains("1 秒"), "countdown");
            f.Game.Update(f.Context, 1);
            Check(host.Current == original && View().Kind == SecondaryMenuKind.Settings && store.Writes == 0, "timeout reverts");
            Choose(SecondaryMenuAction.SettingsResolution, "1280 × 720");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "preview again");
            f.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
            Check(host.Current.Resolution.Width == 1280 && f.Game.Settings.Display?.Resolution.Width == 1280 && store.Writes > 0,
                "confirmed and saved");
            var confirmed = host.Current;
            Choose(SecondaryMenuAction.SettingsWindowMode, "无边框全屏");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "mode preview");
            store.FailNextKey = "luo.settings.v1";
            f.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
            Check(host.Current == confirmed && f.Game.Settings.Display == confirmed, "save failure reverts");
            Choose(SecondaryMenuAction.SettingsWindowMode, "无边框全屏");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "retry preview");
            host.FailNext = true; f.Game.Command(f.Context, "pause");
            Check(f.Context.Overlay.Lines[0].Contains("恢复失败"), "restore failure shown");
            f.Game.Command(f.Context, "pause");
            Check(host.Current == confirmed, "restore retry");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsVSync), "vsync draft");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "vsync apply");
            Check(!host.Current.VSync && f.Game.Settings.Display?.VSync == false && View().Kind == SecondaryMenuKind.Settings,
                "non-video change applies directly");
        }
        var fresh = new TestDisplayControl();
        using (var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }, display: fresh))
            Check(fresh.Current.Resolution.Width == 1280 && !fresh.Current.VSync, "saved settings restored on startup");
    }

    private static void DisplayDeadlineFlowTest()
    {
        foreach (string scenario in new[] { "late-confirm", "timeout-update", "accept", "save-failure", "startup-restore-failure" })
        {
            var host = new TestDeadlineDisplayControl();
            var original = host.Current;
            var store = new MemoryStore();
            using var f = new Fixture(() => new BoxTestWorld(), store,
                new LevelData { Id = LuoGameModule.MenuLevel }, display: host);
            Check(f.Game.ActivateHomeMenu(f.Context, 4), "settings");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Display)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "display tab");
            var view = f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
            int row = view.Rows.Single(r => r.Item.Action == SecondaryMenuAction.SettingsWindowMode).Index;
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, row)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "mode choice");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 1)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "select mode");
            if (scenario == "startup-restore-failure") { host.FailBegin = true; host.FailRestoreOnBegin = true; }
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
                (host.Active || scenario == "startup-restore-failure"), "preview did not start");
            var target = host.Current;
            if (scenario == "startup-restore-failure")
            {
                Check(f.Context.Overlay.Lines[0].Contains("恢复失败"), "recovery prompt missing");
                f.Context.Overlay.Buttons.Single(b => b.Text == "取消").Action();
                Check(host.Current == original && store.Writes == 0, "manual restore retry failed");
            }
            else if (scenario == "late-confirm" || scenario == "timeout-update")
            {
                host.Expire(restore: scenario == "late-confirm");
                if (scenario == "late-confirm") f.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
                else f.Game.Update(f.Context, 0);
                Check(host.Current == original && !host.Active && store.Writes == 0,
                    "expired preview was saved or not restored: " + scenario);
            }
            else
            {
                if (scenario == "save-failure") store.FailNextKey = "luo.settings.v1";
                f.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
                Check(!host.Active && (scenario == "accept" ? host.Current == target &&
                    f.Game.Settings.Display == target && store.Writes > 0 : host.Current == original),
                    "confirmation or save failure: " + scenario);
            }
            Check(f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)?.Kind == SecondaryMenuKind.Settings,
                "settings page not restored: " + scenario);
        }
    }

    private static void DisplayShutdownTest()
    {
        var host = new TestDisplayControl();
        var original = host.Current;
        using (var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel }, display: host))
        {
            Check(f.Game.ActivateHomeMenu(f.Context, 4), "settings");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Display)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "display tab");
            var view = f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
            int row = view.Rows.Single(r => r.Item.Action == SecondaryMenuAction.SettingsWindowMode).Index;
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, row)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "mode choice");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 1)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "select mode");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) && host.Current != original,
                "preview active");
        }
        Check(host.Current == original, "shutdown restores preview");
    }

    private static void BindingMenuFlowTest()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel });
        SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
        void Focus(SecondaryMenuRegion region, int index) =>
            Check(f.Game.FocusSecondaryMenu(new(region, index)), "binding focus");
        void Activate() => Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "binding activate");
        Check(f.Game.ActivateHomeMenu(f.Context, 4), "open settings");
        Focus(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Controls); Activate();
        f.Game.Command(f.Context, "bindings");
        Check(View().Kind == SecondaryMenuKind.Bindings && View().MaxScroll > 0 &&
            View().Rows[0].Item.Value == "N", "shortcut layout");
        Focus(SecondaryMenuRegion.Rows, 15);
        Check(View().Rows.Any(r => r.Index == 15 && r.Item.Value == "ShiftKey"), "scroll to walk");
        Focus(SecondaryMenuRegion.Rows, 0); Activate();
        Check(View().Choice != null && !f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 1)), "binding popup traps focus");
        f.Game.MoveSecondaryMenuFocus(1);
        f.Game.Command(f.Context, "pause");
        Check(View().Choice == null && View().Rows[0].Item.Value == "N", "cancel binding");
        Activate();
        Focus(SecondaryMenuRegion.Choice, 0); Activate();
        Check(View().Rows[0].Item.Value == ShortcutBindings.AvailableKeys.First(k =>
            !Enum.GetValues<ShortcutAction>().Where(a => a != ShortcutAction.FreeView)
                .Select(a => ShortcutBindings.KeyFor(null, a)).Contains(k)) &&
            f.Game.Settings.ShortcutKeys.Count == 0, "draft binding");
        Focus(SecondaryMenuRegion.Rows, 8); Activate();
        Check(View().Choice != null, "movement choice");
        Focus(SecondaryMenuRegion.Choice, 0);
        string movementKey = View().Choice!.Options.Single(o => o.Index == 0).Label;
        Activate();
        Check(movementKey != "W" && View().Rows.Any(r => r.Index == 8 && r.Item.Value == movementKey) &&
            f.Game.Settings.ControlKeys.Count == 0, "movement draft only");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.BindingsReset), "reset binding");
        Focus(SecondaryMenuRegion.Rows, 0);
        Check(View().Rows[0].Item.Value == "N", "reset shortcut");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.BindingsBack) &&
            View().Kind == SecondaryMenuKind.Settings && View().Tabs[(int)SettingsMenuTab.Controls].Active, "return settings");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings);
        Check(f.Game.Settings.ShortcutKeys.Count == 0, "reset persisted");
    }

    private static void PlayerBindingRuntimeTest()
    {
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            void Activate(SecondaryMenuRegion region, int index)
            {
                Check(f.Game.FocusSecondaryMenu(new(region, index)), "focus binding");
                Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "activate binding");
            }
            Check(f.Game.ActivateHomeMenu(f.Context, 4), "settings");
            Activate(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Controls);
            f.Game.Command(f.Context, "bindings");
            Activate(SecondaryMenuRegion.Rows, 8); Activate(SecondaryMenuRegion.Choice, 0);
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.BindingsBack), "back");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Forward) == "B",
                "persisted movement key");
            Check(PlayerControlBindings.TrySet(f.Game.Settings.ControlKeys, PlayerControlAction.Pause, "Y",
                f.Game.Settings.ShortcutKeys), "set pause");
            var player = f.Game.Player!;
            float z = player.Feet.Z;
            for (int i = 0; i < 12; i++)
                f.Step(new InputState { Move = new(0, 1), Held = new HashSet<string> { "W" } });
            Check(MathF.Abs(player.Feet.Z - z) < .001f, "old key does not move");
            for (int i = 0; i < 12; i++)
                f.Step(new InputState { Held = new HashSet<string> { "B" } });
            Check(player.Feet.Z > z + .01f, "new key moves");
            long tick = player.Tick;
            f.Step(new InputState { Pressed = new HashSet<string> { "Y" }, Held = new HashSet<string> { "Y" } });
            Check(f.Context.Paused && player.Tick == tick, "pause edge before movement");
            f.Game.Command(f.Context, "pause");
            Check(!f.Context.Paused, "resume command");
            f.Step(new InputState { Held = new HashSet<string> { "Y" } });
            Check(!f.Context.Paused && player.Tick > tick, "held pause does not repeat");
        }
    }

    private static void LibraryMenuFlowTest()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel });
        SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
        void Focus(SecondaryMenuRegion region, int index)
        {
            Check(f.Game.FocusSecondaryMenu(new(region, index)), "library focus " + region + index);
        }
        void Activate() => Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "library activate");
        f.Game.Command(f.Context, "atlas-search atlas.topic.11.20");
        Check(View().Kind == SecondaryMenuKind.Atlas && View().Search?.Value == "atlas.topic.11.20" &&
            View().Tabs.Count == 4 && View().Rows.Count == 2, "atlas initial query");
        Focus(SecondaryMenuRegion.Rows, 1); Activate();
        Check(f.Game.Atlas.Get("atlas.topic.11.20")?.Read == true && View().Preview.Title.StartsWith("11.20"),
            "article pinned and marked read");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryRelated) &&
            View().Preview.Title.StartsWith("05.01"), "related article");
        f.Game.Command(f.Context, "pause");
        Check(View().Preview.Title.StartsWith("11.20"), "related history");
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryFavorite) &&
            f.Game.Atlas.Get("atlas.topic.11.20")?.Favorite == true, "favorite selected article");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryCategory) &&
            View().Choice != null && !f.Game.SearchLibraryMenu(f.Context, "other"), "category traps search");
        f.Game.Command(f.Context, "pause");
        Check(View().Choice == null, "cancel category");
        Check(f.Game.SearchLibraryMenu(f.Context, ""), "clear atlas search");
        Focus(SecondaryMenuRegion.Tabs, (int)AtlasFilter.Favorites); Activate();
        Check(View().Tabs[(int)AtlasFilter.Favorites].Active &&
            View().Rows.Any(r => r.Item.Label.StartsWith("11.20")), "favorite tab");
        f.Game.Command(f.Context, "pause");

        const string levelId = "test.coordinate.start";
        var record = f.Game.Progress.Level(levelId);
        record.LastPlayedUtcTicks = 42; record.BestSeconds = 2.5; record.Attempts = 3;
        f.Game.Progress.CompletedIds.Add(levelId); record.Completed = true;
        f.Game.Atlas.ToggleFavorite(levelId);
        f.Game.Command(f.Context, "level-records");
        Check(View().Kind == SecondaryMenuKind.Records && View().Search == null && View().Tabs.Count == 3 &&
            View().Rows.Any(r => r.Item.Label.Contains("起点与方向")), "records initial");
        Focus(SecondaryMenuRegion.Tabs, (int)LibraryRecordFilter.Favorites); Activate();
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryStatus), "status popup");
        Focus(SecondaryMenuRegion.Choice, (int)LibraryRecordStatus.InProgress); Activate();
        Check(View().Rows.Count == 3 && !f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryView),
            "status filters records");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryStatus), "status reopen");
        Focus(SecondaryMenuRegion.Choice, (int)LibraryRecordStatus.Completed); Activate();
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LibraryView) &&
            f.Game.IsCatalogBrowserOpen && f.Game.Browser.Selected?.Level.Id == levelId, "record opens level");
        f.Game.Command(f.Context, "pause");
        Check(View().Kind == SecondaryMenuKind.Records &&
            View().Rows[2].Item.Value == "已完成", "catalog returns to filtered records");
    }

    private static void AtlasFlowTest()
    {
        var saves = new MemoryStore();
        using (var menu = new Fixture(() => new BoxTestWorld(), saves, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Game.Command(menu.Context, "atlas-search points and vectors");
            menu.Context.Overlay.Buttons.Single(b => b.Text.Contains("点与向量")).Action();
            Check(menu.Game.Atlas.Get("atlas.topic.05.01") is { Read: true }, "article read");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "收藏").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "关联内容").Action();
            Check(menu.Context.Overlay.Title == "关联内容", "multiple related entries open chooser");
            menu.Game.Command(menu.Context, "pause");
            Check(menu.Context.Overlay.Title.StartsWith("05.01"), "related chooser cancel");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "关联内容").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text.Contains("起点与方向")).Action();
            Check(menu.Game.IsCatalogBrowserOpen && menu.Game.Browser.Selected?.Level.Id == "test.coordinate.start", "related level opens catalog");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "收藏").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "返回").Action();
            Check(menu.Context.Overlay.Title.StartsWith("05.01"), "catalog returns to article");
            menu.Game.Command(menu.Context, "pause");
            Check(menu.Context.Overlay.Title == "图鉴", "article returns to list");
            menu.Game.Command(menu.Context, "atlas-search atlas.topic.11.20");
            menu.Context.Overlay.Buttons.Single(b => b.Text.StartsWith("11.20")).Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "关联内容").Action();
            Check(menu.Context.Overlay.Title.StartsWith("05.01"), "related article opens");
            menu.Game.Command(menu.Context, "pause");
            Check(menu.Context.Overlay.Title.StartsWith("11.20"), "article history returns to parent");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "返回").Action();
            Check(menu.Context.Overlay.Title == "图鉴", "article history returns to list");
            menu.Game.Command(menu.Context, "level-records");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "范围 Recent").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "范围 All").Action();
            Check(menu.Context.Overlay.Buttons.Any(b => b.Text.Contains("起点与方向")), "favorite level");
        }
        using (var level = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            Check(level.Game.Atlas.Get("atlas.topic.05.01") is { Read: true, Favorite: true } &&
                level.Game.Atlas.Get("test.coordinate.start") is { Favorite: true }, "atlas persistence");
            for (int i = 0; i < 200 && !level.Game.Finished; i++) level.Step(Move(0, 1));
            var record = level.Game.Progress.Level("test.coordinate.start");
            Check(record.Completed && record.LastPlayedUtcTicks > 0 && record.LastSeconds > 0, "level history");
        }
        using (var menu = new Fixture(() => new BoxTestWorld(), saves, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Game.Command(menu.Context, "level-records");
            menu.Context.Overlay.Buttons.Single(b => b.Text.Contains("起点与方向")).Action();
            Check(menu.Context.Overlay.Lines.Any(s => s.Contains("已完成")) &&
                menu.Context.Overlay.Lines.Any(s => s.Contains("上次")), "record detail");
        }
    }

    private static void RaceDiagnosticsFlowSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " race and diagnostic integration", () =>
        {
            var level = Synthetic();
            level.Objects.Single(o => o.Role == "finish").Role = "run-end";
            using (var f = new Fixture(create, new MemoryStore(), level))
            {
                var events = new List<GameEvent>();
                f.Game.Event += events.Add;
                f.Game.Command(f.Context, "pause");
                f.Context.Overlay.Buttons.Single(b => b.Text == "本地竞速").Action();
                f.Context.Overlay.Buttons.Single(b => b.Text == "开始竞速并继续").Action();
                Check(f.Game.Race.Active && !f.Context.Paused, "race start");
                f.Game.Run.Start(2);
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(!f.Game.Race.Active && f.Game.Race.Finishes.Single().Racer == RaceSession.LocalRacer &&
                    events.Count(e => e.Kind == "racer-finished") == 1 &&
                    events.Count(e => e.Kind == "race-end") == 1, "run finish did not finish race");
            }
            level = Synthetic(); level.Objects.RemoveAll(o => o.Collider?.Sensor == true);
            using (var f = new Fixture(create, new MemoryStore(), level))
            {
                f.Game.Settings.DiagnosticsEnabled = true;
                f.Game.Settings.InvalidateOnViolation = true;
                f.Game.Diagnostics.Reset(f.Game.Player!.Feet);
                var events = new List<GameEvent>(); f.Game.Event += events.Add;
                f.Game.Run.Start(1);
                f.Game.Player.RestorePose(new(0, 0, 5), Quaternion.Identity, Vector3.Zero);
                f.Step(Move(0, 0));
                Check(f.Game.Diagnostics.Violations == 1 && !f.Game.Run.Valid &&
                    events.Count(e => e.Kind == "movement-violation") == 1, "violation invalidation");
                f.Game.Settings.InvalidateOnViolation = false; f.Game.Run.Start(1);
                f.Game.Player.RestorePose(new(0, 0, 0), Quaternion.Identity, Vector3.Zero);
                f.Step(Move(0, 0));
                Check(f.Game.Diagnostics.Violations == 2 && f.Game.Run.Valid, "diagnostic should be observational");
            }
        });
    }

    private static void RecordFlowSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " signed course finish and record reload", () =>
        {
            var level = Synthetic();
            var end = level.Objects.Single(o => o.Role == "finish");
            end.Role = "run-end"; end.Properties["course"] = "-7";
            var store = new MemoryStore();
            using (var f = new Fixture(create, store, level))
            {
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(f.Game.Finished && f.Game.Run.Course == -7 &&
                    f.Game.Records.PersonalBest(-7, true) != null, "signed course finish failed");
            }
            using (var f = new Fixture(create, store, level))
                Check(f.Game.Records.PersonalBest(-7, true) != null, "signed course record did not reload");
        });
        Run(name + " run records persist, migrate and clear", () =>
        {
            var saves = new MemoryStore();
            const string levelId = "test.coordinate.start";
            saves.Write("luo.runbest." + levelId + ".2.SimpleKz", new RunRecord
            { Course = 2, Seconds = 12.5, Mode = MovementMode.SimpleKz });
            LevelData Level()
            {
                var level = Synthetic();
                var end = level.Objects.Single(o => o.Role == "finish");
                end.Role = "run-end";
                end.Properties["course"] = "2";
                return level;
            }
            using (var f = new Fixture(create, saves, Level()))
            {
                var events = new List<GameEvent>();
                f.Game.Event += events.Add;
                f.Game.Run.Start(2); f.Game.Run.Teleported();
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(f.Game.Finished && f.Game.Records.Records.Count == 2 &&
                    f.Game.Records.PersonalBest(2, true)?.Seconds == 12.5 &&
                    f.Game.Records.Records.Any(r => !r.Valid && r.Teleports == 1), "legacy import or invalid run");
                Check(events.Count(e => e.Kind == "record-added") == 1, "record event");
            }
            using (var f = new Fixture(create, saves, Level()))
            {
                Check(f.Game.Records.Records.Count == 2, "record reload");
                f.Game.Command(f.Context, "records");
                f.Context.Overlay.Buttons.Single(b => b.Text == "清空本关成绩").Action();
                f.Context.Overlay.Buttons.Single(b => b.Text == "取消").Action();
                Check(f.Game.Records.Records.Count == 2, "cancel cleared records");
                f.Context.Overlay.Buttons.Single(b => b.Text == "清空本关成绩").Action();
                f.Context.Overlay.Buttons.Single(b => b.Text == "确认清空").Action();
                Check(f.Game.Records.Records.Count == 0, "clear");
            }
            using (var f = new Fixture(create, saves, Level()))
            {
                f.Game.Run.Start(2); f.Game.Run.Teleported();
                for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
                Check(f.Game.Records.Records.Count == 1 && f.Game.Records.PersonalBest(2, true) == null,
                    "cleared legacy PB reappeared");
            }
        });
    }

    private static void JumpFlowSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " jump statistics and measure workflow", () =>
        {
            var level = Synthetic();
            level.Objects.RemoveAll(o => o.Collider?.Sensor == true);
            using var f = new Fixture(create, new MemoryStore(), level);
            var events = new List<GameEvent>();
            f.Game.Event += events.Add;
            for (int i = 0; i < 32; i++) f.Step(Move(0, 1));
            f.Step(Move(0, 1, jump: true, held: true));
            for (int i = 0; i < 140 && f.Game.JumpStats.Last == null; i++)
            {
                var input = Move(1, 0);
                input.Look = new(i % 24 < 12 ? .003f : -.003f, 0);
                f.Step(input);
            }
            var result = f.Game.JumpStats.Last;
            Check(result != null && result.DistanceHu > 32 && result.Airtime > .1f &&
                result.Strafes > 1 && result.TakeoffSpeedHu > 0, "jump result");
            Check(events.Count(e => e.Kind == "jump-start") == 1 &&
                events.Count(e => e.Kind == "jump-complete") == 1, "jump events");
            Console.WriteLine($"  tick={f.Game.Player!.Tick} distance={result!.DistanceHu:F2} HU airtime={result.Airtime:F4}s strafes={result.Strafes}");
            string summary = JumpHudReport.Lines(result, true)[0];
            Check(f.Context.HudLines.Contains(summary), "jump report visible after landing");
            f.Game.Update(f.Context, 5.9f);
            Check(f.Context.HudLines.Contains(summary), "jump report visible before timeout");
            f.Game.Update(f.Context, .2f);
            Check(!f.Context.HudLines.Contains(summary) && ReferenceEquals(result, f.Game.JumpStats.Last),
                "jump report expires while result remains available");
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(b => b.Text == "跳跃统计与测距").Action();
            f.Context.Overlay.Buttons.Single(b => b.Text == "当前位置设为起点并继续").Action();
            var start = f.Game.Player!.Feet;
            for (int i = 0; i < 24; i++) f.Step(Move(0, 1));
            var end = f.Game.Player.Feet;
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(b => b.Text == "跳跃统计与测距").Action();
            f.Context.Overlay.Buttons.Single(b => b.Text == "当前位置设为终点并继续").Action();
            Check(MathF.Abs(f.Game.Measure.DistanceHu - Vector3.Distance(start, end) * SourcePlayer.HuPerUnit) < .001f &&
                !f.Context.Paused, "measure UI");
            f.Game.Command(f.Context, "saveloc");
            f.Step(Move(0, 0, jump: true, held: true));
            f.Game.Command(f.Context, "loadloc");
            var previous = f.Game.JumpStats.Last;
            for (int i = 0; i < 150; i++) f.Step(Move(0, 0));
            Check(ReferenceEquals(previous, f.Game.JumpStats.Last), "restored pose produced phantom jump");
        });
        Run(name + " anti-jumpstats suppresses tracking", () =>
        {
            var level = Synthetic();
            level.Objects.RemoveAll(o => o.Collider?.Sensor == true);
            level.Objects.Add(new SceneObject
            {
                Id = 20, Role = "anti-jumpstats", Position = Vector3.Zero, Visible = false,
                Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(10, 10, 10), Sensor = true }
            });
            using var f = new Fixture(create, new MemoryStore(), level);
            f.Step(Move(0, 0));
            f.Step(Move(0, 1, jump: true, held: true));
            for (int i = 0; i < 150; i++) f.Step(Move(0, 1));
            Check(f.Game.Player!.JumpCount == 1 && f.Game.JumpStats.Last == null, "restricted jump recorded");
        });
    }
    
    private static void PortalLabHostTest()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "PortalLab.luoproject"));
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
        using var session = new Luo.Runtime.GameSession(project, saves: store, log: _ => {});
        Check(session.Context.Level.Id == LuoGameModule.PortalLabLevel &&
            session.Context.Rendering.Views.Count == 6, "portal lab startup");
        bool crossed = false;
        for (int i = 0; i < 700 && !session.Context.Paused; i++)
        {
            session.FixedUpdate(Move(0, 1), Dt);
            session.Update(Dt);
            crossed |= session.Context.Camera.Position.X > 9;
        }
        Check(crossed && session.Context.Overlay.Title == "关卡完成", "portal lab route");
        session.Command("restart");
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.PortalLabLevel &&
            session.Context.Rendering.Views.Count == 6, "portal lab restart");
        session.Command("menu");
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel &&
            session.Context.Rendering.Views.Count == 0, "portal lab menu");
        Check(store.Read<GameProgress>("luo.progress.v1") is not { ResumeEligible: true }, "lab wrote normal progress");
    }

    private static void PortalLabCharacterTest()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "PortalLab.luoproject"));
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
        using var session = new Luo.Runtime.GameSession(project, saves: store, log: _ => {});
        var ctx = session.Context;
        var root = ctx.Level.Objects.Single(o => o.Id == 60);
        var parts = ctx.Level.Objects.Where(o => o.Name.StartsWith(root.Name + " ", StringComparison.Ordinal)).ToArray();
        Check(!root.Visible && parts.Length == 7 && parts.All(o => o.Visible && o.Collider == null), "character visual parts");
        Check(ctx.Rendering.Views.Count == 6 && ctx.Rendering.Views.All(v =>
            parts.All(p => v.Level!.Objects.Contains(p))), "character included in every portal view");
        const string profileKey = "luo.playerprofile.v1.luo.portal-lab";
        session.Command("gokz sm_hide");
        Check(parts.All(o => !o.Visible) && !root.Visible &&
            store.Read<ScenePlayerProfile>(profileKey) is { ShowPlayers: false }, "hide persists scene profile");
        store.FailNextKey = profileKey;
        session.Command("sm_hide");
        Check(parts.All(o => !o.Visible) &&
            store.Read<ScenePlayerProfile>(profileKey) is { ShowPlayers: false }, "failed hide change rolls back");
        session.Command("hide");
        Check(parts.All(o => o.Visible), "show character again");
        session.Command("sm_hide");
        Check(parts.All(o => !o.Visible), "hide before collision and motion checks");
        var ray = ctx.Physics.Raycast(new(10.56f, .685f, .95f), new(0, 0, -1.5f));
        Check(ray is { Entity: 60 }, $"character ray hit {ray}");
        var network = new PortalNetwork(ctx.Level.Objects);
        var half = new Vector3(SourcePlayer.Radius - .001f, SourcePlayer.StandingHeight * .5f - .001f,
            SourcePlayer.Radius - .001f);
        var remote = network.TraceRemote(ctx.Physics, new(0, .685f, .99f), half, new(-.35f, 0, 0));
        Check(remote is { Entity: 60 } hit && hit.Fraction > 0 && hit.Fraction < 1 && hit.Normal.X > .25f &&
            MathF.Abs(hit.Normal.Length() - 1) < .001f,
            $"remote character sweep {remote}");
        float startX = root.Position.X;
        Vector3 headStart = parts[0].Position;
        for (int i = 0; i < 64; i++) session.FixedUpdate(new InputState(), Dt);
        session.Update(0);
        float travel = root.Position.X - startX;
        Check(travel > .035f && travel < .04f && MathF.Abs(parts[0].Position.X - headStart.X - travel) < .001f,
            $"character visual follows moving collider travel={travel} head={parts[0].Position} start={headStart} root={root.Position}");
        var movedRay = ctx.Physics.Raycast(root.Position + new Vector3(0, 0, .45f), new(0, 0, -1));
        Check(movedRay is { Entity: 60 }, $"moving character ray {movedRay}");
        session.Command("pause");
        for (int i = 0; i < 16; i++) session.FixedUpdate(new InputState(), Dt);
        Check(MathF.Abs(root.Position.X - startX - travel) < .0001f, "paused character moved");
        Console.WriteLine($"  character ray={ray} remote={remote}");
        Console.WriteLine($"  hidden character tick=64 travel={travel:F5} m movedRay={movedRay}");
        session.Command("restart");
        Check(session.ApplyPendingLevel(), "restart with hidden character");
        var restoredParts = session.Context.Level.Objects.Where(o => o.Name.StartsWith(root.Name + " ", StringComparison.Ordinal)).ToArray();
        Check(restoredParts.Length == 7 && restoredParts.All(o => !o.Visible), "hidden character restored on restart");
        session.Command("sm_hide");
        Check(restoredParts.All(o => o.Visible), "show restored character");
    }

    private static void AudioPauseCueFlow(Func<IPhysicsWorld> create)
    {
        using var audio = new PauseTestAudio();
        using var f = new Fixture(create, new MemoryStore(), Synthetic(), audio);
        f.Game.PlaySubtitledCue(f.Context, "Audio/effect.wav", [new(0, "effect")]);
        uint effect = audio.LastVoice;
        f.Game.PlaySubtitledCue(f.Context, "Audio/music.wav", [], AudioBus.Music);
        uint music = audio.LastVoice;
        f.Game.PlaySubtitledCue(f.Context, "Audio/finished.wav", []);
        uint finishedVoice = audio.LastVoice;
        audio.Finish(finishedVoice);
        f.Game.PlaySubtitledCue(f.Context, "Audio/ui.wav", [], AudioBus.Ui);
        uint ui = audio.LastVoice;
        f.Game.Command(f.Context, "pause");
        Check(f.Context.Paused && audio.Voices[effect] && audio.Voices[music] && !audio.Voices[ui],
            "pause did not isolate gameplay voices");
        Check(!audio.PauseCalls.Any(c => c.Voice == finishedVoice || c.Voice == ui), "paused a finished or UI voice");
        audio.FailNextResume = true;
        f.Context.Overlay.Buttons.Single(b => b.Text == "继续").Action();
        Check(!f.Context.Paused && audio.Voices.Values.Any(p => p), "failed resume was not retained for retry");
        uint menuVoice = audio.LastVoice;
        Check(audio.Buses[menuVoice] == AudioBus.Ui && !audio.Voices[menuVoice], "menu sound did not play");
        f.Game.Update(f.Context, .01f);
        Check(!audio.Voices[effect] && !audio.Voices[music] && !audio.Voices[ui], "resume retry failed");
        audio.FailNextPause = true;
        f.Game.Command(f.Context, "pause");
        Check(!audio.Voices[effect] || !audio.Voices[music], "pause failure was not injected");
        f.Game.Update(f.Context, .01f);
        Check(audio.Voices[effect] && audio.Voices[music] && !audio.Voices[ui], "pause retry failed");
        f.Game.Command(f.Context, "pause");
        Check(!audio.Voices[effect] && !audio.Voices[music], "second resume failed");
    }

    private static void AudioPauseNativeFlow(string root)
    {
        using var audio = new ObservedAudio(root);
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic(), audio);
        static AudioVoicePosition Position(ObservedAudio audio, uint voice) =>
            audio.TryGetVoicePosition(voice, out var position) ? position : throw new Exception("voice unavailable");
        f.Game.PlaySubtitledCue(f.Context, "quiet.wav", [new(0, "quiet")]);
        uint effect = audio.LastVoice;
        Thread.Sleep(200); audio.Update();
        var playing = Position(audio, effect).FramesPlayed;
        Check(playing > 0, "gameplay voice did not advance");
        f.Game.Command(f.Context, "pause");
        f.Game.PlaySubtitledCue(f.Context, "quiet.wav", [], AudioBus.Ui);
        uint ui = audio.LastVoice;
        Thread.Sleep(120); audio.Update();
        var pausedStart = Position(audio, effect).FramesPlayed;
        var uiStart = Position(audio, ui).FramesPlayed;
        Thread.Sleep(200); audio.Update();
        var pausedEnd = Position(audio, effect).FramesPlayed;
        var uiEnd = Position(audio, ui).FramesPlayed;
        Check(pausedEnd == pausedStart, "paused gameplay voice advanced");
        Check(uiEnd > uiStart, "UI voice stopped during pause");
        f.Game.Command(f.Context, "pause");
        Thread.Sleep(200); audio.Update();
        var resumed = Position(audio, effect).FramesPlayed;
        Check(resumed > pausedStart, "gameplay voice did not resume");
        Console.WriteLine($"frames 48kHz: playing={playing} paused={pausedStart}..{pausedEnd} UI={uiStart}..{uiEnd} resumed={resumed}");
    }

    private static void AudioPauseDialogueFlow(Func<IPhysicsWorld> create)
    {
        var definition = new SelfDialogueDefinition { Lines = [new() { Text = "Hello", Audio = "Audio/line.wav" }] };
        var level = new LevelData
        {
            Id = "test.coordinate.start",
            Objects = [
                new() { Id = 10, Position = new(0, -.2f, 0), Visible = false,
                    Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(8, .2f, 8) } },
                new() { Id = 30, Role = "self-dialogue", Position = new(0, 1, 0), Visible = false,
                    Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(1, 1, 1), Sensor = true },
                    Properties = new() { ["dialogue"] = JsonSerializer.Serialize(definition) } }
            ]
        };
        using var audio = new PauseTestAudio();
        using var f = new Fixture(create, new MemoryStore(), level, audio);
        f.Step(new()); f.Step(new() { Pressed = new HashSet<string> { "F" } });
        uint voice = audio.LastVoice;
        Check(f.Game.Dialogue.Active && voice != 0, "dialogue did not start");
        f.Game.Command(f.Context, "pause");
        Check(audio.Voices[voice], "dialogue was not paused");
        f.Game.Command(f.Context, "pause");
        Check(!audio.Voices[voice], "dialogue did not resume");
        f.Game.Player!.RestorePose(new(3, 0, 0), Quaternion.Identity, Vector3.Zero);
        f.Step(new());
        Check(audio.Stops.Contains(voice), "dialogue voice did not stop");
        audio.PauseCalls.Clear();
        f.Game.Command(f.Context, "pause");
        Check(!audio.PauseCalls.Any(c => c.Voice == voice), "stopped dialogue was registered");
    }

    private static void SelfDialogueStateTest()
    {
        Check(!SelfDialogue.TryParse("{}", out _) &&
            !SelfDialogue.TryParse("{", out _) &&
            !SelfDialogue.TryParse("""{"trigger":"unknown","lines":[{"text":"x"}]}""", out _),
            "invalid dialogue definitions");
        Check(SelfDialogue.TryParse("""{"trigger":"Input","lines":[{"text":"Hello"},{"text":"Next"}]}""",
            out var definition) && definition != null, "parse dialogue");
        var d = new SelfDialogue();
        Check(d.Start(30, definition!) && d.VisibleText == "H" && d.LineIndex == 0, "first character");
        Check(!d.Start(31, definition!) && d.Advance() == SelfDialogueAdvance.CoolingDown, "start and lockout");
        d.Tick(.05f);
        Check(d.VisibleText == "He", "source character interval");
        d.Tick(.45f);
        Check(d.VisibleText == "Hello" && d.Advance() == SelfDialogueAdvance.NextLine &&
            d.VisibleText == "N", "next sentence");
        d.Tick(.5f);
        Check(d.Advance() == SelfDialogueAdvance.Ended && !d.Active, "end dialogue");
        var staticText = new SelfDialogueDefinition { AnimateText = false, Lines = [new() { Text = "Full text" }] };
        Check(d.Start(30, staticText) && d.VisibleText == "Full text", "animation disabled");
        static Vector2 Measure(string text, float size) => new(text.Length * size * .5f, size * 1.2f);
        var reference = SelfDialogueLayout.Build(d, 800, 600, Measure);
        Check(reference.Backgrounds.Count == 1 && reference.Backgrounds[0].Pixels.X == 54.9f &&
            reference.Texts.Any(t => t.Text == "Continue \"F\""), "reference layout");
        var background = reference.Backgrounds[0];
        Check(background.Texture == SelfDialogueLayout.BackgroundTexture && background.Uv.HasValue &&
            background.Slice is { } slice && Vector4.Distance(slice.DestinationBorder, new(5)) < .0001f &&
            MathF.Abs(slice.SourceBorder.X - .31219f) < .0001f, "original sliced background");
        var message = reference.Texts.Single(t => t.Text == "Full text");
        Check(MathF.Abs(message.Pixels.X - 102.450356f) < .001f &&
            MathF.Abs(message.Pixels.Y - 504.545625f) < .001f &&
            MathF.Abs(message.Pixels.Z - 563.054834f) < .001f, "prefab message margins");
        var wide = SelfDialogueLayout.Build(d, 1280, 720, Measure);
        Check(wide.Backgrounds.All(b => b.Pixels.X >= 0 && b.Pixels.Y >= 0 &&
            b.Pixels.X + b.Pixels.Z <= 1280 && b.Pixels.Y + b.Pixels.W <= 720), "wide layout fits");
        d.Stop();
        Check(SelfDialogueLayout.Build(d, 800, 600, Measure).Texts.Count == 0, "closed layout");
    }

    private static void SelfDialogueFlow(Func<IPhysicsWorld> create)
    {
        var definition = new SelfDialogueDefinition
        {
            Trigger = SelfDialogueTrigger.Input,
            Lines = [new() { Text = "First line", Audio = "Audio/first.wav" },
                     new() { Text = "Second line", Audio = "Audio/second.wav" }]
        };
        var level = new LevelData
        {
            Id = "test.coordinate.start",
            Objects = [
                new() { Id = 10, Position = new(0, -.2f, 0), Visible = false,
                    Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(8, .2f, 8) } },
                new() { Id = 30, Name = "Dialogue", Role = "self-dialogue", Position = new(0, 1, 0), Visible = false,
                    Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(1, 1, 1), Sensor = true },
                    Properties = new() { ["dialogue"] = JsonSerializer.Serialize(definition) } }
            ]
        };
        var audio = new RecordingAudio();
        using (var f = new Fixture(create, new MemoryStore(), level, audio))
        {
            List<GameEvent> events = [];
            f.Game.Event += events.Add;
            static InputState Key(string key) => new() { Pressed = new HashSet<string> { key } };
            f.Step(new());
            Check(!f.Game.Dialogue.Active, "input zone starts automatically");
            f.Step(Key("F"));
            Check(f.Game.Dialogue.Active && f.Game.Dialogue.VisibleText == "F" && audio.Plays == 1,
                "input starts dialogue and voice");
            f.Game.Command(f.Context, "pause");
            f.Game.Update(f.Context, 2);
            Check(f.Game.Dialogue.LineIndex == 0 && f.Game.Dialogue.VisibleText == "F", "pause freezes dialogue");
            f.Game.Command(f.Context, "pause");
            f.Step(Key("F"));
            Check(f.Game.Dialogue.LineIndex == 0, "early input ignored");
            f.Game.Update(f.Context, .5f);
            f.Step(Key("F"));
            Check(f.Game.Dialogue.LineIndex == 1 && audio.Plays == 2 && audio.Stops.Contains(1),
                "next line replaces voice");
            f.Game.Update(f.Context, .5f);
            f.Step(Key("F"));
            Check(!f.Game.Dialogue.Active && audio.Stops.Contains(2) &&
                events.Count(e => e.Kind == "dialogue-end") == 1, "finish stops voice");
            f.Step(Key("F"));
            Check(!f.Game.Dialogue.Active, "completed zone does not retrigger");
            f.Game.Player!.RestorePose(new(3, 0, 0), Quaternion.Identity, Vector3.Zero, 1, false, 0);
            f.Step(new());
            f.Game.Player.RestorePose(Vector3.Zero, Quaternion.Identity, Vector3.Zero, 1, false, 0);
            f.Step(new()); f.Step(Key("F"));
            Check(f.Game.Dialogue.Active, "reenter allows replay");
            f.Game.Player.RestorePose(new(3, 0, 0), Quaternion.Identity, Vector3.Zero, 1, false, 0);
            f.Step(new());
            Check(!f.Game.Dialogue.Active && events.Count(e => e.Kind == "dialogue-end") == 2, "exit ends dialogue");
        }
        definition.Trigger = SelfDialogueTrigger.Collision;
        level.Objects[1].Properties["dialogue"] = JsonSerializer.Serialize(definition);
        using (var f = new Fixture(create, new MemoryStore(), level))
        {
            f.Step(new());
            Check(f.Game.Dialogue.Active, "collision starts dialogue");
        }
    }

    private static void FirstLevelMenuFlow()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0, ShowKeys = false, ShowCenterPanel = false });
        using var session = new Luo.Runtime.GameSession(project, saves: store, log: _ => {});
        var presentation = new ScreenPresentation { Width = 1280, Height = 720 };
        void Draw() { presentation.Reset(); session.Context.Presentation = presentation; session.Update(0); }
        void Click(Vector4 rect)
        {
            var p = MenuArtwork.StageRect(MenuArtwork.FitStage(1280, 720), rect);
            presentation.PointerClick!(new(p.X + p.Z / 2, p.Y + p.W / 2));
        }
        Draw(); Click(new HomeMenuPresentation().Row(1)); Draw();
        var module = (LuoGameModule)typeof(Luo.Runtime.GameSession)
            .GetField("module", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        Check(module.Browser.Selected?.Level.Id == LuoGameModule.FirstLevel, "first level is the default chapter selection");
        var start = session.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == "开始游戏").Rect;
        Click(new(start.X * MenuArtwork.DesignWidth, start.Y * MenuArtwork.DesignHeight,
            start.Z * MenuArtwork.DesignWidth, start.W * MenuArtwork.DesignHeight));
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.FirstLevel, "first level from menu");
        module = (LuoGameModule)typeof(Luo.Runtime.GameSession)
            .GetField("module", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        Check(module.Player?.Mode == MovementMode.KzTimer && session.Context.Level.Objects.Count == 9, "first level player mode and objects");
        Check(module.Settings.ShowKeys && module.Settings.ShowCenterPanel, "first level uses prefab profile defaults");
        var anchor = session.Context.Level.SpawnPosition;
        Check(Vector3.Distance(anchor, new(-4.23061f, 0, .48611f)) < .0001f, "first level spawn anchor");
        var movementSpawn = FirstLevelPlayerSpawn.Default;
        Check(Vector3.Distance(movementSpawn.SceneRootPosition, anchor) < .0001f &&
            Vector3.Distance(movementSpawn.MovementPosition, new(-22.27761f, .786f, 7.17311f)) < .0001f,
            "first level nested movement spawn");
        var floor = session.Context.Physics.Raycast(anchor + Vector3.UnitY * 3, -Vector3.UnitY * 5);
        var cube = session.Context.Physics.Raycast(new(-25.7f, 10, 19.04f), new(0, -10, 0));
        uint cubeId = session.Context.Level.Objects.Single(o => o.Name == "Cube (3)").Id;
        Check(floor is { } f && f.Normal.Y > .9f && cube is { Entity: var id } && id == cubeId,
            $"first level collision floor={floor} cube={cube}");
        Vector3 before = module.Player!.Feet;
        Check(Vector3.Distance(before, movementSpawn.MovementPosition) < .02f, "first level movement root position");
        var initialForward = Vector3.Transform(Vector3.UnitZ, module.Player.ViewRotation);
        Check(Vector3.Distance(initialForward, Vector3.UnitX) < .0001f, "first level initial view");
        for (int i = 0; i < 64; i++) session.FixedUpdate(Move(0, 1), Dt);
        Check(module.Player.Feet.X > before.X + 1 && module.Player.Grounded, "first level movement");
        session.Command("gokz restart");
        session.Update(0);
        Check(Vector3.Distance(module.Player.Feet, before) < .02f &&
            MathF.Abs(Quaternion.Dot(module.Player.ViewRotation, Quaternion.Normalize(movementSpawn.MovementRotation))) > .999999f,
            "run restart uses the nested movement root rotation");
        session.Command("gokz startpos");
        session.Update(0);
        Check(MathF.Abs(Quaternion.Dot(module.Player.ViewRotation, Quaternion.Normalize(movementSpawn.MovementRotation))) > .999999f,
            "return to start uses the nested movement root rotation");
        session.Update(0);
        var hud = module.BuildHudScreen(session.Context, 1280, 720,
            (text, size) => new(text.Length * size * .5f, size * 1.2f));
        Check(!hud.SupplementalLines.Any(line => line.Contains("第一关") || line.StartsWith("跑图 ")),
            "first level omits extra navigation and run status overlays");
        Check(session.Context.HudLines.Any(line => line.StartsWith("跑图 ")),
            "text-only host retains run status");
        session.Command("pause"); Check(session.Context.Paused, "first level pause");
        session.Command("pause"); Check(!session.Context.Paused, "first level resume");
        session.Command("options keys off");
        Check(!module.Settings.ShowKeys && store.Read<ScenePlayerProfile>("luo.playerprofile.v1.luo.first-level")?.ShowKeys == false,
            "first level profile saved locally");
        session.Command("mode vanilla");
        Check(module.Player?.Mode == MovementMode.Vanilla &&
            store.Read<GameSettings>("luo.settings.v1")?.Mode == MovementMode.SimpleKz, "first level mode stays local");
        session.Command("restart"); Check(session.ApplyPendingLevel(), "first level restart");
        module = (LuoGameModule)typeof(Luo.Runtime.GameSession)
            .GetField("module", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        Check(module.Player?.Mode == MovementMode.Vanilla, "first level mode preference after restart");
        Check(!module.Settings.ShowKeys && module.Settings.ShowCenterPanel, "first level profile after restart");
        var restarted = session.Context.Camera.Position;
        Check(MathF.Abs(restarted.X - before.X) < .01f && MathF.Abs(restarted.Z - before.Z) < .01f, "first level restart movement root");
        session.Command("menu"); Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel,
            "first level return");
        Console.WriteLine($"  first level anchor={anchor} resolved feet={before} floor={floor} cube={cube}");
    }

    private static void SceneCharacterVisualsTest()
    {
        var root = new SceneObject { Id = 1, Name = "character", Role = "player", Visible = false,
            Position = new(1, 2, 3), Collider = new ColliderSpec { Kind = ShapeKind.Capsule, Radius = .3f, Height = 1.4f } };
        root.Properties["characterVisual"] = "primitive";
        var level = new LevelData { Objects = [root] };
        using (var visuals = new SceneCharacterVisuals(level))
        {
            Check(level.Objects.Count == 8 && level.Objects.Select(o => o.Id).Distinct().Count() == 8, "unique part IDs");
            var part = level.Objects[1]; var before = part.Position;
            root.Position += new Vector3(3, 0, 0); root.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1);
            visuals.Update();
            Check(Vector3.Distance(part.Position, before + new Vector3(3, 0, 0)) < 1e-5f &&
                part.Rotation == root.Rotation, "character pose follows root");
        }
        Check(level.Objects.Count == 1 && level.Objects[0] == root, "character part cleanup");
    }

    private static void PortalLabFromMenuFlow()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
        using var session = new Luo.Runtime.GameSession(project, saves: store, log: _ => {});
        var presentation = new ScreenPresentation { Width = 1280, Height = 720 };
        void Draw() { presentation.Reset(); session.Context.Presentation = presentation; session.Update(0); }
        void ClickRect(Vector4 rect)
        {
            var p = MenuArtwork.StageRect(MenuArtwork.FitStage(1280, 720), rect);
            presentation.PointerClick!(new(p.X + p.Z / 2, p.Y + p.W / 2));
        }
        void ClickText(string text)
        {
            var r = session.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == text).Rect;
            ClickRect(new(r.X * MenuArtwork.DesignWidth, r.Y * MenuArtwork.DesignHeight,
                r.Z * MenuArtwork.DesignWidth, r.W * MenuArtwork.DesignHeight));
        }
        Check(session.Context.AvailableLevelIds.Contains(LuoGameModule.PortalLabLevel), "demo registered in LUO");
        Draw(); ClickRect(new HomeMenuPresentation().Row(1));
        session.Command("search 传送门实验场"); Draw();
        Check(session.Context.Rendering.Main.ScreenTexts.Any(t => t.Text.Contains("传送门实验场", StringComparison.Ordinal)),
            "demo searchable in the chapter menu");
        ClickText("开始游戏");
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.PortalLabLevel &&
            session.Context.Rendering.Views.Count == 6, "enter demo from LUO");
        session.Command("pause"); Check(session.Context.Paused, "pause demo");
        session.Command("pause"); Check(!session.Context.Paused, "resume demo");
        bool crossed = false;
        for (int i = 0; i < 700 && !session.Context.Paused; i++)
        {
            session.FixedUpdate(Move(0, 1), Dt); session.Update(Dt);
            crossed |= session.Context.Camera.Position.X > 9;
        }
        Check(crossed && session.Context.Overlay.Title == "关卡完成", "menu-launched demo route");
        session.Command("restart"); Check(session.ApplyPendingLevel(), "restart demo");
        session.Command("menu"); Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel,
            "return to LUO menu");
    }
    private static void PausedControlFlow()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Settings.ControlKeys["Pause"] = "B";
        var edge = new InputState { Pressed = new HashSet<string> { "B" }, Held = new HashSet<string> { "B" } };
        f.Step(edge);
        Check(f.Context.Paused, "rebound pause did not open");
        f.Game.PausedInput(f.Context, new InputState { Held = new HashSet<string> { "B" } });
        f.Game.PausedInput(f.Context, new InputState { Pressed = new HashSet<string> { "Y" } });
        Check(f.Context.Paused, "held or unrelated key resumed");
        f.Game.PausedInput(f.Context, edge);
        Check(!f.Context.Paused, "rebound pause did not resume");
        f.Game.PausedInput(f.Context, edge);
        Check(!f.Context.Paused, "paused input affected active gameplay");
    }

    private static void CatalogNextFlow()
    {
        var first = GameCatalog.Find("test.coordinate.start")!;
        var second = GameCatalog.Find("test.coordinate.checkpoint")!;
        var last = GameCatalog.Find("test.progress.finish")!;
        var firstPrerequisites = first.Prerequisites;
        var secondPrerequisites = second.Prerequisites;
        var lastPrerequisites = last.Prerequisites;
        try
        {
            using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
            first.Prerequisites = ["missing"];
            f.Game.Command(f.Context, "next");
            Check(f.Requested == second.Id, "locked current level lost its catalog position");
            second.Prerequisites = ["missing"];
            f.Game.Command(f.Context, "next");
            Check(f.Requested == last.Id, "locked next level was not skipped");
            last.Prerequisites = ["missing"];
            f.Game.Command(f.Context, "next");
            Check(f.Requested == LuoGameModule.MenuLevel, "no playable level should return to menu");
        }
        finally
        {
            first.Prerequisites = firstPrerequisites;
            second.Prerequisites = secondPrerequisites;
            last.Prerequisites = lastPrerequisites;
        }
        var level = Synthetic(); level.Id = last.Id;
        using var end = new Fixture(() => new BoxTestWorld(), new MemoryStore(), level);
        end.Game.Command(end.Context, "next");
        Check(end.Requested == LuoGameModule.MenuLevel, "last level did not return to menu");
    }

    private static void LoadRecoveryFlow()
    {
        string parent = Path.GetFullPath(Path.GetTempPath());
        string root = Path.GetFullPath(Path.Combine(parent, "LuoLoadRecovery-" + Guid.NewGuid().ToString("N")));
        Check(root.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase), "temporary fixture path");
        Directory.CreateDirectory(root);
        try
        {
            void Write<T>(string name, T value) => File.WriteAllText(Path.Combine(root, name),
                JsonSerializer.Serialize(value, LuoJson.Options));
            var project = new ProjectData
            {
                ProjectId = "load-recovery-test", Name = "Load recovery",
                ModuleType = typeof(LoadRecoveryModule).AssemblyQualifiedName!, EntryLevel = "one",
                Levels = new() { ["one"] = "one.json", ["bad"] = "bad.json", ["two"] = "two.json" }
            };
            Write("test.luoproject", project);
            foreach (string id in new[] { "one", "bad", "two" })
                Write(id + ".json", new LevelData { Id = id });
            LoadRecoveryModule.Shutdowns.Clear(); LoadRecoveryModule.Steps = 0;
            using (var session = new Luo.Runtime.GameSession(
                Luo.Runtime.ProjectFile.Open(Path.Combine(root, "test.luoproject")), saves: new MemoryStore(), log: _ => {}))
            {
                var original = session.Context;
                original.RequestLevel("missing");
                Check(!session.ApplyPendingLevel() && session.TakeLoadError() != null &&
                    session.TakeLoadError() == null && ReferenceEquals(session.Context, original), "missing level recovery");
                original.RequestLevel("bad");
                Check(!session.ApplyPendingLevel() && session.TakeLoadError() != null &&
                    ReferenceEquals(session.Context, original) && !session.ExitRequested, "initialization recovery");
                Check(!session.ApplyPendingLevel() && LoadRecoveryModule.Shutdowns.SequenceEqual(new[] { "bad" }),
                    "failed initialization cleanup and callbacks");
                session.FixedUpdate(new InputState(), Dt);
                Check(LoadRecoveryModule.Steps == 1, "old level remains usable");
                original.RequestLevel("two");
                Check(session.ApplyPendingLevel() && session.Context.Level.Id == "two" &&
                    session.TakeLoadError() == null, "subsequent transition");
            }
            Check(LoadRecoveryModule.Shutdowns.SequenceEqual(new[] { "bad", "one", "two" }), "level shutdown order");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void LoadFailureMenuFlow()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
        using var session = new Luo.Runtime.GameSession(project, saves: new MemoryStore(), log: _ => {});
        var presentation = new ScreenPresentation { Width = 1280, Height = 720 };
        void Draw() { presentation.Reset(); session.Context.Presentation = presentation; session.Update(0); }
        void Click(string text)
        {
            var r = session.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == text).Rect;
            var design = new Vector4(r.X * MenuArtwork.DesignWidth, r.Y * MenuArtwork.DesignHeight,
                r.Z * MenuArtwork.DesignWidth, r.W * MenuArtwork.DesignHeight);
            var p = MenuArtwork.StageRect(MenuArtwork.FitStage(1280, 720), design);
            presentation.PointerClick!(new(p.X + p.Z / 2, p.Y + p.W / 2));
        }
        var original = session.Context;
        original.RequestLevel("missing-level");
        Check(!session.ApplyPendingLevel() && session.TakeLoadError() == null &&
            ReferenceEquals(original, session.Context) && session.Context.Paused, "game handles failure without host dialog");
        Draw();
        Check(session.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "加载失败") &&
            session.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "未找到关卡：missing-level"), "localized error page is visible");
        Click("重试");
        Check(!session.ApplyPendingLevel() && session.TakeLoadError() == null, "retry repeats the requested load");
        Draw(); Click("返回主菜单"); Draw();
        Check(!session.ApplyPendingLevel() && session.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "章节选择"),
            "return from error on the menu");
        session.Context.RequestLevel("test.coordinate.start");
        Check(session.ApplyPendingLevel(), "enter a level");
        session.Context.RequestLevel("missing-level");
        Check(!session.ApplyPendingLevel() && session.TakeLoadError() == null, "failure in a level is handled");
        Draw(); Click("返回主菜单");
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel, "return from level to menu");
    }

    private static void HostFlowTest()
    {
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0, ControlKeys = new() { ["Pause"] = "B" } });
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
        using var session = new Luo.Runtime.GameSession(project, saves: store, log: _ => {});
        Check(session.Context.Level.Id == LuoGameModule.MenuLevel && session.Context.Paused, "host menu");
        for (int round = 0; round < 3; round++)
        {
            session.Command("search test.coordinate.start");
            Check(session.Context.Overlay.Buttons.Count == 2, "search result");
            session.Context.Overlay.Buttons[0].Action();
            session.Context.Overlay.Buttons.Single(b => b.Text == "开始").Action();
            Check(session.ApplyPendingLevel() && session.Context.Level.Id == "test.coordinate.start", "load A");
            session.Command("pause");
            Check(session.Context.Paused && session.Context.Overlay.Title == "已暂停", "pause A");
            session.Command("pause");
            Check(!session.Context.Paused, "resume A");
            if (round == 0)
            {
                var pause = new InputState { Pressed = new HashSet<string> { "B" } };
                session.FixedUpdate(pause, Dt);
                Check(session.Context.Paused, "host rebound pause");
                session.PausedInput(pause);
                Check(!session.Context.Paused, "host rebound resume");
            }
            for (int i = 0; i < 1200 && !session.Context.Paused; i++)
            {
                var pos = session.Context.Camera.Position;
                float dx = (pos.Z < 5.8f ? 1.65f : 0) - pos.X;
                float forward = pos.Z < 1.5f && MathF.Abs(dx) > .10f ? 0 : 1;
                session.FixedUpdate(Move(Math.Clamp(dx * 3, -1, 1), forward), Dt);
            }
            Check(session.Context.Overlay.Title == "关卡完成", "finish A");
            foreach (string id in new[] { "test.coordinate.checkpoint", "test.progress.finish" })
            {
                session.Command("next");
                Check(session.ApplyPendingLevel() && session.Context.Level.Id == id, "load next " + id);
                for (int i = 0; i < 600 && !session.Context.Paused; i++) session.FixedUpdate(Move(0, 1), Dt);
                Check(session.Context.Overlay.Title == "关卡完成", "finish " + id);
            }
            session.Context.Overlay.Buttons.Single(b => b.Text == "主菜单").Action();
            Check(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel, "return menu");
            Check(session.Context.Overlay.Buttons.Any(b => b.Text == "继续游戏"), "completed level continue missing");
            Console.WriteLine($"  host A→B→C→menu round={round + 1}");
        }
        var progress = store.Read<GameProgress>("luo.progress.v1");
        Check(progress != null && new[] { "test.coordinate.start", "test.coordinate.checkpoint", "test.progress.finish" }
            .All(progress.CompletedIds.Contains), "host persisted completions");
    }
    private static void RealSceneTest()
    {
        var level = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", "Test_A.json"));
        using var f = new Fixture(() => new NativePhysicsWorld(), new MemoryStore(), level);
        bool reachedCheckpoint = false;
        for (int i = 0; i < 1200 && !f.Game.Finished; i++)
        {
            var p = f.Game.Player!;
            float x = p.Feet.X, z = p.Feet.Z;
            float targetX = z < 5.8f ? 1.65f : 0;
            float dx = targetX - x;
            float forward = z < 1.5f && MathF.Abs(dx) > .10f ? 0 : 1;
            f.Step(Move(Math.Clamp(dx * 3, -1, 1), forward));
            reachedCheckpoint |= f.Game.Progress.Level(level.Id).CheckpointId.Length > 0;
        }
        Console.WriteLine($"  native A tick={f.Game.Player!.Tick} feet={f.Game.Player.Feet} finished={f.Game.Finished}");
        Check(reachedCheckpoint, "real checkpoint not reached");
        Check(f.Game.Finished, "real finish not reached");
    }

    private static void DiskSaveRecoveryTest()
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        string root = Path.GetFullPath(Path.Combine(temp, "LuoRecoveryTests-" + Guid.NewGuid().ToString("N")));
        Check(root.StartsWith(Path.TrimEndingDirectorySeparator(temp) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase) && !Directory.Exists(root), "temporary recovery path");
        static string Hash(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(text)));
        try
        {
            const string key = "luo.progress.v1", broken = "{broken";
            var store = new Luo.Runtime.SaveStore("luo-recovery-test", root);
            store.Write(key, new GameProgress());
            string original = Path.Combine(root, Hash("luo-recovery-test"), Hash(key) + ".json");
            Check(File.Exists(original), "test-owned save file missing");
            File.WriteAllText(original, broken);
            var access = new SaveRecovery();
            var progress = access.Read(store, key, new GameProgress(), _ => {});
            progress.LastLevelId = "test.coordinate.start"; progress.ResumeEligible = true;
            access.Write(store, key, progress, _ => {});
            Check(File.ReadAllText(original) == broken, "disk original changed");
            var next = new SaveRecovery().Read(new Luo.Runtime.SaveStore("luo-recovery-test", root), key,
                new GameProgress(), _ => {});
            Check(next.LastLevelId == "test.coordinate.start" && next.ResumeEligible, "disk recovery did not survive restart");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static void SaveRecoveryTest()
    {
        const string key = "luo.progress.v1", bad = "{broken";
        string recovery = key + SaveRecovery.RecoverySuffix;
        var store = new MemoryStore(); store.SetRaw(key, bad);
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            for (int i = 0; i < 100 && f.Game.Progress.Level("test.coordinate.start").CheckpointId == ""; i++)
                f.Step(Move(0, 1));
            Check(f.Game.Progress.Level("test.coordinate.start").CheckpointId != "", "recovered checkpoint");
        }
        Check(store.Raw(key) == bad && store.Read<GameProgress>(recovery)?.LastLevelId == "test.coordinate.start",
            "corrupt original overwritten");
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            Check(menu.Context.Overlay.Lines.Any(x => x.Contains("存档需要检查")), "recovery warning missing");
            menu.Game.Command(menu.Context, "continue");
            Check(menu.Requested == "test.coordinate.start", "recovery continue");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            Check(f.Game.Progress.Level("test.coordinate.start").CheckpointUses == 1 && store.Raw(key) == bad,
                "recovered progress did not survive restart");

        var future = new MemoryStore();
        future.SetRaw(key, JsonSerializer.Serialize(new GameProgress { Version = 2 }, LuoJson.Options));
        string? original = future.Raw(key);
        using (var f = new Fixture(() => new BoxTestWorld(), future, Synthetic()))
            Check(f.Game.Progress.Level("test.coordinate.start").Attempts == 1, "future fallback");
        Check(future.Raw(key) == original && future.Raw(recovery) == null, "future save was overwritten");

        var both = new MemoryStore(); both.SetRaw(key, bad); both.SetRaw(recovery, bad + "2");
        using (var f = new Fixture(() => new BoxTestWorld(), both, Synthetic()))
            for (int i = 0; i < 100 && !f.Game.Finished; i++) f.Step(Move(0, 1));
        Check(both.Raw(key) == bad && both.Raw(recovery) == bad + "2", "both corrupt files overwritten");

        var unreadReplay = new MemoryStore(); unreadReplay.SetRaw("replay", bad);
        var access = new SaveRecovery();
        access.Write(unreadReplay, "replay", new ReplayData(), _ => {});
        Check(unreadReplay.Raw("replay") == bad && unreadReplay.Read<ReplayData>("replay" + SaveRecovery.RecoverySuffix) != null,
            "write without prior read destroyed corrupt data");
    }

    private static void ProgressPolicyTest() => ProgressPolicyWithWorld(() => new BoxTestWorld());

    private static void ProgressPolicyWithWorld(Func<IPhysicsWorld> createWorld)
    {
        var store = new MemoryStore();
        const string a = "test.coordinate.start", b = "test.coordinate.checkpoint";
        using (var f = new Fixture(createWorld, store, Synthetic()))
        {
            Check(f.Game.SavedLocation?.Feet == f.Game.Player!.Feet, "spawn did not save location");
            for (int i = 0; i < 100 && f.Game.Progress.Level(a).CheckpointId == ""; i++) f.Step(Move(0, 1));
            var record = f.Game.Progress.Level(a);
            Check(record.Attempts == 1 && record.CheckpointId != "" && f.Game.SavedLocation != null, "first start and anchor");
        }
        using (var menu = new Fixture(createWorld, store, new LevelData { Id = LuoGameModule.MenuLevel }))
            menu.Game.Command(menu.Context, "continue");
        using (var f = new Fixture(createWorld, store, Synthetic()))
        {
            var record = f.Game.Progress.Level(a);
            Check(record.Attempts == 2 && record.CheckpointUses == 1, "continued start count");
            Check(f.Game.SavedLocation is { } restored && restored.Feet == f.Game.Player!.Feet && restored.Velocity == Vector3.Zero,
                "restored level anchor did not save the player location");
            f.Game.Command(f.Context, "saveloc");
            Check(f.Game.SavedLocation != null, "manual position save");
            f.Game.Command(f.Context, "runreset");
            Check(f.Game.SavedLocation == null, "run reset retained saved position");
            f.Game.Player!.SetVelocity(Vector3.Zero);
            f.Game.Command(f.Context, "loadloc");
            Check(f.Game.Player.Velocity == Vector3.Zero && f.Game.Run.Teleports == 0 && f.Game.Run.Valid,
                "reset must prevent loading old saved position");
        }
        store.Write("luo.settings.v1", new GameSettings { AutoSave = false });
        var other = Synthetic(); other.Id = b;
        int writes = store.Writes;
        using (var f = new Fixture(createWorld, store, other))
        {
            var saved = store.Read<GameProgress>("luo.progress.v1")!;
            Check(store.Writes == writes && saved.LastLevelId == a && saved.Level(a).CheckpointId != "" &&
                !saved.Levels.ContainsKey(b), "autosave off changed last level");
            f.Game.Player!.RestorePose(other.SpawnPosition + new Vector3(0, 0, .25f), Quaternion.Identity, Vector3.UnitZ);
            f.Game.Command(f.Context, "saveloc");
            Check(f.Game.SavedLocation?.Feet != other.SpawnPosition, "manual save did not move away from start");
            f.Game.Command(f.Context, "loadlevelcheckpoint");
            Check(f.Game.Player!.Feet == other.SpawnPosition, "loaded another level's checkpoint");
            Check(f.Game.SavedLocation is { } fallback && fallback.Feet == f.Game.Player!.Feet &&
                fallback.Velocity == Vector3.Zero, "fallback did not save the restored start");
            for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
            Check(f.Game.Finished, "second level did not finish");
        }
        var completed = store.Read<GameProgress>("luo.progress.v1")!;
        Check(completed.LastLevelId == b && completed.Level(b).Completed && completed.Level(b).Attempts == 0 &&
            completed.Level(a).CheckpointId == "", "completion did not update the last level and clear the anchor");
        using (var menu = new Fixture(createWorld, store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Game.Command(menu.Context, "continue");
            Check(menu.Requested == b, "completed level continuation");
        }
        using (var f = new Fixture(createWorld, store, other))
            Check(f.Game.Player!.Feet == other.SpawnPosition, "completed continuation did not start at spawn");

        string before = JsonSerializer.Serialize(store.Read<GameProgress>("luo.progress.v1"), LuoJson.Options);
        var lab = Synthetic(); lab.Id = LuoGameModule.PortalLabLevel;
        using (var f = new Fixture(createWorld, store, lab))
        {
            f.Game.Command(f.Context, "saveloc");
            f.Game.Command(f.Context, "loadloc");
            for (int i = 0; i < 200 && !f.Game.Finished; i++) f.Step(Move(0, 1));
            Check(f.Game.Finished, "lab finish");
        }
        Check(JsonSerializer.Serialize(store.Read<GameProgress>("luo.progress.v1"), LuoJson.Options) == before,
            "lab modified normal progress");
    }

    private static void MsaaSettingsTest()
    {
        Check(new[] { -1, 0, 1, 2, 3, 5, 6, 8 }.Select(MsaaPolicy.Normalize)
            .SequenceEqual(new[] { 0, 0, 2, 2, 4, 4, 8, 8 }), "source MSAA normalization");
        var a = GameCatalog.Find("test.coordinate.start")!;
        var b = GameCatalog.Find("test.coordinate.checkpoint")!;
        var c = GameCatalog.Find("test.progress.finish")!;
        Check(a.ForceAntiAliasing && a.ForcedAntiAliasing == 2 && !b.ForceAntiAliasing && !c.ForceAntiAliasing,
            "exported level overrides");
        Check(MsaaPolicy.RenderSamples(new GameSettings { MsaaSamples = 0 }, a) == 2 &&
            MsaaPolicy.RenderSamples(new GameSettings { MsaaSamples = 0 }, b) == 1, "effective MSAA");
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(f.Context.Rendering.Samples == 2, "forced scene MSAA");
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(x => x.Text == "游戏设置").Action();
            Check(f.Context.Overlay.Lines.Any(x => x.Contains("本关固定")) &&
                !f.Context.Overlay.Buttons.Any(x => x.Text.StartsWith("多重采样")), "locked scene setting");
        }
        var other = Synthetic(); other.Id = b.Id;
        using (var f = new Fixture(() => new BoxTestWorld(), store, other))
        {
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(x => x.Text == "游戏设置").Action();
            f.Context.Overlay.Buttons.Single(x => x.Text == "多重采样 关闭").Action();
            Check(f.Context.Rendering.Samples == 1, "draft applied too early");
            f.Context.Overlay.Buttons.Single(x => x.Text == "应用更改").Action();
            Check(f.Context.Rendering.Samples == 2 && store.Read<GameSettings>("luo.settings.v1")?.MsaaSamples == 2,
                "global MSAA apply and persistence");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            Check(f.Context.Rendering.Samples == 2 && f.Game.Settings.MsaaSamples == 2,
                "forced value must preserve global setting");
        using (var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
            Check(f.Context.Rendering.Samples == 2, "menu restores global setting");
    }

    private static void AudioSettingsTest()
    {
        static bool Near(float a, float b) => MathF.Abs(a - b) < .0001f;
        Check(AudioLevels.Normalize(float.NaN) == 0 && AudioLevels.Normalize(2) == 1 &&
            AudioLevels.Adjust(0, -.05f) == 0 && AudioLevels.Adjust(1, .05f) == 1, "audio bounds");
        Check(GameText.Localize("主音量 −5%", true) == "Master Volume −5%", "audio translation");
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings
        { MasterVolume = .5f, MusicVolume = .2f, UiVolume = .4f, EffectsVolume = .8f });
        var audio = new RecordingAudio();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic(), audio))
        {
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            Check(Near(audio.Volumes[AudioBus.Ui], .2f) && Near(audio.Volumes[AudioBus.Music], .1f) &&
                Near(audio.Volumes[AudioBus.Effects], .4f), "initial audio mix");
            f.Game.Command(f.Context, "pause"); Click("游戏设置"); Click("音频设置");
            Click("主音量 −5%"); f.Game.Command(f.Context, "pause");
            Check(f.Context.Overlay.Title == "游戏设置" && Near(audio.Volumes[AudioBus.Ui], .2f), "audio draft escaped");
            Click("取消并返回"); Click("游戏设置"); Click("音频设置"); Click("主音量 −5%");
            Click("返回设置"); store.FailNextKey = "luo.settings.v1"; Click("应用更改");
            Check(Near(audio.Volumes[AudioBus.Ui], .2f) && Near(f.Game.Settings.MasterVolume, .5f),
                "failed audio settings applied");
            Click("应用更改");
            Check(Near(audio.Volumes[AudioBus.Ui], .18f) && Near(audio.Volumes[AudioBus.Music], .09f) &&
                Near(audio.Volumes[AudioBus.Effects], .36f) &&
                Near(store.Read<GameSettings>("luo.settings.v1")!.MasterVolume, .45f), "audio settings commit");
            Click("音频设置");
            for (int i = 0; i < 9; i++) Click("主音量 −5%");
            Click("返回设置"); Click("应用更改");
            int plays = audio.Plays;
            Click("取消并返回");
            Check(audio.Volumes.Values.All(v => v == 0) && audio.Plays == plays, "master mute");
        }
    }

    private static void CatalogFavoritesTest()
    {
        var level = GameCatalog.Find("test.coordinate.start")!;
        Check(GameCatalog.Search("  COORDINATE SPACES AND TRANSFORMS  ").Any(e => e.Id == level.Id) &&
            GameCatalog.Search("起点与恢复").Any(e => e.Id == level.Id), "ancestor search");
        Check(GameCatalog.Search("test.coordinate.start").Single().Id == level.Id, "exact ID search");
        var store = new MemoryStore();
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            menu.Game.Command(menu.Context, "search test.coordinate.start");
            menu.Context.Overlay.Buttons[0].Action();
            Click("收藏");
            Check(menu.Game.Atlas.Get(level.Id)?.Favorite == true, "catalog favorite");
            store.FailNextKey = "luo.atlas.state.v1";
            Click("取消收藏");
            Check(menu.Game.Atlas.Get(level.Id)?.Favorite == true, "failed favorite write was not rolled back");
            Click("取消收藏"); Click("收藏");
            Click("返回");
            Check(menu.Context.Overlay.Buttons.Any(b => b.Text.EndsWith(" · 已收藏")), "favorite list marker");
        }
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            Check(menu.Game.Atlas.Get(level.Id)?.Favorite == true, "favorite reload");
            menu.Game.Command(menu.Context, "level-records");
            menu.Context.Overlay.Buttons.Single(b => b.Text == "范围 Recent").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "范围 All").Action();
            Check(menu.Context.Overlay.Buttons.Any(b => b.Text.Contains(level.NameZh)), "favorite shared with records");
        }
    }

    private static void EntrySceneTest()
    {
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
        using (var menu = new Fixture(() => new NativePhysicsWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Game.Command(menu.Context, "search test.coordinate.start");
            menu.Context.Overlay.Buttons[0].Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "进入设置").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "出生位置 start").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "速度显示 开").Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "开始").Action();
            Check(menu.Requested == "test.coordinate.start", "scene entry request");
        }
        var level = LuoJson.Read<LevelData>(Path.Combine(AppContext.BaseDirectory, "Levels", "Test_A.json"));
        using var visit = new Fixture(() => new NativePhysicsWorld(), store, level);
        var anchor = level.Objects.Single(o => o.Role == "checkpoint");
        var player = visit.Game.Player!;
        Check(player.TryRecoverPosition(anchor.Position, 1, false, out var recovered) &&
            Vector3.Distance(player.Feet, recovered) < .001f && player.IsClear(player.Feet, 1, false),
            "real checkpoint spawn is obstructed");
        Console.WriteLine($"  Jolt checkpoint anchor={anchor.Position} recovered={player.Feet}");
        for (int i = 0; i < 600 && !visit.Game.Finished; i++) visit.Step(Move(0, 1));
        var progress = store.Read<GameProgress>("luo.progress.v1");
        Check(visit.Game.Finished && progress?.CompletedIds.Contains(level.Id) == true,
            "real checkpoint-to-finish route");
        Console.WriteLine($"  Jolt selected anchor {anchor.Position} to finish tick={visit.Game.Player!.Tick}");
    }

    private static void ScreenshotBindingFlow()
    {
        var shortcuts = new Dictionary<string, string>(StringComparer.Ordinal);
        var controls = new Dictionary<string, string>(StringComparer.Ordinal);
        Check(ShortcutBindings.KeyFor(shortcuts, ShortcutAction.Screenshot) == "F1", "default screenshot key");
        Check(!PlayerControlBindings.TrySet(controls, PlayerControlAction.Pause, "F1", shortcuts), "screenshot key conflict");
        Check(!PlayerControlBindings.TrySetShortcut(shortcuts, controls, ShortcutAction.Gravity, "F1"), "shortcut key conflict");
        Check(PlayerControlBindings.TrySetShortcut(shortcuts, controls, ShortcutAction.Screenshot, "F2"), "remap screenshot");
        Check(PlayerControlBindings.TrySet(controls, PlayerControlAction.Pause, "F1", shortcuts), "reuse released key");
        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { ShortcutKeys = shortcuts, ControlKeys = controls });
        using var f = new Fixture(() => new BoxTestWorld(), store, Synthetic());
        int reads = 0;
        void Process() => f.Context.FrameCaptures.Process(() => { reads++; throw new IOException("test readback"); }, _ => { });
        f.Game.PausedInput(f.Context, new InputState { Pressed = new HashSet<string> { "F1" } });
        f.Step(new InputState { Pressed = new HashSet<string> { "F1" } });
        Process();
        Check(reads == 0, "old screenshot key captured");
        f.Game.PausedInput(f.Context, new InputState { Pressed = new HashSet<string> { "F2" } });
        Process();
        Check(reads == 1, "remapped screenshot in pause");
        f.Game.PausedInput(f.Context, new InputState { Pressed = new HashSet<string> { "F1" } });
        f.Step(new InputState { Pressed = new HashSet<string> { "F2" } });
        Process();
        Check(reads == 2, "remapped screenshot in play");
        Console.WriteLine("  screenshot binding conflict, reload, play and pause verified");
    }

    private static void ScreenshotInputFlow()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        int failures = 0, reads = 0;
        f.Game.Event += e => { if (e.Kind == "message" && e.Detail == "截图失败，请查看日志。") failures++; };
        void Process() => f.Context.FrameCaptures.Process(() => { reads++; throw new IOException("test readback"); }, _ => { });
        f.Step(new InputState());
        Process();
        Check(reads == 0, "no capture without F1");
        f.Step(new InputState { Pressed = new HashSet<string> { "F1" } });
        Process();
        Check(reads == 1 && failures == 1, "play screenshot failure delivered");
        f.Game.Command(f.Context, "pause");
        f.Game.PausedInput(f.Context, new InputState { Pressed = new HashSet<string> { "F1" } });
        Process();
        Check(reads == 2 && failures == 2, "paused screenshot failure delivered");
    }

    private static void HudScreenFlow()
    {
        static Vector2 Measure(string s, float size) => new(s.Length * size * .5f, size * 1.2f);
        var store = new MemoryStore();
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            Check(menu.Game.BuildHudScreen(menu.Context, 800, 600, Measure).Texts.Count == 0, "menu has no HUD");
            void Click(string label) => menu.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
            Click("游戏设置"); Click("速度字号 +0.1"); Click("取消并返回");
            Check(menu.Game.Settings.SpeedFontSize == .5f, "font draft cancelled");
            Click("游戏设置"); Click("速度字号 +0.1"); Click("应用更改"); Click("取消并返回");
            Check(menu.Game.Settings.SpeedFontSize == .6f, "font applied");
        }
        using (var keys = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic()))
        {
            keys.Game.Player!.SetMode(MovementMode.KzTimer);
            keys.Step(new InputState());
            keys.Step(new InputState { Crouch = true, JumpPressed = true, JumpHeld = true });
            var jumpHud = keys.Game.BuildHudScreen(keys.Context, 800, 600, Measure);
            Check(!keys.Game.Player.EffectiveDuckButton && !jumpHud.Texts.Any(t => t.Text == "C") &&
                jumpHud.Texts.Any(t => t.Text == "J"), "suppressed duck is absent from HUD");
            keys.Step(new InputState { Crouch = true });
            var duckHud = keys.Game.BuildHudScreen(keys.Context, 800, 600, Measure);
            Check(keys.Game.Player.EffectiveDuckButton && duckHud.Texts.Any(t => t.Text == "C"), "effective duck is visible");
            keys.Step(new InputState { Pressed = new HashSet<string> { "WheelUp" } });
            var wheelHud = keys.Game.BuildHudScreen(keys.Context, 800, 600, Measure);
            Check(wheelHud.Texts.Any(t => t.Text == "J"), "wheel jump is visible in HUD");
        }
        using var game = new Fixture(() => new BoxTestWorld(), store, Synthetic());
        game.Step(Move(0, 0));
        var hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(game.Game.Settings.SpeedFontSize == .6f && hud.Texts.Any(t => t.Text == "Speed: ") &&
            hud.Texts.Single(t => t.Text == "Speed: ").FontSize == 31, "HUD uses saved font setting");
        game.Game.Settings.ShowCenterPanel = false;
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(hud.Texts.Any(t => t.FontSize == 54) && !hud.Texts.Any(t => t.Text == "Speed: "), "bottom speed");
        game.Game.Settings.ShowControls = true;
        game.Game.Command(game.Context, "gokz menu off"); game.Game.Update(game.Context, 0);
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(hud.Backgrounds.Count == 0, "hidden checkpoint panel");
        Check(hud.SupplementalLines.Any(l => l.StartsWith("Esc 暂停")) &&
            !hud.SupplementalLines.Contains("检查点菜单已隐藏。") &&
            !game.Context.HudLines.Contains("检查点菜单已隐藏。") &&
            game.Context.HudLines.Any(l => l.StartsWith("Esc 暂停")), "supplemental HUD and text fallback");
        game.Game.Publish(game.Context, "测试提示"); game.Game.Update(game.Context, 0);
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(hud.SupplementalLines.Contains("[GOKZ] 测试提示"), "general notice outside center panel");
        game.Game.Settings.ShowCenterPanel = true;
        game.Game.Update(game.Context, 0);
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(!hud.Texts.Any(t => t.Text == "[GOKZ] 测试提示") &&
            hud.SupplementalLines.Count(l => l == "[GOKZ] 测试提示") == 1 &&
            hud.Texts.Any(t => t.Text == "检查点菜单已隐藏。"), "notice and command feedback stay separate");
        game.Game.Update(game.Context, 3.1f);
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(!hud.SupplementalLines.Contains("[GOKZ] 测试提示") &&
            hud.Texts.Any(t => t.Text == "检查点菜单已隐藏。"), "command feedback outlasts notice");
        game.Game.Update(game.Context, 1);
        hud = game.Game.BuildHudScreen(game.Context, 800, 600, Measure);
        Check(!hud.Texts.Any(t => t.Text == "检查点菜单已隐藏。"), "command feedback expires");
        game.Game.Command(game.Context, "pause");
        Check(game.Game.BuildHudScreen(game.Context, 800, 600, Measure).Texts.Count == 0, "pause hides HUD");
    }

    private static void HudFlowTest(Func<IPhysicsWorld> create)
    {
        using var f = new Fixture(create, new MemoryStore(), Synthetic());
        f.Game.Settings.ShowDeadStrafe = false;
        f.Step(Move(0, 0));
        f.Step(Move(0, 0, jump: true, held: true));
        Check(!f.Context.HudLines.Any(l => l.EndsWith("PERF")), "initial jump is not a landing jump");
        for (int i = 0; i < 200 && !f.Game.Player!.Grounded; i++) f.Step(Move(0, 0));
        Check(f.Game.Player!.Grounded, "first jump did not land");
        f.Step(Move(0, 0, jump: true, held: true));
        Check(f.Context.HudLines.Any(l => l.EndsWith("PERF")), "perfect takeoff HUD");
        f.Step(Move(0, 0));
        Check(f.Context.HudLines.Any(l => l.EndsWith("PERF")), "airborne HUD retains perfect jump");
        f.Game.Settings.ShowTimer = false;
        f.Game.Update(f.Context, Dt);
        Check(f.Context.HudLines.Any(l => l.StartsWith("跑图 ") && !l.Contains(':')) &&
            !f.Context.HudLines.Any(l => l.StartsWith("00:00.")), "hidden timer does not leak through run status");
    }

    private static void GokzCommandFeedbackFlow()
    {
        static Vector2 Measure(string s, float size) => new(s.Length * size * .5f, size * 1.2f);
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Settings.ShowCenterPanel = false;
        f.Game.Command(f.Context, "gokz menu off");
        f.Game.Update(f.Context, 3.5f);
        Check(!f.Context.HudLines.Contains("检查点菜单已隐藏。"), "command feedback hidden without center panel");
        f.Game.Settings.ShowCenterPanel = true; f.Game.Update(f.Context, 0);
        var hud = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
        Check(hud.Texts.Any(t => t.Text == "检查点菜单已隐藏。") &&
            !hud.SupplementalLines.Contains("检查点菜单已隐藏。"), "command feedback lasts four seconds");
        f.Game.Update(f.Context, .51f);
        Check(!f.Context.HudLines.Contains("检查点菜单已隐藏。"), "command feedback expired");
        f.Game.Command(f.Context, "gokz start"); f.Game.Update(f.Context, 0);
        Check(f.Context.HudLines.Contains("计时已开始。"), "start command result");
        f.Game.Command(f.Context, "gokz resume"); f.Game.Update(f.Context, 0);
        Check(f.Context.HudLines.Contains("计时未暂停。"), "failed command result");
        f.Game.Settings.AtlasEnglish = true;
        f.Game.Command(f.Context, "gokz pause"); f.Game.Update(f.Context, 0);
        Check(f.Context.HudLines.Contains("Timer paused."), "localized command result");
        f.Game.Command(f.Context, "gokz unknown"); f.Game.Update(f.Context, 0);
        Check(f.Context.HudLines.Contains("Unknown GOKZ command unknown"), "localized unknown command");
    }

    private static void GokzCommandFlow(Func<IPhysicsWorld> create)
    {
        var store = new MemoryStore();
        using var f = new Fixture(create, store, Synthetic());
        void Command(string command) => f.Game.Command(f.Context, command);
        f.Step(Move(0, 0));
        Command("gokz start");
        Check(f.Game.Run.State == RunState.Running, "prefixed start");
        Command("cp");
        Check(f.Game.Run.Checkpoint == 1, "direct checkpoint alias");
        for (int i = 0; i < 16; i++) f.Step(Move(0, 1));
        Check(f.Game.Player!.Feet.Z > .1f, "movement before return");
        double elapsed = f.Game.Run.Seconds;
        Command("gokz returnstart");
        Check(f.Game.Player.Feet.Length() < .05f && f.Game.Player.Velocity.Length() < .01f &&
            f.Game.Run.State == RunState.Running && f.Game.Run.Seconds == elapsed &&
            f.Game.Run.Checkpoint == 0 && f.Game.Run.Teleports == 1 && !f.Game.Run.Valid,
            "return start keeps time and invalidates run");
        Command("gokz tp");
        Check(f.Game.Run.Checkpoint == 1 && f.Game.Run.Teleports == 2, "checkpoint retained after return");
        Command("gokz pause"); Check(f.Game.Run.State == RunState.Paused && !f.Context.Paused, "timer pause");
        Command("resume"); Check(f.Game.Run.State == RunState.Running, "direct resume");
        Command("gokz mode kzt");
        Check(f.Game.Player.Mode == MovementMode.KzTimer && f.Game.Settings.Mode == MovementMode.KzTimer, "mode alias");
        Command("gokz\t/mode\tvnl");
        Check(f.Game.Player.Mode == MovementMode.Vanilla, "tab and slash command");
        Command("/mode skz"); Command("mode invalid");
        Check(f.Game.Player.Mode == MovementMode.SimpleKz, "invalid mode preserves selection");
        Command("gokz saveloc");
        var saved = f.Game.Player.Feet;
        for (int i = 0; i < 4; i++) f.Step(Move(0, 1));
        Command("gokz loadloc");
        Check(Vector3.Distance(f.Game.Player.Feet, saved) < .001f, "prefixed location commands");
        Command("gokz replay start"); f.Step(Move(0, 0));
        Command("gokz replay stop"); Command("gokz replay save");
        Check(store.Read<ReplayData>("luo.replay.manual.v1.test.coordinate.start")?.Frames.Count > 0,
            "prefixed replay commands");
        Command("stop"); Check(f.Game.Run.State == RunState.Stopped, "direct stop");
        Command("start"); Check(f.Game.Run.State == RunState.Running, "direct start");
        Command("startpos");
        Check(f.Game.Run.Teleports == 1 && !f.Game.Run.Valid, "direct return start");
    }

    private static void CheckpointPausedHudKeys(Func<IPhysicsWorld> create)
    {
        static Vector2 Measure(string text, float size) => new(text.Length * size * .5f, size);
        foreach (bool command in new[] { false, true })
        {
            using var f = new Fixture(create, new MemoryStore(), Synthetic());
            f.Game.Settings.ShowCenterPanel = true;
            f.Game.Settings.ShowKeys = true;
            f.Step(Move(0, 0));
            f.Step(Move(0, 1, held: true));
            var before = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
            Check(before.Texts.Any(t => t.Text == "W") && before.Texts.Any(t => t.Text == "J"), "active keys");
            var feet = f.Game.Player!.Feet;
            var velocity = f.Game.Player.Velocity;
            if (command) f.Game.Command(f.Context, "gokz pause");
            else f.Step(new InputState { Move = new(0, 1), JumpHeld = true, Pressed = new HashSet<string> { "D5" } });
            Check(f.Game.Run.State == RunState.Paused && !f.Context.Paused, "checkpoint timer pause");
            var atPause = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
            Check(!atPause.Texts.Any(t => t.Text is "W" or "J"), "keys cleared on pause");
            f.Step(Move(-1, 0, held: true));
            var paused = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
            Check(!paused.Texts.Any(t => t.Text is "W" or "A" or "J") &&
                f.Context.HudLines.Contains("Keys: _ _ _ _ _ _") && f.Game.Player.Feet == feet &&
                f.Game.Player.Velocity == velocity, "paused keys and movement must be clear");
            f.Step(new InputState { Pressed = new HashSet<string> { "D5" } });
            f.Step(Move(-1, 0));
            var resumed = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
            Check(f.Game.Run.State == RunState.Running && resumed.Texts.Any(t => t.Text == "A") &&
                !resumed.Texts.Any(t => t.Text == "W"), "resumed keys");
        }
    }

    private static void CheckpointMenuFeedback(Func<IPhysicsWorld> create)
    {
        static Vector2 Measure(string text, float size) => new(text.Length * size * .5f, size);
        using var f = new Fixture(create, new MemoryStore(), Synthetic());
        f.Game.Settings.ShowCenterPanel = true;
        void Key(string key) => f.Step(new InputState { Pressed = new HashSet<string> { key } });
        void Expect(string message)
        {
            f.Game.Update(f.Context, 0);
            var hud = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
            Check(f.Context.HudLines.Contains(message) && hud.Texts.Any(t => t.Text == message) &&
                !hud.SupplementalLines.Contains(message), "checkpoint menu feedback: " + message);
        }
        f.Step(Move(0, 0));
        Key("D1"); Expect("检查点 #1 已建立。");
        Key("D1"); Expect("检查点 #2 已建立。");
        Key("D3"); Expect("检查点已读取。");
        Key("D4"); Expect("检查点已读取。");
        Key("D2"); Expect("检查点已读取。");
        Key("D5"); Expect("计时已暂停。");
        Key("D5"); Expect("计时已恢复。");
        Key("D6"); Expect("跑图已重新开始。");
        f.Game.Update(f.Context, 3.5f);
        Check(f.Context.HudLines.Contains("跑图已重新开始。"), "menu feedback lasts four seconds");
        f.Game.Update(f.Context, .51f);
        Check(!f.Context.HudLines.Contains("跑图已重新开始。"), "menu feedback expires");
        f.Game.Settings.ShowCenterPanel = false;
        Key("D5");
        var hidden = f.Game.BuildHudScreen(f.Context, 800, 600, Measure);
        Check(!f.Context.HudLines.Contains("计时已暂停。") &&
            !hidden.SupplementalLines.Contains("计时已暂停。"), "menu feedback hidden with center panel");
    }

    private static void CheckpointMenuFlow(Func<IPhysicsWorld> create)
    {
        using var f = new Fixture(create, new MemoryStore(), Synthetic());
        static InputState Key(string key, float forward = 0) =>
            new() { Move = new(0, forward), Pressed = new HashSet<string> { key } };
        f.Step(Move(0, 0));
        var panel = f.Game.CheckpointPanel!;
        Check(panel.NoTeleports && panel.Items.Count == 6 && panel.Items[0].Enabled &&
            !panel.Items[1].Enabled && panel.Items[4].Enabled, "initial panel");
        f.Step(Key("D1"));
        Check(f.Game.CheckpointPanel!.Items[0].Label == "CP #2" &&
            f.Game.CheckpointPanel.Items[1].Enabled, "first checkpoint");
        for (int i = 0; i < 16; i++) f.Step(Move(0, 1));
        f.Step(Key("NumPad1"));
        Check(f.Game.CheckpointPanel!.Items[0].Label == "CP #3" &&
            f.Game.CheckpointPanel.Items[2].Enabled, "second checkpoint");
        f.Step(Key("D3"));
        Check(f.Game.Run.Teleports == 1 && !f.Game.CheckpointPanel!.NoTeleports &&
            f.Game.CheckpointPanel.Items[3].Enabled, "previous checkpoint");
        f.Step(Key("NumPad4"));
        Check(f.Game.Run.Teleports == 2 && !f.Game.CheckpointPanel!.Items[3].Enabled, "next checkpoint");
        f.Step(Key("D2"));
        Check(f.Game.Run.Teleports == 3, "current checkpoint");
        f.Step(Key("D5", 1));
        var feet = f.Game.Player!.Feet;
        double time = f.Game.Run.Seconds;
        for (int i = 0; i < 20; i++) f.Step(Move(0, 1));
        Check(f.Game.Run.State == RunState.Paused && !f.Context.Paused &&
            f.Game.Player.Feet == feet && f.Game.Run.Seconds == time &&
            f.Game.CheckpointPanel!.Items[4].Label == "Resume", "timer pause freezes movement");
        f.Game.Command(f.Context, "pause"); f.Game.Command(f.Context, "pause");
        Check(!f.Context.Paused && f.Game.Run.State == RunState.Paused, "global pause preserves timer pause");
        f.Step(Key("NumPad5"));
        Check(f.Game.Run.State == RunState.Running && f.Game.Run.Seconds > time, "timer resume");
        f.Game.Command(f.Context, "gokz menu off");
        f.Step(Key("D1"));
        Check(f.Game.CheckpointPanel == null, "hidden panel ignores numbers");
        f.Game.Command(f.Context, "gokz menu on");
        f.Game.Command(f.Context, "gokz restart");
        f.Game.Update(f.Context, 0);
        Check(f.Game.Run.State == RunState.Running && f.Game.Run.Seconds == 0 &&
            f.Game.Run.Teleports == 0 && f.Game.CheckpointPanel!.Items[0].Label == "CP #1" &&
            !f.Game.CheckpointPanel.Items[1].Enabled, "restart clears checkpoints and timer");
        f.Step(Key("D6"));
        Check(f.Game.Run.State == RunState.Running && f.Game.Run.Teleports == 0, "number restart");
        f.Game.Command(f.Context, "saveloc");
        f.Step(Key("D1"));
        f.Game.Command(f.Context, "loadloc");
        f.Game.Update(f.Context, 0);
        Check(f.Game.Run.Checkpoint == 0 && !f.Game.CheckpointPanel!.Items[2].Enabled &&
            f.Game.CheckpointPanel.Items[3].Enabled, "saved location restores checkpoint selection");
        f.Step(Key("D2"));
        Check(f.Game.Run.Checkpoint == 1, "teleport falls back to last checkpoint");
    }

    private static void GokzProfileImportFlow()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{"centerPanel":false,"showTimeType":false,"showKeys":false,"speedText":true,"showPlayers":false}""");
            var store = new MemoryStore();
            using var f = new Fixture(() => new BoxTestWorld(), store, Synthetic());
            void Click(string label) => f.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
            string command = "import-gokz-profile \"" + path + "\"";
            const string key = "luo.playerprofile.v1.test.coordinate.start";
            f.Game.Command(f.Context, command);
            Check(f.Context.Overlay.Title == "GOKZ 配置预览" &&
                f.Context.Overlay.Lines.Any(l => l.Contains("场景路径")), "profile preview");
            Click("返回设置"); Click("取消并返回"); f.Game.Command(f.Context, "pause");
            Check(f.Game.Settings.ShowCenterPanel && store.Read<ScenePlayerProfile>(key) == null, "cancel profile import");
            f.Game.Command(f.Context, command);
            Click("采用到草稿");
            Check(f.Game.Settings.ShowCenterPanel && store.Read<ScenePlayerProfile>(key) == null, "draft only");
            Click("应用更改");
            Check(!f.Game.Settings.ShowCenterPanel && !f.Game.Settings.ShowTimeType &&
                store.Read<ScenePlayerProfile>(key) is { ShowCenterPanel: false, ShowPlayers: false } &&
                !f.Game.Settings.ShowPlayers, "save scene profile");
            Click("取消并返回"); f.Game.Command(f.Context, "pause"); f.Step(Move(0, 0));
            Check(f.Game.CheckpointPanel?.ShowTimeType == false &&
                !f.Context.HudLines.Any(l => l.StartsWith("Keys:")) &&
                f.Context.HudLines.Count(l => l.StartsWith("00:")) == 1, "HUD uses profile");
            Check(File.ReadAllText(path).Contains("centerPanel"), "source remains read only");
        }
        finally { File.Delete(path); }
    }

    private static void HudCommandFlow()
    {
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            f.Game.Command(f.Context, "sm_speed off");
            f.Game.Command(f.Context, "gokz sm_options keys off");
            f.Game.Command(f.Context, "sm_options deadstrafe false");
            f.Game.Command(f.Context, "gokz sm_jso jumpstats 0");
            f.Game.Command(f.Context, "sm_jso strafe toggle");
            Check(!f.Game.Settings.ShowSpeed && !f.Game.Settings.ShowKeys && !f.Game.Settings.ShowDeadStrafe &&
                !f.Game.Settings.ShowJumpStats && !f.Game.Settings.ShowStrafeStats, "HUD command values");
            f.Game.Command(f.Context, "sm_options speed invalid");
            f.Game.Command(f.Context, "sm_speed on extra");
            Check(!f.Game.Settings.ShowSpeed, "invalid HUD command preserves settings");
            f.Game.Command(f.Context, "gokz speed always");
            Check(f.Game.Settings.ShowSpeed, "prefixed speed command");
        }
        using var restored = new Fixture(() => new BoxTestWorld(), store, Synthetic());
        Check(restored.Game.Settings.ShowSpeed && !restored.Game.Settings.ShowKeys &&
            !restored.Game.Settings.ShowDeadStrafe && !restored.Game.Settings.ShowJumpStats &&
            !restored.Game.Settings.ShowStrafeStats, "HUD scene profile persistence");
        using var other = new Fixture(() => new BoxTestWorld(), store,
            new LevelData { Id = LuoGameModule.MenuLevel });
        Check(other.Game.Settings.ShowKeys && other.Game.Settings.ShowSpeed, "global defaults preserved");
    }

    private static void CheckpointMenuRestrictions()
    {
        var level = Synthetic();
        level.Objects.Add(new SceneObject
        {
            Id = 30, Role = "anti-pause", Visible = false, Position = new(0, 1, 0),
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(2, 2, 2), Sensor = true }
        });
        level.Objects.Add(new SceneObject
        {
            Id = 31, Role = "anti-checkpoint", Visible = false, Position = new(0, 1, 0),
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(2, 2, 2), Sensor = true }
        });
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), level);
        f.Step(Move(0, 0));
        Check(!f.Game.CheckpointPanel!.Items[0].Enabled && !f.Game.CheckpointPanel.Items[4].Enabled,
            "restricted panel actions");
        f.Step(new InputState { Pressed = new HashSet<string> { "D5" } });
        Check(f.Game.Run.State == RunState.Running, "restricted pause");
        f.Step(new InputState { Pressed = new HashSet<string> { "D1" } });
        Check(f.Game.CheckpointPanel!.Items[0].Label == "CP #1", "restricted checkpoint");
        f.Game.Command(f.Context, "gokz menu invalid");
        f.Game.Update(f.Context, 0);
        Check(f.Game.CheckpointPanel != null, "invalid option preserves visibility");
    }

    private static void EntrySettingsTest()
    {
        var level = GameCatalog.Find("test.coordinate.start")!;
        Check(LevelSessionPolicy.StartPoints(level).SequenceEqual(new[] { "start", "checkpoint-a" }),
            "exported entry points");
        Check(LevelSessionPolicy.StartPoints(GameCatalog.Find("test.coordinate.checkpoint")!).Length == 1,
            "unexpected entry point");
        var restricted = new CatalogEntry
        {
            StartPointId = "start", CheckpointIds = ["CP", "cp"],
            AllowSpeedSetting = false, ForcedTimer = false, ForcedMovement = true, AllowAutoSaveSetting = false
        };
        var normalized = LevelSessionPolicy.Normalize(restricted, new("cp", true, false, false, true, false));
        Check(normalized.StartPointId == "CP" && normalized.Timer == null && normalized.Speed == null &&
            normalized.Movement == null && normalized.AutoSave == null && normalized.Tips == true &&
            !LevelSessionPolicy.Timer(restricted, normalized, new GameSettings()) &&
            LevelSessionPolicy.Movement(restricted, normalized, false), "forced and restricted settings");
        Check(LevelSessionPolicy.Normalize(level, new("missing")).StartPointId == "start",
            "invalid start fallback");
        Check(GameText.Localize("出生位置 checkpoint-a", true) == "Start Position checkpoint-a" &&
            GameText.Localize("进入设置", true) == "Entry Settings", "entry translations");

        var store = new MemoryStore();
        store.Write("luo.settings.v1", new GameSettings { UiVolume = 0, EffectsVolume = 0 });
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            menu.Game.Command(menu.Context, "search test.coordinate.start");
            menu.Context.Overlay.Buttons[0].Action(); Click("进入设置");
            Click("出生位置 start"); Click("自动保存 开"); Click("计时显示 开");
            Click("恢复全局默认"); Click("出生位置 start"); Click("自动保存 开"); Click("计时显示 开");
            menu.Game.Command(menu.Context, "pause");
            Check(menu.Context.Overlay.Buttons.Any(b => b.Text == "进入设置"), "entry back navigation");
            Click("进入设置"); Click("出生位置 start"); Click("自动保存 开"); Click("计时显示 开"); Click("开始");
            Check(menu.Requested == level.Id, "entry request");
        }
        using (var visit = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(visit.Game.Player!.Feet == new Vector3(0, 1, 1.5f), "selected anchor spawn");
            Check(store.Read<GameProgress>("luo.progress.v1") == null, "session autosave disabled");
            visit.Game.Update(visit.Context, Dt);
            Check(!visit.Context.HudLines.Any(l => l.StartsWith("00:")), "session timer override");
            visit.Game.Command(visit.Context, "pause");
            visit.Context.Overlay.Buttons.Single(b => b.Text == "游戏设置").Action();
            visit.Context.Overlay.Buttons.Single(b => b.Text == "应用更改").Action();
            Check(store.Read<GameSettings>("luo.settings.v1")?.ShowTimer == true &&
                store.Read<GameSettings>("luo.settings.v1")?.AutoSave == true &&
                store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start") == null,
                "entry overrides leaked to persistent settings");
            visit.Context.Overlay.Buttons.Single(b => b.Text == "取消并返回").Action();
            visit.Game.Command(visit.Context, "pause");
            visit.Game.Command(visit.Context, "loadlevelcheckpoint");
            Check(visit.Game.Player!.Feet == new Vector3(0, 1, 1.5f), "fallback uses selected start");
            visit.Game.Player.RestorePose(new(10001, 0, 0), Quaternion.Identity, Vector3.Zero);
            visit.Step(Move(0, 0));
            Check(visit.Game.Player.Feet == new Vector3(0, 1, 1.5f), "out-of-world uses selected start");
            visit.Game.Command(visit.Context, "restart");
            Check(visit.Requested == level.Id, "restart request");
        }
        using (var restarted = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(restarted.Game.Player!.Feet == new Vector3(0, 1, 1.5f), "restart keeps selected start");
            restarted.Game.Update(restarted.Context, Dt);
            Check(!restarted.Context.HudLines.Any(l => l.StartsWith("00:")) &&
                store.Read<GameProgress>("luo.progress.v1") == null, "restart keeps session overrides");
            restarted.Game.Command(restarted.Context, "restart");
        }
        // Consume the pending restart and verify a fresh visit uses default settings.
        using (var restarted = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            restarted.Game.Command(restarted.Context, "menu");
        using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Game.Command(menu.Context, "search test.coordinate.start");
            menu.Context.Overlay.Buttons[0].Action();
            menu.Context.Overlay.Buttons.Single(b => b.Text == "开始").Action();
        }
        using (var fresh = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(fresh.Game.Player!.Feet == Vector3.Zero, "fresh default start");
            fresh.Game.Update(fresh.Context, Dt);
            Check(fresh.Context.HudLines.Any(l => l.StartsWith("00:")) &&
                store.Read<GameProgress>("luo.progress.v1")?.ResumeEligible == true, "fresh default options");
        }
    }

    private static void ShortcutSettingsTest()
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        Check(ShortcutBindings.KeyFor(keys, ShortcutAction.Gravity) == "Q", "default shortcut");
        Check(!ShortcutBindings.TrySet(keys, ShortcutAction.Gravity, "N") &&
              !ShortcutBindings.TrySet(keys, ShortcutAction.Gravity, "W"), "shortcut conflicts");
        Check(ShortcutBindings.TrySet(keys, ShortcutAction.Gravity, "B") &&
              ShortcutBindings.KeyFor(keys, ShortcutAction.Gravity) == "B", "shortcut assignment");
        Check(ShortcutBindings.Normalize(new Dictionary<string, string> { ["Gravity"] = "N" }).Count == 0 &&
              ShortcutBindings.Normalize(new Dictionary<string, string> { ["Gravity"] = "W" }).Count == 0,
              "invalid shortcut data");
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            f.Game.Command(f.Context, "pause"); Click("游戏设置"); Click("快捷键设置");
            Click("切换重力  Q"); Click("B"); Click("返回设置");
            Check(ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "Q",
                "draft leaked into active shortcuts");
            f.Game.Command(f.Context, "pause");
            Click("游戏设置"); Click("快捷键设置");
            Click("切换重力  Q"); Click("B"); Click("返回设置");
            store.FailNextKey = "luo.settings.v1";
            Click("应用更改");
            Check(ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "Q",
                "failed shortcut save changed active settings");
            Click("应用更改"); Click("取消并返回");
            Check(ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "B", "shortcut apply");
            f.Game.Command(f.Context, "pause");
            f.Step(new InputState { Pressed = new HashSet<string> { "Q" } });
            Check(f.Game.Player!.GravitySign == 1, "old shortcut still active");
            f.Step(new InputState { Pressed = new HashSet<string> { "B" } });
            Check(f.Game.Player.GravitySign == -1, "new shortcut did not trigger");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            Check(ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "B",
                "shortcut persistence");
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            f.Game.Command(f.Context, "pause"); Click("游戏设置"); Click("语言 中文"); Click("Shortcut Settings");
            Click("Toggle Gravity  B"); f.Game.Command(f.Context, "pause");
            Check(f.Context.Overlay.Title == "Shortcut Settings", "shortcut page escape");
            Click("Reset All Keys"); Click("Back to Settings"); Click("Cancel and Back");
            Check(ShortcutBindings.KeyFor(f.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "B",
                "reset draft leaked");
        }
    }

    private static void LanguageSettingsTest()
    {
        Check(GameText.Localize("颜色 红 · 大小 小", true) == "Color Red · Size Small" &&
              GameText.Localize("第 2/5 页 · 42 项", true) == "Page 2/5 · 42 items" &&
              GameText.Localize("自动保存 开", true) == "Auto Save On" &&
              GameText.Localize("搜索  原文", true) == "Search  原文", "interface translations");
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            f.Game.Command(f.Context, "pause"); Click("游戏设置"); Click("语言 中文");
            Check(f.Context.Overlay.Title == "Game Settings" && !f.Game.Settings.AtlasEnglish,
                "language draft preview");
            Click("Cancel and Back");
            Check(f.Context.Overlay.Title == "已暂停" && !f.Game.Settings.AtlasEnglish, "language cancel");
            Click("游戏设置"); Click("语言 中文"); Click("Apply Changes"); Click("Cancel and Back");
            Check(f.Context.Overlay.Title == "Paused" && f.Game.Settings.AtlasEnglish &&
                  store.Read<GameSettings>("luo.settings.v1")?.AtlasEnglish == true, "language saved");
            void CheckEnglish()
            {
                var words = f.Context.Overlay.Lines.Concat(f.Context.Overlay.Buttons.Select(b => b.Text))
                    .Append(f.Context.Overlay.Title);
                foreach (var word in words)
                {
                    bool authoredFallback = GameCatalog.Entries.Any(e =>
                        (string.IsNullOrWhiteSpace(e.NameEn) && !string.IsNullOrWhiteSpace(e.NameZh) &&
                            word.EndsWith(e.Number + "  " + e.NameZh, StringComparison.Ordinal)) ||
                        (string.IsNullOrWhiteSpace(e.DescriptionEn) && !string.IsNullOrWhiteSpace(e.DescriptionZh) &&
                            word == e.DescriptionZh) ||
                        (string.IsNullOrWhiteSpace(e.TechnicalNotesEn) && !string.IsNullOrWhiteSpace(e.TechnicalNotesZh) &&
                            word == e.TechnicalNotesZh));
                    Check(authoredFallback || !word.Any(c => c >= '\u4e00' && c <= '\u9fff'), "untranslated UI: " + word);
                }
            }
            CheckEnglish();
            foreach (string page in new[] { "Paint", "Replay", "Run Records", "Local Race",
                "Jump Statistics and Measure", "Run Checkpoints", "Game Settings", "Atlas", "Level Records" })
            {
                Click(page); CheckEnglish(); Click(page == "Game Settings" ? "Cancel and Back" : "Back");
                CheckEnglish();
            }
            Click("Chapter Catalog");
            Check(f.Context.Overlay.Title == "Return to chapters", "chapter confirmation language");
            CheckEnglish();
            Click("Confirm");
            Check(f.Requested == LuoGameModule.MenuLevel, "chapter transition");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            Check(f.Context.Overlay.Title == "Level Select" &&
                f.Context.Overlay.Buttons.Any(b => b.Text == "Back"), "catalog language");
            f.Context.Overlay.Buttons.Single(b => b.Text == "Back").Action();
            Check(f.Context.Overlay.Buttons.Any(b => b.Text == "Game Settings"), "language not restored at menu");
        }
    }

    private static void LandingAudioTest(Func<IPhysicsWorld> create)
    {
        foreach (var mode in new[] { MovementMode.Vanilla, MovementMode.SimpleKz, MovementMode.KzTimer })
        {
            var audio = new RecordingAudio();
            using var f = new Fixture(create, new MemoryStore(), Synthetic(), audio);
            var player = f.Game.Player!;
            player.SetMode(mode);
            void Wait(int ticks) { for (int i = 0; i < ticks; i++) f.Step(new InputState()); }
            Wait(4);
            Check(player.Grounded && audio.Plays == 0, "initial ground played a sound");
            player.RestorePose(new(0, 2, 0), Quaternion.Identity, Vector3.Zero);
            Wait(128);
            Check(player.Grounded && audio.Plays == 0, "fall without jump played a sound");
            f.Step(new InputState { JumpPressed = true });
            Check(!player.Grounded && audio.Plays == 0, "jump played before landing");
            Wait(160);
            Check(player.Grounded && audio.Plays == 1 && audio.LastAsset == "Audio/landing.wav" &&
                audio.LastBus == AudioBus.Effects && audio.LastVolume == 1, "landing cue or bus");
            Wait(32);
            Check(audio.Plays == 1, "standing repeated the cue");
            f.Step(new InputState { JumpPressed = true });
            player.RestorePose(Vector3.Zero, Quaternion.Identity, Vector3.Zero);
            Wait(160);
            Check(audio.Plays == 1, "reset played a stale landing cue");
            f.Step(new InputState { JumpPressed = true });
            Wait(160);
            Check(audio.Plays == 2, "second jump did not play exactly once");
            Console.WriteLine($"  mode={mode} landing cues={audio.Plays}");
        }
    }

    private static void LookSensitivityTest()
    {
        Check(MathF.Abs(LookSensitivity.Scale(.3f) - 1) < 1e-6f &&
              MathF.Abs(LookSensitivity.Scale(.01f) - .13f) < 1e-6f &&
              MathF.Abs(LookSensitivity.Scale(2) - 6.1f) < 1e-6f, "source sensitivity mapping");
        Check(LookSensitivity.Normalize(float.NaN) == .3f &&
              LookSensitivity.Normalize(-1) == .01f && LookSensitivity.Normalize(9) == 2,
              "sensitivity validation");
        var store = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            f.Game.Command(f.Context, "pause"); Click("游戏设置");
            Click("灵敏度 +0.05");
            Check(f.Game.Settings.Sensitivity == .3f, "draft applied early");
            f.Game.Command(f.Context, "pause");
            Check(f.Game.Settings.Sensitivity == .3f, "cancel changed sensitivity");
            Click("游戏设置"); Click("灵敏度 +0.05"); Click("应用更改");
            Check(f.Game.Settings.Sensitivity == .35f &&
                  store.Read<GameSettings>("luo.settings.v1")?.Sensitivity == .35f, "sensitivity not saved");
            f.Game.Command(f.Context, "pause"); f.Game.Command(f.Context, "pause");
            f.Step(new InputState { Look = new(.2f, 0) });
            var forward = Vector3.Transform(Vector3.UnitZ, f.Game.Player!.ViewRotation);
            Check(MathF.Abs(forward.X - MathF.Sin(.2f * 1.15f)) < 1e-5f, "game look scale");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            Check(f.Game.Settings.Sensitivity == .35f, "sensitivity not restored");
    }

    private static void GravityViewTest()
    {
        using var world = new BoxTestWorld();
        var p = new SourcePlayer(world, new(0, 10, 0), Quaternion.Identity);
        p.Step(new InputState { Look = new(.3f, .4f) }, Dt);
        Quaternion before = p.CameraRotation;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, before);
        p.SetGravity(-1);
        Check(MathF.Abs(Quaternion.Dot(before, p.CameraRotation)) > .999999f &&
              Vector3.Distance(forward, Vector3.Transform(Vector3.UnitZ, p.ViewRotation)) < 1e-5f,
              "gravity flip changed view direction immediately");
        p.Step(new InputState(), Dt);
        float roll = -MathF.PI * 5f * Dt;
        var expected = Quaternion.CreateFromYawPitchRoll(.3f, .4f, roll);
        Check(MathF.Abs(Quaternion.Dot(expected, p.CameraRotation)) > .999999f,
              "first reverse-gravity camera roll");
        p.SetGravity(1);
        p.Step(new InputState(), Dt);
        expected = Quaternion.CreateFromYawPitchRoll(.3f, .4f, roll * (1 - 5f * Dt));
        Check(MathF.Abs(Quaternion.Dot(expected, p.CameraRotation)) > .999999f,
              "reversed transition did not return from current roll");
        p.SetGravity(-1);
        p.SetNoclip(true);
        expected = Quaternion.CreateFromYawPitchRoll(.3f, .4f, -MathF.PI);
        Check(MathF.Abs(Quaternion.Dot(expected, p.CameraRotation)) > .999999f,
              "free camera did not snap to gravity");
        p.Step(new InputState { Look = new(.1f, .2f) }, Dt);
        expected = Quaternion.CreateFromYawPitchRoll(.2f, .2f, -MathF.PI);
        Check(MathF.Abs(Quaternion.Dot(expected, p.CameraRotation)) > .999999f,
              "inverted mouse signs");
        p.Step(new InputState { Look = new(0, -10) }, Dt);
        Check(MathF.Abs(Vector3.Transform(Vector3.UnitZ, p.CameraRotation).Y + 1) < 1e-5f,
              "source view pitch limit");
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Step(new InputState { Pressed = new HashSet<string> { "Q" } });
        Check(MathF.Abs(Quaternion.Dot(f.Context.Camera.Rotation, f.Game.Player!.CameraRotation)) > .999999f &&
              MathF.Abs(Quaternion.Dot(f.Context.Camera.Rotation, f.Game.Player.ViewRotation)) < .5f,
              "render camera did not receive the in-progress roll");
    }

    private static void RotatingPlatformTest()
    {
        using var world = new NativePhysicsWorld();
        Vector3 platformPosition = new(0, -.2f, 0);
        uint body = world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, Motion = MotionKind.Kinematic,
            HalfExtents = new(3, .2f, 3) }, platformPosition, Quaternion.Identity, Vector3.One, 53);
        var p = new SourcePlayer(world, new(1, 0, 0), Quaternion.Identity);
        p.Step(Move(0, 0), Dt);
        Check(p.Grounded, "rotating platform not grounded");
        for (int i = 1; i <= 128; i++)
        {
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, i * .01f);
            world.SetPose(body, platformPosition, rotation);
            p.Step(Move(0, 0), Dt);
            Vector3 expected = Vector3.Transform(Vector3.UnitX, rotation);
            Check(p.Grounded && Vector3.Distance(p.Feet, expected) < .004f,
                $"rotating platform tick={i} feet={p.Feet} expected={expected}");
        }
        Console.WriteLine($"  Jolt rotating platform tick={p.Tick} feet={p.Feet}");
    }

    private static void WrappedPrestrafeYawTest(Func<IPhysicsWorld> create)
    {
        foreach (var mode in new[] { MovementMode.SimpleKz, MovementMode.KzTimer })
        foreach (var pair in new[] { (Raw: 1.5f * MathF.PI, Wrapped: -.5f * MathF.PI),
                                     (Raw: -1.5f * MathF.PI, Wrapped: .5f * MathF.PI),
                                     (Raw: MathF.Tau, Wrapped: 0f) })
        {
            using var world = create(); Floor(world);
            var raw = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            var wrapped = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            raw.Step(Move(0, 0), Dt); wrapped.Step(Move(0, 0), Dt);
            raw.SetVelocity(Vector3.UnitZ * (250f * SourcePlayer.UnitPerHu));
            wrapped.SetVelocity(raw.Velocity);
            raw.Step(new InputState { Move = new(-.7f, .7f), Look = new(pair.Raw, 0) }, Dt);
            wrapped.Step(new InputState { Move = new(-.7f, .7f), Look = new(pair.Wrapped, 0) }, Dt);
            Console.WriteLine($"  {mode} tick={raw.Tick} raw={pair.Raw:F5} delta={raw.ViewYawDeltaDegrees:F4} pre={raw.PrestrafeMultiplier:F6}/{wrapped.PrestrafeMultiplier:F6}");
            Check(MathF.Abs(raw.PrestrafeMultiplier - wrapped.PrestrafeMultiplier) < 1e-5f,
                $"{mode} wrapped prestrafe differs");
            raw.Step(new InputState { Move = new(-.7f, .7f), Look = new(-.002f, 0) }, Dt);
            wrapped.Step(new InputState { Move = new(-.7f, .7f), Look = new(-.002f, 0) }, Dt);
            Check(MathF.Abs(raw.PrestrafeMultiplier - wrapped.PrestrafeMultiplier) < 1e-5f &&
                  Vector3.Distance(raw.Velocity, wrapped.Velocity) < 1e-4f,
                $"{mode} wrapped prestrafe follow-up differs");
        }
    }

    private static void LookSensitivityMovementTest()
    {
        foreach (var mode in new[] { MovementMode.SimpleKz, MovementMode.KzTimer })
        {
            using var world = new BoxTestWorld(); Floor(world);
            var scaled = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            var direct = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            scaled.SetVelocity(Vector3.UnitZ * (250 * SourcePlayer.UnitPerHu));
            direct.SetVelocity(scaled.Velocity);
            for (int tick = 0; tick < 128; tick++)
            {
                scaled.Step(new InputState { Move = new(1, 0), Look = new(.003f, .001f) }, Dt, 1.6f);
                direct.Step(new InputState { Move = new(1, 0), Look = new(.003f * 1.6f, .001f * 1.6f) }, Dt);
                Check(Vector3.Distance(scaled.Velocity, direct.Velocity) < 1e-4f &&
                      MathF.Abs(scaled.PrestrafeMultiplier - direct.PrestrafeMultiplier) < 1e-5f &&
                      Quaternion.Dot(scaled.ViewRotation, direct.ViewRotation) > .99999f,
                      $"scaled movement mismatch {mode} tick {tick + 1}");
            }
        }
    }

    private static void SettingsDraftTest()
    {
        var store = new MemoryStore();
        using var level = new Fixture(() => new BoxTestWorld(), store, Synthetic());
        void Click(string text) => level.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
        level.Game.Command(level.Context, "pause");
        Click("游戏设置");
        int writes = store.Writes;
        Click("速度显示 开"); Click("字幕 开");
        Check(level.Game.Settings.ShowSpeed && level.Game.Settings.ShowSubtitles && store.Writes == writes,
            "draft changed active settings or storage");
        level.Game.Command(level.Context, "pause");
        Check(level.Context.Overlay.Title == "已暂停" && level.Game.Settings.ShowSpeed && store.Writes == writes,
            "escape did not discard draft");

        Click("游戏设置"); Click("速度显示 开"); Click("字幕 开"); Click("应用更改");
        Check(!level.Game.Settings.ShowSpeed && !level.Game.Settings.ShowSubtitles, "apply did not commit");
        Check(store.Read<GameSettings>("luo.settings.v1") is { ShowSpeed: true, ShowSubtitles: false } &&
              store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start") is { ShowSpeed: false },
              "settings scopes were mixed");

        Click("按键显示 开");
        store.FailNextKey = "luo.playerprofile.v1.test.coordinate.start";
        Click("应用更改");
        Check(level.Game.Settings.ShowKeys &&
              store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start") is { ShowKeys: true },
              "profile failure changed active or saved settings");
        store.FailNextKey = "luo.settings.v1";
        Click("应用更改");
        Check(level.Game.Settings.ShowKeys &&
              store.Read<ScenePlayerProfile>("luo.playerprofile.v1.test.coordinate.start") is { ShowKeys: true },
              "global failure did not restore profile");
        Click("应用更改");
        Check(!level.Game.Settings.ShowKeys, "retry did not apply retained draft");
        Click("恢复默认");
        Check(!level.Game.Settings.ShowKeys && !level.Game.Settings.ShowSubtitles, "defaults applied before commit");
        Click("取消并返回");
        Check(level.Context.Overlay.Title == "已暂停" && !level.Game.Settings.ShowKeys,
            "cancel after defaults changed active settings");
    }

    private static void ProfileFlowTest()
    {
        var store = new MemoryStore();
        using (var a = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
        {
            a.Game.Command(a.Context, "paint color blue");
            a.Game.Command(a.Context, "pause");
            a.Context.Overlay.Buttons.Single(b => b.Text == "游戏设置").Action();
            a.Context.Overlay.Buttons.Single(b => b.Text == "速度显示 开").Action();
            a.Context.Overlay.Buttons.Single(b => b.Text == "按键显示 开").Action();
            a.Context.Overlay.Buttons.Single(b => b.Text == "字幕 开").Action();
            a.Context.Overlay.Buttons.Single(b => b.Text == "跑图检查点消息 关").Action();
            a.Context.Overlay.Buttons.Single(b => b.Text == "应用更改").Action();
            a.Game.Command(a.Context, "pause"); a.Game.Command(a.Context, "pause");
            var messages = new List<GameEvent>(); a.Game.Event += messages.Add;
            a.Game.Command(a.Context, "runstart 2");
            Check(messages.Any(e => e.Kind == "message" && e.Detail.Contains("计时开始")), "run message");
            a.Game.Update(a.Context, 45);
            Check(messages.Any(e => e.Kind == "message" && e.Detail.Contains("[GOKZ]")), "tip message");
        }
        var bLevel = Synthetic(); bLevel.Id = "test.coordinate.checkpoint";
        using (var b = new Fixture(() => new BoxTestWorld(), store, bLevel))
        {
            Check(b.Game.Settings.ShowSpeed && b.Game.Settings.ShowKeys && b.Game.Settings.PaintColor == "red",
                "independent scene defaults");
            Check(!b.Game.Settings.ShowSubtitles, "global subtitles");
            b.Game.Command(b.Context, "pause");
            b.Context.Overlay.Buttons.Single(x => x.Text == "游戏设置").Action();
            b.Context.Overlay.Buttons.Single(x => x.Text == "计时显示 开").Action();
            b.Context.Overlay.Buttons.Single(x => x.Text == "应用更改").Action();
        }
        using (var a = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            Check(!a.Game.Settings.ShowSpeed && !a.Game.Settings.ShowKeys && a.Game.Settings.ShowTimer &&
                a.Game.Settings.PaintColor == "blue" && a.Game.Settings.ShowCheckpointMessages, "restore scene A");
        using (var b = new Fixture(() => new BoxTestWorld(), store, bLevel))
            Check(b.Game.Settings.ShowSpeed && !b.Game.Settings.ShowTimer, "restore scene B");
    }

    private static void PaintFlowSuite(string name, Func<IPhysicsWorld> create)
    {
        PaintSuite.Layers(name, create, Run);
        PaintSuite.World(name, create, Run);
        Run(name + " paint module commands and pause", () =>
        {
            var level = Synthetic();
            level.Objects.Add(new SceneObject { Id = 13, Position = new(0, 1, 2), Visible = true,
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, 2, .1f) } });
            using var f = new Fixture(create, new MemoryStore(), level);
            f.Game.Command(f.Context, "paint color blue");
            f.Game.Settings.PaintDiameterHu = 3.25f;
            f.Game.Command(f.Context, "paint size big");
            Check(f.Game.Settings.PaintColor == "blue" && f.Game.Settings.PaintSize == PaintSize.Big &&
                f.Game.Settings.PaintDiameterHu == null, "paint settings and preset clears override");
            f.Step(new InputState { Pressed = new HashSet<string> { "P" } });
            Check(f.Game.Paint.Count == 1 && f.Context.Rendering.Main.Decals.Count == 1, "paint key");
            f.Game.Command(f.Context, "+paint");
            for (int i = 0; i < 30; i++) f.Step(Move(1, 0));
            Check(f.Game.Paint.Count > 1, "held command");
            f.Game.Command(f.Context, "-paint");
            int count = f.Game.Paint.Count;
            f.Game.Command(f.Context, "pause"); f.Step(new InputState { Pressed = new HashSet<string> { "P" } });
            Check(f.Game.Paint.Count == count, "paused painting");
            f.Game.Command(f.Context, "paint clear");
            Check(f.Game.Paint.Count == 0 && f.Context.Rendering.Main.Decals.Count == 0, "clear module");
        });
    }

    private static void PaintHeldBindingSuite(string name, Func<IPhysicsWorld> create)
    {
        Run(name + " remapped paint hold and release", () =>
        {
            var level = Synthetic();
            level.Objects.Add(new SceneObject { Id = 13, Position = new(0, 1, 2), Visible = true,
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, 2, .1f) } });
            using var f = new Fixture(create, new MemoryStore(), level);
            Check(PlayerControlBindings.TrySetShortcut(f.Game.Settings.ShortcutKeys, f.Game.Settings.ControlKeys,
                ShortcutAction.Paint, "H"), "set paint");
            f.Step(new InputState { Pressed = new HashSet<string> { "H" }, Held = new HashSet<string> { "H" } });
            Check(f.Game.Paint.Count == 1, "initial paint edge");
            for (int i = 0; i < 30; i++)
                f.Step(new InputState { Move = new(1, 0), Held = new HashSet<string> { "H" } });
            int heldCount = f.Game.Paint.Count;
            Check(heldCount > 1, "held paint samples");
            for (int i = 0; i < 30; i++)
                f.Step(new InputState { Move = new(1, 0), Held = new HashSet<string> { "P" } });
            Check(f.Game.Paint.Count == heldCount, "released or old key cannot paint");
        });
    }

    private static void UnityBindingImportFlow()
    {
        string path = Path.GetTempFileName();
        const string json = """{"bindings":[{"action":"FirstRoom/GravityShift","id":"ecfbc81b-af2a-45cb-9fc9-901276fe020b","path":"<Keyboard>/h","interactions":"null","processors":"null"}]}""";
        try
        {
            File.WriteAllText(path, json);
            var store = new MemoryStore();
            using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
            {
                void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
                string command = "import-bindings \"" + path + "\"";
                menu.Game.Command(menu.Context, command);
                Check(menu.Context.Overlay.Title == "Unity 按键预览" && store.Writes == 0, "preview");
                menu.Game.Command(menu.Context, "pause");
                Check(menu.Context.Overlay.Title == "快捷键设置", "cancel navigation");
                Click("返回设置"); Click("取消并返回");
                Check(ShortcutBindings.KeyFor(menu.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "Q", "cancel changed key");
                menu.Game.Command(menu.Context, command);
                Click("采用到草稿"); Click("返回设置");
                store.FailNextKey = "luo.settings.v1";
                Click("应用更改");
                Check(ShortcutBindings.KeyFor(menu.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "Q", "failed save changed key");
                Click("应用更改");
                Check(ShortcutBindings.KeyFor(menu.Game.Settings.ShortcutKeys, ShortcutAction.Gravity) == "H", "apply key");
            }
            using var level = new Fixture(() => new BoxTestWorld(), store, Synthetic());
            Check(level.Game.Player?.GravitySign == 1, "initial gravity");
            level.Step(new InputState { Pressed = new HashSet<string> { "H" } });
            Check(level.Game.Player?.GravitySign == -1 && File.ReadAllText(path) == json, "persisted key or source changed");
        }
        finally { File.Delete(path); }
    }

    private static void UnitySettingsImportFlow()
    {
        string path = Path.GetTempFileName();
        const string json = """{"schemaVersion":3,"showSpeed":false,"sensitivity":0.7,"masterVolume":0.5}""";
        try
        {
            File.WriteAllText(path, json);
            var store = new MemoryStore();
            using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
            {
                void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
                string command = "import-settings \"" + path + "\"";
                menu.Game.Command(menu.Context, command);
                Check(menu.Context.Overlay.Title == "Unity 设置预览" &&
                    menu.Context.Overlay.Lines.Contains("showSpeed = False"), "preview values");
                Check(menu.Game.Settings.ShowSpeed && store.Writes == 0, "preview changed active settings");
                menu.Game.Command(menu.Context, "pause");
                Check(menu.Context.Overlay.Title == "游戏设置", "preview cancel navigation");
                Click("取消并返回");
                Check(menu.Game.Settings.ShowSpeed && store.Writes == 0, "cancel changed settings");

                menu.Game.Command(menu.Context, command);
                Click("采用到草稿");
                Check(menu.Game.Settings.ShowSpeed && store.Writes == 0, "adoption changed active settings");
                store.FailNextKey = "luo.settings.v1";
                Click("应用更改");
                Check(menu.Game.Settings.ShowSpeed, "failed save changed active settings");
                Click("应用更改");
                Check(!menu.Game.Settings.ShowSpeed && menu.Game.Settings.Sensitivity == .7f &&
                    store.Read<GameSettings>("luo.settings.v1")?.MasterVolume == .5f, "import apply");
                Click("取消并返回");
            }
            Check(File.ReadAllText(path) == json, "source file changed");
            using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
                Check(!menu.Game.Settings.ShowSpeed && menu.Game.Settings.Sensitivity == .7f, "import persistence");
            using (var level = new Fixture(() => new BoxTestWorld(), store, Synthetic()))
            {
                level.Game.Command(level.Context, "import-settings \"" + path + "\"");
                Check(level.Context.Overlay.Title != "Unity 设置预览", "import allowed during a level");
            }
        }
        finally { File.Delete(path); }
    }

    private static void UnityAtlasImportFlow()
    {
        string path = Path.GetTempFileName();
        const string json = """{"schemaVersion":1,"levels":[],"favorites":["test.coordinate.start"],"recent":[]}""";
        try
        {
            File.WriteAllText(path, json);
            var store = new MemoryStore();
            store.Write("luo.atlas.state.v1", new AtlasStateData
            { Entries = [new() { Id = "test.coordinate.checkpoint", Favorite = true }] });
            using (var menu = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel }))
            {
                void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
                string command = "import-atlas \"" + path + "\"";
                menu.Game.Command(menu.Context, command);
                Check(menu.Context.Overlay.Title == "Unity 图鉴预览" &&
                    menu.Game.Atlas.Get("test.coordinate.start") == null, "preview changed atlas");
                menu.Game.Command(menu.Context, "pause");
                Check(menu.Context.Overlay.Title == "图鉴", "cancel navigation");
                menu.Game.Command(menu.Context, command);
                store.FailNextKey = "luo.atlas.state.v1";
                Click("合并并保存");
                Check(menu.Game.Atlas.Get("test.coordinate.start") == null &&
                    menu.Context.Overlay.Title == "Unity 图鉴预览", "failed save changed atlas");
                Click("合并并保存");
                Check(menu.Game.Atlas.Get("test.coordinate.start")?.Favorite == true &&
                    menu.Game.Atlas.Get("test.coordinate.checkpoint")?.Favorite == true, "merge lost favorites");
            }
            using var reopened = new Fixture(() => new BoxTestWorld(), store, new LevelData { Id = LuoGameModule.MenuLevel });
            Check(reopened.Game.Atlas.Get("test.coordinate.start")?.Favorite == true &&
                File.ReadAllText(path) == json, "persistence or source changed");
        }
        finally { File.Delete(path); }
    }

    private static void UnityProgressImportFlow(Func<IPhysicsWorld> create)
    {
        string path = Path.GetTempFileName();
        const string json = """
            {"schemaVersion":1,"lastLevelId":"test.coordinate.start","currentCheckpointId":"checkpoint-a",
             "levels":[{"levelId":"test.coordinate.start","status":0,"attempts":3,"checkpointUses":1}]}
            """;
        try
        {
            File.WriteAllText(path, json);
            var store = new MemoryStore();
            using (var menu = new Fixture(create, store, new LevelData { Id = LuoGameModule.MenuLevel }))
            {
                void Click(string text) => menu.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
                string command = "import-progress \"" + path + "\"";
                menu.Game.Command(menu.Context, command);
                Check(menu.Context.Overlay.Title == "Unity 进度预览" && menu.Game.Progress.Levels.Count == 0 &&
                    store.Writes == 0, "preview changed progress");
                menu.Game.Command(menu.Context, "pause");
                Check(menu.Context.Overlay.Title == "关卡记录" && store.Writes == 0, "cancel import");
                menu.Game.Command(menu.Context, command);
                store.FailNextKey = "luo.progress.v1";
                Click("合并并保存");
                Check(menu.Game.Progress.Levels.Count == 0 && menu.Context.Overlay.Title == "Unity 进度预览",
                    "failed save changed progress");
                Click("合并并保存");
                Check(menu.Game.Progress.LastLevelId == "test.coordinate.start" &&
                    store.Read<GameProgress>("luo.progress.v1")?.Levels["test.coordinate.start"].CheckpointId == "checkpoint-a",
                    "progress not saved");
                menu.Game.Command(menu.Context, "continue");
                Check(menu.Requested == "test.coordinate.start", "resume request");
            }
            Check(File.ReadAllText(path) == json, "source file changed");
            using var level = new Fixture(create, store, Synthetic());
            Check(MathF.Abs(level.Game.Player!.Feet.Z - 1.5f) < 1e-4f && level.Game.Elapsed == 0,
                "imported checkpoint not restored");
            level.Game.Command(level.Context, "import-progress \"" + path + "\"");
            Check(level.Context.Overlay.Title != "Unity 进度预览", "import allowed during play");
        }
        finally { File.Delete(path); }
    }

    // Opt-in integration probe. Exit 2 while failed level initialization destroys the active session.
    private static int ProbeLevelLoadFailure()
    {
        var project = Luo.Runtime.ProjectFile.Open(Path.Combine(AppContext.BaseDirectory, "LUO.luoproject"));
        string id = "test.invalid.initialization." + Guid.NewGuid().ToString("N");
        string relative = "Levels/" + id + ".json";
        string path = Path.Combine(project.Root, relative);
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(file))
            writer.Write(JsonSerializer.Serialize(new LevelData { Id = id }, LuoJson.Options));
        project.Data.Levels[id] = relative;
        try
        {
            using var session = new Luo.Runtime.GameSession(project, saves: new MemoryStore(), log: _ => { });
            bool Probe(string target)
            {
                string previous = session.Context.Level.Id;
                session.Context.RequestLevel(target);
                bool rejected = false;
                try { session.ApplyPendingLevel(); }
                catch (Exception e) when (e is InvalidDataException or KeyNotFoundException)
                { rejected = true; Console.WriteLine($"Load {target}: {e.GetType().Name}"); }
                bool retained;
                try { retained = session.Context.Level.Id == previous; }
                catch (InvalidOperationException) { retained = false; }
                Console.WriteLine($"Rejected={rejected}, previous level retained={retained}");
                return rejected && retained;
            }
            bool missing = Probe("test.missing." + Guid.NewGuid().ToString("N"));
            bool initialization = Probe(id);
            return missing && initialization ? 0 : 2;
        }
        finally { File.Delete(path); }
    }

    private static void DiagnosticSettingsFlow()
    {
        var saves = new MemoryStore();
        using var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic());
        f.Game.Command(f.Context, "diagnostics on");
        f.Game.Command(f.Context, "diagnostics invalidate on");
        Check(f.Game.Settings.DiagnosticsEnabled && f.Game.Settings.InvalidateOnViolation, "diagnostic settings");
        var saved = saves.Read<GameSettings>("luo.settings.v1")!;
        Check(saved.DiagnosticsEnabled && saved.InvalidateOnViolation, "diagnostics persisted");
        f.Game.Command(f.Context, "options center off");
        f.Game.Command(f.Context, "options timetype off");
        f.Game.Command(f.Context, "options messages on");
        f.Game.Command(f.Context, "options controls on");
        Check(!f.Game.Settings.ShowCenterPanel && !f.Game.Settings.ShowTimeType &&
            f.Game.Settings.ShowCheckpointMessages && f.Game.Settings.ShowControls, "HUD options persisted");
    }

    private static void AudioSettingsFlow()
    {
        var saves = new MemoryStore();
        using var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic());
        f.Game.Command(f.Context, "audio ui 35");
        Check(MathF.Abs(f.Game.Settings.UiVolume - .35f) < .001f &&
            MathF.Abs(saves.Read<GameSettings>("luo.settings.v1")!.UiVolume - .35f) < .001f, "audio command saved");
        f.Game.Command(f.Context, "audio ui 101");
        Check(MathF.Abs(f.Game.Settings.UiVolume - .35f) < .001f, "invalid audio value ignored");
        f.Game.Command(f.Context, "pause");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Audio)) &&
            f.Game.ActivateSecondaryMenuFocus(f.Context), "audio tab");
        var view = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
        Check(view.Rows.Count == 4 && view.Rows[2].Item.Action == SecondaryMenuAction.SettingsEffects,
            "audio page rows");
        f.Game.Command(f.Context, "audio ui 25");
        Check(MathF.Abs(f.Game.Settings.UiVolume - .35f) < .001f, "audio command updates draft");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
            MathF.Abs(f.Game.Settings.UiVolume - .25f) < .001f, "audio draft applied");
    }

    private static void ControlsSettingsFlow()
    {
        var saves = new MemoryStore();
        using var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic());
        var host = new ScreenPresentation { Width = 1280, Height = 720 };
        f.Context.Presentation = host;
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "open settings");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Controls)) &&
            f.Game.ActivateSecondaryMenuFocus(f.Context), "controls tab");
        SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
        void Choose(SecondaryMenuAction action, string key)
        {
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, action), "open binding");
            for (int i = 0; i < 128; i++)
            {
                var focused = View().Choice?.Options.SingleOrDefault(o => o.Focused)
                    ?? throw new Exception("missing binding focus");
                if (focused.Label == key)
                {
                    Check(f.Game.ActivateSecondaryMenuFocus(f.Context), "select binding");
                    return;
                }
                Check(f.Game.MoveSecondaryMenuFocus(1), "move binding focus");
            }
            throw new Exception("binding key unavailable: " + key);
        }
        Choose(SecondaryMenuAction.SettingsBindForward, "I");
        Choose(SecondaryMenuAction.SettingsBindChoose, "Y");
        Check(f.Game.Settings.ControlKeys.Count == 0, "bindings remain draft");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsAutoBhop) &&
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsWheelJump), "legacy toggles");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply controls");
        Check(PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Forward) == "I" &&
            PlayerControlBindings.KeyFor(f.Game.Settings.ControlKeys, PlayerControlAction.Choose) == "Y" &&
            !f.Game.Settings.LegacyAutoBhop && f.Game.Settings.LegacyWheelJump, "controls persisted");
        f.Game.Update(f.Context, 0);
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 1)) &&
            host.KeyDown?.Invoke("Y") == true && View().Focus.Region == SecondaryMenuRegion.Footer, "rebound choose navigates");
        Check(host.KeyDown?.Invoke("Tab") == false, "old choose key inactive");
        Check(!PlayerControlBindings.TrySet(f.Game.Settings.ControlKeys, PlayerControlAction.Choose, "Escape",
            f.Game.Settings.ShortcutKeys), "escape reserved");
        string json = JsonSerializer.Serialize(new { bindings = new[] {
            new { id = "bb2bbe39-3daa-4237-a92d-2e8452a31986", action = "FirstRoom/Chose", path = "<Keyboard>/t" } } });
        var imported = UnityPlayerControlOverrides.Parse(json, null);
        Check(!imported.Conflict && PlayerControlBindings.KeyFor(imported.Keys, PlayerControlAction.Choose) == "T",
            "source choose binding import");
    }

    private static void GraphicsSettingsFlow()
    {
        var importedLevel = new LevelData { TextureAnisotropy = new() { ["textures/stripe.png"] = 16 } };
        var importedPlan = new SceneRenderPlan();
        importedPlan.TextureAnisotropy["old.png"] = 4;
        SceneLighting.Apply(importedLevel, importedPlan);
        Check(importedPlan.TextureAnisotropy.Count == 1 && importedPlan.TextureAnisotropy["textures/stripe.png"] == 16,
            "scene texture filtering metadata");
        importedPlan.Clear();
        Check(importedPlan.AnisotropicFiltering && importedPlan.RenderScalePercent == 100 && importedPlan.TextureAnisotropy.Count == 0, "clear filtering metadata");
        var plan = new SceneRenderPlan
        {
            PostProcess = new ScenePostProcess(.25f, .8f, 1.4f, .2f, true) { FastApproximateAntialiasing = true, Dithering = true },
            AmbientOcclusion = new SceneAmbientOcclusion(.7f, 1, .01f, 8)
        };
        var defaults = SceneGraphicsDefaults.Capture(plan);
        var options = new GameSettings { FastApproximateAntialiasing = false, AmbientOcclusion = false, Bloom = false };
        SceneGraphicsSettings.Apply(plan, defaults, options);
        Check(plan.PostProcess is { FastApproximateAntialiasing: false, Dithering: true, ToneMapping: true, BloomIntensity: 0 } &&
            plan.AmbientOcclusion == null, "graphics overrides preserve unrelated scene values");
        options.FastApproximateAntialiasing = options.AmbientOcclusion = options.Bloom = null;
        SceneGraphicsSettings.Apply(plan, defaults, options);
        Check(plan.PostProcess == defaults.Post && plan.AmbientOcclusion == defaults.Ao, "restore authored graphics");

        var preset = new GameSettings { ShadowQuality = 0, AmbientOcclusion = true, Bloom = true, RenderScalePercent = 75 };
        Check(SceneGraphicsSettings.DiffersFromQualityLevel(preset, defaults), "custom quality");
        SceneGraphicsSettings.SelectQualityLevel(preset, 0);
        Check(preset.QualityLevel == 0 && preset.ShadowQuality == null && preset.AmbientOcclusion == null &&
            preset.Bloom == null && preset.RenderScalePercent == 75 && !SceneGraphicsSettings.DiffersFromQualityLevel(preset, defaults),
            "quality restores only preset overrides");
        var saves = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            var view = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!;
            Check(view.Rows.Count == 8 && view.Rows[0].Item.Action == SecondaryMenuAction.SettingsQualityPreset && view.Rows[0].Item.Enabled &&
                view.Rows.Single(r => r.Item.Action == SecondaryMenuAction.SettingsShadowQuality).Item.Enabled &&
                view.Rows.Single(r => r.Item.Action == SecondaryMenuAction.SettingsAnisotropicFiltering).Item.Enabled,
                "graphics rows and unsupported settings");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsShadowQuality) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 0)) && f.Game.ActivateSecondaryMenuFocus(f.Context),
                "quality override");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsQualityPreset), "quality choices");
            var quality = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!.Choice!;
            Check(quality.Options.Count == 4 && !quality.Options[3].Enabled &&
                !f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 2)) && f.Game.ActivateSecondaryMenuFocus(f.Context),
                "quality preset restores overrides");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa), "AA choices");
            var aa = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!.Choice!;
            Check(aa.Options.Count == 4 && aa.Options.All(o => o.Enabled) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)), "available AA choices");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 0)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "off selection");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsUpscaling), "upscaling choices");
            var upscale = f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!.Choice!;
            Check(upscale.Options.Count == 3 && upscale.Options.All(o => o.Enabled) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 0)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "linear upscaling draft");
            Check(f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsRenderScale, .5f), "render scale draft");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsShadowQuality) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 0)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "shadow draft");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsAnisotropicFiltering), "filter draft");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsAmbientOcclusion) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsBloom), "effect draft toggles");
            Check(f.Context.Rendering.PostProcess?.FastApproximateAntialiasing == true &&
                f.Game.Settings.AmbientOcclusion == null, "draft does not alter renderer");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply graphics");
            Check(f.Context.Rendering.Upscaling == SceneUpscalingMode.Linear && f.Context.Rendering.ShadowResolution == 1024 && f.Context.Rendering.RenderScalePercent == 75 && !f.Context.Rendering.AnisotropicFiltering && f.Context.Rendering.PostProcess is { FastApproximateAntialiasing: false, BloomIntensity: 1 } &&
                f.Context.Rendering.AmbientOcclusion is { Samples: 16 }, "renderer receives effects");
            var saved = saves.Read<GameSettings>("luo.settings.v1")!;
            Check(saved.QualityLevel == 2 && saved.UpscalingMode == 0 && saved.ShadowQuality == 0 && saved.RenderScalePercent == 75 && !saved.AnisotropicFiltering && saved.FastApproximateAntialiasing == false && saved.AmbientOcclusion == true && saved.Bloom == true, "persist effects");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            Check(f.Context.Rendering.Upscaling == SceneUpscalingMode.Linear && f.Context.Rendering.ShadowResolution == 1024 && f.Context.Rendering.RenderScalePercent == 75 && !f.Context.Rendering.AnisotropicFiltering && f.Context.Rendering.PostProcess is { FastApproximateAntialiasing: false, BloomIntensity: 1 } &&
                f.Context.Rendering.AmbientOcclusion is { Samples: 16 }, "reload graphics settings");
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Defaults);
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings);
            Check(f.Context.Rendering.Upscaling == SceneUpscalingMode.Fsr1 && f.Context.Rendering.ShadowResolution == 4096 && f.Context.Rendering.RenderScalePercent == 100 && f.Context.Rendering.AnisotropicFiltering && f.Context.Rendering.PostProcess is { FastApproximateAntialiasing: true, BloomIntensity: 0 } &&
                f.Context.Rendering.AmbientOcclusion == null, "reset graphics to scene");
        }
    }

    private static void DefaultAntialiasingFlow()
    {
        var settings = new GameSettings();
        var plan = new SceneRenderPlan();
        SceneLighting.Apply(new LevelData { Id = LuoGameModule.FirstLevel }, plan);
        var defaults = SceneGraphicsDefaults.Capture(plan);
        Check(settings.MsaaSamples == 0 && MsaaPolicy.RenderSamples(settings, null) == 1,
            "new settings disable MSAA");
        Check(SceneGraphicsSettings.Antialiasing(settings, defaults) == SceneAntialiasingMode.Smaa,
            "first level defaults to SMAA");
        SceneGraphicsSettings.Apply(plan, defaults, settings);
        Check(plan.PostProcess?.Antialiasing == SceneAntialiasingMode.Smaa, "default SMAA reaches renderer");
        settings.AntialiasingMode = SceneAntialiasingMode.Off;
        settings.MsaaSamples = 2;
        SceneGraphicsSettings.Apply(plan, defaults, settings);
        Check(plan.PostProcess?.Antialiasing == SceneAntialiasingMode.Off &&
            MsaaPolicy.RenderSamples(settings, null) == 2, "explicit settings override defaults");
        settings = new GameSettings();
        var authored = new SceneRenderPlan();
        UnityTestEnvironment.Apply(new LevelData { Id = "test.coordinate.start" }, authored);
        var authoredDefaults = SceneGraphicsDefaults.Capture(authored);
        SceneGraphicsSettings.Apply(authored, authoredDefaults, settings);
        Check(authored.PostProcess is { FastApproximateAntialiasing: true, Antialiasing: null } &&
            SceneGraphicsSettings.Antialiasing(settings, authoredDefaults) == SceneAntialiasingMode.Fxaa,
            "authored test scene retains FXAA");
        settings.FastApproximateAntialiasing = false;
        Check(SceneGraphicsSettings.Antialiasing(settings, authoredDefaults) == SceneAntialiasingMode.Off,
            "legacy explicit FXAA off");
    }

    private static void SmaaSettingsFlow()
    {
        var saves = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 2)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "SMAA draft");
            Check(f.Context.Rendering.PostProcess?.Antialiasing != SceneAntialiasingMode.Smaa, "SMAA draft isolated");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply SMAA");
            var saved = saves.Read<GameSettings>("luo.settings.v1")!;
            Check(saved.AntialiasingMode == SceneAntialiasingMode.Smaa && saved.FastApproximateAntialiasing == false &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Smaa, "SMAA persistence");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
            Check(f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Smaa, "reload SMAA");
        var defaults = SceneGraphicsDefaults.Capture(new SceneRenderPlan());
        Check(SceneGraphicsSettings.Antialiasing(new GameSettings { FastApproximateAntialiasing = true }, defaults) ==
            SceneAntialiasingMode.Fxaa, "legacy FXAA");
    }

    private static void TemporalUpscalingSettingsFlow()
    {
        var defaults = SceneGraphicsDefaults.Capture(new SceneRenderPlan());
        var plan = new SceneRenderPlan();
        foreach (var (value, expected) in new[] {
            (0, SceneUpscalingMode.Linear), (1, SceneUpscalingMode.Fsr1),
            (2, SceneUpscalingMode.Temporal), (-1, SceneUpscalingMode.Fsr1), (99, SceneUpscalingMode.Fsr1) })
        {
            SceneGraphicsSettings.Apply(plan, defaults, new GameSettings { UpscalingMode = value });
            Check(plan.Upscaling == expected, "upscaling mode mapping " + value);
        }
        var saves = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsUpscaling) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 2)) && f.Game.ActivateSecondaryMenuFocus(f.Context),
                "temporal draft selection");
            Check(f.Context.Rendering.Upscaling == SceneUpscalingMode.Fsr1 && f.Game.Settings.UpscalingMode == 1,
                "temporal draft remains isolated");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Back) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings), "cancel settings");
            Check(f.Game.Settings.UpscalingMode == 1 && f.Context.Rendering.Upscaling == SceneUpscalingMode.Fsr1,
                "cancel leaves upscaler unchanged");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsUpscaling) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 2)) && f.Game.ActivateSecondaryMenuFocus(f.Context) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)) && f.Game.ActivateSecondaryMenuFocus(f.Context) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply temporal and TAA");
            var saved = saves.Read<GameSettings>("luo.settings.v1")!;
            Check(saved.UpscalingMode == 2 && saved.AntialiasingMode == SceneAntialiasingMode.Taa &&
                f.Context.Rendering.Upscaling == SceneUpscalingMode.Temporal &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Taa, "independent temporal settings saved");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            Check(f.Game.Settings.UpscalingMode == 2 && f.Context.Rendering.Upscaling == SceneUpscalingMode.Temporal &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Taa, "reload temporal settings");
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.AdjustSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsUpscaling, 1) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
                f.Context.Rendering.Upscaling == SceneUpscalingMode.Linear &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Taa, "wrap without changing TAA");
        }
    }

    private static void TaaSettingsFlow()
    {
        var saves = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context), "TAA selection");
            Check(f.Context.Rendering.PostProcess?.Antialiasing != SceneAntialiasingMode.Taa, "TAA draft isolated");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply TAA");
            var saved = saves.Read<GameSettings>("luo.settings.v1")!;
            Check(saved.AntialiasingMode == SceneAntialiasingMode.Taa && saved.FastApproximateAntialiasing == false &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Taa, "TAA persistence");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            Check(f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Taa, "reload TAA");
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.AdjustSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa, 1) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
                f.Context.Rendering.PostProcess?.Antialiasing == SceneAntialiasingMode.Off, "TAA wraps to off");
        }
    }

    private static void TaaPreviewFlow()
    {
        var presentation = new ScreenPresentation { Width = 1280, Height = 720 };
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Context.Presentation = presentation;
        void Draw() { presentation.Reset(); f.Game.Update(f.Context, 0); }
        f.Game.Command(f.Context, "pause");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsFxaa) &&
            f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)) && f.Game.ActivateSecondaryMenuFocus(f.Context),
            "select TAA preview");
        Draw();
        var view = f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!;
        Check(view.ShowTaaComparison && MathF.Abs(view.TaaSplit - TaaPreviewLayout.InitialSplit) < .0001f &&
            f.Context.Rendering.Main.ScreenSprites.Any(s => s.Texture == "Content/UI/TaaPreviewOn.png") &&
            f.Context.Rendering.Main.ScreenSprites.Any(s => s.Texture == "Content/UI/TaaPreviewOff.png" && s.ClipRect != null),
            "TAA comparison sprites and initial split");
        var stage = MenuArtwork.FitStage(presentation.Width, presentation.Height);
        var center = MenuArtwork.StageRect(stage, TaaPreviewLayout.Bounds);
        presentation.PointerClick!(new(center.X + center.Z * .7f, center.Y + center.W * .5f));
        presentation.PointerDrag!(new(1, .5f));
        Draw();
        Check(f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.TaaSplit == TaaPreviewLayout.MaxSplit,
            "comparison drag clamps outside bounds");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 2)) &&
            f.Game.MoveSecondaryMenuFocus(1, true) &&
            f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.Focus.Region == SecondaryMenuRegion.Preview &&
            f.Game.AdjustSecondaryMenuFocus(f.Context, -1), "comparison keyboard focus and adjustment");
        Check(f.Game.MoveSecondaryMenuFocus(1, true) &&
            f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.Focus.Region == SecondaryMenuRegion.Footer,
            "comparison returns to footer");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 3)), "leave comparison");
        Draw();
        Check(!f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.ShowTaaComparison &&
            !f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Preview, 0)), "comparison hidden off row");
    }

    private static void QualityPresetFlow()
    {
        var saves = new MemoryStore();
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsRenderScale, .5f), "scale draft");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsShadowQuality) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 0)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "shadow override");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsAmbientOcclusion) &&
                f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsBloom), "feature overrides");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsQualityPreset) &&
                f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 1)) && f.Game.ActivateSecondaryMenuFocus(f.Context), "balanced preset");
            Check(f.Game.Settings.QualityLevel == 2 && f.Context.Rendering.ShadowResolution == 4096, "quality draft is isolated");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings), "apply quality");
            var saved = saves.Read<GameSettings>("luo.settings.v1")!;
            Check(saved.QualityLevel == 1 && saved.ShadowQuality == null && saved.AmbientOcclusion == null &&
                saved.Bloom == null && saved.RenderScalePercent == 75 && f.Context.Rendering.ShadowResolution == 4096 &&
                f.Context.Rendering.AmbientOcclusion == null, "persist preset and restore its overrides");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic()))
        {
            Check(f.Game.Settings.QualityLevel == 1 && f.Context.Rendering.RenderScalePercent == 75, "reload quality");
            f.Game.Command(f.Context, "pause");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsQualityPreset) &&
                f.Game.BuildSecondaryMenuView((text, size) => text.Length * size)!.Choice!.Options.Count == 3, "reload quality choices");
        }
    }

    private static void SettingsMenuFlow()
    {
        var saves = new MemoryStore();
        using var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic());
        SecondaryMenuView View() => f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2)!;
        void Tab(SettingsMenuTab tab)
        {
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)tab)) &&
                f.Game.ActivateSecondaryMenuFocus(f.Context) && View().Tabs[(int)tab].Active, "tab selection " + tab);
        }
        f.Game.Command(f.Context, "pause");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
        Check(View().Kind == SecondaryMenuKind.Settings && View().Tabs.Count == 6 && View().Tabs[1].Active &&
            View().Rows[0].Item.Enabled, "initial graphics and quality preset");
        Check(!f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsMsaa), "forced MSAA blocked");
        Tab(SettingsMenuTab.Display);
        Check(!View().Rows[0].Item.Enabled, "display requires host");
        Check(f.Game.MoveSecondaryMenuFocus(1) && View().Tabs[1].Active, "tab arrow selection");
        Tab(SettingsMenuTab.Audio);
        var audioRow = View().Rows[0];
        var track = audioRow.TrackBounds!.Value;
        var hit = View().HitTestSlider(new((track.X + track.Z / 2) / 1672, (track.Y + 1) / 941), 1672, 941);
        Check(hit.HasValue && hit.Value.Action == SecondaryMenuAction.SettingsMaster &&
            MathF.Abs(hit.Value.Fraction - .5f) < .001f, "slider hit");
        float originalVolume = f.Game.Settings.MasterVolume;
        Check(f.Game.SetSecondaryMenuSlider(f.Context, hit!.Value.Action, hit.Value.Fraction) &&
            View().Rows[0].Item.Value == "50%" && f.Game.Settings.MasterVolume == originalVolume, "slider draft");
        Check(!f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsMaster, float.NaN) &&
            !f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsSensitivity, .5f), "invalid slider");
        Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 0)) &&
            f.Game.AdjustSecondaryMenuFocus(f.Context, 1) && View().Rows[0].Item.Value == "52%", "slider keyboard");
        Tab(SettingsMenuTab.Controls);
        Check(f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsSensitivity, .5f) &&
            MathF.Abs(float.Parse(View().Rows[0].Item.Value!, System.Globalization.CultureInfo.InvariantCulture) - 1.005f) < .006f,
            "sensitivity slider");
        var mode = View().Rows[1].Item.Value;
        Check(f.Game.AdjustSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsKeyboardLayout, -1) &&
            View().Rows[1].Item.Value != mode, "mode previous");
        string? previousMode = View().Rows[1].Item.Value;
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsKeyboardLayout) &&
            View().Choice?.Options.Count == 3, "mode popup");
        Check(!f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsSensitivity, 0) &&
            f.Game.MoveSecondaryMenuFocus(1), "settings popup traps input");
        f.Game.Command(f.Context, "pause");
        Check(View().Choice == null && View().Rows[1].Item.Value == previousMode, "settings popup cancel");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsKeyboardLayout);
        f.Game.MoveSecondaryMenuFocus(1);
        Check(f.Game.ActivateSecondaryMenuFocus(f.Context) && View().Rows[1].Item.Value != previousMode,
            "settings popup selection");
        Tab(SettingsMenuTab.Interface);
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsLanguage) &&
            View().Title == "Game Settings" && View().Tabs[4].Label == "Interface" && !f.Game.Settings.AtlasEnglish,
            "language draft");
        Check(View().Rows.Count == 7, "approved interface settings rows");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsMovement),
            "movement data draft");
        Tab(SettingsMenuTab.Controls);
        Tab(SettingsMenuTab.Accessibility);
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsHighContrast);
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsReduceMotion);
        Check(View().HighContrast && View().ReducedMotion && !f.Game.Settings.HighContrast, "accessibility draft");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.SettingsOpenAudio);
        Check(View().Tabs[2].Active && View().Rows[0].Item.Value == "52%", "settings tab draft retained");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Back);
        Check(f.Game.Settings.MasterVolume == originalVolume && !f.Game.Settings.AtlasEnglish &&
            f.Context.Overlay.Title == "已暂停", "cancel discards draft");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.GameSettings);
        Tab(SettingsMenuTab.Audio);
        f.Game.SetSecondaryMenuSlider(f.Context, SecondaryMenuAction.SettingsMaster, .25f);
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.ApplySettings) &&
            MathF.Abs(f.Game.Settings.MasterVolume - .25f) < .001f &&
            MathF.Abs(saves.Read<GameSettings>("luo.settings.v1")!.MasterVolume - .25f) < .001f,
            "settings applied and persisted");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Defaults);
        Check(View().Rows[0].Item.Value == "100%" && MathF.Abs(f.Game.Settings.MasterVolume - .25f) < .001f,
            "defaults remain draft");
        f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Back);
        var other = Synthetic(); other.Id = "test.coordinate.checkpoint";
        using var g = new Fixture(() => new BoxTestWorld(), new MemoryStore(), other);
        g.Game.Command(g.Context, "pause");
        g.Game.ActivateSecondaryMenuAction(g.Context, SecondaryMenuAction.GameSettings);
        var graphics = g.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!;
        if (!graphics.Tabs[(int)SettingsMenuTab.Graphics].Active)
        {
            g.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Graphics));
            g.Game.ActivateSecondaryMenuFocus(g.Context);
        }
        Check(g.Game.ActivateSecondaryMenuAction(g.Context, SecondaryMenuAction.SettingsMsaa) &&
            g.Game.MoveSecondaryMenuFocus(-1) && g.Game.ActivateSecondaryMenuFocus(g.Context) &&
            g.Game.ActivateSecondaryMenuAction(g.Context, SecondaryMenuAction.ApplySettings) &&
            g.Game.Settings.MsaaSamples == 2 && g.Context.Rendering.Samples == 2, "MSAA popup apply");
    }

    private static void SecondaryMenuFlow(Func<IPhysicsWorld> create)
    {
        var saves = new MemoryStore();
        using (var f = new Fixture(create, saves, Synthetic()))
        {
            void Click(string text) => f.Context.Overlay.Buttons.Single(b => b.Text == text).Action();
            SecondaryMenuView? View() => f.Game.BuildSecondaryMenuView((s, size) => s.Length * size / 2);
            Check(View() == null, "play should not expose a secondary menu");
            f.Game.Command(f.Context, "pause");
            var view = View()!;
            Check(view.Kind == SecondaryMenuKind.Pause && view.Rows[2].Item.Enabled &&
                view.Preview.Title == GameCatalog.Find("test.coordinate.start")!.NameZh, "pause definition");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 8)) &&
                View()!.Rows[^1].Index == 8 && View()!.ScrollOffset > 0, "keyboard scroll");
            Check(f.Game.MoveSecondaryMenuFocus(1) && View()!.Focus.Index == 0, "row wrap");
            Check(f.Game.MoveSecondaryMenuFocus(1, true) && View()!.Focus.Region == SecondaryMenuRegion.Footer,
                "footer navigation");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Technical) &&
                View()!.Kind == SecondaryMenuKind.Technical &&
                View()!.Preview.Body.Contains(GameCatalog.Find("test.coordinate.start")!.TechnicalNotesZh), "technical page");
            f.Game.Command(f.Context, "pause");
            Check(View()!.Kind == SecondaryMenuKind.Pause, "technical back");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LevelSettings), "level settings action");
            var entryView = View()!;
            Check(entryView.Kind == SecondaryMenuKind.Entry && entryView.Rows.Count == 7 &&
                !entryView.Rows[0].Item.Enabled && entryView.Rows[1].Item.Adjustable &&
                entryView.Footer[^1].Item.Enabled, "entry settings layout");
            Check(f.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 1)) &&
                View()!.Preview.Title == "出生位置", "entry preview focus");
            Check(f.Game.ActivateSecondaryMenuFocus(f.Context) && View()!.Choice?.Options.Count == 2 &&
                View()!.Choice!.Options[0].Checked, "start position popup");
            Check(!f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.EntrySpeed) &&
                f.Game.MoveSecondaryMenuFocus(1) && View()!.Focus == new SecondaryMenuFocus(SecondaryMenuRegion.Choice, 1),
                "popup traps focus");
            f.Game.Command(f.Context, "pause");
            Check(View()!.Choice == null && View()!.Rows[1].Item.Value == "start", "popup cancel");
            f.Game.ActivateSecondaryMenuFocus(f.Context);
            f.Game.MoveSecondaryMenuFocus(1);
            Check(f.Game.ActivateSecondaryMenuFocus(f.Context) && View()!.Choice == null &&
                View()!.Rows[1].Item.Value == "checkpoint-a", "popup select");
            Check(f.Game.AdjustSecondaryMenuFocus(f.Context, 1) &&
                View()!.Rows[1].Item.Value == "start", "start next wrap");
            Check(f.Game.AdjustSecondaryMenuFocus(f.Context, -1) &&
                View()!.Rows[1].Item.Value == "checkpoint-a", "entry previous start");
            var nextRect = View()!.Rows[1].NextBounds!.Value;
            var hit = View()!.HitTestAdjustment(new((nextRect.X + 1) / 1672, (nextRect.Y + 1) / 941), 1672, 941);
            Check(hit == (SecondaryMenuAction.EntryStart, 1) &&
                f.Game.AdjustSecondaryMenuAction(f.Context, hit!.Value.Action, hit.Value.Direction) &&
                View()!.Rows[1].Item.Value == "start", "entry arrow hit and wrap");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.EntrySpeed) &&
                View()!.Rows[3].Item.Value == "关闭", "entry toggle");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Defaults) &&
                View()!.Rows[3].Item.Value == entryView.Rows[3].Item.Value, "entry defaults");
            var speed = f.Context.Overlay.Buttons.Single(b => b.Text.StartsWith("速度显示 "));
            string original = speed.Text;
            speed.Action();
            string changed = f.Context.Overlay.Buttons.Single(b => b.Text.StartsWith("速度显示 ")).Text;
            Check(changed != original, "session draft toggle");
            Click("返回");
            Check(View()!.Kind == SecondaryMenuKind.Pause, "paused settings back");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LevelSettings);
            Check(f.Context.Overlay.Buttons.Any(b => b.Text == original), "cancel must discard draft");
            f.Context.Overlay.Buttons.Single(b => b.Text.StartsWith("速度显示 ")).Action();
            Click("开始");
            Check(f.Requested == "test.coordinate.start", "apply restarts level");
            using var reloaded = new Fixture(create, saves, Synthetic());
            reloaded.Game.Command(reloaded.Context, "pause");
            reloaded.Game.ActivateSecondaryMenuAction(reloaded.Context, SecondaryMenuAction.LevelSettings);
            Check(reloaded.Context.Overlay.Buttons.Any(b => b.Text == changed), "applied session settings survived reload");
        }
        using (var f = new Fixture(create, saves, Synthetic()))
        {
            f.Game.Command(f.Context, "pause");
            Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Chapters) &&
                f.Requested == null && f.Context.Overlay.Title == "返回章节", "chapter confirmation");
            f.Game.Command(f.Context, "pause");
            Check(f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.Kind == SecondaryMenuKind.Pause, "cancel chapters");
            f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Chapters);
            f.Context.Overlay.Buttons.Single(b => b.Text == "确认").Action();
            Check(f.Requested == LuoGameModule.MenuLevel, "chapters unload to menu");
            using var menu = new Fixture(create, saves, new LevelData { Id = LuoGameModule.MenuLevel });
            Check(menu.Game.IsCatalogBrowserOpen && menu.Game.Browser.Selected?.Level.Id == "test.coordinate.start",
                "return to chapters selects current level");
        }
        var noCheckpoint = Synthetic(); noCheckpoint.Id = "test.coordinate.checkpoint";
        using (var f = new Fixture(create, saves, noCheckpoint))
        {
            f.Game.Command(f.Context, "pause");
            Check(!f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.LoadCheckpoint) &&
                !f.Context.Overlay.Buttons.Any(b => b.Text == "读取检查点"), "checkpoint disabled without anchors");
        }
        using (var f = new Fixture(create, saves, Synthetic()))
        {
            for (int i = 0; i < 300 && !f.Game.Finished; i++) f.Step(Move(0, 1));
            var view = f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!;
            Check(f.Game.Finished && view.Kind == SecondaryMenuKind.Results &&
                view.Preview.Body.Contains("尝试：") && view.Preview.Body.Contains("检查点读取：") &&
                view.Footer.Count == 1 && view.Footer[0].Item.Key == "Enter", "result detail and actions");
            f.Game.Command(f.Context, "replay tools");
            Check(f.Context.Overlay.Title == "回放", "results replay tools through command");
            f.Context.Overlay.Buttons.Single(b => b.Text == "返回").Action();
            Check(f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!.Kind == SecondaryMenuKind.Results,
                "results restored after replay tools");
        }
    }

    private static void GameplayCameraHistoryEvents()
    {
        using (var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic()))
        {
            var camera = f.Context.Camera;
            long Revision() => camera.TemporalHistoryRevision;
            Check(Revision() == 0, "initial history");
            f.Game.Command(f.Context, "loadloc");
            Check(Revision() == 0, "failed restore leaves history");
            for (int i = 0; i < 4; i++) f.Step(Move(0, 1));
            Check(Revision() == 0, "continuous movement leaves history");
            f.Game.Command(f.Context, "saveloc");
            f.Game.Command(f.Context, "loadloc");
            Check(Revision() == 1, "location restore resets history");
            f.Game.Command(f.Context, "returnstart");
            Check(Revision() == 2, "return to start resets history");
            f.Game.Command(f.Context, "gravity");
            f.Game.Command(f.Context, "gravity");
            Check(Revision() == 4, "gravity changes reset history");
            f.Game.Command(f.Context, "replay start");
            for (int i = 0; i < 4; i++) f.Step(Move(0, 1));
            f.Game.Command(f.Context, "replay stop");
            f.Game.Command(f.Context, "replay save");
            f.Game.Command(f.Context, "replay play");
            f.Step(Move(0, 0));
            Check(Revision() == 5, "first replay frame resets history");
            f.Step(Move(0, 0));
            Check(Revision() == 5, "continuous replay leaves history");
            f.Game.Command(f.Context, "stopreplay");
            Check(Revision() == 6, "return from replay resets history");
        }
        using (var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic()))
        {
            for (int i = 0; i < 4; i++) f.Step(Move(0, 0));
            f.Game.Command(f.Context, "checkpoint");
            f.Game.Command(f.Context, "loadcheckpoint");
            Check(f.Context.Camera.TemporalHistoryRevision == 1, "checkpoint restore resets history");
            f.Game.Command(f.Context, "loadlevelcheckpoint");
            Check(f.Context.Camera.TemporalHistoryRevision == 2, "level start fallback resets history");
        }
        var level = Synthetic();
        level.Objects.Add(new SceneObject {
            Id = 50, Name = "zone", Role = "teleport", Position = new(0, 1, 0), Visible = false,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.5f, 1, .5f), Sensor = true },
            Properties = new() { ["targetId"] = "51" }
        });
        level.Objects.Add(new SceneObject { Id = 51, Name = "destination", Position = new(4, 0, 0), Visible = false });
        using var zone = new Fixture(() => new BoxTestWorld(), new MemoryStore(), level);
        zone.Step(Move(0, 0));
        Check(zone.Context.Camera.TemporalHistoryRevision == 1 && zone.Game.Player!.Feet.X > 3,
            "successful zone transition resets history");
        zone.Step(Move(0, 0));
        Check(zone.Context.Camera.TemporalHistoryRevision == 1, "no repeated zone reset");
    }

    private static void CatalogWheelRouting()
    {
        using var menu = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel });
        var host = new ScreenPresentation { Width = 1280, Height = 720 };
        menu.Context.Presentation = host;
        void Draw() { host.Reset(); menu.Game.Update(menu.Context, 0); }
        Vector2 Center(Vector4 r)
        {
            var stage = MenuArtwork.StageRect(MenuArtwork.FitStage(host.Width, host.Height), r);
            return new(stage.X + stage.Z / 2, stage.Y + stage.W / 2);
        }
        Check(menu.Game.ActivateHomeMenu(menu.Context, 1), "open catalog");
        Check(menu.Game.SearchCatalog(menu.Context, "0") && menu.Game.Browser.Visible.Count > 10, "scrollable results");
        var browser = menu.Game.Browser;
        browser.SetScroll(CatalogFocusRegion.Levels, 0);
        Draw();
        host.PointerWheel!(Center(CatalogBrowserView.PreviewRect), -120);
        Check(browser.LevelOffset == 0, "preview wheel leaves levels unchanged");
        host.PointerWheel!(Center(CatalogBrowserView.SearchRect), -120);
        Check(browser.LevelOffset == 0, "search wheel leaves levels unchanged");
        host.PointerWheel!(Center(CatalogBrowserView.FooterRect), -120);
        Check(browser.LevelOffset == 0, "footer wheel leaves levels unchanged");
        host.PointerWheel!(Center(CatalogBrowserView.CategoryViewport), -120);
        Check(browser.LevelOffset == 0, "category wheel leaves levels unchanged");
        Check(browser.CategoryOffset > 0, "category wheel scrolls categories");
        host.PointerWheel!(Center(CatalogBrowserView.LevelViewport), -120);
        Check(browser.LevelOffset > 0, "level wheel scrolls levels");
    }

    private static void CatalogKeyboardParity()
    {
        using var menu = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel });
        var host = new ScreenPresentation { Width = 1280, Height = 720 };
        menu.Context.Presentation = host;
        void Draw() { host.Reset(); menu.Game.Update(menu.Context, 0); }
        Check(menu.Game.ActivateHomeMenu(menu.Context, 1), "open catalog");
        Draw();
        var browser = menu.Game.Browser;
        Check(browser.Categories.Count > 1, "catalog has multiple categories");
        Check(browser.Focus(CatalogFocusRegion.Categories, 0), "focus first category");
        string nextCategory = browser.Categories[1].Id;
        Check(host.KeyDown!("Right") && browser.FocusRegion == CatalogFocusRegion.Categories &&
            browser.FocusIndex == 1 && browser.Category?.Id == nextCategory, "right selects next category");
        Draw();
        Check(host.KeyDown!("Left") && browser.FocusRegion == CatalogFocusRegion.Categories &&
            browser.FocusIndex == 0 && browser.Category?.Id == browser.Categories[0].Id, "left selects previous category");
        Draw();
        Check(host.KeyDown!("Tab") && browser.FocusRegion == CatalogFocusRegion.Levels, "tab changes region");
        int levelIndex = browser.FocusIndex;
        Check(host.KeyDown!("Right") && browser.FocusRegion == CatalogFocusRegion.Levels &&
            browser.FocusIndex == levelIndex, "right does not change level region");
        Draw();
        Check(host.KeyDown!("Shift+Tab") && browser.FocusRegion == CatalogFocusRegion.Categories, "reverse tab changes region");
        Draw();
        Check(host.KeyDown!("Down") && browser.FocusRegion == CatalogFocusRegion.Categories &&
            browser.Category?.Id == browser.Categories[1].Id, "down selects next category");
    }

    private static void ScreenPresentationFlow()
    {
        HighContrastPresentationFlow();
        CatalogLabelEllipsisFlow();
        static Vector2 Center(Vector4 rect) => new(rect.X + rect.Z / 2, rect.Y + rect.W / 2);
        var presentation = new ScreenPresentation { Width = 1280, Height = 720,
            MeasureText = (text, size, _, _) => text.Length * size * .6f };
        using (var menu = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            menu.Context.Presentation = presentation;
            void Draw(float dt = 0) { presentation.Reset(); menu.Game.Update(menu.Context, dt); }
            Draw(.3f);
            Check(presentation.Enabled && presentation.MenuVisible, "screen presentation enabled");
            Check(menu.Context.Rendering.Main.ScreenSprites.Any(s => s.Texture == MenuArtwork.ImagePath) &&
                menu.Context.Rendering.Main.ScreenTexts.Count >= MenuArtwork.HomeItemCount, "home artwork and text");
            Check(menu.Game.ActivateHomeMenu(menu.Context, 6), "open quit confirmation");
            Draw();
            Check(menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "确认操作") &&
                menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "取消") &&
                menu.Context.Rendering.Main.ScreenSprites.Any(s => s.Texture == MenuArtwork.ImagePath),
                "confirmation retains the home page behind the modal");
            presentation.PointerClick!(new(10, 10));
            Check(!menu.Exit && presentation.KeyDown!("Enter") && !menu.Exit, "confirmation defaults to cancel");
            Draw();
            Check(menu.Game.ActivateHomeMenu(menu.Context, 5), "open about");
            Draw();
            Check(menu.Game.BuildSecondaryMenuView((s, size) => s.Length * size) is { Kind: SecondaryMenuKind.About, Rows.Count: 2 } &&
                menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "关于游戏") &&
                menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "项目介绍"), "about uses secondary layout");
            Check(menu.Game.ActivateSecondaryMenuAction(menu.Context, SecondaryMenuAction.Back), "about returns to home");
            Draw();
            var stage = MenuArtwork.FitStage(presentation.Width, presentation.Height);
            var row = MenuArtwork.StageRect(stage, menu.Game.HomeMenu.Row(1));
            presentation.PointerClick!(Center(row));
            Draw();
            Check(!menu.Game.Browser.Legacy && menu.Game.Browser.Selected is { Level.Playable: false } selected &&
                selected.Level.Id.StartsWith("render.level.", StringComparison.Ordinal), "original default catalog");
            Check(menu.Context.Rendering.Main.ScreenTexts.Count > 5, "catalog screen text");
            var initialCatalog = menu.Game.BuildCatalogBrowserView((s, size) => s.Length * size)!;
            Check(menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == initialCatalog.SearchPlaceholder &&
                t.FontSize == 25 && Vector4.Distance(t.Color, new(.318547f, .318547f, .318547f, 1)) < .0001f),
                "catalog search placeholder size and color");
            presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect)));
            Check(presentation.TextInput!('0') && menu.Game.Browser.Search == "0", "catalog search input");
            Draw();
            Check(menu.Context.Rendering.Main.ScreenTexts.Any(t => t.Text == "0" && t.FontSize == 27),
                "catalog search input retains its font size");
            Check(presentation.KeyDown!("Back") && menu.Game.Browser.Search == "", "catalog search backspace");
            Check(presentation.TextInput!('a') && presentation.TextInput!('b') &&
                presentation.KeyDown!("Home") && presentation.KeyDown!("Right") && presentation.TextInput!('X') &&
                presentation.KeyDown!("Delete") && menu.Game.Browser.Search == "aX",
                "catalog consecutive input and caret editing");
            string? clipboard = null;
            presentation.WriteClipboardText = s => { clipboard = s; return true; };
            presentation.ReadClipboardText = () => clipboard;
            Check(presentation.KeyDown!("Ctrl+A") && presentation.KeyDown!("Ctrl+C") && clipboard == "aX" &&
                presentation.KeyDown!("Ctrl+X") && menu.Game.Browser.Search == "" &&
                presentation.KeyDown!("Ctrl+V") && menu.Game.Browser.Search == "aX", "catalog clipboard commands");
            Check(presentation.KeyDown!("End") && presentation.KeyDown!("Back") && presentation.KeyDown!("Back") &&
                presentation.TextInput!('\ud83d') && presentation.TextInput!('\ude00') &&
                presentation.KeyDown!("Back") && menu.Game.Browser.Search == "", "catalog Unicode deletion");
            Draw();
            var catalog = menu.Game.BuildCatalogBrowserView((s, size) => s.Length * size)!;
            var toggle = catalog.Footer.Single(f => f.Action == CatalogFooterAction.ToggleSource);
            presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, toggle.Bounds)));
            Draw();
            Check(menu.Game.Browser.Legacy && menu.Game.Browser.Visible.Any(r => r.Level.Playable),
                "legacy catalog reachable through original footer");
            menu.Game.Command(menu.Context, "pause");
            menu.Game.ActivateHomeMenu(menu.Context, 2);
            Draw();
            presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, SecondaryMenuSearch.Bounds)));
            Check(presentation.TextInput!('a') && presentation.TextInput!('b') &&
                presentation.KeyDown!("Back") && presentation.TextInput!('c') &&
                menu.Game.BuildLibraryMenuView((s, size) => s.Length * size)!.Search!.Value == "ac",
                "library consecutive input uses live search");
            menu.Game.Command(menu.Context, "pause");
            menu.Game.ActivateHomeMenu(menu.Context, 4);
            Draw();
            Check(menu.Game.BuildSecondaryMenuView((s, size) => s.Length * size) is { Tabs.Count: > 0 } &&
                menu.Context.Rendering.Main.ScreenTexts.Count > 5, "settings screen");
            var brand = menu.Context.Rendering.Main.ScreenSprites.Single(s => s.Texture == MenuArtwork.BrandPath);
            Check(brand.Uv is null && Vector4.Distance(brand.Color, new(.933107f, .933107f, .911408f, 1)) < .0001f,
                "secondary menu brand uses the paper tint and full texture");
        }
        using (var quit = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            presentation.Reset(); quit.Context.Presentation = presentation;
            quit.Game.Update(quit.Context, 0);
            Check(quit.Game.ActivateHomeMenu(quit.Context, 6), "reopen quit confirmation");
            presentation.Reset(); quit.Game.Update(quit.Context, 0);
            Check(presentation.KeyDown!("Right"), "confirmation changes focus");
            var stage = MenuArtwork.FitStage(presentation.Width, presentation.Height);
            presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, new(830, 453, 280, 60))));
            Check(quit.Exit, "confirmation pointer activates the requested action");
        }
        using (var play = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic()))
        {
            presentation.Reset();
            play.Context.Presentation = presentation;
            play.Game.Update(play.Context, Dt);
            Check(presentation.Enabled && !presentation.MenuVisible &&
                play.Context.Rendering.Main.ScreenTexts.Count > 0, "gameplay HUD");
        }
    }

    private static void HighContrastPresentationFlow()
    {
        static Vector4 Design(Vector4 r) => new(r.X / MenuArtwork.DesignWidth, r.Y / MenuArtwork.DesignHeight,
            r.Z / MenuArtwork.DesignWidth, r.W / MenuArtwork.DesignHeight);
        static float Linear(float c) => MathF.Pow((c + .055f) / 1.055f, 2.4f);
        static void CheckDrawing(Fixture f, bool high, Vector4 body)
        {
            var output = f.Context.Rendering.Main;
            var header = output.ScreenSprites.Single(s => s.Texture == null && s.Rect == Design(SecondaryMenuView.HeaderRule));
            Check(MathF.Abs(header.Color.W - (high ? .65f : .23f)) < .0001f, "contrast header opacity");
            var pos = Design(body);
            var text = output.ScreenTexts.Single(t => t.Layout == SceneScreenTextLayout.Typographic &&
                MathF.Abs(t.Rect.X - pos.X) < .00001f && MathF.Abs(t.Rect.Y - pos.Y) < .00001f);
            var expected = high ? new Vector4(Linear(.97f), Linear(.97f), Linear(.96f), 1) :
                new Vector4(Linear(.78f), Linear(.78f), Linear(.78f), 1);
            Check(Vector4.Distance(text.Color, expected) < .0001f, "contrast preview color");
        }
        static void Draw(Fixture f, ScreenPresentation p)
        {
            p.Reset(); f.Context.Presentation = p; f.Game.Update(f.Context, 0);
        }
        using (var settings = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel }))
        {
            var p = new ScreenPresentation { Width = 1280, Height = 720 };
            Draw(settings, p);
            Check(settings.Game.ActivateHomeMenu(settings.Context, 4), "open settings for contrast");
            Check(settings.Game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Accessibility)) &&
                settings.Game.ActivateSecondaryMenuFocus(settings.Context), "open accessibility tab");
            var states = new[] { false, true, false };
            for (int i = 0; i < states.Length; i++)
            {
                bool high = states[i];
                Draw(settings, p);
                var view = settings.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!;
                Check(view.HighContrast == high, "contrast draft state");
                CheckDrawing(settings, high, view.Preview.BodyClip);
                if (i + 1 < states.Length)
                    Check(settings.Game.ActivateSecondaryMenuAction(settings.Context, SecondaryMenuAction.SettingsHighContrast), "toggle contrast");
            }
        }
        foreach (bool high in new[] { false, true })
        {
            var saves = new MemoryStore();
            saves.Write("luo.settings.v1", new GameSettings { HighContrast = high });
            using var catalog = new Fixture(() => new BoxTestWorld(), saves, new LevelData { Id = LuoGameModule.MenuLevel });
            var p = new ScreenPresentation { Width = 1280, Height = 720 };
            Draw(catalog, p);
            Check(catalog.Game.ActivateHomeMenu(catalog.Context, 1), "open catalog for contrast");
            Draw(catalog, p);
            var view = catalog.Game.BuildCatalogBrowserView((s, size) => s.Length * size)!;
            CheckDrawing(catalog, high, view.Preview.BodyClip);
            var row = view.Levels.First();
            var rule = Design(new(row.Bounds.X, row.Bounds.Y + 47, 550, 1));
            var sprite = catalog.Context.Rendering.Main.ScreenSprites.First(s => s.Texture == null && s.Rect == rule);
            Check(MathF.Abs(sprite.Color.W - (high ? .65f : .025f)) < .0001f, "contrast catalog row opacity");
        }
    }

    private static void CatalogLabelEllipsisFlow()
    {
        var saves = new MemoryStore();
        saves.Write("luo.settings.v1", new GameSettings { AtlasEnglish = true });
        using var menu = new Fixture(() => new BoxTestWorld(), saves, new LevelData { Id = LuoGameModule.MenuLevel });
        var p = new ScreenPresentation { Width = 1280, Height = 720, MeasureText = (s, _, _, _) => s.Length * 80 };
        void Draw() { p.Reset(); menu.Context.Presentation = p; menu.Game.Update(menu.Context, 0); }
        Draw();
        Check(menu.Game.ActivateHomeMenu(menu.Context, 1), "open catalog for label overflow");
        Draw();
        var view = menu.Game.BuildCatalogBrowserView((s, size) => s.Length * size)!;
        foreach (var rows in new[] { view.Categories, view.Levels })
        {
            var row = rows.First(r => r.Label.Length * 80 > r.LabelRect.Z);
            var rect = row.LabelRect;
            var text = menu.Context.Rendering.Main.ScreenTexts.Single(t =>
                MathF.Abs(t.Rect.X - rect.X / MenuArtwork.DesignWidth) < .00001f &&
                MathF.Abs(t.Rect.Y - rect.Y / MenuArtwork.DesignHeight) < .00001f).Text;
            Check(text.EndsWith("…", StringComparison.Ordinal) &&
                row.Label.StartsWith(text[..^1], StringComparison.Ordinal) && text != row.Label,
                "catalog label is shortened for display while retaining its name");
        }
    }

    private static void CatalogSearchBlur()
    {
        var presentation = new ScreenPresentation { Width = 1280, Height = 720 };
        using var menu = new Fixture(() => new BoxTestWorld(), new MemoryStore(), new LevelData { Id = LuoGameModule.MenuLevel });
        menu.Context.Presentation = presentation;
        void Draw() { presentation.Reset(); menu.Game.Update(menu.Context, 0); }
        Draw();
        Check(menu.Game.ActivateHomeMenu(menu.Context, 1), "open catalog");
        Draw();
        var stage = MenuArtwork.FitStage(presentation.Width, presentation.Height);
        static Vector2 Center(Vector4 r) => new(r.X + r.Z / 2, r.Y + r.W / 2);
        presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect)));
        Check(presentation.TextInput!('a') && menu.Game.Browser.Search == "a", "focused search accepts input");
        Draw();
        presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, new Vector4(440, 300, 12, 30))));
        Check(presentation.TextInput?.Invoke('b') == false && menu.Game.Browser.Search == "a", "blank click releases search focus");
        Draw();
        presentation.PointerClick!(Center(MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect)));
        Check(presentation.TextInput!('c') && menu.Game.Browser.Search.Contains('c'), "search can be focused again");
    }

    private static void PauseFooterParity()
    {
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Command(f.Context, "pause");
        var view = f.Game.BuildSecondaryMenuView((s, size) => s.Length * size)!;
        Check(view.Kind == SecondaryMenuKind.Pause && view.Footer.Count == 1 &&
            view.Footer[0].Item is { Action: SecondaryMenuAction.Resume, Key: "ESC", Accent: true },
            "pause footer contains only the original resume action");
        f.Game.Command(f.Context, "runtools");
        Check(f.Context.Overlay.Title == "跑图工具", "run tools remain available through command");
        f.Game.Command(f.Context, "pause");
        Check(f.Game.ActivateSecondaryMenuAction(f.Context, SecondaryMenuAction.Resume) && !f.Context.Paused,
            "resume remains available");
    }

    // Models the Unity non-convex penetration blind spot while retaining Jolt
    // overlap, pose and sweep queries for the actual static triangle mesh.
    private sealed class MeshBlindWorld(bool blind = true) : IPhysicsWorld
    {
        private readonly NativePhysicsWorld inner = new();
        public IReadOnlyList<PhysicsHit> NativeOverlap(Vector3 center, Vector3 half) =>
            inner.OverlapBox(center, half, Quaternion.Identity);
        public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) => inner.SetLayerCollisionMatrix(masks);
        public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) =>
            inner.AddBody(spec, position, rotation, scale, entity);
        public void Remove(uint body) => inner.Remove(body);
        public void SetPose(uint body, Vector3 position, Quaternion rotation) => inner.SetPose(body, position, rotation);
        public BodyPose GetPose(uint body) => inner.GetPose(body);
        public void SetVelocity(uint body, Vector3 velocity) => inner.SetVelocity(body, velocity);
        public Vector3 GetVelocity(uint body) => inner.GetVelocity(body);
        public void SetGravity(Vector3 gravity) => inner.SetGravity(gravity);
        public void Step(float dt) => inner.Step(dt);
        public PhysicsHit? Raycast(Vector3 origin, Vector3 delta, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            inner.Raycast(origin, delta, mask, ignore, sensors);
        public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 delta,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            inner.SweepBox(center, half, rotation, delta, mask, ignore, sensors);
        public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 delta,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            inner.SweepBoxAll(center, half, rotation, delta, mask, ignore, sensors);
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) =>
            inner.OverlapBox(center, half, rotation, mask, ignore, sensors)
                .Select(h => blind && h.Entity == 77 ? h with { Penetration = 0 } : h).ToArray();
        public void Dispose() => inner.Dispose();
    }

    private static void MovementMeshShallowContact()
    {
        foreach (int sign in new[] { 1, -1 })
        {
            using var world = new NativePhysicsWorld();
            var collider = new ColliderSpec
            {
                Kind = ShapeKind.Mesh, Motion = MotionKind.Static,
                MeshVertices = [new(0, -2, -2), new(0, 2, -2), new(0, 2, 2), new(0, -2, 2)],
                MeshIndices = [0, 1, 2, 0, 2, 3]
            };
            var mesh = new SceneObject { Id = 77, Collider = collider };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, new[] { mesh });
            if (sign < 0) player.SetGravity(-1);
            for (int i = 0; i < 127; i++) player.Step(new InputState(), Dt);
            Vector3 before = player.Feet;
            mesh.Position = before + player.Up * (player.Height * .5f) + Vector3.UnitX * .003f;
            world.AddBody(collider, mesh.Position, Quaternion.Identity, Vector3.One, mesh.Id);
            Box(world, before + player.Up * (.006f - .2f), new(2, .2f, 2), 78);
            var overlaps = world.OverlapBox(before + player.Up * (player.Height * .5f),
                new(SourcePlayer.Radius - .001f, player.Height * .5f - .001f, SourcePlayer.Radius - .001f), Quaternion.Identity);
            float floorDepth = overlaps.Single(h => h.Entity == 78).Penetration;
            Check(floorDepth > .001f && floorDepth < .011f, "shallow floor setup");
            player.Step(new InputState(), Dt);
            float dx = player.Feet.X - before.X;
            Console.WriteLine($"  gravity={sign} floorDepth={floorDepth:F4} dx={dx:F4}");
            Check(dx > .25f, "shallow floor must allow back-face shell recovery");
        }
    }

    private static void MovementMeshNativeRecovery()
    {
        foreach (int sign in new[] { 1, -1 })
        foreach (bool backface in new[] { true, false })
        {
            using var world = new MeshBlindWorld(false);
            var collider = new ColliderSpec
            {
                Kind = ShapeKind.Mesh, Motion = MotionKind.Static,
                MeshVertices = [new(0, -2, -2), new(0, 2, -2), new(0, 2, 2), new(0, -2, 2)],
                MeshIndices = backface ? [0, 1, 2, 0, 2, 3] : [0, 2, 1, 0, 3, 2]
            };
            var mesh = new SceneObject { Id = 77, Collider = collider };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, new[] { mesh });
            if (sign < 0) player.SetGravity(-1);
            for (int i = 0; i < 127; i++) player.Step(new InputState(), Dt);
            Vector3 before = player.Feet;
            mesh.Position = before + player.Up * (player.Height * .5f) + Vector3.UnitX * .003f;
            world.AddBody(collider, mesh.Position, Quaternion.Identity, Vector3.One, mesh.Id);
            player.Step(new InputState(), Dt);
            float dx = player.Feet.X - before.X;
            Console.WriteLine($"  native gravity={sign} backface={backface} dx={dx:F4}");
            Check(backface ? dx > .25f : dx < -.25f, "native mesh facing recovery direction");
        }
    }

    private static void MovementMeshShellRecovery()
    {
        foreach (int sign in new[] { 1, -1 })
        foreach (float angle in new[] { 0f, MathF.PI * .25f, MathF.PI * .5f, MathF.PI })
        foreach (var (enabled, offset, blocked) in new[]
        {
            (false, .003f, false), (true, .003f, false), (true, .3f, false), (true, .003f, true)
        })
        {
            using var world = new MeshBlindWorld();
            var collider = new ColliderSpec
            {
                Kind = ShapeKind.Mesh, Motion = MotionKind.Static, Center = new(.2f, 0, 0),
                MeshVertices = [new(0, -2, -2), new(0, 2, -2), new(0, 2, 2), new(0, -2, 2)],
                MeshIndices = [0, 1, 2, 0, 2, 3]
            };
            var mesh = new SceneObject { Id = 77, Collider = collider, Scale = new(2, 1.5f, .75f) };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer,
                enabled ? new[] { mesh } : Array.Empty<SceneObject>());
            if (sign < 0) player.SetGravity(-1);
            for (int i = 0; i < 127; i++) player.Step(new InputState(), Dt);
            Vector3 before = player.Feet;
            Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
            Vector3 normal = Vector3.Transform(Vector3.UnitX, rotation);
            Vector3 hullCenter = before + player.Up * (player.Height * .5f);
            Vector3 center = hullCenter + normal * offset;
            mesh.Position = center - Vector3.Transform(collider.Center * mesh.Scale, rotation);
            mesh.Rotation = rotation;
            world.AddBody(collider, mesh.Position, rotation, mesh.Scale, mesh.Id);
            if (blocked)
            {
                if (MathF.Abs(normal.X) > .01f) Box(world, hullCenter + Vector3.UnitX * MathF.Sign(normal.X) * .5f, new(.08f), 78);
                if (MathF.Abs(normal.Z) > .01f) Box(world, hullCenter + Vector3.UnitZ * MathF.Sign(normal.Z) * .5f, new(.08f), 79);
            }
            var contacts = world.OverlapBox(before + player.Up * (player.Height * .5f),
                new(SourcePlayer.Radius - .001f, player.Height * .5f - .001f, SourcePlayer.Radius - .001f), Quaternion.Identity);
            Check(contacts.Any(h => h.Entity == 77), "mesh overlap setup");
            if (sign == 1 && angle == 0 && enabled && offset == .003f && !blocked)
            {
                var raw = world.NativeOverlap(hullCenter,
                    new(SourcePlayer.Radius - .001f, player.Height * .5f - .001f, SourcePlayer.Radius - .001f))
                    .Single(h => h.Entity == 77);
                Console.WriteLine($"  native mesh penetration={raw.Penetration:F6} normal={raw.Normal}");
            }
            player.Step(new InputState(), Dt);
            float displacement = Vector3.Dot(player.Feet - before, normal);
            bool expectRecovery = enabled && offset < .1f && !blocked;
            Check(expectRecovery ? displacement > .18f : MathF.Abs(displacement) < .001f,
                $"shell recovery sign={sign} angle={angle} enabled={enabled} offset={offset} blocked={blocked} displacement={displacement}");
            Console.WriteLine($"  gravity={sign} angle={angle:F3} enabled={enabled} offset={offset:F3} blocked={blocked} displacement={displacement:F4}");
        }
    }

    private static void GroundClassificationOrder()
    {
        foreach (int sign in new[] { 1, -1 })
        {
            using var world = new BoxTestWorld();
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            if (sign < 0) p.SetGravity(-1);
            for (int i = 0; i < 127; i++) p.Step(new InputState(), Dt);
            Check(!p.Grounded, "ground classification setup");
            Vector3 feet = p.Feet;
            uint solid = Box(world, feet + p.Up * (p.Height * .5f), new(20, 20, 20), 83);
            Box(world, feet - p.Up * .2f, new(2, .2f, 2), 84);
            int sweeps = 0;
            world.SweepOverride = (_, _, _) => { sweeps++; return null; };
            p.Step(new InputState(), Dt);
            Check(sweeps == 0 && !p.Grounded && p.Feet == feet,
                $"blocked command classified ground, gravity={sign}, sweeps={sweeps}");
            world.Remove(solid);
            p.Step(new InputState(), Dt);
            Check(sweeps > 0 && p.Grounded, $"clear command did not classify ground, gravity={sign}");
        }
    }

    private static void PreMoveStuckRecovery(Func<IPhysicsWorld> create)
    {
        static SourcePlayer AtCheck(IPhysicsWorld world, int sign)
        {
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            if (sign < 0) p.SetGravity(-1);
            for (int i = 0; i < 127; i++) p.Step(new InputState(), Dt);
            Check(p.Tick == 127, "check cadence setup");
            p.SetVelocity(Vector3.UnitX);
            return p;
        }
        foreach (int sign in new[] { 1, -1 })
        {
            using (var world = create())
            {
                var p = AtCheck(world, sign);
                uint solid = Box(world, p.Feet + p.Up * (p.Height * .5f), new(20, 20, 20), 80);
                Box(world, p.Feet - p.Up * .2f, new(2, .2f, 2), 82);
                p.SetVelocity(Vector3.UnitX - p.Up);
                Vector3 feet = p.Feet, velocity = p.Velocity;
                Check(!p.IsClear(feet, sign), "deep embed setup");
                p.Step(Move(0, 1), Dt);
                Check(Vector3.Distance(p.Feet, feet) < 1e-5f && Vector3.Distance(p.Velocity, velocity) < 1e-5f,
                    $"deep block gravity={sign} delta={p.Feet - feet} velocity={p.Velocity}");
                for (int i = 0; i < 6; i++)
                {
                    p.Step(Move(0, 1), Dt);
                    Check(Vector3.Distance(p.Feet, feet) < 1e-5f && Vector3.Distance(p.Velocity, velocity) < 1e-5f,
                        $"retry moved before 0.05s, tick={p.Tick}");
                }
                world.Remove(solid);
                p.Step(Move(0, 1), Dt);
                Check(Vector3.Distance(p.Feet, feet) > .001f, "clear hull did not resume");
            }
            using (var world = create())
            {
                var p = AtCheck(world, sign);
                Vector3 feet = p.Feet;
                Box(world, feet + new Vector3(SourcePlayer.Radius + .05f, 0, 0) + p.Up * (p.Height * .5f),
                    new(.1f, 2, 2), 81);
                Check(!p.IsClear(feet, sign), "shallow embed setup");
                p.Step(new InputState(), Dt);
                Check(p.IsClear(p.Feet, sign) && p.Feet.X < feet.X - .04f, "shallow embed did not separate");
            }
        }
    }

    private static void DisplacementStuck(Func<IPhysicsWorld> create)
    {
        foreach (var mode in new[] { MovementMode.Vanilla, MovementMode.SimpleKz, MovementMode.KzTimer })
        foreach (int sign in new[] { 1, -1 })
        foreach (bool blocked in new[] { false, true })
        {
            using var world = create();
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            if (sign < 0) p.SetGravity(-1);
            p.Step(new InputState { Crouch = true }, Dt);
            Check(p.Crouched, "air duck setup");
            p.SetVelocity(Vector3.UnitX);
            p.Step(new InputState(), Dt);
            Check(!p.Crouched, "air unduck setup");
            if (blocked)
            {
                Vector3 obstruction = p.Feet + p.Up * ((SourcePlayer.StandingHeight + SourcePlayer.CrouchingHeight) * .5f);
                Box(world, obstruction, new(.5f, .03f, .5f), 70);
                Check(!p.IsClear(p.Feet, sign) && p.IsClear(p.Feet, sign, true), "obstruction setup");
            }
            p.SetVelocity(Vector3.UnitX * 4);
            // Hold the pose while checking the pre-movement velocity restoration.
            p.SetFrozen(true);
            p.Step(new InputState(), Dt);
            float expected = blocked && mode != MovementMode.Vanilla ? 1 : 4;
            Check(MathF.Abs(p.Velocity.X - expected) < .01f,
                $"mode={mode} gravity={sign} blocked={blocked} velocity={p.Velocity.X}");
            if (blocked && mode != MovementMode.Vanilla) Check(p.Crouched, "blocked unduck did not retain crouch");
        }
    }

    private static void VanillaStamina(Func<IPhysicsWorld> create)
    {
        foreach (var mode in new[] { MovementMode.Vanilla, MovementMode.SimpleKz, MovementMode.KzTimer })
        {
            using var world = create();
            Floor(world);
            Box(world, new(0, 2.25f, 0), new(2, .1f, 2), 2);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            p.Step(Move(0, 0), Dt);
            Check(p.Grounded, "stamina fixture grounded");
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            float first = Vector3.Dot(p.Velocity, p.Up) * SourcePlayer.HuPerUnit;
            float firstStamina = p.Stamina;
            float jumpCost = .08f * 301.993377f;
            Check(MathF.Abs(p.Stamina - (mode == MovementMode.Vanilla ? jumpCost : 0)) < .001f,
                $"{mode} first jump stamina {p.Stamina}");
            int ticks = 0;
            while (!p.Grounded && ticks++ < 128) p.Step(Move(0, 0), Dt);
            Check(p.Grounded && ticks < 128, "low jump landed");
            float recovered = mode == MovementMode.Vanilla ? MathF.Max(0, p.Stamina - 60 * Dt) : 0;
            p.Step(Move(0, 0, jump: true, held: true), Dt);
            float second = Vector3.Dot(p.Velocity, p.Up) * SourcePlayer.HuPerUnit;
            Console.WriteLine($"  {mode} first={first:F4} HU/s stamina={firstStamina:F4} low-jump ticks={ticks} second={second:F4} HU/s stamina={p.Stamina:F4}");
            Check(p.JumpCount == 2 && first > 290, $"{mode} jump count and speed");
            if (mode == MovementMode.Vanilla)
            {
                Check(second < first * .96f && second > first * .7f,
                    $"Vanilla low jump first={first} second={second} ticks={ticks}");
                float expected = 301.993377f * (1 - recovered / 100) - 800 * Dt;
                Check(MathF.Abs(second - expected) < .02f &&
                    MathF.Abs(p.Stamina - MathF.Min(80, recovered + jumpCost)) < .001f,
                    $"Vanilla second jump speed={second} expected={expected} stamina={p.Stamina}");
            }
            else Check(MathF.Abs(second - first) < .01f, $"{mode} stamina must remain disabled");
            p.SetMode(mode == MovementMode.Vanilla ? MovementMode.KzTimer : MovementMode.Vanilla);
            Check(p.Stamina == 0, "mode change clears stamina");
        }
        using var fallWorld = create();
        Floor(fallWorld);
        var falling = new SourcePlayer(fallWorld, new(0, .095f, 0), Quaternion.Identity, MovementMode.Vanilla);
        falling.SetVelocity(-Vector3.UnitY * (400 * SourcePlayer.UnitPerHu));
        falling.Step(Move(0, 0), Dt);
        Check(falling.Grounded && MathF.Abs(falling.Stamina - .05f * (400 + 400 * Dt)) < .02f,
            $"landing grounded={falling.Grounded} feet={falling.Feet} velocity={falling.Velocity} stamina={falling.Stamina}");
        float landed = falling.Stamina;
        falling.Step(Move(0, 0), Dt);
        Check(MathF.Abs(falling.Stamina - MathF.Max(0, landed - 60 * Dt)) < .001f, "stamina recovery per tick");
        falling.SetVelocity(Vector3.UnitZ * (400 * SourcePlayer.UnitPerHu));
        falling.Step(Move(0, 1), Dt);
        float speedScale = 1 - falling.Stamina / 100;
        Console.WriteLine($"  landing stamina={landed:F4} recovered speed={falling.HorizontalSpeedHu:F4} HU/s scale={speedScale * speedScale:F6}");
        Check(MathF.Abs(falling.HorizontalSpeedHu - 250 * speedScale * speedScale) < .02f,
            $"stamina ground speed {falling.HorizontalSpeedHu} scale={speedScale}");
        falling.Reset(Vector3.Zero, Quaternion.Identity);
        Check(falling.Stamina == 0, "reset clears stamina");
    }

    private static void WaterWishCommands(Func<IPhysicsWorld> create)
    {
        using var world = create();
        var water = new SceneObject
        {
            Id = 41, Role = "water", Position = Vector3.Zero,
            Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(8, 1, 8), Sensor = true }
        };
        world.AddBody(water.Collider, water.Position, Quaternion.Identity, Vector3.One, water.Id);
        const float unit = SourcePlayer.UnitPerHu;
        foreach (var (axis, sprint, duck, initial) in new[]
        {
            (.1f, false, false, 0f), (1f, false, false, 0f), (1f, true, false, 0f),
            (.1f, false, true, 0f), (1f, true, false, 180f)
        })
        {
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.Vanilla, [water]);
            p.SetVelocity(Vector3.UnitZ * (initial * unit));
            p.Step(new InputState { Move = new(0, axis), Sprint = sprint, Crouch = duck }, Dt);
            Check(p.Water == WaterLevel.Waist, "water command fixture");
            float velocity = initial * (1 - 5.2f * Dt);
            float duckScale = 1 - .66f * p.DuckAmount;
            float max = 250 * duckScale;
            if (!duck && sprint && velocity < 250 * .52f + 25) max *= .52f;
            float command = MathF.Min(axis * 450 * (duck ? duckScale : 1), max);
            float wish = command * .8f;
            float expected = velocity + MathF.Max(0, MathF.Min(10 * wish * Dt, wish - velocity));
            Check(MathF.Abs(p.Velocity.Z * SourcePlayer.HuPerUnit - expected) < .002f,
                $"axis={axis} sprint={sprint} duck={duck} initial={initial} actual={p.Velocity.Z * SourcePlayer.HuPerUnit} expected={expected}");
        }
    }

    private static void WaterCrouchBoost(Func<IPhysicsWorld> create)
    {
        static SceneObject Water(uint id, Vector3 half) => new()
        {
            Id = id, Role = "water", Position = Vector3.Zero,
            Collider = new() { Kind = ShapeKind.Box, HalfExtents = half, Sensor = true }
        };
        static float FirstDuck(Func<IPhysicsWorld> create, MovementMode mode, int sign, Vector3 waterHalf)
        {
            using var world = create();
            var water = Water(41, waterHalf);
            world.AddBody(water.Collider!, water.Position, Quaternion.Identity, Vector3.One, water.Id);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode, [water]);
            if (sign < 0) p.SetGravity(-1);
            Vector3 start = p.Feet, up = p.Up;
            p.Step(new InputState { Crouch = true }, Dt);
            float first = Vector3.Dot(p.Feet - start, up) * SourcePlayer.HuPerUnit;
            start = p.Feet;
            p.SetVelocity(Vector3.Zero);
            p.Step(new InputState { Crouch = true }, Dt);
            float held = Vector3.Dot(p.Feet - start, up) * SourcePlayer.HuPerUnit;
            Check(MathF.Abs(held) < 1, $"held duck repeated boost: {held} HU");
            return first;
        }
        foreach (int sign in new[] { 1, -1 })
        {
            float vanilla = FirstDuck(create, MovementMode.Vanilla, sign, new(8, 4, 8));
            foreach (var mode in new[] { MovementMode.SimpleKz, MovementMode.KzTimer })
            {
                float boost = FirstDuck(create, mode, sign, new(8, 4, 8)) - vanilla;
                Check(MathF.Abs(boost - 9) < .15f, $"mode={mode} gravity={sign} boost={boost} HU");
                float shallow = FirstDuck(create, mode, sign, new(8, .05f, 8)) -
                    FirstDuck(create, MovementMode.Vanilla, sign, new(8, .05f, 8));
                Check(MathF.Abs(shallow) < .15f, $"shallow water boost={shallow} HU");
            }
        }
        using var groundedWorld = create();
        Floor(groundedWorld);
        var wet = Water(42, new(8, 4, 8));
        groundedWorld.AddBody(wet.Collider!, wet.Position, Quaternion.Identity, Vector3.One, wet.Id);
        var grounded = new SourcePlayer(groundedWorld, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [wet]);
        grounded.Step(new(), Dt);
        Check(grounded.Grounded, "ground fixture");
        grounded.Step(new InputState { Crouch = true }, Dt);
        Check(grounded.Feet.Y < SourcePlayer.UnitPerHu, "grounded water duck boosted");
    }

    private static void LadderEdgeGrab(Func<IPhysicsWorld> create)
    {
        var cases = new[]
        {
            (Walked: true, Jumped: false, Velocity: new Vector3(1, -.1f, 1), Grab: true),
            (Walked: false, Jumped: false, Velocity: new Vector3(1, -.1f, 1), Grab: false),
            (Walked: true, Jumped: true, Velocity: new Vector3(1, -.1f, 1), Grab: false),
            (Walked: true, Jumped: false, Velocity: new Vector3(1, .1f, 1), Grab: false),
            (Walked: true, Jumped: false, Velocity: new Vector3(1, -1, 1), Grab: false),
            (Walked: true, Jumped: false, Velocity: new Vector3(0, -.1f, 1), Grab: false)
        };
        foreach (var mode in new[] { MovementMode.Vanilla, MovementMode.SimpleKz, MovementMode.KzTimer })
        foreach (var c in cases)
        {
            using var world = create();
            uint floor = Box(world, new(0, -.2f, 0), new(2, .2f, 2), 1);
            var ladder = new SceneObject { Id = 42, Role = "ladder", Position = new(-.5f, 1, -.4f),
                Collider = new() { Kind = ShapeKind.Box, HalfExtents = new(.1f, 1, 1) } };
            Box(world, ladder.Position, ladder.Collider.HalfExtents, ladder.Id);
            var p = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode, [ladder]);
            if (c.Walked)
            {
                p.Step(Move(0, 0), Dt);
                Check(p.Grounded, "initial ground contact");
                if (c.Jumped) { p.Step(Move(0, 0, true, true), Dt); Check(p.JumpCount == 1, "initial jump"); }
            }
            // Detach from the fixture floor while preserving the movement history.
            p.SetNoclip(true); p.SetNoclip(false);
            world.Remove(floor);
            p.SetVelocity(c.Velocity);
            p.Step(Move(0, 1), Dt);
            Check(p.OnLadder == c.Grab, $"mode={mode} case={c} onLadder={p.OnLadder} feet={p.Feet}");
            if (c.Grab) Check(p.LadderNormal.X > .99f, $"edge contact normal={p.LadderNormal}");
        }
    }

    private static void OutOfWorldCameraHistory(Func<IPhysicsWorld> create)
    {
        using var f = new Fixture(create, new MemoryStore(), Synthetic());
        long initial = f.Context.Camera.TemporalHistoryRevision;
        f.Game.FixedUpdate(f.Context, Move(0, 0), Dt);
        Check(f.Context.Camera.TemporalHistoryRevision == initial, "continuous movement reset history");
        f.Game.Player!.RestorePose(new(10001, 0, 0), Quaternion.Identity, Vector3.Zero);
        f.Game.FixedUpdate(f.Context, Move(0, 0), Dt);
        Check(f.Game.Player!.Feet.LengthSquared() < 1, "out-of-world return did not reach spawn");
        Check(f.Context.Camera.TemporalHistoryRevision == initial + 1, "return did not reset history exactly once");
        f.Game.FixedUpdate(f.Context, Move(0, 0), Dt);
        Check(f.Context.Camera.TemporalHistoryRevision == initial + 1, "history reset repeated on next tick");
    }

    private static void HudTimerPresentationContract()
    {
        Check(PlayerHud.FormatHudTimer(RunState.Running, 62.125f, true, true) == "Time: 01:02.125", "running timer format");
        Check(PlayerHud.FormatHudTimer(RunState.Paused, 62.125f, false, true) == "Time: 01:02.12 (PAUSED)", "paused timer format");
        Check(PlayerHud.FormatHudTimer(RunState.Finished, 62.125f, false, true) == "Time: 01:02.12 (FINISHED)", "finished timer format");
        Check(PlayerHud.FormatHudTimer(RunState.Stopped, 0, false, true) == "Time: Stopped" &&
            PlayerHud.FormatHudTimer(RunState.Stopped, 0, false, false) == "", "stopped timer format");
        var data = new GokzHudData(true, true, false, false, RunState.Running, 62.125f,
            0, 0, true, false, false, SpeedIndicator.Normal, default, .5f, null, null, PreciseTimer: true);
        static Vector2 Measure(string s, float size) => new(s.Length * size * .5f, size);
        var visible = HudScreenPresentation.Build(data, 1280, 720, Measure);
        Check(visible.Texts.Count(t => t.Text == "Time: 01:02.125") == 1, "positioned timer visible once");
        var hidden = HudScreenPresentation.Build(data with { Timer = false }, 1280, 720, Measure);
        Check(!hidden.Texts.Any(t => t.Text.StartsWith("Time: ", StringComparison.Ordinal)), "positioned timer hidden");
        using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
        f.Game.Update(f.Context, 0);
        Check(f.Context.HudLines.Count(t => t.StartsWith("Time: ", StringComparison.Ordinal)) == 1, "text HUD timer visible once");
        var screen = f.Game.BuildHudScreen(f.Context, 1280, 720, Measure);
        Check(screen.Texts.Count(t => t.Text.StartsWith("Time: ", StringComparison.Ordinal)) == 1, "game screen timer visible once");
        f.Game.Settings.ShowCenterPanel = false;
        f.Game.Update(f.Context, 0);
        Check(!f.Context.HudLines.Any(t => t.StartsWith("Time: ", StringComparison.Ordinal)) &&
            !f.Game.BuildHudScreen(f.Context, 1280, 720, Measure).Texts.Any(t => t.Text.StartsWith("Time: ", StringComparison.Ordinal)),
            "center panel hides timer in both HUD paths");
    }

    private static void CheckpointAudioSettingsTest()
    {
        foreach (var (enabled, volume, expected) in new (bool, float, float)[]
            { (false, 1, 0), (true, 0, 0), (true, .25f, .25f), (true, 2, 1) })
        {
            var saves = new MemoryStore();
            saves.Write("luo.settings.v1", new GameSettings { CheckpointSounds = enabled, CheckpointVolume = volume });
            var audio = new RecordingAudio();
            using var f = new Fixture(() => new BoxTestWorld(), saves, Synthetic(), audio);
            for (int i = 0; i < 100 && f.Game.Progress.Level("test.coordinate.start").Checkpoint == null; i++)
                f.Step(Move(0, 1));
            Check(f.Game.Progress.Level("test.coordinate.start").Checkpoint != null, "checkpoint not saved");
            Check(audio.Plays == (expected > 0 ? 1 : 0), "checkpoint play count");
            if (expected > 0) Check(audio.LastVolume == expected, "checkpoint volume");
            Console.WriteLine($"  enabled={enabled} volume={volume} plays={audio.Plays} actual={audio.LastVolume}");
        }
    }

    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--menu-key-geometry")
        {
            Run("menu key geometry", MenuKeyGeometrySuite.Run);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length > 0 && (args[0] == "--audio-pause-native"
            ? args.Length != 2 || string.IsNullOrWhiteSpace(args[1])
            : args.Length != 1 || !args[0].StartsWith("--", StringComparison.Ordinal)))
        {
            Console.Error.WriteLine("Invalid test arguments. Supply one test flag, or --audio-pause-native <root>.");
            return 2;
        }
        if (args.Length == 1 && args[0] == "--level-saved-location-jolt")
        {
            Run("Jolt level spawn and checkpoint saved locations", () => ProgressPolicyWithWorld(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--level-saved-location")
        {
            Run("level spawn and checkpoint saved locations", ProgressPolicyTest);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--checkpoint-audio-settings")
        {
            Run("checkpoint audio settings", CheckpointAudioSettingsTest);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--landing-audio")
        {
            Run("boxes landing audio", () => LandingAudioTest(() => new BoxTestWorld()));
            Run("Jolt landing audio", () => LandingAudioTest(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--menu-about")
        {
            Run("menu about and confirmation navigation", MenuConfirmationTest);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--checkpoint-menu-feedback")
        {
            Run("boxes checkpoint menu feedback", () => CheckpointMenuFeedback(() => new BoxTestWorld()));
            Run("Jolt checkpoint menu feedback", () => CheckpointMenuFeedback(() => new NativePhysicsWorld()));
            Run("GOKZ command feedback", GokzCommandFeedbackFlow);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--checkpoint-paused-hud-keys")
        {
            Run("boxes checkpoint paused HUD keys", () => CheckpointPausedHudKeys(() => new BoxTestWorld()));
            Run("Jolt checkpoint paused HUD keys", () => CheckpointPausedHudKeys(() => new NativePhysicsWorld()));
            Run("boxes checkpoint panel", () => CheckpointMenuFlow(() => new BoxTestWorld()));
            Run("Jolt checkpoint panel", () => CheckpointMenuFlow(() => new NativePhysicsWorld()));
            Run("HUD screen and font", HudScreenFlow);
            Run("HUD commands and profiles", HudCommandFlow);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--movement-mesh-contacts")
        {
            Run("mesh recovery with shallow floor contact", MovementMeshShallowContact);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--movement-mesh-native")
        {
            Run("native mesh facing recovery", MovementMeshNativeRecovery);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--movement-mesh-shell")
        {
            Run("movement mesh shell recovery", MovementMeshShellRecovery);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--ground-classification-order")
        {
            Run("ground classification after pre-move stuck check", GroundClassificationOrder);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--pre-move-stuck-recovery")
        {
            Run("boxes pre-move stuck recovery", () => PreMoveStuckRecovery(() => new BoxTestWorld()));
            Run("Jolt pre-move stuck recovery", () => PreMoveStuckRecovery(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--displacement-stuck")
        {
            Run("boxes GOKZ displacement stuck", () => DisplacementStuck(() => new BoxTestWorld()));
            Run("Jolt GOKZ displacement stuck", () => DisplacementStuck(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--settings-remaining-options")
        {
            Run("remaining settings options", SettingsRemainingOptions);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--settings-audio-ui")
        {
            Run("UI audio settings", SettingsAudioUi);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--screenshot-binding")
        {
            Run("screenshot binding and conflict", ScreenshotBindingFlow);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--settings-bindings-entry")
        {
            Run("complete bindings entry and draft", SettingsBindingsEntry);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--settings-slider-drag")
        {
            Run("settings slider drag", SettingsSliderDrag);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--movement-settings-toggle")
        {
            Run("movement settings preserve strafe details", MovementSettingsToggle);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--audio-unavailable-flow")
        {
            Run("unavailable audio menu and subtitle fallback", UnavailableAudioFlow);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--wrapped-prestrafe-yaw")
        {
            Run("boxes wrapped prestrafe yaw", () => WrappedPrestrafeYawTest(() => new BoxTestWorld()));
            Run("Jolt wrapped prestrafe yaw", () => WrappedPrestrafeYawTest(() => new NativePhysicsWorld()));
            Run("look sensitivity movement sampling", LookSensitivityMovementTest);
            return failed == 0 ? 0 : 1;
        }

        if (args.Length == 1 && args[0] == "--vanilla-stamina")
        {
            Run("boxes Vanilla stamina", () => VanillaStamina(() => new BoxTestWorld()));
            Run("Jolt Vanilla stamina", () => VanillaStamina(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--water-wish-commands")
        {
            Run("boxes Source water wish commands", () => WaterWishCommands(() => new BoxTestWorld()));
            Run("Jolt Source water wish commands", () => WaterWishCommands(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--water-crouch-boost")
        {
            Run("boxes Source water crouch boost", () => WaterCrouchBoost(() => new BoxTestWorld()));
            Run("Jolt Source water crouch boost", () => WaterCrouchBoost(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--ladder-edge-grab")
        {
            Run("boxes Source ladder edge grab", () => LadderEdgeGrab(() => new BoxTestWorld()));
            Run("Jolt Source ladder edge grab", () => LadderEdgeGrab(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--out-of-world-camera-history")
        {
            Run("boxes out-of-world camera history", () => OutOfWorldCameraHistory(() => new BoxTestWorld()));
            Run("Jolt out-of-world camera history", () => OutOfWorldCameraHistory(() => new NativePhysicsWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 1 && args[0] == "--hud-timer-contract")
        {
            Run("HUD timer formatting and presentation", HudTimerPresentationContract);
            return failed == 0 ? 0 : 1;
        }
        if (args.Length == 2 && args[0] == "--audio-pause-native")
        {
            Run("native gameplay and UI audio pause", () => AudioPauseNativeFlow(args[1]));
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--audio-pause-flow"))
        {
            Run("boxes audio cue pause and resume", () => AudioPauseCueFlow(() => new BoxTestWorld()));
            Run("Jolt audio cue pause and resume", () => AudioPauseCueFlow(() => new NativePhysicsWorld()));
            Run("boxes dialogue voice pause and resume", () => AudioPauseDialogueFlow(() => new BoxTestWorld()));
            Run("Jolt dialogue voice pause and resume", () => AudioPauseDialogueFlow(() => new NativePhysicsWorld()));
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--movement-core"))
        {
            MovementSuite("boxes", () => new BoxTestWorld());
            MovementSuite("Jolt", () => new NativePhysicsWorld());
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--post-move-depenetration"))
        {
            MovementPostMoveSuite.Run(Run, "boxes", () => new BoxTestWorld());
            MovementPostMoveSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--display-deadline"))
        {
            DisplaySettingsSuite.Run(Run);
            Run("display host deadline confirmation and save flow", DisplayDeadlineFlowTest);
            Run("display settings menu preview", DisplayMenuFlowTest);
            Run("display preview restored on shutdown", DisplayShutdownTest);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--paint-profile"))
        {
            UnityGokzProfileImportSuite.Run(Run);
            PaintSuite.Run(Run);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--paint-regression"))
        {
            PaintSuite.Run(Run);
            PaintFlowSuite("boxes", () => new BoxTestWorld());
            PaintFlowSuite("Jolt", () => new NativePhysicsWorld());
            PaintHeldBindingSuite("boxes", () => new BoxTestWorld());
            PaintHeldBindingSuite("Jolt", () => new NativePhysicsWorld());
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--view-yaw"))
        {
            PlayerCameraSettingsSuite.Run(Run, "boxes", () => new BoxTestWorld());
            PlayerCameraSettingsSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            JumpStatsSuite.Run(Run);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--surface-factors"))
        {
            SourceSurfaceSuite.Run(Run, "boxes", () => new BoxTestWorld());
            SourceSurfaceSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            ModeSuite("boxes", () => new BoxTestWorld());
            ModeSuite("Jolt", () => new NativePhysicsWorld());
            MovementGeometrySuite.Run(Run, "boxes", () => new BoxTestWorld());
            MovementGeometrySuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            EnvironmentSuite("boxes", () => new BoxTestWorld());
            EnvironmentSuite("Jolt", () => new NativePhysicsWorld());
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--paint-raycast-layers"))
        {
            PaintSuite.Layers("boxes", () => new BoxTestWorld(), Run);
            PaintSuite.Layers("Jolt", () => new NativePhysicsWorld(), Run);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--pause-footer-parity"))
        {
            Run("pause footer parity", PauseFooterParity);
            Run("pause, technical, settings and results", () => SecondaryMenuFlow(() => new BoxTestWorld()));
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--catalog-search-blur"))
        {
            Run("catalog search blur", CatalogSearchBlur);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--player-collision-layers"))
        {
            MovementSuite("boxes", () => new BoxTestWorld());
            PortalTraversalSuite("boxes", () => new BoxTestWorld());
            MovementSuite("Jolt", () => new NativePhysicsWorld());
            PortalTraversalSuite("Jolt", () => new NativePhysicsWorld());
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--gameplay-camera-history"))
        {
            Run("gameplay camera history events", GameplayCameraHistoryEvents);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--catalog-wheel-routing"))
        {
            Run("catalog wheel routing", CatalogWheelRouting);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--catalog-keyboard-parity"))
        {
            Run("catalog keyboard parity", CatalogKeyboardParity);
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--catalog-browser-smoke"))
        {
            Run("catalog browser actions and return", CatalogBrowserFlowTest);
            Run("catalog screen presentation", ScreenPresentationFlow);
            MenuTextEditorSuite.Run(Run);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--graphics-settings-smoke"))
        {
            Run("graphics settings and scene overrides", GraphicsSettingsFlow);
            Run("quality preset draft and persistence", QualityPresetFlow);
            Run("SMAA settings and persistence", SmaaSettingsFlow);
            Run("TAA settings and persistence", TaaSettingsFlow);
            Run("temporal upscaling settings and persistence", TemporalUpscalingSettingsFlow);
            Run("TAA comparison preview", TaaPreviewFlow);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--host-contract-smoke"))
        {
            Run("rebound pause and paused input routing", PausedControlFlow);
            Run("level load failure recovery", LoadRecoveryFlow);
            Run("game load failure menu and retry", LoadFailureMenuFlow);
            Run("portal demo from LUO chapter menu", PortalLabFromMenuFlow);
            Run("first level from LUO chapter menu", FirstLevelMenuFlow);
            Run("self dialogue state and layout", SelfDialogueStateTest);
            Run("self dialogue host flow", () => SelfDialogueFlow(() => new BoxTestWorld()));
            Run("display settings menu preview and persistence", DisplayMenuFlowTest);
            Run("display preview restored on shutdown", DisplayShutdownTest);
            Run("settings tabs and drafts", SettingsMenuFlow);
            Run("audio settings and command", AudioSettingsFlow);
            Run("controls settings and navigation", ControlsSettingsFlow);
            Run("shortcut menu draft and reset", BindingMenuFlowTest);
            Run("player bindings runtime persistence", PlayerBindingRuntimeTest);
            PlayerControlSuite.Run(Run);
            UnityBindingOverridesSuite.Run(Run);
            Run("graphics settings and scene overrides", GraphicsSettingsFlow);
            Run("quality preset draft and persistence", QualityPresetFlow);
            Run("SMAA settings and persistence", SmaaSettingsFlow);
            Run("TAA settings and persistence", TaaSettingsFlow);
            Run("temporal upscaling settings and persistence", TemporalUpscalingSettingsFlow);
            Run("TAA comparison preview", TaaPreviewFlow);
            Run("diagnostic and HUD settings", DiagnosticSettingsFlow);
            Run("screen presentation flow", ScreenPresentationFlow);
            Run("catalog browser flow", CatalogBrowserFlowTest);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        if (args.Contains("--probe-load-failure")) return ProbeLevelLoadFailure();
        MovementSlidePlaneSuite.Run(Run);
        SourceSurfaceSuite.Run(Run, "boxes", () => new BoxTestWorld());
        MovementWheelSuite.Run(Run, "boxes", () => new BoxTestWorld());
        JumpStatsSuite.Run(Run);
        RecordSuite.Run(Run);
        AtlasSuite.Run(Run);
        PaintSuite.Run(Run);
        SubtitleSuite.Run(Run);
        PlayerHudSuite.Run(Run);
        ScreenshotSuite.Run(Run);
        Run("screenshot input during play and pause", ScreenshotInputFlow);
        HudScreenSuite.Run(Run);
        Run("game HUD screen state and speed font persistence", HudScreenFlow);
        Run("GOKZ command feedback timing and visibility", GokzCommandFeedbackFlow);
        Run("boxes HUD state and timer visibility", () => HudFlowTest(() => new BoxTestWorld()));
        Run("boxes GOKZ command aliases and prefixes", () => GokzCommandFlow(() => new BoxTestWorld()));
        Run("boxes checkpoint panel and number keys", () => CheckpointMenuFlow(() => new BoxTestWorld()));
        Run("checkpoint panel restrictions", CheckpointMenuRestrictions);
        Run("GOKZ HUD commands and scene profiles", HudCommandFlow);
        UnitySettingsImportSuite.Run(Run);
        UnityGokzProfileImportSuite.Run(Run);
        Run("Unity GOKZ profile preview and persistence", GokzProfileImportFlow);
        UnityBindingOverridesSuite.Run(Run);
        UnityReplayImportSuite.Run(Run);
        UnityProgressImportSuite.Run(Run);
        UnityAtlasImportSuite.Run(Run);
        Run("Unity atlas import preview and persistence", UnityAtlasImportFlow);
        Run("boxes Unity progress import preview, retry and checkpoint", () => UnityProgressImportFlow(() => new BoxTestWorld()));
        Run("Unity settings import preview and persistence", UnitySettingsImportFlow);
        Run("Unity binding import preview and persistence", UnityBindingImportFlow);
        Run("disk save recovery across sessions", DiskSaveRecoveryTest);
        Run("save recovery preserves original data", SaveRecoveryTest);
        Run("source progress, autosave and continuation", ProgressPolicyTest);
        Run("source MSAA overrides and global settings", MsaaSettingsTest);
        Run("settings draft, cancellation and write recovery", SettingsDraftTest);
        Run("audio settings, master mix and persistence", AudioSettingsTest);
        Run("checkpoint audio settings", CheckpointAudioSettingsTest);
        Run("boxes audio cue pause and resume", () => AudioPauseCueFlow(() => new BoxTestWorld()));
        Run("boxes dialogue voice pause and resume", () => AudioPauseDialogueFlow(() => new BoxTestWorld()));
        Run("catalog search and favorite persistence", CatalogFavoritesTest);
        Run("rebound pause and paused input routing", PausedControlFlow);
        Run("next playable level and final menu", CatalogNextFlow);
        Run("level entry settings, spawn and session lifetime", EntrySettingsTest);
        Run("shortcut settings, conflicts and persistence", ShortcutSettingsTest);
        Run("global language settings and persistence", LanguageSettingsTest);
        Run("look sensitivity settings and persistence", LookSensitivityTest);
        Run("gravity view roll, input and camera", GravityViewTest);
        Run("look sensitivity movement sampling", LookSensitivityMovementTest);
        Run("scene player profiles and local messages", ProfileFlowTest);
        Run("subtitle HUD pause and settings", () =>
        {
            using var f = new Fixture(() => new BoxTestWorld(), new MemoryStore(), Synthetic());
            f.Game.PlaySubtitledCue(f.Context, "Audio/notification.wav", [new(0, "first"), new(1, "second"), new(2, "")]);
            f.Game.Update(f.Context, .5f);
            Check(f.Context.HudLines.Contains("first"), "initial subtitle");
            f.Game.Command(f.Context, "pause"); f.Game.Update(f.Context, 5);
            Check(!f.Context.HudLines.Contains("first") && f.Game.Subtitles.Elapsed == .5, "pause hides and freezes");
            f.Game.Command(f.Context, "pause"); f.Game.Update(f.Context, .5f);
            Check(f.Context.HudLines.Contains("second"), "resume");
            f.Game.Command(f.Context, "pause");
            f.Context.Overlay.Buttons.Single(b => b.Text == "游戏设置").Action();
            f.Context.Overlay.Buttons.Single(b => b.Text == "字幕 开").Action();
            f.Context.Overlay.Buttons.Single(b => b.Text == "应用更改").Action();
            Check(f.Game.Subtitles.Current == "" && !f.Game.Settings.ShowSubtitles, "disable clears");
        });
        PaintFlowSuite("boxes", () => new BoxTestWorld());
        PaintHeldBindingSuite("boxes", () => new BoxTestWorld());
        Run("menu about and confirmation navigation", MenuConfirmationTest);
        Run("atlas and level records menu persistence", AtlasFlowTest);
        RunClockSuite.Run(Run);
        RaceDiagnosticsSuite.Run(Run);
        RaceDiagnosticsFlowSuite("boxes", () => new BoxTestWorld());
        RecordFlowSuite("boxes", () => new BoxTestWorld());
        JumpFlowSuite("boxes", () => new BoxTestWorld());
        Run("KZTimer prestrafe source branches", KzTimerPrestrafeTest);
        Run("KZTimer slope fix source branches", KzTimerSlopeFixTest);
        Run("portal transform and aperture", PortalTest);
        Run("portal recursive view plan and cleanup", PortalViewTest);
        Run("portal scene validation", PortalValidationTest);
        Run("scene character visual lifecycle", SceneCharacterVisualsTest);
        PortalTraversalSuite("boxes", () => new BoxTestWorld());
        Run("screen presentation flow", ScreenPresentationFlow);
        Run("menu artwork and design layout", MenuArtworkTest);
        Run("home menu focus, layout and input", HomeMenuPresentationTest);
        CatalogBrowserSuite.Run(Run);
        SecondaryMenuSuite.Run(Run);
        MenuTextEditorSuite.Run(Run);
        LibraryMenuSuite.Run(Run);
        PlayerControlSuite.Run(Run);
        DisplaySettingsSuite.Run(Run);
        Run("display settings menu preview, rollback and persistence", DisplayMenuFlowTest);
        Run("display preview restored on shutdown", DisplayShutdownTest);
        Run("library menu navigation and persistence", LibraryMenuFlowTest);
        Run("shortcut menu draft, selection and reset", BindingMenuFlowTest);
        Run("player binding menu persistence and runtime input", PlayerBindingRuntimeTest);
        Run("box pause, technical, settings and results", () => SecondaryMenuFlow(() => new BoxTestWorld()));
        Run("settings tabs, sliders, drafts and persistence", SettingsMenuFlow);
        Run("audio settings and command", AudioSettingsFlow);
        Run("controls settings and navigation", ControlsSettingsFlow);
        Run("graphics settings and scene overrides", GraphicsSettingsFlow);
        Run("quality preset draft and persistence", QualityPresetFlow);
        Run("SMAA settings and persistence", SmaaSettingsFlow);
        Run("TAA settings and persistence", TaaSettingsFlow);
        Run("temporal upscaling settings and persistence", TemporalUpscalingSettingsFlow);
        Run("TAA comparison preview", TaaPreviewFlow);
        Run("diagnostic and HUD settings", DiagnosticSettingsFlow);
        Run("catalog browser actions and return", CatalogBrowserFlowTest);
        Run("home accessibility settings and persistence", HomeAccessibilityTest);
        Run("Unity test-scene environment and probe data", UnityEnvironmentTest);
        Run("scene lighting and menu clear color", SceneLightingTest);
        Run("export data and catalog", ExportTest);
        MovementSuite("boxes", () => new BoxTestWorld());
        MovementPostMoveSuite.Run(Run, "boxes", () => new BoxTestWorld());
        MovementGeometrySuite.Run(Run, "boxes", () => new BoxTestWorld());
        Run("replay clip validation", ReplayValidationTest);
        ManualReplaySuite("boxes", () => new BoxTestWorld());
        UnityReplayImportFlow("boxes", () => new BoxTestWorld());
        FlowSuite("boxes", () => new BoxTestWorld());
        EnvironmentSuite("boxes", () => new BoxTestWorld());
        ModeSuite("boxes", () => new BoxTestWorld());
        ZoneSuite("boxes", () => new BoxTestWorld());
        if (args.Contains("--native"))
        {
            Run("Jolt pause, technical, settings and results", () => SecondaryMenuFlow(() => new NativePhysicsWorld()));
            Run("Jolt HUD state and timer visibility", () => HudFlowTest(() => new NativePhysicsWorld()));
            Run("Jolt GOKZ command aliases and prefixes", () => GokzCommandFlow(() => new NativePhysicsWorld()));
            Run("Jolt checkpoint panel and number keys", () => CheckpointMenuFlow(() => new NativePhysicsWorld()));
            Run("Jolt Unity progress import preview, retry and checkpoint", () => UnityProgressImportFlow(() => new NativePhysicsWorld()));
            SourceSurfaceSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            MovementSuite("Jolt", () => new NativePhysicsWorld());
            Run("Jolt audio cue pause and resume", () => AudioPauseCueFlow(() => new NativePhysicsWorld()));
            Run("Jolt dialogue voice pause and resume", () => AudioPauseDialogueFlow(() => new NativePhysicsWorld()));
            MovementPostMoveSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            MovementGeometrySuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            JumpFlowSuite("Jolt", () => new NativePhysicsWorld());
            RecordFlowSuite("Jolt", () => new NativePhysicsWorld());
            RaceDiagnosticsFlowSuite("Jolt", () => new NativePhysicsWorld());
            PaintFlowSuite("Jolt", () => new NativePhysicsWorld());
            PaintHeldBindingSuite("Jolt", () => new NativePhysicsWorld());
            PortalTraversalSuite("Jolt", () => new NativePhysicsWorld());
            Run("Jolt angled portal remote contact", AngledPortalTest);
            Run("Jolt rotating platform carry", RotatingPlatformTest);
            Run("Jolt KZTimer slope landing", NativeSlopeLandingTest);
            MovementGeometrySuite.RunSlopes(Run, () => new NativePhysicsWorld());
            MovementWheelSuite.Run(Run, "Jolt", () => new NativePhysicsWorld());
            ManualReplaySuite("Jolt", () => new NativePhysicsWorld());
            UnityReplayImportFlow("Jolt", () => new NativePhysicsWorld());
            FlowSuite("Jolt", () => new NativePhysicsWorld());
            EnvironmentSuite("Jolt", () => new NativePhysicsWorld());
            ModeSuite("Jolt", () => new NativePhysicsWorld());
            ZoneSuite("Jolt", () => new NativePhysicsWorld());
            Run("Jolt exported checkpoint entry route", EntrySceneTest);
            Run("Jolt exported Test_A route", RealSceneTest);
            Run("Jolt level load failure recovery", LoadRecoveryFlow);
            Run("Jolt host A to C and menu, three rounds", HostFlowTest);
            Run("Jolt portal lab host flow", PortalLabHostTest);
            Run("Jolt portal lab remote character", PortalLabCharacterTest);
            Run("Jolt first level menu and collision", FirstLevelMenuFlow);
            Run("Jolt self dialogue flow", () => SelfDialogueFlow(() => new NativePhysicsWorld()));
            Run("Jolt disk checkpoint across sessions", DiskResumeTest);
        }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}

public sealed class LoadRecoveryModule : IGameModule
{
    public static readonly List<string> Shutdowns = new();
    public static int Steps;
    public void Initialize(GameContext context)
    {
        if (context.Level.Id == "bad")
        {
            context.RequestLevel("unwanted");
            context.RequestExit();
            throw new InvalidOperationException("Deliberate initialization failure");
        }
    }
    public void FixedUpdate(GameContext context, InputState input, float dt) => Steps++;
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) => Shutdowns.Add(context.Level.Id);
}
