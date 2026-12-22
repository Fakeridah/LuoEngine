using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Audio;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;

internal static class Program
{
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeStart(uint processId, out IntPtr probe);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeDrain(IntPtr probe, out ulong samples, out double peak, out double squares);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern void LuoProbeStop(IntPtr probe);

    private sealed class MemoryStore : ISaveStore
    {
        private readonly Dictionary<string, object?> values = new();
        public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
        public void Write<T>(string key, T value) => values[key] = value;
    }

    [MTAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Expected LUO content root."); return 2; }
        IntPtr probe = IntPtr.Zero;
        try
        {
            using var world = new BoxTestWorld();
            using var audio = new AudioSystem(args[0]);
            var floor = new SceneObject
            {
                Id = 10, Name = "floor", Position = new(0, -.2f, 3), Visible = false,
                Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(5, .2f, 10) }
            };
            var level = new LevelData { Id = "test.coordinate.start", Name = "Landing device test", Objects = [floor] };
            uint body = world.AddBody(floor.Collider!, floor.Position, floor.Rotation, floor.Scale, floor.Id);
            var context = new GameContext
            {
                Physics = world, Audio = audio, Level = level,
                Bodies = new Dictionary<uint, uint> { [floor.Id] = body }, Saves = new MemoryStore(),
                RequestLevel = _ => throw new InvalidOperationException("Unexpected level request"),
                RequestExit = () => throw new InvalidOperationException("Unexpected exit"),
                Log = Console.WriteLine
            };
            var game = new LuoGameModule();
            game.Initialize(context);
            try
            {
                const float dt = 1f / 128;
                void Step(InputState input)
                {
                    game.FixedUpdate(context, input, dt);
                    world.Step(dt);
                    game.Update(context, dt);
                    audio.Update();
                }
                for (int i = 0; i < 4; i++) Step(new());
                if (game.Player is not { Grounded: true }) throw new InvalidOperationException("Player did not settle.");
                // Decode before starting capture. The game will reuse the cached sound on landing.
                audio.Load("Audio/landing.wav");
                Marshal.ThrowExceptionForHR(LuoProbeStart((uint)Environment.ProcessId, out probe));
                (ulong Samples, double Peak, double Rms) Observe(int milliseconds)
                {
                    ulong samples = 0;
                    double peak = 0, squares = 0;
                    var clock = Stopwatch.StartNew();
                    while (clock.ElapsedMilliseconds < milliseconds)
                    {
                        Marshal.ThrowExceptionForHR(LuoProbeDrain(probe, out ulong count, out double p, out double s));
                        samples += count; peak = Math.Max(peak, p); squares += s;
                        audio.Update();
                        Thread.Sleep(10);
                    }
                    return (samples, peak, samples == 0 ? 0 : Math.Sqrt(squares / samples));
                }
                var baseline = Observe(350);
                Step(new() { JumpPressed = true });
                if (game.Player is not { Grounded: false }) throw new InvalidOperationException("Jump did not start.");
                for (int i = 0; i < 160; i++) Step(new());
                if (game.Player is not { Grounded: true }) throw new InvalidOperationException("Player did not land.");
                var landing = Observe(1300);
                Console.WriteLine("RESULT " + JsonSerializer.Serialize(new { baseline, landing },
                    new JsonSerializerOptions { IncludeFields = true }));
                if (baseline.Peak > .0001) throw new InvalidOperationException("Unexpected audio before jumping.");
                if (landing.Samples < 4410 || landing.Peak < .001 || landing.Rms < .0003)
                    throw new InvalidOperationException("Landing did not reach the process audio stream.");
                Console.WriteLine("PASS game landing reached the current process audio stream");
            }
            finally { game.Shutdown(context); }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (probe != IntPtr.Zero) LuoProbeStop(probe); }
    }
}
