using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using Luo.Rendering;
using LuoPlayer;

internal static class Program
{
    private const int Width = 640, Height = 360;
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool DestroyWindow(nint window);

    private sealed class NoSaves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }

    private static Renderer GetRenderer(RendererBridge bridge) =>
        (Renderer)(typeof(RendererBridge).GetField("renderer", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(bridge) ?? throw new MissingFieldException("renderer"));

    private static Dictionary<int, FrameImage> Sequence(nint window, string root, string mode)
    {
        using var world = new NativePhysicsWorld();
        var level = new LevelData
        {
            Id = "camera-contract", Objects =
            [
                new SceneObject { Id = 1, Mesh = "cube", Position = new(-1, 0, 3), Scale = new(1, 2, 1) },
                new SceneObject { Id = 2, Mesh = "cube", Position = new(2, .5f, 5), Scale = new(2, 1, 2) },
                new SceneObject { Id = 3, Mesh = "cube", Position = new(0, -1.5f, 3), Scale = new(15, 1, 15) }
            ]
        };
        var context = new GameContext
        {
            Physics = world, Level = level, Bodies = new Dictionary<uint, uint>(), Saves = new NoSaves(),
            RequestLevel = _ => throw new InvalidOperationException(), RequestExit = () => throw new InvalidOperationException()
        };
        context.Rendering.RenderScalePercent = 50;
        context.Rendering.Upscaling = SceneUpscalingMode.Temporal;
        context.Rendering.PostProcess = new ScenePostProcess { Antialiasing = SceneAntialiasingMode.Taa };
        using var bridge = new RendererBridge(window, Width, Height);
        var frames = new Dictionary<int, FrameImage>();
        for (int i = mode == "fresh" ? 16 : 0; i < 32; i++)
        {
            bool cut = i >= 16;
            int step = cut ? i - 16 : i;
            context.Camera.Position = new Vector3(cut ? 1.5f + step * .01f : step * .01f, 0, cut ? .5f : 0);
            context.Camera.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, cut ? .65f + step * .001f : step * .001f);
            if (i == 16 && mode == "request")
            {
                context.Camera.RequestTemporalHistoryReset();
                context.Camera.RequestTemporalHistoryReset();
            }
            if (i == 16 && mode == "direct") GetRenderer(bridge).ResetTemporalHistory(0);
            if (i is 15 or 16 or 23 or 31)
                context.FrameCaptures.Request(frame => frames.Add(i, frame), error => throw new InvalidOperationException("Capture failed", error));
            bridge.Render(context, root);
        }
        if (frames.Count != (mode == "fresh" ? 3 : 4)) throw new InvalidOperationException("Missing frames");
        return frames;
    }

    private static int PixelsOver8(FrameImage a, FrameImage b)
    {
        var x = a.Rgba.Span; var y = b.Rgba.Span;
        if (x.Length != y.Length) throw new InvalidOperationException("Frame size mismatch");
        int count = 0;
        for (int i = 0; i < x.Length; i += 4)
            if (Math.Max(Math.Abs(x[i] - y[i]), Math.Max(Math.Abs(x[i + 1] - y[i + 1]), Math.Abs(x[i + 2] - y[i + 2]))) > 8) count++;
        return count;
    }

    public static int Main(string[] args)
    {
        if (args.Length != 3) { Console.Error.WriteLine("native-dll shader-directory content-root"); return 2; }
        nint window = 0;
        try
        {
            nint native = NativeLibrary.Load(Path.GetFullPath(args[0]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly, (name, _, _) => name == "LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH", Path.Combine(Path.GetFullPath(args[1]), "Lit.hlsl"));
            window = CreateWindowExW(0, "STATIC", "Luo camera history test", 0x00cf0000, 0, 0, Width, Height, 0, 0, 0, 0);
            if (window == 0) throw new InvalidOperationException("Hidden window creation failed");
            var continuous = Sequence(window, args[2], "continuous");
            var requested = Sequence(window, args[2], "request");
            var direct = Sequence(window, args[2], "direct");
            var fresh = Sequence(window, args[2], "fresh");
            var rows = requested.Keys.Order().Select(i => new
            {
                frame = i, requestVsDirect = PixelsOver8(requested[i], direct[i]),
                continuousVsRequest = PixelsOver8(continuous[i], requested[i]),
                requestVsFresh = fresh.ContainsKey(i) ? PixelsOver8(requested[i], fresh[i]) : (int?)null
            }).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(rows));
            if (rows.Any(row => row.requestVsDirect != 0 || row.requestVsFresh is > 0) ||
                rows.Single(row => row.frame == 15).continuousVsRequest != 0 ||
                rows.Single(row => row.frame == 16).continuousVsRequest == 0)
                throw new InvalidOperationException("Camera history comparison failed");
            Console.WriteLine("PASS explicit camera reset, coalescing, and continuous history");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if (window != 0) DestroyWindow(window); }
    }
}
