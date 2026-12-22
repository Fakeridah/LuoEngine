using System.Numerics;
using System.Reflection;
using LUO.Game.Movement;
using Luo.Engine;

namespace Luo.Gameplay.Tests;

// Compare the source's near-horizontal plane treatment with the actual slide solver.
internal static class MovementSlidePlaneSuite
{
    public static void Run(Action<string, Action> run)
    {
        run("step recovers only a supported face on the same body", () =>
        {
            foreach (int sign in new[] { -1, 1 })
            foreach (string sample in new[] { "valid", "other body", "other normal", "unsupported" })
            {
                using var world = new BoxTestWorld();
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
                player.SetGravity(sign);
                Vector3 up = player.Up;
                Vector3 face = new(0, sign * .76604444f, -.64278764f);
                Vector3 edge = new(0, sign * .6f, -.8f);
                Vector3 point = Vector3.Zero;
                world.SweepOverride = (center, half, delta) =>
                {
                    if (half == Vector3.Zero)
                    {
                        // Only the vertical confirmation ray sees the face.
                        if (MathF.Abs(delta.Z) > 1e-6f) return Array.Empty<PhysicsHit>();
                        return new[] { new PhysicsHit(sample == "other body" ? 2u : 1u, 1, .5f, 0,
                            sample == "other normal" ? up : face,
                            point + (sample == "unsupported" ? face * .02f : Vector3.Zero)) };
                    }
                    if (Vector3.Dot(delta, up) >= 0) return Array.Empty<PhysicsHit>();
                    Vector3 at = center + delta * .5f;
                    float support = Vector3.Dot(Vector3.Abs(face), half);
                    point = at - up * (support / Vector3.Dot(face, up));
                    return new[] { new PhysicsHit(1, 1, .5f, 0, edge, point) };
                };
                var type = typeof(SourcePlayer).GetNestedType("SlideResult", BindingFlags.NonPublic)!;
                object ordinary = Activator.CreateInstance(type,
                    new object[] { Vector3.Zero, new Vector3(7, 0, 0), true })!;
                var step = typeof(SourcePlayer).GetMethod("TryStep", BindingFlags.NonPublic | BindingFlags.Instance)!;
                object result = step.Invoke(player, [Vector3.Zero, Vector3.UnitX, .01f, ordinary])!;
                Vector3 velocity = (Vector3)type.GetProperty("Velocity")!.GetValue(result)!;
                float expected = sample == "valid" ? 1 : 7;
                if (MathF.Abs(velocity.X - expected) > 1e-5f)
                    throw new Exception($"gravity={sign} sample={sample} velocity={velocity}");
            }
        });
        run("step selection requires a meaningful planar gain", () =>
        {
            foreach (int sign in new[] { -1, 1 })
            foreach (float gainSquared in new[] { 0f, .5e-6f, 2e-6f })
            {
                using var world = new BoxTestWorld();
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
                player.SetGravity(sign);
                float riseTrace = 0, fallTrace = 0;
                world.SweepOverride = (center, half, delta) =>
                {
                    float vertical = Vector3.Dot(delta, player.Up);
                    if (vertical > 0) riseTrace = vertical;
                    if (vertical >= 0) return Array.Empty<PhysicsHit>();
                    fallTrace = -vertical;
                    return new[] { new PhysicsHit(1, 1, .99f, 0, player.Up, Vector3.Zero) };
                };
                var type = typeof(SourcePlayer).GetNestedType("SlideResult", BindingFlags.NonPublic)!;
                float ordinaryDistance = MathF.Sqrt(.01f * .01f - gainSquared);
                object ordinary = Activator.CreateInstance(type,
                    new object[] { new Vector3(ordinaryDistance, 0, 0), new Vector3(7, 0, 0), true })!;
                var step = typeof(SourcePlayer).GetMethod("TryStep", BindingFlags.NonPublic | BindingFlags.Instance)!;
                object result = step.Invoke(player, [Vector3.Zero, Vector3.UnitX, .01f, ordinary])!;
                Vector3 velocity = (Vector3)type.GetProperty("Velocity")!.GetValue(result)!;
                float traceDistance = 18.03125f * SourcePlayer.UnitPerHu;
                if (MathF.Abs(riseTrace - traceDistance) > 1e-6f || MathF.Abs(fallTrace - traceDistance) > 1e-6f)
                    throw new Exception($"step trace rise={riseTrace:R} fall={fallTrace:R}");
                float expected = gainSquared > 1e-6f ? 1 : 7;
                if (MathF.Abs(velocity.X - expected) > 1e-5f)
                    throw new Exception($"gravity={sign} gainSquared={gainSquared:R} velocity={velocity}");
            }
        });
        run("slide handles degenerate and unnormalized planes", () =>
        {
            foreach (var (normal, expected) in new[]
            {
                (Vector3.Zero, new Vector3(5, 0, 1)),
                (new Vector3(float.NaN, 0, 0), new Vector3(5, 0, 1)),
                (new Vector3(-3, 0, 0), new Vector3(0, 0, 1))
            })
            {
                using var world = new BoxTestWorld();
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
                int casts = 0;
                world.SweepOverride = (center, half, delta) => ++casts == 1
                    ? new[] { new PhysicsHit(1, 1, .5f, 0, normal, Vector3.Zero) }
                    : Array.Empty<PhysicsHit>();
                var slide = typeof(SourcePlayer).GetMethod("Slide", BindingFlags.NonPublic | BindingFlags.Instance)!;
                object result = slide.Invoke(player, [Vector3.Zero, new Vector3(5, 0, 1), .1f, 0u])!;
                Vector3 actual = (Vector3)result.GetType().GetProperty("Velocity")!.GetValue(result)!;
                if (!float.IsFinite(actual.LengthSquared()) || Vector3.Distance(actual, expected) > 1e-5f)
                    throw new Exception($"normal={normal} velocity={actual}");
            }
        });
        run("slide normal threshold for both gravity directions", () =>
        {
            foreach (int sign in new[] { -1, 1 })
            foreach (float tilt in new[] { 0.00005f, 0.0002f })
            {
                using var world = new BoxTestWorld();
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
                player.SetGravity(sign);
                Vector3 normal = Vector3.Normalize(new(-1, sign * tilt, 0));
                int casts = 0;
                world.SweepOverride = (center, half, delta) => ++casts == 1
                    ? new[] { new PhysicsHit(1, 1, .5f, 0, normal, Vector3.Zero) }
                    : Array.Empty<PhysicsHit>();
                var slide = typeof(SourcePlayer).GetMethod("Slide", BindingFlags.NonPublic | BindingFlags.Instance)!;
                object result = slide.Invoke(player, [Vector3.Zero, new Vector3(5, 0, 1), .1f, 0u])!;
                Vector3 actual = (Vector3)result.GetType().GetProperty("Velocity")!.GetValue(result)!;
                // GokzKzTimerMovement.TrySlideMove flattens |dot(normal, up)| < 0.0001.
                if (tilt < .0001f && MathF.Abs(actual.Y) > 1e-7f)
                    throw new Exception($"gravity={sign} tilt={tilt:R} vertical={actual.Y:R}");
                if (tilt > .0001f && MathF.Abs(actual.Y - sign * .001f) > 1e-6f)
                    throw new Exception($"gravity={sign} tilt={tilt:R} vertical={actual.Y:R}");
            }
        });
    }
}
