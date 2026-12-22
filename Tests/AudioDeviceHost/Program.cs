using System.Diagnostics;
using System.Runtime.InteropServices;
using Luo.Audio;

internal static class Program
{
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeStart(uint processId, out IntPtr probe);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern int LuoProbeDrain(IntPtr probe, out ulong samples, out double peak, out double squares);
    [DllImport("LuoAudioLoopbackProbe", CallingConvention = CallingConvention.Cdecl)]
    private static extern void LuoProbeStop(IntPtr probe);

    private static void WriteTone(string path)
    {
        const int rate = 44100, frames = rate * 3 / 4;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8); writer.Write(36 + frames * 2); writer.Write("WAVE"u8);
        writer.Write("fmt "u8); writer.Write(16); writer.Write((ushort)1); writer.Write((ushort)1);
        writer.Write(rate); writer.Write(rate * 2); writer.Write((ushort)2); writer.Write((ushort)16);
        writer.Write("data"u8); writer.Write(frames * 2);
        for (int i = 0; i < frames; i++)
        {
            double fade = Math.Min(1, Math.Min(i, frames - 1 - i) / (rate * .02));
            writer.Write((short)(32767 * .025 * fade * Math.Sin(2 * Math.PI * 440 * i / rate)));
        }
    }

    [MTAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1 && !(args.Length == 3 && args[1] == "--clip"))
        { Console.Error.WriteLine("Usage: Luo.AudioDeviceHost <fixture directory> [--clip <audio file>]"); return 2; }
        IntPtr probe = IntPtr.Zero;
        try
        {
            string root = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(root);
            string asset = args.Length == 3 ? "probe-clip.wav" : "probe-tone.wav";
            if (args.Length == 3) File.Copy(Path.GetFullPath(args[2]), Path.Combine(root, asset));
            else WriteTone(Path.Combine(root, asset));
            using var audio = new AudioSystem(root);
            var info = AudioSystem.InspectFile(Path.Combine(root, asset));
            if (info.SampleRate <= 0 || info.Frames <= 0) throw new InvalidDataException("Invalid audio duration.");
            double durationMs = 1000.0 * info.Frames / info.SampleRate;
            if (durationMs > 10000) throw new InvalidDataException("Probe clips must be at most 10 seconds.");
            int observeMs = Math.Max(1300, (int)Math.Ceiling(durationMs + 550));
            Console.WriteLine($"Asset={asset} frames={info.Frames} rate={info.SampleRate} observeMs={observeMs}");
            uint sound = audio.Load(asset);
            int rejected = LuoProbeStart(0, out IntPtr invalidProbe);
            if (rejected != unchecked((int)0x80070005) || invalidProbe != IntPtr.Zero)
                throw new InvalidOperationException("The probe must reject other process IDs.");
            Marshal.ThrowExceptionForHR(LuoProbeStart((uint)Environment.ProcessId, out probe));
            uint voice = audio.Play(sound, volume: .4f);
            ulong samples = 0;
            double peak = 0, squares = 0;
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < observeMs)
            {
                Marshal.ThrowExceptionForHR(LuoProbeDrain(probe, out ulong count, out double p, out double s));
                samples += count; peak = Math.Max(peak, p); squares += s;
                Thread.Sleep(10);
            }
            audio.Stop(voice);
            audio.Unload(sound);
            double rms = samples == 0 ? 0 : Math.Sqrt(squares / samples);
            Console.WriteLine($"Process loopback samples={samples} peak={peak:F6} rms={rms:F6} elapsedMs={clock.ElapsedMilliseconds}");
            if (samples < 4410 || peak < .001 || rms < .0003)
                throw new InvalidOperationException("The generated tone was not detected in the process audio stream.");
            Console.WriteLine("PASS engine audio reached the Windows process audio stream");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (probe != IntPtr.Zero) LuoProbeStop(probe); }
    }
}
