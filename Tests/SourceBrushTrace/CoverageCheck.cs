using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Movement;

// D33 coverage: static/dynamic/kinematic and irregular (sphere, capsule, mesh)
// collision all resolved through SourceBrushWorld; SourcePlayer uses it when
// entityBodies is supplied (the real game path).
internal static class CoverageCheck
{
    private static int failures;

    private static void Check(bool ok, string name, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " :: " + detail : "")}");
        if (!ok) failures++;
    }

    private static SceneObject Box(uint id, Vector3 position, Vector3 half, MotionKind motion = MotionKind.Static,
        uint layer = 0) => new()
    {
        Id = id, Name = "box" + id, Layer = (int)layer, Position = position,
        Rotation = Quaternion.Identity, Scale = Vector3.One,
        Collider = new ColliderSpec { Kind = ShapeKind.Box, Motion = motion, Layer = layer, HalfExtents = half }
    };

    private static Dictionary<uint, uint> Map(params uint[] ids)
    {
        Dictionary<uint, uint> map = [];
        foreach (uint id in ids) map[id] = 1000 + id;
        return map;
    }

    private static void Primitives()
    {
        const uint solid = uint.MaxValue;
        // Static sphere: top support plane is exact at center.y + radius.
        {
            var sphere = new SceneObject
            {
                Id = 1, Position = new(0, 1, 0),
                Collider = new ColliderSpec { Kind = ShapeKind.Sphere, Motion = MotionKind.Static, Radius = 1 }
            };
            var world = SourceBrushWorld.Create([sphere], 0, null, Map(1));
            var down = world.SweepBoxAll(new(0, 4, 0), new(.1f), new(0, -5, 0), solid, 0);
            Check(down.Count > 0 && down[0].Normal.Y > .99f && MathF.Abs(down[0].Fraction - .38f) < .01f,
                "sphere brush top contact", down.Count == 0 ? "no hit" : $"frac={down[0].Fraction:F4} n={down[0].Normal}");
            var side = world.SweepBoxAll(new(-4, 1, 0), new(.1f), new(5, 0, 0), solid, 0);
            Check(side.Count > 0 && side[0].Normal.X < -.99f && MathF.Abs(side[0].Fraction - .58f) < .01f,
                "sphere brush side contact", side.Count == 0 ? "no hit" : $"frac={side[0].Fraction:F4} n={side[0].Normal}");
            var overlaps = world.OverlapBox(new(0, 2.6f, 0), new(.5f), solid, 0);
            Check(overlaps.Count == 0, "sphere overlap clears hull above cap", $"count={overlaps.Count}");
            overlaps = world.OverlapBox(new(0, 2.2f, 0), new(.5f), solid, 0);
            Check(overlaps.Count == 1 && overlaps[0].Penetration > .2f && overlaps[0].Normal.Y > .99f,
                "sphere overlap reports penetration", overlaps.Count == 0 ? "none" : $"p={overlaps[0].Penetration:F3} n={overlaps[0].Normal}");
        }
        // Static capsule (local Y): top = origin.y + halfCylinder + radius = 2 + .5 + .5.
        {
            var capsule = new SceneObject
            {
                Id = 2, Position = new(0, 2, 0),
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Capsule, Motion = MotionKind.Static, Radius = .5f, Height = 2f
                }
            };
            var world = SourceBrushWorld.Create([capsule], 0, null, Map(2));
            var down = world.SweepBoxAll(new(0, 5, 0), new(.1f), new(0, -5, 0), solid, 0);
            Check(down.Count > 0 && down[0].Normal.Y > .99f && MathF.Abs(down[0].Fraction - .38f) < .01f,
                "capsule brush top contact", down.Count == 0 ? "no hit" : $"frac={down[0].Fraction:F4} n={down[0].Normal}");
            var side = world.SweepBoxAll(new(-4, 2, 0), new(.1f), new(5, 0, 0), solid, 0);
            Check(side.Count > 0 && side[0].Normal.X < -.99f && MathF.Abs(side[0].Fraction - .68f) < .01f,
                "capsule brush side contact", side.Count == 0 ? "no hit" : $"frac={side[0].Fraction:F4} n={side[0].Normal}");
        }
        // Rotated irregular mesh (tilted quad, 45 degrees about Z).
        {
            var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f);
            var mesh = new SceneObject
            {
                Id = 3, Position = new(0, 1, 0), Rotation = tilt,
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Mesh, Motion = MotionKind.Static,
                    MeshVertices = [new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)],
                    MeshIndices = [0, 1, 2, 0, 2, 3]
                }
            };
            var world = SourceBrushWorld.Create([mesh], 0, null, Map(3));
            var down = world.SweepBoxAll(new(0, 4, 0), new(.1f), new(0, -3, 0), solid, 0);
            Vector3 expected = Vector3.Transform(Vector3.UnitY, tilt);
            Check(down.Count > 0 && Vector3.Dot(down[0].Normal, expected) > .99f && down[0].Fraction > 0 && down[0].Fraction < 1,
                "rotated mesh face normal", down.Count == 0 ? "no hit" : $"frac={down[0].Fraction:F4} n={down[0].Normal}");
        }
        // Box collider center offset + scale and resting overlap semantics.
        {
            var floor = Box(4, new(0, -1, 0), new(10, .5f, 10)); // top y = -.5
            var world = SourceBrushWorld.Create([floor], 0, null, Map(4));
            float height = SourcePlayer.StandingHeight;
            var half = new Vector3(SourcePlayer.Radius - .001f, height * .5f - .001f, SourcePlayer.Radius - .001f);
            var rest = world.OverlapBox(new(0, height * .5f - .5f, 0), half, solid, 0);
            Check(rest.Count == 0, "resting hull overlap clear of floor plane", $"count={rest.Count}");
            var sunk = world.OverlapBox(new(0, height * .5f - .55f, 0), half, solid, 0);
            Check(sunk.Count == 1 && sunk[0].Penetration > .04f && sunk[0].Normal.Y > .99f,
                "sunk hull overlap reports floor", sunk.Count == 0 ? "none" : $"p={sunk[0].Penetration:F3} n={sunk[0].Normal}");
        }
        // Oriented hull queries (portal-mapped hulls): a hull half(.1,.1,.5)
        // rotated 90 degrees about Y has reach .5 along X.
        {
            var wall = Box(5, new(2, 0, 0), new(.5f, 5, 5));
            var world = SourceBrushWorld.Create([wall], 0, null, Map(5));
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            var side = world.SweepBoxAll(new(0, 0, 0), new(.1f, .1f, .5f), turned, new(5, 0, 0));
            Check(side.Count > 0 && MathF.Abs(side[0].Fraction - .2f) < .02f,
                "oriented hull sweep uses rotated reach", side.Count == 0 ? "no hit" : $"frac={side[0].Fraction:F4}");
            var overlap = world.OverlapBox(new(1.1f, 0, 0), new(.1f, .1f, .5f), turned);
            Check(overlap.Count == 1 && overlap[0].Normal.X < -.99f && overlap[0].Penetration > .08f,
                "oriented hull overlap uses rotated reach",
                overlap.Count == 0 ? "none" : $"p={overlap[0].Penetration:F3} n={overlap[0].Normal}");
        }
    }

    private static readonly Vector3[] CubeVertices =
    [
        new(-.8f, -1, -.5f), new(.8f, -1, -.5f), new(.8f, 1, -.5f), new(-.8f, 1, -.5f),
        new(-.8f, -1, .5f), new(.8f, -1, .5f), new(.8f, 1, .5f), new(-.8f, 1, .5f)
    ];
    private static readonly uint[] CubeIndices =
    [
        0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
        0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6,
        0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5
    ];

    private static void DynamicMesh()
    {
        const float dt = SourcePlayer.TickInterval;
        // 1. Dynamic Mesh is simulated by Jolt with mesh mass properties.
        using (var world = new NativePhysicsWorld())
        {
            world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            world.SetGravity(new(0, -10, 0));
            var spec = new ColliderSpec
            {
                Kind = ShapeKind.Mesh, Motion = MotionKind.Dynamic, Mass = 2,
                MeshVertices = CubeVertices, MeshIndices = CubeIndices
            };
            uint body = world.AddBody(spec, new(0, 5, 0), Quaternion.Identity, Vector3.One, 50);
            float start = world.GetPose(body).Position.Y;
            for (int i = 0; i < 60; i++) world.Step(dt);
            float end = world.GetPose(body).Position.Y;
            Check(end < start - .5f, "dynamic mesh falls under gravity", $"start={start:F3} end={end:F4}");
        }
        // 2. Dynamic Mesh blocks the Source brush player.
        using (var world = new NativePhysicsWorld())
        {
            world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            world.SetGravity(Vector3.Zero);
            var floor = Box(1, new(0, -.5f, 0), new(10, .5f, 12));
            var mesh = new SceneObject
            {
                Id = 6, Position = new(0, 1, 3),
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Mesh, Motion = MotionKind.Dynamic, Mass = 2,
                    MeshVertices = CubeVertices, MeshIndices = CubeIndices
                }
            };
            uint floorBody = world.AddBody(floor.Collider!, floor.Position, floor.Rotation, floor.Scale, floor.Id);
            uint meshBody = world.AddBody(mesh.Collider!, mesh.Position, mesh.Rotation, mesh.Scale, mesh.Id);
            var bodies = new Dictionary<uint, uint> { [1] = floorBody, [6] = meshBody };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor, mesh],
                layerTags: new LayerTagSettings(), playerLayer: 0, entityBodies: bodies);
            var input = new InputState { Move = new(0, 1) };
            float maxZ = float.NegativeInfinity;
            for (int tick = 0; tick < 256; tick++)
            {
                player.Step(input, dt);
                world.Step(dt);
                maxZ = MathF.Max(maxZ, player.Feet.Z);
            }
            float limit = 3f - .5f - SourcePlayer.Radius + .02f;
            Check(player.Grounded && maxZ > 1f && maxZ <= limit,
                "dynamic mesh blocks brush player", $"maxZ={maxZ:F4} limit={limit:F4}");
        }
    }

    private static void PlayerPath()
    {
        const float dt = SourcePlayer.TickInterval;
        // 1. Dynamic Box blocks the moving player hull; floor keeps the player grounded.
        using (var world = new NativePhysicsWorld())
        {
            world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            world.SetGravity(Vector3.Zero);
            var floor = Box(1, new(0, -.5f, 0), new(10, .5f, 12));
            var obstacle = Box(2, new(0, 1, 3), new(.8f, 1, .5f), MotionKind.Dynamic);
            SceneObject[] objects = [floor, obstacle];
            uint floorBody = world.AddBody(floor.Collider!, floor.Position, floor.Rotation, floor.Scale, floor.Id);
            uint obstacleBody = world.AddBody(obstacle.Collider!, obstacle.Position, obstacle.Rotation, obstacle.Scale, obstacle.Id);
            var bodies = new Dictionary<uint, uint> { [1] = floorBody, [2] = obstacleBody };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, objects,
                layerTags: new LayerTagSettings(), playerLayer: 0, entityBodies: bodies);
            var input = new InputState { Move = new(0, 1) };
            float maxZ = float.NegativeInfinity;
            for (int tick = 0; tick < 256; tick++)
            {
                player.Step(input, dt);
                world.Step(dt);
                maxZ = MathF.Max(maxZ, player.Feet.Z);
            }
            float limit = 3f - .5f - SourcePlayer.Radius + .02f;
            Check(player.Grounded, "dynamic brush player stays grounded");
            Check(maxZ > 1f && maxZ <= limit, "dynamic box blocks brush player", $"maxZ={maxZ:F4} limit={limit:F4}");
        }
        // 2. Kinematic platform carries the player through the refreshed brush.
        using (var world = new NativePhysicsWorld())
        {
            world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            world.SetGravity(Vector3.Zero);
            var platform = Box(3, new(0, -.2f, 0), new(3, .2f, 3), MotionKind.Kinematic);
            uint platformBody = world.AddBody(platform.Collider!, platform.Position, platform.Rotation, platform.Scale, platform.Id);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [platform],
                layerTags: new LayerTagSettings(), playerLayer: 0, entityBodies: new Dictionary<uint, uint> { [3] = platformBody });
            var idle = new InputState();
            player.Step(idle, dt);
            world.Step(dt);
            Check(player.Grounded && player.GroundBody == platformBody, "kinematic platform found by brush ground trace",
                $"grounded={player.Grounded} body={player.GroundBody}");
            world.SetPose(platformBody, new(.1f, -.2f, 0), Quaternion.Identity);
            player.Step(idle, dt);
            world.Step(dt);
            Check(MathF.Abs(player.Feet.X - .1f) < .02f && player.Grounded,
                "kinematic platform carries player", $"feet={player.Feet} grounded={player.Grounded}");
        }
    }

    private static void Sensors()
    {
        const uint all = uint.MaxValue;
        // Non-solid sensor volumes (water, trigger zones) use Source plane
        // geometry too: solid queries must not see them, sensor queries must.
        {
            var zone = new SceneObject
            {
                Id = 7, Position = new(0, 1, 2),
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Box, Motion = MotionKind.Static, Sensor = true, HalfExtents = new(1, 1, 1)
                }
            };
            var world = SourceBrushWorld.Create([zone], 0, null, Map(7));
            var inside = world.OverlapSensors(new(0, 1, 2), new(.3f), all, 0);
            Check(inside.Count == 1 && inside[0].Entity == 7, "sensor box overlap reports zone",
                inside.Count == 0 ? "none" : $"entity={inside[0].Entity}");
            var outside = world.OverlapSensors(new(0, 1, 5), new(.3f), all, 0);
            Check(outside.Count == 0, "sensor box overlap misses outside", $"count={outside.Count}");
            var solid = world.OverlapBox(new(0, 1, 2), new(.3f), all, 0);
            Check(solid.Count == 0, "solid overlap ignores sensor", $"count={solid.Count}");
            var ray = world.RaycastSensors(new(0, 1, 0), new(0, 0, 4), all, 0);
            Check(ray is { } r && r.Entity == 7 && MathF.Abs(r.Fraction - .25f) < .01f,
                "sensor raycast hits zone", ray is { } h ? $"entity={h.Entity} frac={h.Fraction:F4}" : "none");
            Check(world.Raycast(new(0, 1, 0), new(0, 0, 4), all, 0) is null, "solid ray ignores sensor");
        }
        // SourcePlayer water sampling reads the same sensor brushes.
        using (var world = new NativePhysicsWorld())
        {
            world.SetLayerCollisionMatrix(Enumerable.Repeat(uint.MaxValue, LayerTagSettings.LayerCount).ToArray());
            world.SetGravity(Vector3.Zero);
            var floor = Box(1, new(0, -.5f, 0), new(10, .5f, 10));
            var water = new SceneObject
            {
                Id = 8, Name = "water", Role = "water", Position = new(0, 1, 0),
                Collider = new ColliderSpec
                {
                    Kind = ShapeKind.Box, Motion = MotionKind.Static, Sensor = true, HalfExtents = new(2, 2, 2)
                }
            };
            uint floorBody = world.AddBody(floor.Collider!, floor.Position, floor.Rotation, floor.Scale, floor.Id);
            uint waterBody = world.AddBody(water.Collider!, water.Position, water.Rotation, water.Scale, water.Id);
            var bodies = new Dictionary<uint, uint> { [1] = floorBody, [8] = waterBody };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor, water],
                layerTags: new LayerTagSettings(), playerLayer: 0, entityBodies: bodies);
            player.Step(new InputState(), SourcePlayer.TickInterval);
            world.Step(SourcePlayer.TickInterval);
            Check(player.Grounded && player.Water == WaterLevel.Eyes,
                "player samples water sensor through source brushes",
                $"grounded={player.Grounded} water={player.Water}");
        }
    }

    public static int Run()
    {
        failures = 0;
        Primitives();
        Sensors();
        PlayerPath();
        DynamicMesh();
        Console.WriteLine(failures == 0 ? "COVERAGE ALL PASS" : $"COVERAGE {failures} FAILED");
        return failures;
    }
}
