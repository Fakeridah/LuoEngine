using System.Numerics;
using Luo.Engine;
using Luo.Runtime;

namespace LuoPlayer;

// One JSON line per fixed tick: the exact inputs fed to the simulation plus
// the camera eye, so a played session can be replayed offline tick-for-tick.
internal static class InputRecording
{
    public static string FormatTickInput(InputState input, Vector3 eye) =>
        $"{{\"look\":[{input.Look.X:R},{input.Look.Y:R}],\"move\":[{input.Move.X:R},{input.Move.Y:R}]," +
        $"\"pf\":{(input.PrimaryFirePressed ? 1 : 0)},\"sf\":{(input.SecondaryFirePressed ? 1 : 0)}," +
        $"\"fw\":{(input.MoveForwardHeld ? 1 : 0)},\"bk\":{(input.MoveBackHeld ? 1 : 0)}," +
        $"\"lf\":{(input.MoveLeftHeld ? 1 : 0)},\"rt\":{(input.MoveRightHeld ? 1 : 0)}," +
        $"\"jp\":{(input.JumpPressed ? 1 : 0)},\"cr\":{(input.Crouch ? 1 : 0)}," +
        $"\"eye\":[{eye.X:R},{eye.Y:R},{eye.Z:R}]}}";
}
