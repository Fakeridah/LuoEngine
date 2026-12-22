using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using LUO.Game.Movement;

// D33 per-tick differential evidence.
//
// Authoritative reference: CS:GO cstrike15_src-master engine/cmodel.cpp:1511
// CM_ClipBoxToBrush. Unity runtime is not available in this environment, so the
// oracle is a faithful C# transcription of that C++ routine (same plane-expansion,
// enter/leave clipping and DIST_EPSILON), pinned by the source SHA-256 recorded in
// the evidence manifest. It executes against the exact same brush planes built by
// SourceBrushWorld from the scenario SceneObjects, so any divergence is a defect
// in the LuoEngine port, not a geometry mismatch.
//
// Four scenarios are required by FIRST_VERSION_SCOPE.md F2: corner, thin wall,
// slope, step. For each we record, per tick, position / velocity / grounded /
// hit normal / ground body for the real SourcePlayer (brush trace active), and
// independently compare every hull sweep against the CSGO oracle.

internal static class Differential
{
    // CSGO: DIST_EPSILON = 0.03125 HU (public/coordsize.h:35).
    // SourceBrushWorld works in world units; HuPerUnit is the same conversion.
    private const float DistEpsilonHu = 0.03125f;
    private static readonly float UnitPerHu = SourcePlayer.UnitPerHu;

    private sealed record TickRow(int Tick, float[] Feet, float[] Velocity, bool Grounded,
        float[] HitNormal, uint GroundBody, float HitFraction);
    private sealed record SweepRow(string Kind, float[] Start, float[] Delta, float[] Half,
        float OracleFraction, float PortFraction, float OracleNormalDot, uint PortBody, bool Pass);
    private sealed record Scenario(string Name, string Geometry, List<SweepRow> Sweeps, List<TickRow> Ticks,
        int SweepFailures, float MaxFractionError, float MinNormalDot);
    private sealed record Manifest(string GeneratedAt, string CmodelSha256, string CmodelPath,
        string SourceBrushWorldSha256, string PortDescription, List<Scenario> Scenarios,
        int TotalSweepFailures, bool AllPass);

    private static float[] A(Vector3 v) => [v.X, v.Y, v.Z];
    private static Vector3 V(float[] a) => new(a[0], a[1], a[2]);

    // Verbatim transcription of CM_ClipBoxToBrush<false> (box sweep over a brush),
    // cstrike15_src-master/engine/cmodel.cpp:1511-1674. Returns the entering
    // fraction and the lead plane normal; fraction < 0 means no hit.
    private static bool ClipBoxToBrush(Vector3 start, Vector3 extents, Vector3 end,
        IReadOnlyList<SourcePlane> planes, out float fraction, out Vector3 normal)
    {
        fraction = 1f;
        normal = Vector3.Zero;
        float enterfrac = -2f; // NEVER_UPDATED sentinel (cookiejar); any real hit is > -1
        float leavefrac = 1f;
        bool startout = false;
        SourcePlane? lead = null;

        foreach (var side in planes)
        {
            Vector3 planeNormal = side.Normal;
            // dist = plane->dist + DotProductAbs(planeNormal, extents)
            float dist = side.Distance +
                MathF.Abs(planeNormal.X) * extents.X +
                MathF.Abs(planeNormal.Y) * extents.Y +
                MathF.Abs(planeNormal.Z) * extents.Z;

            float d1 = Vector3.Dot(start, planeNormal) - dist;
            float d2 = Vector3.Dot(end, planeNormal) - dist;

            if (d1 > 0f)
            {
                startout = true;
                if (d2 > 0f) return false; // entirely in front
            }
            else
            {
                if (d2 <= 0f) continue; // entirely behind
            }

            if (d1 > d2)
            {   // enter
                float f = d1 - DistEpsilonHu * UnitPerHu;
                if (f < 0f) f = 0f;
                f /= (d1 - d2);
                if (f > enterfrac) { enterfrac = f; lead = side; }
            }
            else
            {   // leave
                float f = (d1 + DistEpsilonHu * UnitPerHu) / (d1 - d2);
                if (f < leavefrac) leavefrac = f;
            }
        }

        if (!startout) return false; // started inside; SourceBrushWorld defers to recovery
        if (enterfrac < leavefrac && enterfrac > -1f && enterfrac < 1f && lead is not null)
        {
            fraction = MathF.Max(0f, enterfrac);
            normal = lead.Value.Normal;
            return true;
        }
        return false;
    }

