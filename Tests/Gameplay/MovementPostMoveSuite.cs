using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class MovementPostMoveSuite
{
    internal static void Run(Action<string, Action> run, string backend, Func<IPhysicsWorld> create)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        foreach (var mode in Enum.GetValues<MovementMode>())
        {
            foreach (int sign in new[] { 1, -1 })
            foreach (bool crouched in new[] { false, true })
            {
                run($"{backend} {mode} post-move separation gravity={sign} crouched={crouched}", () =>
                {
                    using var world = create();
                    world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.4f, .1f, .4f) },
                        new(0, sign * .1f, 0), Quaternion.Identity, Vector3.One, 1);
                    var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                    player.RestorePose(Vector3.Zero, Quaternion.Identity, Vector3.Zero, sign, crouched, crouched ? 1 : 0);
                    Check(!player.IsClear(player.Feet, sign, crouched), "fixture must start embedded");
                    player.Step(new InputState { Crouch = crouched }, SourcePlayer.TickInterval);
                    float height = sign * player.Feet.Y;
                    Check(height > .19f && height < .23f, $"unexpected separation {player.Feet}");
                    Check(player.IsClear(player.Feet, sign, player.Crouched), "committed hull remains embedded");
                });
            }

            run($"{backend} {mode} frozen movement does not separate", () =>
            {
                using var world = create();
                world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.4f, .1f, .4f) },
                    new(0, .1f, 0), Quaternion.Identity, Vector3.One, 1);
                var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
                player.SetFrozen(true);
                player.Step(new InputState(), SourcePlayer.TickInterval);
                Check(player.Feet == Vector3.Zero, $"frozen player moved {player.Feet}");
            });
        }
    }
}
