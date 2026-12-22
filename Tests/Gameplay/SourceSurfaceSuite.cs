using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class SourceSurfaceSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static SceneObject Floor(params (string Key, string Value)[] properties)
    {
        return new SceneObject { Id = 7, Name = "surface", Collider = new ColliderSpec
        {
            Kind = ShapeKind.Box, HalfExtents = new(50, .2f, 50)
        }, Properties = properties.ToDictionary(p => p.Key, p => p.Value) };
    }

    private static void AddFloor(IPhysicsWorld world, SceneObject floor) =>
        world.AddBody(floor.Collider!, new(0, -.2f, 0), Quaternion.Identity, Vector3.One, floor.Id);

    public static void Run(Action<string, Action> run, string name, Func<IPhysicsWorld> create)
    {
        run(name + " surface presets and validation", () =>
        {
            var floor = Floor();
            Check(SourceSurfaceData.Resolve(floor) == SourceSurfaceData.Default, "default surface");
            floor.Tag = "Ice";
            Check(SourceSurfaceData.Resolve(floor) == new SourceSurfaceData(.05f, 1, 1, false), "ice tag");
            floor.Properties["surfacePreset"] = "Ladder";
            Check(SourceSurfaceData.Resolve(floor).Climbable, "preset precedes tag");
            floor.Properties["surfaceOverride"] = "true";
            floor.Properties["sourceFriction"] = "-2";
            floor.Properties["sourceMaxSpeedFactor"] = "0.5";
            floor.Properties["sourceJumpFactor"] = "2";
            Check(SourceSurfaceData.Resolve(floor) == new SourceSurfaceData(0, .5f, 2, false), "custom factors");
            floor.Properties["sourceFriction"] = "NaN";
            bool rejected = false;
            try { SourceSurfaceData.Resolve(floor); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "nonfinite factor");
        });
        run(name + " surface friction and acceleration", () =>
        {
            using var world = create();
            var floor = Floor(("surfaceOverride", "true"), ("sourceFriction", "0.5"));
            AddFloor(world, floor);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor]);
            player.SetVelocity(Vector3.UnitZ * (100 * SourcePlayer.UnitPerHu));
            player.Step(new InputState(), SourcePlayer.TickInterval);
            Check(MathF.Abs(player.HorizontalSpeedHu - 100 * (1 - 2.5f / 128)) < .03f,
                $"friction speed {player.HorizontalSpeedHu}");
            using var other = create(); AddFloor(other, floor);
            var accelerating = new SourcePlayer(other, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor]);
            accelerating.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            Check(MathF.Abs(accelerating.HorizontalSpeedHu - 6.5f * 250 * .5f / 128) < .03f,
                $"acceleration speed {accelerating.HorizontalSpeedHu}");
        });
        run(name + " surface speed and jump factors", () =>
        {
            using var world = create();
            var floor = Floor(("surfaceOverride", "true"), ("sourceMaxSpeedFactor", "0.5"), ("sourceJumpFactor", "0.5"));
            AddFloor(world, floor);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor]);
            for (int i = 0; i < 128; i++) player.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            Check(MathF.Abs(player.HorizontalSpeedHu - 125) < .1f, $"surface speed {player.HorizontalSpeedHu}");
            float Jump(bool custom)
            {
                using var w = create();
                var f = custom ? floor : Floor(); AddFloor(w, f);
                var p = new SourcePlayer(w, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [f]);
                p.Step(new InputState { JumpPressed = true }, SourcePlayer.TickInterval);
                return Vector3.Dot(p.Velocity, Vector3.UnitY) / SourcePlayer.UnitPerHu;
            }
            float normal = Jump(false), half = Jump(true);
            Check(MathF.Abs((normal - half) - 301.993377f * .5f) < .05f, $"jump {normal} / {half}");
        });
        run(name + " surface speed factor persists in air", () =>
        {
            using var world = create();
            var floor = Floor(("surfaceOverride", "true"), ("sourceMaxSpeedFactor", "0.05"));
            AddFloor(world, floor);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer, [floor]);
            player.Step(new InputState { Move = new(0, 1), JumpPressed = true }, SourcePlayer.TickInterval);
            player.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            Check(!player.Grounded && MathF.Abs(player.HorizontalSpeedHu - 12.5f) < .05f,
                $"air wish speed {player.HorizontalSpeedHu}");
        });
        run(name + " custom climbable surface", () =>
        {
            using var world = create();
            var wall = new SceneObject { Id = 42, Name = "climbable", Collider = new ColliderSpec
            { Kind = ShapeKind.Box, HalfExtents = new(3, 2, .1f) },
                Properties = new() { ["surfaceOverride"] = "true", ["sourceClimbable"] = "true" } };
            world.AddBody(wall.Collider, new(0, 2, 1), Quaternion.Identity, Vector3.One, wall.Id);
            var player = new SourcePlayer(world, new(0, 0, .59f), Quaternion.Identity, environment: [wall]);
            player.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            Check(player.OnLadder, "custom surface was not climbable");
        });
    }
}