    private static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s));
    }

    // Marker interface: scenarios expose their brushes and the live player.
    private sealed class Case
    {
        public required string Name;
        public required string Geometry;
        public required SourceBrushWorld World;
        public required SourcePlayer Player;
        public required Func<int, InputState> Input;
        public required int Ticks;
        public required List<(Vector3 Start, Vector3 Delta, Vector3 Half)> Sweeps;
    }

    private static PhysicsHit? GroundSweep(SourceBrushWorld world, Vector3 feet, float height, float radius)
    {
        // Lift the hull a few HU so it starts clear of the support plane, then
        // sweep down far enough to re-contact it. A hull starting exactly on the
        // face is "inside" the expanded brush and CM_ClipBoxToBrush correctly
        // reports no entry — so measure from just above instead.
        Vector3 center = feet + Vector3.UnitY * (height * 0.5f + 4f * UnitPerHu);
        Vector3 half = new(radius, height * 0.5f, radius);
        var hits = world.SweepBoxAll(center, half, -Vector3.UnitY * (12f * UnitPerHu), uint.MaxValue, 0);
        foreach (var h in hits)
            if (Vector3.Dot(h.Normal, Vector3.UnitY) >= 0.7f) return h;
        return hits.Count > 0 ? hits[0] : null;
    }

    public static void Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var cases = new List<Case>();
        uint bod = 0;
        uint NextBody() => ++bod;

        SceneObject Box(uint id, Vector3 pos, Vector3 half, uint layer = 0) => new()
        {
            Id = id, Name = "box", Layer = (int)layer, Position = pos,
            Rotation = Quaternion.Identity, Scale = Vector3.One,
            Collider = new ColliderSpec { Kind = ShapeKind.Box, Motion = MotionKind.Static,
                Layer = layer, HalfExtents = half }
        };

        // 1. Corner: two walls meeting at the origin; sweeps hit the nearer plane.
        //    A floor box (top y=0) keeps the player grounded for the per-tick trace.
        {
            var floor = Box(7, new(0, -0.5f, 0), new(12, 0.5f, 12));
            var a = Box(1, new(2, 0, 0), new(0.25f, 4, 4));
            var b = Box(2, new(0, 0, 2), new(4, 4, 0.25f));
            var objs = new[] { floor, a, b };
            var map = new Dictionary<uint, uint> { [7] = NextBody(), [1] = NextBody(), [2] = NextBody() };
            var world = SourceBrushWorld.Create(objs, 0, null, map);
            var player = new SourcePlayer(new NullPhysics(), Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, objs, entityBodies: map);
            cases.Add(new Case
            {
                Name = "corner", Geometry = "floor top y=0 + two static boxes meeting at origin (x=1.75 and z=1.75 faces)",
                World = world, Player = player, Ticks = 96,
                Input = t => new InputState { Move = new(1, 1) },
                Sweeps =
                [
                    (new(0,0,0), new(6,0,6), new(.2f)),
                    (new(0,0,0), new(6,0,0), new(.2f)),
                    (new(0,0,0), new(0,0,6), new(.2f)),
                    (new(-3,0,0), new(8,0,2), new(.2f)),
                    (new(0,0,-3), new(2,0,8), new(.2f))
                ]
            });
        }

        // 2. Thin wall: 2 HU-thick wall; sweep must stop at the face, not tunnel.
        {
            var floor = Box(8, new(0, -0.5f, 0), new(12, 0.5f, 12));
            var wall = Box(3, new(2, 0, 0), new(0.019f, 4, 4)); // ~2 HU half-thickness in world units
            var objs = new[] { floor, wall };
            var map = new Dictionary<uint, uint> { [8] = NextBody(), [3] = NextBody() };
            var world = SourceBrushWorld.Create(objs, 0, null, map);
            var player = new SourcePlayer(new NullPhysics(), Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, objs, entityBodies: map);
            cases.Add(new Case
            {
                Name = "thin-wall", Geometry = "floor top y=0 + thin static box at x=2 (half-thickness 0.019 world units)",
                World = world, Player = player, Ticks = 96,
                Input = t => new InputState { Move = new(1, 0) },
                Sweeps =
                [
                    (new(0,0,0), new(6,0,0), new(.2f)),
                    (new(1.5f,0,0), new(3,0,0), new(.2f)),
                    (new(0,0,0), new(12,0,0), new(.01f)) // fast, small hull
                ]
            });
        }

        // 3. Slope: a rotated box ramp; sweep normal must reflect the ramp plane.
        {
            var ramp = new SceneObject
            {
                Id = 4, Name = "ramp", Layer = 0,
                Position = new(0, 0, 0),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.5f),
                Scale = Vector3.One,
                Collider = new ColliderSpec { Kind = ShapeKind.Box, Motion = MotionKind.Static,
                    Layer = 0, HalfExtents = new(4, 0.2f, 4) }
            };
            var map = new Dictionary<uint, uint> { [4] = NextBody() };
            var world = SourceBrushWorld.Create([ramp], 0, null, map);
            var player = new SourcePlayer(new NullPhysics(), new(0, 2.5f, 0), Quaternion.Identity,
                MovementMode.KzTimer, [ramp], entityBodies: map);
            cases.Add(new Case
            {
                Name = "slope", Geometry = "static box ramp rotated -0.5 rad about X (half-extents 4x0.2x4)",
                World = world, Player = player, Ticks = 96,
                Input = t => new InputState { Move = new(0, 1) },
                Sweeps =
                [
                    (new(0,3,0), new(0,-6,0), new(.2f)),
                    (new(0,3,2), new(0,-6,0), new(.2f)),
                    (new(0,3,-2), new(0,-6,0), new(.2f)),
                    (new(0,1,3), new(0,0,-6), new(.2f))
                ]
            });
        }

        // 4. Step: two stacked boxes; upward hull sweep hits the step top plane.
        {
            var lower = Box(5, new(0, -0.5f, 0), new(4, 0.5f, 4));
            var upper = Box(6, new(3, 0f, 0), new(1, 1f, 4));
            var map = new Dictionary<uint, uint> { [5] = NextBody(), [6] = NextBody() };
            var world = SourceBrushWorld.Create([lower, upper], 0, null, map);
            var player = new SourcePlayer(new NullPhysics(), new(0, 0, 0), Quaternion.Identity,
                MovementMode.KzTimer, [lower, upper], entityBodies: map);
            cases.Add(new Case
            {
                Name = "step", Geometry = "floor box top y=0 plus raised step box top y=1 at x=3",
                World = world, Player = player, Ticks = 96,
                Input = t => new InputState { Move = new(1, 0) },
                Sweeps =
                [
                    (new(0,2,0), new(0,-6,0), new(.2f)),
                    (new(3,2,0), new(0,-6,0), new(.2f)),
                    (new(0,0.2f,0), new(6,0,0), new(.2f)),
                    (new(0,2,0), new(6,0,0), new(.2f))
                ]
            });
        }

        var results = new List<Scenario>();
        int totalFail = 0;
        foreach (var c in cases)
        {
            var sweeps = new List<SweepRow>();
            int fail = 0;
            float maxErr = 0f, minDot = 1f;

            // Sweep-level differential against the CSGO oracle, over each brush.
            foreach (var (start, delta, half) in c.Sweeps)
            {
                float bestOracle = 1f, bestPort = 1f;
                Vector3 oracleNormal = Vector3.Zero, portNormal = Vector3.Zero;
                uint portBody = 0;
                foreach (var brush in c.World.Brushes)
                {
                    if (ClipBoxToBrush(start, half, start + delta, brush.Planes, out float of, out Vector3 on) && of < bestOracle)
                    { bestOracle = of; oracleNormal = on; }
                }
                var hits = c.World.SweepBoxAll(start, half, delta, uint.MaxValue, 0);
                if (hits.Count > 0)
                { bestPort = hits[0].Fraction; portNormal = hits[0].Normal; portBody = hits[0].Body; }

                bool oracleHit = bestOracle < 1f, portHit = bestPort < 1f;
                float err = MathF.Abs(bestOracle - bestPort);
                float dot = oracleHit && portHit ? Vector3.Dot(oracleNormal, portNormal) : (oracleHit == portHit ? 1f : 0f);
                bool pass = oracleHit == portHit && err <= 0.01f && dot >= 0.999f;
                if (!pass) fail++;
                maxErr = MathF.Max(maxErr, err);
                minDot = MathF.Min(minDot, dot);
                sweeps.Add(new SweepRow("box-hull", A(start), A(delta), A(half),
                    bestOracle, bestPort, dot, portBody, pass));
            }

            // Per-tick record of the real player (brush trace active).
            var ticks = new List<TickRow>();
            for (int t = 1; t <= c.Ticks; t++)
            {
                c.Player.Step(c.Input(t), SourcePlayer.TickInterval);
                var g = GroundSweep(c.World, c.Player.Feet, SourcePlayer.StandingHeight, SourcePlayer.Radius);
                ticks.Add(new TickRow((int)c.Player.Tick, A(c.Player.Feet), A(c.Player.Velocity),
                    c.Player.Grounded,
                    g is { } h ? A(h.Normal) : A(Vector3.Zero),
                    c.Player.GroundBody,
                    g is { } g2 ? g2.Fraction : 1f));
            }

            totalFail += fail;
            results.Add(new Scenario(c.Name, c.Geometry, sweeps, ticks, fail, maxErr, minDot));
        }

        var manifest = new Manifest(
            DateTimeOffset.UtcNow.ToString("O"),
            Sha256(@"D:\Unity\LUO\ThirdParty\cstrike15_src-master\engine\cmodel.cpp"),
            "cstrike15_src-master/engine/cmodel.cpp:1511 CM_ClipBoxToBrush<false>",
            Sha256(@"D:\Unity\LuoEngine\Games\LUO\Movement\SourceBrushWorld.cs"),
            "LuoEngine SourceBrushWorld (D33 port) vs CSGO CM_ClipBoxToBrush oracle, identical planes",
            results, totalFail, totalFail == 0);

        string json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outDir, "differential.json"), json);

        Console.WriteLine($"[DIFF] scenarios={results.Count} sweepFailures={totalFail} allPass={manifest.AllPass}");
        foreach (var s in results)
            Console.WriteLine($"[DIFF]   {s.Name}: sweeps={s.Sweeps.Count} fail={s.SweepFailures} " +
                              $"maxFracErr={s.MaxFractionError:F5} minNormalDot={s.MinNormalDot:F5} ticks={s.Ticks.Count}");
        Environment.ExitCode = manifest.AllPass ? 0 : 1;
    }

    // The harness drives SourcePlayer with a physics backend only for the parts
    // SourcePlayer still routes to Jolt (dynamic bodies / overlap). The scenarios
    // are static-only, so an empty world is sufficient and keeps the evidence
    // isolated to the brush trace path.
    private sealed class NullPhysics : IPhysicsWorld
    {
        public void Dispose() { }
        public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) { }
        public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) => 0;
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
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => [];
    }
}
