using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

public static class MovementGeometrySuite
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Box(IPhysicsWorld world, uint id, Vector3 center, Vector3 half) =>
        world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = half }, center, Quaternion.Identity, Vector3.One, id);

    private static InputState Forward() => new() { Move = new(0, 1) };

    public static void RunSlopes(Action<string, Action> run, Func<IPhysicsWorld> create)
    {
        run("Jolt ramp and flat transitions", () =>
        {
            foreach (float degrees in new[] { 20f, 40f })
            foreach (float heading in new[] { 0f, 37f, 90f, 160f })
            foreach (bool uphill in new[] { false, true })
            {
                using var world = create();
                float angle = degrees * MathF.PI / 180;
                var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, uphill ? -angle : angle);
                var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading * MathF.PI / 180);
                var rotation = Quaternion.Concatenate(tilt, yaw);
                Vector3 normal = Vector3.Transform(Vector3.UnitY, rotation);
                Vector3 forward = Vector3.Transform(Vector3.UnitZ, yaw);
                float z = uphill ? 2 : -2;
                Vector3 topCenter = new(0, 2 * MathF.Tan(angle), z);
                world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(4, .2f, 2 / MathF.Cos(angle)) },
                    Vector3.Transform(topCenter, yaw) - normal * .2f, rotation, Vector3.One, 1);
                world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(4, .2f, 2) },
                    Vector3.Transform(new(0, -.2f, uphill ? -2 : 2), yaw), yaw, Vector3.One, 2);
                var p = new SourcePlayer(world, Vector3.Transform(new Vector3(0, uphill ? 0 : 2.5f * MathF.Tan(angle) +
                    SourcePlayer.Radius * MathF.Tan(angle), -2.5f), yaw), yaw, MovementMode.KzTimer);
                p.SetVelocity(forward * (250 * SourcePlayer.UnitPerHu));
                for (int i = 0; i < 120; i++)
                {
                    p.Step(Forward(), SourcePlayer.TickInterval);
                    Check(p.Grounded, $"angle={degrees} uphill={uphill} tick={p.Tick} feet={p.Feet}");
                }
                Check(Vector3.Dot(p.Feet, forward) > 1 && MathF.Abs(p.HorizontalSpeedHu - 250) < .1f,
                    $"angle={degrees} heading={heading} uphill={uphill} tick={p.Tick} feet={p.Feet} speed={p.HorizontalSpeedHu}");
                Console.WriteLine($"  Jolt ramp={degrees} deg heading={heading} uphill={uphill} tick={p.Tick} feet={p.Feet} speed={p.HorizontalSpeedHu:F4} HU/s");
            }
        });
        run("Jolt walkable slope normal boundary", () =>
        {
            foreach (float degrees in new[] { 20f, 45f, 45.5f, 45.6f, 46f, 55f })
            {
                using var world = create();
                float angle = degrees * MathF.PI / 180;
                var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
                Vector3 normal = Vector3.Transform(Vector3.UnitY, rotation);
                world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(6, .2f, 8) },
                    new(0, -.2f, 0), rotation, Vector3.One, 1);
                float z = -3;
                float y = -.2f + (.2f - normal.Z * (z - SourcePlayer.Radius + .001f)) / normal.Y + .01f;
                var p = new SourcePlayer(world, new(0, y, z), Quaternion.Identity, MovementMode.KzTimer);
                p.SetVelocity(new(0, -20, 0));
                p.Step(new InputState(), SourcePlayer.TickInterval);
                bool walkable = normal.Y >= .7f;
                Check(p.Grounded == walkable, $"angle={degrees} normal={normal.Y:F6} tick={p.Tick} grounded={p.Grounded} feet={p.Feet}");
                Console.WriteLine($"  Jolt slope={degrees} deg normalY={normal.Y:F6} tick={p.Tick} grounded={p.Grounded} speed={p.HorizontalSpeedHu:F4} HU/s");
            }
        });
    }

    public static void Run(Action<string, Action> run, string name, Func<IPhysicsWorld> create)
    {
        run(name + " walkable floor seams", () =>
        {
            foreach (float gapHu in new[] { 0f, 1f, 8f, 24f })
            {
                using var world = create();
                float gap = gapHu * SourcePlayer.UnitPerHu;
                float halfLength = 3 - gap / 4;
                Box(world, 1, new(0, -.2f, -3 - gap / 4), new(4, .2f, halfLength));
                Box(world, 2, new(0, -.2f, 3 + gap / 4), new(4, .2f, halfLength));
                var p = new SourcePlayer(world, new(0, 0, -2.5f), Quaternion.Identity, MovementMode.KzTimer);
                p.SetVelocity(Vector3.UnitZ * (250 * SourcePlayer.UnitPerHu));
                for (int i = 0; i < 140; i++)
                {
                    p.Step(Forward(), SourcePlayer.TickInterval);
                    Check(p.Grounded, $"gap={gapHu} HU tick={p.Tick} feet={p.Feet} velocity={p.Velocity}");
                }
                Check(p.Feet.Z > 2, $"gap={gapHu} HU stalled at {p.Feet}");
                Console.WriteLine($"  {name} seam={gapHu} HU tick={p.Tick} z={p.Feet.Z:F4} speed={p.HorizontalSpeedHu:F4} HU/s");
            }
        });
        run(name + " narrow passage hull clearance", () =>
        {
            foreach (float widthHu in new[] { 31f, 34f })
            {
                using var world = create();
                float halfGap = widthHu * SourcePlayer.UnitPerHu / 2;
                Box(world, 1, new(0, -.2f, 0), new(4, .2f, 8));
                Box(world, 2, new(-halfGap - .5f, 1.5f, 1), new(.5f, 1.5f, 2));
                Box(world, 3, new(halfGap + .5f, 1.5f, 1), new(.5f, 1.5f, 2));
                var p = new SourcePlayer(world, new(0, 0, -3), Quaternion.Identity, MovementMode.KzTimer);
                for (int i = 0; i < 180; i++) p.Step(Forward(), SourcePlayer.TickInterval);
                Check(p.Grounded && (widthHu < 32 ? p.Feet.Z < -1 : p.Feet.Z > 3),
                    $"width={widthHu} HU tick={p.Tick} feet={p.Feet}");
                Console.WriteLine($"  {name} passage={widthHu} HU tick={p.Tick} z={p.Feet.Z:F4}");
            }
        });
        run(name + " step height boundary", () =>
        {
            foreach (float heightHu in new[] { 17f, 19f })
            {
                using var world = create();
                float height = heightHu * SourcePlayer.UnitPerHu;
                Box(world, 1, new(0, -.2f, 0), new(4, .2f, 8));
                Box(world, 2, new(0, height / 2, 3), new(4, height / 2, 3));
                var p = new SourcePlayer(world, new(0, 0, -2.5f), Quaternion.Identity, MovementMode.KzTimer);
                for (int i = 0; i < 160; i++) p.Step(Forward(), SourcePlayer.TickInterval);
                Check(p.Grounded && (heightHu < 18 ? p.Feet.Z > 2 && p.Feet.Y > height - .01f : p.Feet.Z < 0),
                    $"height={heightHu} HU tick={p.Tick} feet={p.Feet}");
                Console.WriteLine($"  {name} step={heightHu} HU tick={p.Tick} feet={p.Feet} speed={p.HorizontalSpeedHu:F4} HU/s");
            }
        });
    }
}
