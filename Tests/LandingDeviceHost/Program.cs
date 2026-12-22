using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Audio;
using Luo.Engine;
using LUO.Game.Movement;
using Luo.Gameplay.Tests;

internal static class Program
{
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeStart(uint processId, out IntPtr probe);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeDrain(IntPtr probe, out ulong samples, out double peak, out double squares);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern void LuoProbeStop(IntPtr probe);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    [MTAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        IntPtr probe = IntPtr.Zero;
        try
        {
            using var world = new BoxTestWorld();
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(15, .2f, 20) },
                new(0, -.2f, 3), Quaternion.Identity, Vector3.One, 1);
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, MovementMode.KzTimer);
            using var audio = new AudioSystem(args[0]);
            uint sound = audio.Load("Audio/landing.wav");
            audio.SetBusVolume(AudioBus.Effects, .4f);
            int cues = 0;
            void Step(InputState input)
            {
                player.Step(input, SourcePlayer.TickInterval);
                if (player.LandedAfterJump)
                {
                    audio.Play(sound, volume: 1, bus: AudioBus.Effects);
                    cues++;
                }
            }

            for (int i = 0; i < 4; i++) Step(new InputState());
            Check(player.Grounded && cues == 0, "Initial ground must be silent.");
            player.RestorePose(new(0, 2, 0), Quaternion.Identity, Vector3.Zero);
            for (int i = 0; i < 128; i++) Step(new InputState());
            Check(player.Grounded && cues == 0, "Unprompted fall must be silent.");

            Marshal.ThrowExceptionForHR(LuoProbeStart((uint)Environment.ProcessId, out probe));
            double baselinePeak = 0;
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 250)
            {
                Marshal.ThrowExceptionForHR(LuoProbeDrain(probe, out _, out double p, out _));
                baselinePeak = Math.Max(baselinePeak, p);
                Thread.Sleep(10);
            }
            Check(baselinePeak < .001, "Unexpected audio before the landing event.");
            Step(new InputState { JumpPressed = true });
            Check(!player.Grounded && cues == 0, "Jump must not play the landing sound.");
            for (int i = 0; i < 160; i++) Step(new InputState());
            Check(player.Grounded && cues == 1, "Expected exactly one landing event.");
            ulong samples = 0;
            double peak = 0, squares = 0;
            clock.Restart();
            while (clock.ElapsedMilliseconds < 1200)
            {
                audio.Update();
                Marshal.ThrowExceptionForHR(LuoProbeDrain(probe, out ulong n, out double p, out double s));
                samples += n; peak = Math.Max(peak, p); squares += s;
                Thread.Sleep(10);
            }
            for (int i = 0; i < 32; i++) Step(new InputState());
            Check(cues == 1, "Standing must not repeat the cue.");
            double rms = samples == 0 ? 0 : Math.Sqrt(squares / samples);
            Console.WriteLine($"KzTimer cues={cues} baselinePeak={baselinePeak:F6} samples={samples} peak={peak:F6} rms={rms:F6}");
            Check(samples >= 4410 && peak >= .001 && rms >= .0003, "Landing event did not reach process audio.");
            Console.WriteLine("PASS isolated player landing event reached Windows process audio.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (probe != IntPtr.Zero) LuoProbeStop(probe); }
    }
}

