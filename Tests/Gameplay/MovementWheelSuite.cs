using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class MovementWheelSuite
{
    private const float Dt = SourcePlayer.TickInterval;
    private static InputState Input(bool key = false, bool wheel = false, float forward = 0, bool duck = false) =>
        new()
        {
            Move = new(0, forward), JumpPressed = key, Crouch = duck,
            Pressed = wheel ? new HashSet<string>(StringComparer.Ordinal) { "WheelUp" } : new HashSet<string>()
        };

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(Action<string, Action> run, string name, Func<IPhysicsWorld> create)
    {
        run(name + " wheel-up is a single jump press", () =>
        {
            using var world = create();
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, .2f, 5) },
                new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
            foreach (var mode in Enum.GetValues<MovementMode>())
            {
                var key = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                var wheel = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                key.Step(Input(), Dt); wheel.Step(Input(), Dt);
                key.Step(Input(key: true, duck: true), Dt);
                wheel.Step(Input(wheel: true, duck: true), Dt);
                Check(wheel.JumpCount == 1 && !wheel.Grounded, mode + " wheel did not jump");
                for (int tick = 0; tick < 150; tick++)
                {
                    Check(Vector3.Distance(key.Feet, wheel.Feet) < 1e-5f &&
                        Vector3.Distance(key.Velocity, wheel.Velocity) < 1e-5f &&
                        key.Crouched == wheel.Crouched && key.JumpCount == wheel.JumpCount,
                        mode + " mismatch at tick " + wheel.Tick);
                    key.Step(Input(), Dt); wheel.Step(Input(), Dt);
                }
                Check(wheel.Grounded && wheel.JumpCount == 1, mode + " wheel was held");
            }
        });
        run(name + " wheel-up in water and on ladders", () =>
        {
            static SceneObject Volume(uint id, Vector3 position, Vector3 half, string role, bool sensor) => new()
            {
                Id = id, Position = position, Role = role,
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half, Sensor = sensor }
            };
            static void Add(IPhysicsWorld world, SceneObject obj) =>
                world.AddBody(obj.Collider!, obj.Position, obj.Rotation, obj.Scale, obj.Id);
            static void Equal(SourcePlayer a, SourcePlayer b, string label)
            {
                Check(Vector3.Distance(a.Feet, b.Feet) < 1e-5f && Vector3.Distance(a.Velocity, b.Velocity) < 1e-5f &&
                    a.Water == b.Water && a.OnLadder == b.OnLadder, label);
            }

            using (var world = create())
            {
                var water = Volume(2, Vector3.Zero, new(8, 1, 8), "water", true);
                Add(world, water);
                var key = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: [water]);
                var wheel = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, environment: [water]);
                key.Step(Input(key: true), Dt); wheel.Step(Input(wheel: true), Dt);
                Equal(key, wheel, "water jump"); Check(wheel.Velocity.Y > 90 * SourcePlayer.UnitPerHu, "water impulse");
            }
            using (var world = create())
            {
                world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, .2f, 5) },
                    new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
                var ladder = Volume(2, new(0, 2, 1), new(3, 2, .1f), "ladder", false);
                Add(world, ladder);
                var key = new SourcePlayer(world, new(0, 0, .59f), Quaternion.Identity, environment: [ladder]);
                var wheel = new SourcePlayer(world, new(0, 0, .59f), Quaternion.Identity, environment: [ladder]);
                for (int i = 0; i < 26; i++) { key.Step(Input(forward: 1), Dt); wheel.Step(Input(forward: 1), Dt); }
                Check(wheel.OnLadder, "ladder not acquired");
                key.Step(Input(key: true, forward: 1), Dt); wheel.Step(Input(wheel: true, forward: 1), Dt);
                Equal(key, wheel, "ladder jump"); Check(!wheel.OnLadder && wheel.Velocity.Z < 0, "ladder release");
            }
        });
    }
}
