using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Luo.Audio;
using Luo.Engine;
using Luo.Rendering;
using LuoPlayer;
using LUO.Game;
using Luo.Gameplay.Tests;

internal static class Program
{
    const int Width = 960, Height = 540;
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint renderer, uint target, nint data, nuint size);

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    static T Field<T>(object value, string name) =>
        (T)(value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(value)
            ?? throw new MissingFieldException(value.GetType().Name, name));

    sealed class Store : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }
    sealed class MutedAudio : IAudioSystem
    {
        readonly AudioSystem inner;
        public AudioVoicePosition Position { get; private set; }
        public int Queries { get; private set; }
        public bool QuerySucceeded { get; private set; }
        public MutedAudio(string root) => inner = new(root);
        public uint Load(string asset) => inner.Load(asset);
        public void Unload(uint sound) => inner.Unload(sound);
        public uint Play(uint sound, float volume = 1, bool loop = false, System.Numerics.Vector3? position = null,
            float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1) =>
            inner.Play(sound, 0, loop, position, maxDistance, bus, pitch);
        public bool TryGetVoicePosition(uint voice, out AudioVoicePosition position)
        {
            Queries++;
            QuerySucceeded = inner.TryGetVoicePosition(voice, out position);
            if (QuerySucceeded) Position = position;
            return QuerySucceeded;
        }
        public void Stop(uint voice) => inner.Stop(voice);
        public void SetVoicePosition(uint voice, System.Numerics.Vector3 position) => inner.SetVoicePosition(voice, position);
        public void SetVoiceVolume(uint voice, float volume) => inner.SetVoiceVolume(voice, 0);
        public void SetListener(System.Numerics.Vector3 position, System.Numerics.Vector3 right) => inner.SetListener(position, right);
        public void SetBusVolume(AudioBus bus, float volume) => inner.SetBusVolume(bus, volume);
        public void Update() => inner.Update();
        public void Dispose() => inner.Dispose();
    }

    static unsafe int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Pass capture library and game root.");
        string root = Path.GetFullPath(args[1]);
        nint lib = NativeLibrary.Load(Path.GetFullPath(args[0]));
        NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly, (name, _, _) => name == "LuoNative" ? lib : 0);
        var arm = Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(lib, "LuoCaptureArmMainReadback"));
        var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib, "LuoCaptureReadback"));
        nint window = CreateWindowExW(0, "STATIC", "Test1 hidden clock", 0x00cf0000, 0, 0, Width, Height, 0, 0, 0, 0);
        Check(window != 0, "hidden window");
        try
        {
            using var bridge = new RendererBridge(window, Width, Height);
            nint renderer = Field<nint>(Field<Renderer>(bridge, "renderer"), "handle");
            using var world = new BoxTestWorld();
            using var audio = new MutedAudio(root);
            var level = LuoJson.Read<LevelData>(Path.Combine(root, "Diagnostics", "Test1", "level.json"));
            var context = new GameContext {
                Physics = world, Audio = audio, Level = level, Bodies = new Dictionary<uint, uint>(), Saves = new Store(),
                RequestLevel = _ => { }, RequestExit = () => { }
            };
            var module = new Test1DiagnosticModule();
            module.Initialize(context);
            try
            {
                Check(audio.QuerySucceeded && audio.Position.Loop && audio.Position.FrameCount > 0, "audio clock started");
                Check(context.Rendering.Videos.Count == 1 && !context.Rendering.Videos[0].Loop &&
                    context.Rendering.Videos[0].NonBlocking, "nonloop video driven by audio");
                var watch = Stopwatch.StartNew();
                ulong previous = 0, pauseStart = 0;
                bool paused = false, resumed = false, crossed = false, captured = false;
                int beforeLoopGood = 0, afterLoopGood = 0, lateFrames = 0, frames = 0;
                double maxLag = 0;
                while (watch.Elapsed.TotalSeconds < 25)
                {
                    int queries = audio.Queries;
                    module.Update(context, 1f / 60);
                    Check(audio.Queries == queries + 1 && audio.QuerySucceeded, "audio clock lost");
                    var pos = audio.Position;
                    Check(pos.FramesPlayed >= previous && pos.SampleRate > 0, "audio clock moved backwards");
                    previous = pos.FramesPlayed;
                    double phase = (double)(pos.FramesPlayed % (ulong)pos.FrameCount) / pos.SampleRate;
                    Check(Math.Abs(context.Rendering.VideoTimeSeconds - phase) < 1e-8, "game phase differs from audio");
                    bool looped = pos.FramesPlayed >= (ulong)pos.FrameCount;
                    if (looped) crossed = true;
                    if (!looped && phase >= 1 && !paused)
                    {
                        module.Command(context, "pause");
                        Check(context.Paused, "pause");
                        paused = true; pauseStart = pos.FramesPlayed;
                    }
                    if (paused && !resumed && phase >= 1.8)
                    {
                        Check(pos.FramesPlayed > pauseStart, "audio did not advance during pause");
                        module.Command(context, "pause");
                        Check(!context.Paused, "resume");
                        resumed = true;
                    }
                    bridge.Render(context, root);
                    var videos = Field<System.Collections.IDictionary>(bridge, "videos");
                    var entry = (System.Runtime.CompilerServices.ITuple)videos["test1-video"]!;
                    var video = (VideoTexture)entry[2]!;
                    var frame = Field<object>(video, "current");
                    long timestamp = (long)(frame.GetType().GetProperty("Time")?.GetValue(frame)
                        ?? throw new MissingMemberException("frame Time"));
                    double videoSeconds = timestamp / 10_000_000.0;
                    if (phase >= .75 && phase <= (looped ? 2 : 9.5))
                    {
                        double lag = phase - videoSeconds;
                        maxLag = Math.Max(maxLag, lag);
                        if (lag >= -.05 && lag <= .75)
                        {
                            if (looped) afterLoopGood++; else beforeLoopGood++;
                            if (looped && !captured)
                            {
                                Check(arm(renderer) == 1, "arm readback");
                                bridge.Render(context, root);
                                byte[] pixels = new byte[Width * Height * 4];
                                fixed (byte* data = pixels) Check(read(renderer, 0, (nint)data, (nuint)pixels.Length) == 1, "readback");
                                Check(pixels.Where((_, i) => i % 4 != 3).Any(v => v != 0), "empty frame");
                                Console.WriteLine("GPU FRAME phase=" + phase.ToString("F6") +
                                    " video=" + videoSeconds.ToString("F6") + " sha256=" + Convert.ToHexString(SHA256.HashData(pixels)));
                                captured = true;
                            }
                        }
                        else lateFrames++;
                    }
                    frames++;
                    if (looped && phase >= 2) break;
                    Thread.Sleep(25);
                }
                Check(crossed && paused && resumed && captured && beforeLoopGood >= 3 && afterLoopGood >= 3,
                    "audio/video did not converge across the loop");
                Console.WriteLine($"MEDIA HOST frames={frames} beforeLoopGood={beforeLoopGood} afterLoopGood={afterLoopGood} " +
                    $"lateFrames={lateFrames} maxLagSeconds={maxLag:F6} elapsedSeconds={watch.Elapsed.TotalSeconds:F6}");
            }
            finally { module.Shutdown(context); }
        }
        finally { DestroyWindow(window); }
        return 0;
    }
}
