using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Movement;

// D33 per-tick differential evidence (static + dynamic/kinematic + irregular).
//
// Authoritative reference: CS:GO cstrike15_src-master engine/cmodel.cpp
//   * CM_ClipBoxToBrush (line 1511): box hull sweep vs convex brush.
//   * CM_TestBoxInBrush (line 1698): hull overlap vs convex brush.
// Unity runtime is not available in this environment, so the oracle is a
// faithful C# transcription of those C++ routines, pinned by the source
// SHA-256 recorded in the evidence manifest. It executes against the exact
// same brush planes built by SourceBrushWorld from the scenario SceneObjects,
// so any divergence is a defect in the LuoEngine port, not a geometry mismatch.
//
// Scenarios cover FIRST_VERSION_SCOPE.md F2 and D33 collision scope:
//   static:    corner, thin-wall, slope, step
//   irregular: mesh-ramp, sphere, capsule
//   moving:    dynamic-box (blocked by Jolt-solved box), kinematic-platform
// For each we record, per tick, position / velocity / grounded / hit normal /
// ground body for the real SourcePlayer, compare every hull sweep and overlap
// probe against the CSGO oracle, and count physics backend queries so evidence
// shows the static/dynamic hull path never asks Jolt for collision.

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
    private sealed record OverlapRow(float[] Center, float[] Half, bool OracleHit, bool PortHit,
        float OraclePenetration, float PortPenetration, float NormalDot, bool Pass);
    private sealed record Scenario(string Name, string Kind, string Geometry, List<SweepRow> Sweeps,
        List<OverlapRow> Overlaps, List<TickRow> Ticks, int SweepFailures, float MaxFractionError,
        float MinNormalDot, int OverlapFailures, int PhysicsQueryCalls, int PoseReadCalls,
        string? BehaviorIssue);
    private sealed record Manifest(string GeneratedAt, string CmodelSha256, string CmodelPath,
        string SourceBrushWorldSha256, string PortDescription, List<Scenario> Scenarios,
        int TotalSweepFailures, int TotalOverlapFailures, int TotalPhysicsQueryCalls, bool AllPass);

    private static float[] A(Vector3 v) => [v.X, v.Y, v.Z];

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

    // Transcription of CM_TestBoxInBrush (cstrike15_src-master/engine/cmodel.cpp:1698)
    // for brush sides: ofs picks maxs for negative normal components and mins
    // otherwise, dist = side.dist - dot(ofs, normal); the hull is in front of a
    // face (no overlap) when d1 > 0. Penetration/normal here are LuoEngine's
    // OverlapBox convention (smallest separating translation / limiting plane).
    private static bool TestBoxInBrush(Vector3 center, Vector3 half, IReadOnlyList<SourcePlane> planes,
        out float penetration, out Vector3 normal)
    {
        penetration = 0f;
        normal = Vector3.Zero;
        float maxSigned = float.NegativeInfinity;
        foreach (var side in planes)
        {
            Vector3 n = side.Normal;
            float ofsDot =
                (n.X < 0f ? half.X : -half.X) * n.X +
                (n.Y < 0f ? half.Y : -half.Y) * n.Y +
                (n.Z < 0f ? half.Z : -half.Z) * n.Z;
            float dist = side.Distance - ofsDot;
            float d1 = Vector3.Dot(center, n) - dist;
            if (d1 > maxSigned) { maxSigned = d1; normal = n; }
        }
        if (maxSigned > 0f)
        {
            normal = Vector3.Zero;
            return false;
        }
        penetration = -maxSigned;
        return penetration > 0f;
    }

    private static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s));
    }

    private sealed class Case
    {
        public required string Name;
        public required string Kind;
        public required string Geometry;
        public required SourceBrushWorld World;
        public required SourcePlayer Player;
        public required Func<int, InputState> Input;
        public required int Ticks;
        public required List<(Vector3 Start, Vector3 Delta, Vector3 Half)> Sweeps;
        public required CountingPhysics Backend;
        public List<(Vector3 Center, Vector3 Half)> Overlaps = [];
        public Action<int>? AfterStep;
        public Func<SourcePlayer, IReadOnlyList<TickRow>, string?>? Validate;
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
        var backends = new List<CountingPhysics>();
        uint bod = 0;
        uint NextBody() => ++bod;
        const float dt = SourcePlayer.TickInterval;

        SceneObject MakeBox(uint id, Vector3 pos, Vector3 half, MotionKind motion = MotionKind.Static) => new()
        {
            Id = id, Name = "box", Layer = 0, Position = pos,
            Rotation = Quaternion.Identity, Scale = Vector3.One,
            Collider = new ColliderSpec
            {
                Kind = ShapeKind.Box, Motion = motion, Layer = 0, HalfExtents = half
            }
        };

        CountingPhysics StaticBackend()
        {
            var b = new CountingPhysics(new NullPhysics());
            backends.Add(b);
            return b;
        }

        // 1. Corner: two walls meeting at the origin; sweeps hit the nearer plane.
        //    A floor box (top y=0) keeps the player grounded for the per-tick trace.
        {
            var floor = MakeBox(7, new(0, -0.5f, 0), new(12, 0.5f, 12));
            var a = MakeBox(1, new(2, 0, 0), new(0.25f, 4, 4));
            var b = MakeBox(2, new(0, 0, 2), new(4, 4, 0.25f));
            var objs = new[] { floor, a, b };
            var map = new Dictionary<uint, uint> { [7] = NextBody(), [1] = NextBody(), [2] = NextBody() };
            var world = SourceBrushWorld.Create(objs, 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, objs, entityBodies: map);
            cases.Add(new Case
            {
                Name = "corner", Kind = "static", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "floor top y=0 + two static boxes meeting at origin (x=1.75 and z=1.75 faces)",
                Input = t => new InputState { Move = new(1, 1) },
                Sweeps =
                [
                    (new(0, 0, 0), new(6, 0, 6), new(.2f)),
                    (new(0, 0, 0), new(6, 0, 0), new(.2f)),
                    (new(0, 0, 0), new(0, 0, 6), new(.2f)),
                    (new(-3, 0, 0), new(8, 0, 2), new(.2f)),
                    (new(0, 0, -3), new(2, 0, 8), new(.2f))
                ],
                Overlaps =
                [
                    (new(0, .85f, 0), new(.3f, .9f, .3f)),   // resting on floor (signed touches plane)
                    (new(0, .80f, 0), new(.3f, .9f, .3f)),   // sunk 0.05 into floor
                    (new(1.5f, 1.35f, 0), new(.3f, .9f, .3f)), // overlaps x wall
                    (new(.5f, 1.35f, .5f), new(.3f, .9f, .3f))  // clear of both walls
                ],
                Validate = (p, _) => p.Grounded && MathF.Abs(p.Feet.Y) < .05f ? null : $"grounded={p.Grounded} feetY={p.Feet.Y}"
            });
        }

        // 2. Thin wall: 2 HU-thick wall; sweep must stop at the face, not tunnel.
        {
            var floor = MakeBox(8, new(0, -0.5f, 0), new(12, 0.5f, 12));
            var wall = MakeBox(3, new(2, 0, 0), new(0.019f, 4, 4)); // ~2 HU half-thickness in world units
            var objs = new[] { floor, wall };
            var map = new Dictionary<uint, uint> { [8] = NextBody(), [3] = NextBody() };
            var world = SourceBrushWorld.Create(objs, 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, objs, entityBodies: map);
            cases.Add(new Case
            {
                Name = "thin-wall", Kind = "static", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "floor top y=0 + thin static box at x=2 (half-thickness 0.019 world units)",
                Input = t => new InputState { Move = new(1, 0) },
                Sweeps =
                [
                    (new(0, 0, 0), new(6, 0, 0), new(.2f)),
                    (new(1.5f, 0, 0), new(3, 0, 0), new(.2f)),
                    (new(0, 0, 0), new(12, 0, 0), new(.01f)) // fast, small hull
                ],
                Overlaps =
                [
                    (new(1.9f, 1.35f, 0), new(.3f, .9f, .3f)),  // spans thin wall
                    (new(1.6f, 1.35f, 0), new(.3f, .9f, .3f)),  // clear of wall
                    (new(2.0f, 1.35f, 0), new(.05f, .9f, .3f))  // straddles wall
                ],
                Validate = (p, _) => p.Feet.X > 1.5f && p.Feet.X < 1.72f ? null : $"feetX={p.Feet.X}"
            });
        }

        // 3. Slope: a rotated box ramp; sweep normal must reflect the ramp plane.
        {
            var ramp = new SceneObject
            {
                Id = 4, Name = "ramp", Layer = 0, Position = new(0, 0, 0),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.5f), Scale = Vector3.One,
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Box, Motion = MotionKind.Static, Layer = 0, HalfExtents = new(4, 0.2f, 4)
                }
            };
            var map = new Dictionary<uint, uint> { [4] = NextBody() };
            var world = SourceBrushWorld.Create([ramp], 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, new(0, 2.5f, 0), Quaternion.Identity,
                MovementMode.KzTimer, [ramp], entityBodies: map);
            cases.Add(new Case
            {
                Name = "slope", Kind = "static", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "static box ramp rotated -0.5 rad about X (half-extents 4x0.2x4)",
                Input = t => new InputState { Move = new(0, 1) },
                Sweeps =
                [
                    (new(0, 3, 0), new(0, -6, 0), new(.2f)),
                    (new(0, 3, 2), new(0, -6, 0), new(.2f)),
                    (new(0, 3, -2), new(0, -6, 0), new(.2f)),
                    (new(0, 1, 3), new(0, 0, -6), new(.2f))
                ],
                Overlaps =
                [
                    (new(0, 0, 0), new(.1f)),                    // inside ramp brush
                    (new(0, .35f, 0), new(.1f, .2f, .1f))        // straddles top face
                ],
                Validate = (p, _) => p.Grounded ? null : "not grounded on ramp"
            });
        }

        // 4. Step: two stacked boxes; upward hull sweep hits the step top plane.
        {
            var lower = MakeBox(5, new(0, -0.5f, 0), new(4, 0.5f, 4));
            var upper = MakeBox(6, new(3, 0f, 0), new(1, 1f, 4));
            var map = new Dictionary<uint, uint> { [5] = NextBody(), [6] = NextBody() };
            var world = SourceBrushWorld.Create([lower, upper], 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, new(0, 0, 0), Quaternion.Identity,
                MovementMode.KzTimer, [lower, upper], entityBodies: map);
            cases.Add(new Case
            {
                Name = "step", Kind = "static", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "floor box top y=0 plus raised step box top y=1 at x=3",
                Input = t => new InputState { Move = new(1, 0) },
                Sweeps =
                [
                    (new(0, 2, 0), new(0, -6, 0), new(.2f)),
                    (new(3, 2, 0), new(0, -6, 0), new(.2f)),
                    (new(0, 0.2f, 0), new(6, 0, 0), new(.2f)),
                    (new(0, 2, 0), new(6, 0, 0), new(.2f))
                ],
                Overlaps =
                [
                    (new(2.9f, .8f, 0), new(.2f, .5f, .2f)),     // inside step
                    (new(1f, 1.5f, 0), new(.2f))                 // clear above floor
                ],
                Validate = (p, _) => p.Grounded ? null : $"not grounded feet={p.Feet}"
            });
        }

        // 5. Irregular: rotated triangle mesh ramp (irregular quad, 0.35 rad about Z).
        {
            var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.35f);
            var mesh = new SceneObject
            {
                Id = 9, Name = "mesh-ramp", Layer = 0, Position = new(0, 1, 0), Rotation = tilt, Scale = Vector3.One,
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Mesh, Motion = MotionKind.Static,
                    MeshVertices = [new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)],
                    MeshIndices = [0, 1, 2, 0, 2, 3]
                }
            };
            var map = new Dictionary<uint, uint> { [9] = NextBody() };
            var world = SourceBrushWorld.Create([mesh], 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, new(0, 1.6f, 0), Quaternion.Identity,
                MovementMode.KzTimer, [mesh], entityBodies: map);
            cases.Add(new Case
            {
                Name = "mesh-ramp", Kind = "irregular", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "irregular quad mesh (2 triangles) tilted 0.35 rad about Z at y=1",
                Input = t => new InputState(),
                Sweeps =
                [
                    (new(0, 3, 0), new(0, -5, 0), new(.2f)),
                    (new(-2, 3, 0), new(0, -5, 0), new(.2f)),
                    (new(0, 3, 2), new(0, -5, 0), new(.2f)),
                    (new(2, 3, 0), new(-4, -2, 0), new(.2f))
                ],
                Overlaps =
                [
                    (new(0, 1.0f, 0), new(.2f)),                  // intersects triangle prism
                    (new(0, 1.9f, 0), new(.2f))                   // clear above ramp
                ],
                Validate = (p, _) => p.Grounded ? null : $"not grounded on mesh ramp feet={p.Feet}"
            });
        }

        // 6. Irregular primitive: static Sphere (252-direction support polytope).
        {
            var sphere = new SceneObject
            {
                Id = 10, Name = "sphere", Layer = 0, Position = new(0, 1, 0),
                Collider = new ColliderSpec { Kind = ShapeKind.Sphere, Motion = MotionKind.Static, Radius = 1f }
            };
            var map = new Dictionary<uint, uint> { [10] = NextBody() };
            var world = SourceBrushWorld.Create([sphere], 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, new(0, 2.2f, 0), Quaternion.Identity,
                MovementMode.KzTimer, [sphere], entityBodies: map);
            cases.Add(new Case
            {
                Name = "sphere", Kind = "irregular", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "static sphere radius 1 at y=1 (top y=2, support polytope)",
                Input = t => new InputState(),
                Sweeps =
                [
                    (new(0, 4, 0), new(0, -4, 0), new(.2f)),
                    (new(-3, 1, 0), new(4, 0, 0), new(.2f)),
                    (new(3, 1, 0), new(-4, 0, 0), new(.2f)),
                    (new(0, 4, 0), new(0, -4, 0), new(.05f))
                ],
                Overlaps =
                [
                    (new(0, 1, 0), new(.1f)),                     // inside sphere
                    (new(0, 2.6f, 0), new(.2f))                   // clear above cap
                ],
                Validate = (p, _) => p.Grounded && MathF.Abs(p.Feet.Y - 2f) < .1f
                    ? null : $"grounded={p.Grounded} feetY={p.Feet.Y}"
            });
        }

        // 7. Irregular primitive: static Capsule (segment support polytope).
        {
            var capsule = new SceneObject
            {
                Id = 11, Name = "capsule", Layer = 0, Position = new(0, 2, 0),
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Capsule, Motion = MotionKind.Static, Radius = .5f, Height = 2f
                }
            };
            var map = new Dictionary<uint, uint> { [11] = NextBody() };
            var world = SourceBrushWorld.Create([capsule], 0, null, map);
            var backend = StaticBackend();
            var player = new SourcePlayer(backend, new(0, 4.2f, 0), Quaternion.Identity,
                MovementMode.KzTimer, [capsule], entityBodies: map);
            cases.Add(new Case
            {
                Name = "capsule", Kind = "irregular", Backend = backend, World = world, Player = player, Ticks = 96,
                Geometry = "static capsule radius .5 height 2 at y=2 (top y=3, support polytope)",
                Input = t => new InputState(),
                Sweeps =
                [
                    (new(0, 5, 0), new(0, -4, 0), new(.2f)),
                    (new(-3, 2, 0), new(4, 0, 0), new(.2f)),
                    (new(3, 2, 0), new(-4, 0, 0), new(.2f))
                ],
                Overlaps =
                [
                    (new(0, 2, 0), new(.1f)),                     // inside capsule
                    (new(0, 3.5f, 0), new(.2f))                   // clear above cap
                ],
                Validate = (p, _) => p.Grounded && MathF.Abs(p.Feet.Y - 3f) < .1f
                    ? null : $"grounded={p.Grounded} feetY={p.Feet.Y}"
            });
        }

        // 8. Moving: Jolt-solved Dynamic box blocks the Source brush player.
        {
            var native = new NativePhysicsWorld();
            native.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            native.SetGravity(Vector3.Zero);
            var backend = new CountingPhysics(native);
            backends.Add(backend);
            var floor = MakeBox(1, new(0, -.5f, 0), new(10, .5f, 12));
            var obstacle = MakeBox(12, new(0, 1, 3), new(.8f, 1, .5f), MotionKind.Dynamic);
            SceneObject[] objs = [floor, obstacle];
            uint floorBody = native.AddBody(floor.Collider!, floor.Position, floor.Rotation, floor.Scale, floor.Id);
            uint obstacleBody = native.AddBody(obstacle.Collider!, obstacle.Position, obstacle.Rotation, obstacle.Scale, obstacle.Id);
            var map = new Dictionary<uint, uint> { [1] = floorBody, [12] = obstacleBody };
            var world = SourceBrushWorld.Create(objs, 0, null, map);
            var player = new SourcePlayer(backend, Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, objs, entityBodies: map);
            cases.Add(new Case
            {
                Name = "dynamic-box", Kind = "moving", Backend = backend, World = world, Player = player, Ticks = 256,
                Geometry = "static floor + Jolt Dynamic box at z=3 (half .8,1,.5), player walks +Z into it",
                Input = t => new InputState { Move = new(0, 1) },
                Sweeps =
                [
                    (new(0, 1, 0), new(0, 0, 5), new(.3f, .9f, .3f)), // blocked by dynamic front face
                    (new(0, 2, 0), new(0, -5, 0), new(.3f, .9f, .3f)), // floor under player
                    (new(0, 3, 3), new(0, -5, 0), new(.3f, .9f, .3f))  // dynamic top face
                ],
                Overlaps =
                [
                    (new(0, 1, 3), new(.2f)),                     // inside dynamic box
                    (new(0, 1, 1.5f), new(.2f))                   // clear of box front
                ],
                AfterStep = t => backend.Step(dt),
                Validate = (p, rows) =>
                {
                    float maxZ = rows.Max(r => r.Feet[2]);
                    float limit = 3f - .5f - SourcePlayer.Radius + .02f;
                    return p.Grounded && maxZ > 1f && maxZ <= limit ? null : $"grounded={p.Grounded} maxZ={maxZ:F4} limit={limit:F4}";
                }
            });
        }

        // 9. Moving: Kinematic platform carries the player through refreshed brushes.
        {
            var native = new NativePhysicsWorld();
            native.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            native.SetGravity(Vector3.Zero);
            var backend = new CountingPhysics(native);
            backends.Add(backend);
            var platform = MakeBox(13, new(0, -.2f, 0), new(3, .2f, 3), MotionKind.Kinematic);
            uint platformBody = native.AddBody(platform.Collider!, platform.Position, platform.Rotation, platform.Scale, platform.Id);
            var map = new Dictionary<uint, uint> { [13] = platformBody };
            var world = SourceBrushWorld.Create([platform], 0, null, map);
            var player = new SourcePlayer(backend, Vector3.Zero, Quaternion.Identity,
                MovementMode.KzTimer, [platform], entityBodies: map);
            cases.Add(new Case
            {
                Name = "kinematic-platform", Kind = "moving", Backend = backend, World = world, Player = player, Ticks = 32,
                Geometry = "Jolt Kinematic platform top y=0; after tick 1 its pose moves to x=0.1 and player is carried",
                Input = t => new InputState(),
                Sweeps =
                [
                    (new(.1f, 3, 0), new(0, -4, 0), new(.2f)),   // top face from above
                    (new(-4, -.2f, 0), new(6, 0, 0), new(.2f)),  // left face from outside
                    (new(.1f, -3, 0), new(0, 6, 0), new(.2f))    // bottom face from below
                ],
                Overlaps =
                [
                    (new(.1f, -.2f, 0), new(.1f)),                // inside platform at final pose
                    (new(.1f, 1, 0), new(.2f))                    // clear above platform
                ],
                AfterStep = t =>
                {
                    if (t == 1) backend.SetPose(platformBody, new(.1f, -.2f, 0), Quaternion.Identity);
                },
                Validate = (p, _) => p.Grounded && MathF.Abs(p.Feet.X - .1f) < .02f
                    ? null : $"grounded={p.Grounded} feet={p.Feet}"
            });
        }

        var results = new List<Scenario>();
        int totalSweepFail = 0, totalOverlapFail = 0, totalQueryCalls = 0;
        foreach (var c in cases)
        {
            // Per-tick record of the real player (brush trace active). Run first
            // so the external brush world can be synced to moving bodies' final
            // poses before the oracle compares its brushes below.
            var ticks = new List<TickRow>();
            for (int t = 1; t <= c.Ticks; t++)
            {
                c.Player.Step(c.Input(t), SourcePlayer.TickInterval);
                c.AfterStep?.Invoke(t);
                var g = GroundSweep(c.World, c.Player.Feet, SourcePlayer.StandingHeight, SourcePlayer.Radius);
                ticks.Add(new TickRow((int)c.Player.Tick, A(c.Player.Feet), A(c.Player.Velocity),
                    c.Player.Grounded,
                    g is { } h ? A(h.Normal) : A(Vector3.Zero),
                    c.Player.GroundBody,
                    g is { } g2 ? g2.Fraction : 1f));
            }
            // Static brushes are unchanged; Dynamic/Kinematic brushes rebuild from
            // the final body pose so sweep/overlap probes see the final geometry.
            c.World.RefreshDynamic(c.Backend);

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

            // Overlap differential against CM_TestBoxInBrush oracle.
            var overlaps = new List<OverlapRow>();
            int overlapFail = 0;
            foreach (var (center, half) in c.Overlaps)
            {
                bool oracleHit = false;
                float oraclePen = 0f;
                Vector3 oracleNormal = Vector3.Zero;
                foreach (var brush in c.World.Brushes)
                {
                    if (!TestBoxInBrush(center, half, brush.Planes, out float pen, out Vector3 n)) continue;
                    if (!oracleHit || pen > oraclePen) { oracleHit = true; oraclePen = pen; oracleNormal = n; }
                }
                var portHits = c.World.OverlapBox(center, half, uint.MaxValue, 0);
                bool portHit = portHits.Count > 0;
                float portPen = portHit ? portHits[0].Penetration : 0f;
                Vector3 portNormal = portHit ? portHits[0].Normal : Vector3.Zero;
                float dot = oracleHit && portHit ? Vector3.Dot(oracleNormal, portNormal) : (oracleHit == portHit ? 1f : 0f);
                bool pass = oracleHit == portHit &&
                            (!oracleHit || (MathF.Abs(oraclePen - portPen) <= 1e-3f && dot >= 0.999f));
                if (!pass) overlapFail++;
                overlaps.Add(new OverlapRow(A(center), A(half), oracleHit, portHit,
                    oraclePen, portPen, dot, pass));
            }

            // Per-tick record of the real player (brush trace active).
            string? issue = c.Validate?.Invoke(c.Player, ticks);
            if (c.Backend.QueryCalls != 0)
                issue = (issue is null ? "" : issue + "; ") + $"jolt collision queries={c.Backend.QueryCalls}";
            if (issue is not null) fail++;

            totalSweepFail += fail;
            totalOverlapFail += overlapFail;
            totalQueryCalls += c.Backend.QueryCalls;
            results.Add(new Scenario(c.Name, c.Kind, c.Geometry, sweeps, overlaps, ticks,
                fail, maxErr, minDot, overlapFail, c.Backend.QueryCalls, c.Backend.PoseReads, issue));
        }

        bool allPass = totalSweepFail == 0 && totalOverlapFail == 0 && totalQueryCalls == 0 &&
            results.All(r => r.BehaviorIssue is null);

        var manifest = new Manifest(
            DateTimeOffset.UtcNow.ToString("O"),
            Sha256(@"D:\Unity\LUO\ThirdParty\cstrike15_src-master\engine\cmodel.cpp"),
            "cstrike15_src-master/engine/cmodel.cpp:1511 CM_ClipBoxToBrush<false> + :1698 CM_TestBoxInBrush",
            Sha256(@"D:\Unity\LuoEngine\Games\LUO\Movement\SourceBrushWorld.cs"),
            "LuoEngine SourceBrushWorld (D33 port) vs CSGO cmodel oracle, identical planes; per-tick real SourcePlayer",
            results, totalSweepFail, totalOverlapFail, totalQueryCalls, allPass);

        string json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        File.WriteAllText(Path.Combine(outDir, "differential.json"), json);

        Console.WriteLine($"[DIFF] scenarios={results.Count} sweepFailures={totalSweepFail} " +
                          $"overlapFailures={totalOverlapFail} joltQueries={totalQueryCalls} allPass={allPass}");
        foreach (var s in results)
            Console.WriteLine($"[DIFF]   {s.Name} ({s.Kind}): sweeps={s.Sweeps.Count} fail={s.SweepFailures} " +
                              $"maxFracErr={s.MaxFractionError:F5} minNormalDot={s.MinNormalDot:F5} " +
                              $"overlaps={s.Overlaps.Count} overlapFail={s.OverlapFailures} " +
                              $"ticks={s.Ticks.Count} joltQueries={s.PhysicsQueryCalls} poseReads={s.PoseReadCalls}" +
                              (s.BehaviorIssue is null ? "" : $" ISSUE={s.BehaviorIssue}"));

        foreach (var b in backends) b.Dispose();
        Environment.ExitCode = allPass ? 0 : 1;
    }

    // Wraps a physics backend and counts collision queries vs pose reads.
    // In D33 brush mode the player must never invoke Jolt collision queries for
    // static/dynamic hull collision; GetPose is expected only for moving bodies.
    private sealed class CountingPhysics(IPhysicsWorld inner) : IPhysicsWorld
    {
        public int QueryCalls { get; private set; }
        public int PoseReads { get; private set; }
        public void Dispose() => inner.Dispose();
        public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) => inner.SetLayerCollisionMatrix(masks);
        public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) =>
            inner.AddBody(spec, position, rotation, scale, entity);
        public void Remove(uint body) => inner.Remove(body);
        public void SetPose(uint body, Vector3 position, Quaternion rotation) => inner.SetPose(body, position, rotation);
        public BodyPose GetPose(uint body)
        {
            PoseReads++;
            return inner.GetPose(body);
        }
        public void SetVelocity(uint body, Vector3 velocity) => inner.SetVelocity(body, velocity);
        public Vector3 GetVelocity(uint body) => inner.GetVelocity(body);
        public void SetGravity(Vector3 gravity) => inner.SetGravity(gravity);
        public void Step(float dt) => inner.Step(dt);
        public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        {
            QueryCalls++;
            return inner.Raycast(origin, displacement, mask, ignore, sensors);
        }
        public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        {
            QueryCalls++;
            return inner.SweepBox(center, half, rotation, displacement, mask, ignore, sensors);
        }
        public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        {
            QueryCalls++;
            return inner.SweepBoxAll(center, half, rotation, displacement, mask, ignore, sensors);
        }
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false)
        {
            QueryCalls++;
            return inner.OverlapBox(center, half, rotation, mask, ignore, sensors);
        }
    }

    // Empty backend for static-only scenarios; any collision query would be
    // counted by CountingPhysics and fail the evidence if the player ever falls
    // back to Jolt for static geometry.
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
        public IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => [];
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
            uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => [];
    }
}
