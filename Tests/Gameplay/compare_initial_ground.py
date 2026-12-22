'''Compare first-jump and real-landing perfect-jump flags with the saved Unity method.'''
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.sax.saxutils import escape
import argparse
import hashlib
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def block(source, signature):
    start = source.index(signature)
    opening = source.index('{', start)
    depth = 1
    for i in range(opening + 1, len(source)):
        if source[i] == '{':
            depth += 1
        elif source[i] == '}':
            depth -= 1
            if depth == 0:
                return source[start:i + 1]
    raise ValueError('Unclosed source method')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--unity-root', type=Path, required=True)
    parser.add_argument('--native', action='store_true', help='Also test the Jolt backend')
    args = parser.parse_args()
    source = args.unity_root / 'Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs'
    method = block(source.read_text(encoding='utf-8-sig'), 'private bool IsHitPerfJump()')
    project = escape(str(ROOT / 'Games/LUO/LUO.Game.csproj'), {'"': '&quot;'})
    physics = escape(str(ROOT / 'Engine/Managed/Luo.Physics/Luo.Physics.csproj'), {'"': '&quot;'})
    boxes = escape(str(ROOT / 'Tests/Gameplay/BoxTestWorld.cs'), {'"': '&quot;'})
    with TemporaryDirectory(prefix='luo-initial-ground-') as temp:
        d = Path(temp)
        (d / 'Probe.csproj').write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
            '<Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="'
            + project + '" /><ProjectReference Include="' + physics + '" /><Compile Include="' + boxes + '" /></ItemGroup></Project>', encoding='utf8')
        (d / 'Program.cs').write_text(PROGRAM.replace('// SOURCE_METHOD', method), encoding='utf8')
        print(source.name, hashlib.sha256(source.read_bytes()).hexdigest(), flush=True)
        command = ['dotnet', 'run', '--project', str(d / 'Probe.csproj'), '-c', 'Release']
        if args.native:
            command += ['--', '--native']
        subprocess.run(command, check=True)


PROGRAM = r'''
using System.Numerics;
using Luo.Engine;
using Luo.Gameplay.Tests;
using Luo.Physics;
using LUO.Game.Movement;

enum GokzMode { Vanilla, SimpleKz, KzTimer }
sealed class Reference(GokzMode mode)
{
    private readonly GokzMode _mode = mode;
    private bool _wasOnLadder = false, _landedThisTick;
    private int _landingTick = -1, _movementTick, _lastJumpRequestTick = int.MinValue;
    public void Begin(bool jump)
    {
        _movementTick++;
        _landedThisTick = _landingTick == _movementTick - 1;
        if (jump) _lastJumpRequestTick = _movementTick;
    }
    public void Finish(bool startGrounded, bool finalGrounded)
    {
        if (!startGrounded && finalGrounded) _landingTick = _movementTick;
    }
    public bool Perfect() => _mode != GokzMode.Vanilla && IsHitPerfJump();
    // SOURCE_METHOD
}
static class Program
{
    static int Main(string[] args)
    {
        int failures = 0, checks = 0;
        var worlds = new List<(string, Func<IPhysicsWorld>)> { ("boxes", () => new BoxTestWorld()) };
        if (args.Contains("--native")) worlds.Add(("Jolt", () => new NativePhysicsWorld()));
        foreach (var (backend, create) in worlds)
        foreach (var mode in new[] { MovementMode.KzTimer, MovementMode.SimpleKz, MovementMode.Vanilla })
        foreach (int idle in new[] { 0, 1, 5 })
        {
            using var world = create();
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(50, .2f, 50) },
                new(0, -.2f, 0), Quaternion.Identity, Vector3.One, 1);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, mode);
            var reference = new Reference(Enum.Parse<GokzMode>(mode.ToString()));
            void Step(bool jump, bool initial = false)
            {
                bool start = initial || player.Grounded;
                reference.Begin(jump);
                player.Step(new InputState { JumpPressed = jump, JumpHeld = jump }, SourcePlayer.TickInterval);
                reference.Finish(start, player.Grounded);
            }
            for (int i = 0; i < idle; i++) Step(false, i == 0);
            Step(true, idle == 0);
            checks++;
            bool expected = reference.Perfect();
            Console.WriteLine($"{backend} {mode} idle={idle} first expected={expected} actual={player.LastJumpWasPerfect}");
            if (player.JumpCount != 1 || player.LastJumpWasPerfect != expected) failures++;
            int ticks = 0;
            while (!player.Grounded && ticks++ < 256) Step(false);
            if (!player.Grounded) throw new Exception("Did not land");
            Step(true);
            checks++;
            expected = reference.Perfect();
            Console.WriteLine($"{backend} {mode} idle={idle} afterLanding expected={expected} actual={player.LastJumpWasPerfect}");
            if (player.JumpCount != 2 || player.LastJumpWasPerfect != expected) failures++;
        }
        Console.WriteLine($"checks={checks} failures={failures}");
        return failures == 0 ? 0 : 1;
    }
}
'''


if __name__ == "__main__":
    main()
