using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

// D33 verification: Source-style brush hull trace.
// Mirrors CM_ClipBoxToBrush semantics against known geometry.
static class Program
{
    static int failures;
    static void Check(bool ok, string name, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " :: " + detail : "")}");
        if (!ok) failures++;
    }

    static SceneObject Box(uint id, Vector3 pos, Vector3 half, uint layer = 0) => new()
    {
        Id = id, Name = "box", Layer = (int)layer, Position = pos,
        Rotation = Quaternion.Identity, Scale = Vector3.One,
        Collider = new ColliderSpec { Kind = ShapeKind.Box, Motion = MotionKind.Static,
            Layer = layer, HalfExtents = half }
    };

    static void Main(string[] args)
    {
        // D33 per-tick differential evidence mode.
        if (args.Length > 0 && args[0] == "diff")
        {
            Differential.Run(args.Length > 1 ? args[1] : "differential-evidence");
            return;
        }

        // Optional end-to-end mode: pass the LUO project file.
        if (args.Length > 0)
        {
            E2E.Run(args[0]);
            Console.WriteLine(failures == 0 ? "E2E ALL PASS" : $"E2E {failures} FAILED");
            Environment.ExitCode = failures;
            return;
        }

        var half = new Vector3(.5f);
        uint solid = uint.MaxValue; // allow all layers

        // 1. Floor: a flat thick box at y=-1 with top at y=-0.5.
        {
            var floor = Box(1, new(0, -1, 0), new(10, .5f, 10));
            var map = new Dictionary<uint, uint> { [1] = 100 };
            var world = SourceBrushWorld.Create([floor], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 2, 0), new(.1f), new(0, -5, 0), solid, 0);
            Check(hits.Count > 0, "floor downward sweep hits", $"count={hits.Count}");
            if (hits.Count > 0)
            {
                var h = hits[0];
                // Hull bottom starts at 1.9, floor top at -0.5 -> travel 2.4 over 5 => fraction .48
                Check(MathF.Abs(h.Fraction - .48f) < .02f, "floor fraction ~0.48", $"frac={h.Fraction:F4}");
                Check(Vector3.Dot(h.Normal, Vector3.UnitY) > .99f, "floor normal +Y", $"n={h.Normal}");
            }
        }

        // 2. Wall: box at x=2 spanning, hull sweeps +X.
        {
            var wall = Box(2, new(2, 0, 0), new(.5f, 5, 5));
            var map = new Dictionary<uint, uint> { [2] = 101 };
            var world = SourceBrushWorld.Create([wall], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 0, 0), new(.1f), new(5, 0, 0), solid, 0);
            Check(hits.Count > 0, "wall +X sweep hits", $"count={hits.Count}");
            if (hits.Count > 0)
            {
                // hull right edge 0.1, wall left face 1.5 -> travel 1.4 / 5 = .28
                Check(MathF.Abs(hits[0].Fraction - .28f) < .02f, "wall fraction ~0.28", $"frac={hits[0].Fraction:F4}");
                Check(Vector3.Dot(hits[0].Normal, Vector3.UnitX) < -.99f, "wall normal -X", $"n={hits[0].Normal}");
            }
        }

        // 2b. Rotated box: 45-degree slanted wall. Its local X half-extent (.1)
        // must remain .1 along the rotated axis; the support-dot formula used to
        // mix in the long axis and make the wall several HU thick.
        {
            var wall = new SceneObject
            {
                Id = 20, Name = "rotated", Layer = 0, Position = Vector3.Zero,
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f),
                Scale = Vector3.One,
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Box, Motion = MotionKind.Static, Layer = 0,
                    HalfExtents = new(0.1f, 1f, 1f)
                }
            };
            var map = new Dictionary<uint, uint> { [20] = 200 };
            var world = SourceBrushWorld.Create([wall], 0, null, map);
            var hits = world.SweepBoxAll(new(-5, 0, 0), new(.01f), new(10, 0, 0), solid, 0);
            // Near face is the -axes0 side: dot(axes0, p) = -.1, axes0 = (cos45, sin45, 0);
            // at y=0 that is x*0.7071 = -.1 -> x=-.14142.
            // Near (-X) face: |dot(axes0, p)| = .1 at y=0 -> x=-0.14142; the hull
            // half .01 expands it by .02 in x -> x=-0.16142 -> frac=(5-0.16142)/10.
            float expected = (5f - 0.1f / MathF.Sin(MathF.PI / 4f) - 0.02f) / 10f;
            Check(hits.Count > 0, "rotated box sweep hits", $"count={hits.Count}");
            if (hits.Count > 0)
                Check(MathF.Abs(hits[0].Fraction - expected) < .01f,
                    "rotated box face stays at local half extent",
                    $"frac={hits[0].Fraction:F4} expected~{expected:F4}");
        }

        // 3. Two walls forming a corner: diagonal sweep hits the nearer one.
        {
            var wallX = Box(3, new(2, 0, 0), new(.5f, 5, 5)); // x face at 1.5
            var wallZ = Box(4, new(0, 0, 2), new(5, 5, .5f)); // z face at 1.5
            var map = new Dictionary<uint, uint> { [3] = 102, [4] = 103 };
            var world = SourceBrushWorld.Create([wallX, wallZ], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 0, 0), new(.1f), new(5, 0, 5), solid, 0);
            Check(hits.Count >= 2, "corner diagonal sweep hits both", $"count={hits.Count}");
            Check(hits.Count > 0 && MathF.Abs(hits[0].Fraction - .28f) < .02f, "corner nearest fraction ~0.28",
                hits.Count > 0 ? $"frac={hits[0].Fraction:F4}" : "no hits");
        }

        // 4. Miss: sweep parallel to a wall at distance.
        {
            var wall = Box(5, new(2, 10, 0), new(.5f, 1, 5));
            var map = new Dictionary<uint, uint> { [5] = 104 };
            var world = SourceBrushWorld.Create([wall], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 0, 0), new(.1f), new(5, 0, 0), solid, 0);
            Check(hits.Count == 0, "parallel miss returns no hits", $"count={hits.Count}");
        }

        // 5. Ignore body works.
        {
            var wall = Box(6, new(2, 0, 0), new(.5f, 5, 5));
            var map = new Dictionary<uint, uint> { [6] = 105 };
            var world = SourceBrushWorld.Create([wall], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 0, 0), new(.1f), new(5, 0, 0), solid, 105);
            Check(hits.Count == 0, "ignore body excludes hit", $"count={hits.Count}");
        }

        // 6. Raycast against floor.
        {
            var floor = Box(7, new(0, -1, 0), new(10, .5f, 10));
            var map = new Dictionary<uint, uint> { [7] = 106 };
            var world = SourceBrushWorld.Create([floor], 0, null, map);
            var hit = world.Raycast(new(0, 2, 0), new(0, -5, 0), solid, 0);
            Check(hit is not null, "raycast hits floor", hit is null ? "null" : $"frac={hit.Value.Fraction:F4}");
            if (hit is { } h)
                Check(MathF.Abs(h.Fraction - .5f) < .02f, "raycast fraction ~0.5 (top y=-0.5)", $"frac={h.Fraction:F4}");
        }

        // 7. Static Mesh triangle (first-level Plane data): y=0 quad, no rotation.
        //    A hull sweeping down must hit the triangle slab.
        {
            var plane = new SceneObject
            {
                Id = 8, Name = "Plane", Layer = 0, Position = Vector3.Zero,
                Rotation = Quaternion.Identity, Scale = Vector3.One,
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Mesh, Motion = MotionKind.Static, Layer = 0,
                    MeshVertices = [new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)],
                    MeshIndices = [0, 1, 2, 0, 2, 3]
                }
            };
            var map = new Dictionary<uint, uint> { [8] = 107 };
            var world = SourceBrushWorld.Create([plane], 0, null, map);
            var hits = world.SweepBoxAll(new(0, 2, 0), new(.1f), new(0, -5, 0), solid, 0);
            Check(hits.Count > 0, "mesh plane downward sweep hits", $"count={hits.Count}");
            if (hits.Count > 0)
                Check(MathF.Abs(hits[0].Fraction - .4f) < .03f, "mesh plane fraction ~0.4 (y=0 from y=2)",
                    $"frac={hits[0].Fraction:F4} normal={hits[0].Normal}");
        }

        failures += PerfectJumpCheck.Run();
        failures += CoverageCheck.Run();

        Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
        Environment.ExitCode = failures;
    }
}
