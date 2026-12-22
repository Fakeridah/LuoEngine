using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class PlayerCollisionLayerSuite
{
    public static void Run(Action<string, Action> run, string name, Func<IPhysicsWorld> create)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
        static void Box(IPhysicsWorld world, uint id, uint layer, Vector3 center, Vector3 half)
        {
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, Layer = layer, HalfExtents = half },
                center, Quaternion.Identity, Vector3.One, id);
        }

        run(name + " player collision layers and live matrix", () =>
        {
            using var world = create();
            Box(world, 1, 0, new(0, -.2f, 2), new(4, .2f, 8));
            Box(world, 2, 2, new(0, 1, 1.3f), new(2, 1, .05f));
            Box(world, 3, 8, new(0, 1, 2.4f), new(2, 1, .05f));
            Box(world, 4, 0, new(0, 1, 4), new(2, 1, .05f));
            var layers = new LayerTagSettings();
            layers.SetCollision(9, 8, false);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, layerTags: layers, playerLayer: 9);
            Check(player.IsClear(new(0, 0, 1.3f), 1), "Ignore Raycast must be excluded");
            Check(player.IsClear(new(0, 0, 2.4f), 1), "disabled layer must be excluded");
            Check(!player.IsClear(new(0, 0, 4), 1), "default layer must remain solid");
            Check(player.TryRecoverPosition(new(0, 0, 2.4f), 1, false, out var recovered)
                && recovered == new Vector3(0, 0, 2.4f), "ignored overlap must not depenetrate");
            var forward = new InputState { Move = new(0, 1) };
            for (int i = 0; i < 180; i++) player.Step(forward, SourcePlayer.TickInterval);
            Check(player.Feet.Z > 3.6f && player.Feet.Z < 3.8f, $"solid wall position {player.Feet}");
            layers.SetCollision(9, 8, true);
            player.Reset(Vector3.Zero, Quaternion.Identity);
            Check(!player.IsClear(new(0, 0, 2.4f), 1), "enabled layer must block clearance");
            for (int i = 0; i < 180; i++) player.Step(forward, SourcePlayer.TickInterval);
            Check(player.Feet.Z > 1.95f && player.Feet.Z < 2.15f, $"enabled wall position {player.Feet}");
        });
        run(name + " water sensors retain all layers", () =>
        {
            using var world = create();
            var sensor = new ColliderSpec { Kind = ShapeKind.Box, Layer = 2, Sensor = true,
                HalfExtents = new(5, 5, 5) };
            world.AddBody(sensor, Vector3.Zero, Quaternion.Identity, Vector3.One, 10);
            var water = new SceneObject { Id = 10, Role = "water", Collider = sensor };
            var layers = new LayerTagSettings(); layers.SetCollision(9, 2, false);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity,
                environment: new[] { water }, layerTags: layers, playerLayer: 9);
            player.Step(new InputState(), SourcePlayer.TickInterval);
            Check(player.Water == WaterLevel.Eyes, $"water level {player.Water}");
        });
        run(name + " portal occupancy respects player layers", () =>
        {
            using var world = create();
            var level = PortalFixture.Level();
            level.Objects.Add(new SceneObject { Id = 4, Position = new(9.55f, 1, .75f),
                Collider = new ColliderSpec { Kind = ShapeKind.Box, Layer = 8, HalfExtents = new(.05f, .8f, .1f) } });
            PortalFixture.Populate(world, level);
            var layers = new LayerTagSettings();
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity,
                environment: level.Objects, layerTags: layers, playerLayer: 9);
            var feet = new Vector3(.15f, 0, .9f);
            Check(!player.IsClear(feet, 1), "enabled remote obstacle must block");
            layers.SetCollision(9, 8, false);
            Check(player.IsClear(feet, 1), "disabled remote obstacle must not block");
        });
    }
}
