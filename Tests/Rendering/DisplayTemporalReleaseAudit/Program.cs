using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;
using Luo.Rendering;
using System.Numerics;
using LuoPlayer;

internal static class DisplayTemporalProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public short Show, ReservedSize;
        public nint ReservedBytes, Stdin, Stdout, Stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public nint Process, Thread; public uint Id, ThreadId; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string app, StringBuilder command, nint processSecurity,
        nint threadSecurity, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    private static readonly List<string> checks = [];
    internal static void Check(bool value, string name)
    {
        if (!value) throw new InvalidOperationException(name);
        checks.Add(name);
    }
    private static T Field<T>(object obj, string name) =>
        (T)(obj.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(obj)
            ?? throw new MissingFieldException(name));
    private static void Capture(PlayerForm form, GameSession session, string name)
    {
        var renderer = Field<RendererBridge>(form, "renderer");
        var viewport = Field<Control>(form, "viewport");
        FrameImage? frame = null;
        session.Context.FrameCaptures.Request(image => frame = image);
        renderer.Render(session.Context, session.Project.Root);
        Check(frame != null && frame.Width == viewport.ClientSize.Width && frame.Height == viewport.ClientSize.Height, name);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--child") return Child(args[1]);
        if (args.Length != 1 || Directory.Exists(args[0])) return 2;
        string output = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(output);
        string desktopName = "LuoDisplayCheck_" + Guid.NewGuid().ToString("N");
        nint desktop = CreateDesktopW(desktopName, 0, 0, 0, 0x01ff, 0);
        if (desktop == 0) { File.WriteAllText(Path.Combine(output, "failure.log"), "CreateDesktop: " + Marshal.GetLastWin32Error()); return 1; }
        try
        {
            string exe = Environment.ProcessPath!;
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run the apphost.");
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = desktopName };
            var command = new StringBuilder("\"" + exe + "\" --child \"" + output + "\"");
            if (!CreateProcessW(exe, command, 0, 0, false, 0x08000000, 0, AppContext.BaseDirectory, ref startup, out var info))
                throw new InvalidOperationException("CreateProcess: " + Marshal.GetLastWin32Error());
            using var process = Process.GetProcessById((int)info.Id);
            _ = process.Handle;
            CloseHandle(info.Thread); CloseHandle(info.Process);
            if (!process.WaitForExit(60000))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("Private display probe timed out.");
            }
            return process.ExitCode;
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(output, "failure.log"), ex.ToString()); return 1; }
        finally { CloseDesktop(desktop); }
    }


    private static int DifferencePixels(FrameImage first, FrameImage second)
    {
        Check(first.Width == second.Width && first.Height == second.Height, "control dimensions match");
        var a = first.Rgba.Span; var b = second.Rgba.Span; int count = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i+1] - b[i+1]), Math.Abs(a[i+2] - b[i+2]))) > 8)
                count++;
        return count;
    }

    private static int historyControlPixels;

    private static FrameImage ReadFrame(PlayerForm form, GameSession session, bool reset, string output, string name)
    {
        var bridge = Field<RendererBridge>(form, "renderer");
        var viewport = Field<Control>(form, "viewport");
        var c = session.Context;
        var post = c.Rendering.PostProcess ?? new ScenePostProcess();
        c.Rendering.PostProcess = post with { Antialiasing = SceneAntialiasingMode.Off, FastApproximateAntialiasing = false };
        c.Rendering.RenderScalePercent = 50;
        c.Rendering.Upscaling = SceneUpscalingMode.Temporal;
        c.Overlay.Clear(); c.HudLines.Clear();
        c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
        if (reset) Field<Renderer>(bridge, "renderer").ResetTemporalHistory();
        FrameImage? image = null;
        Exception? failure = null;
        c.FrameCaptures.Request(f => image = f, e => failure = e);
        bridge.Render(c, session.Project.Root);
        if (failure != null) throw new InvalidOperationException("GPU readback failed", failure);
        if (image == null) throw new InvalidOperationException("Missing GPU frame");
        Check(image.Width == viewport.ClientSize.Width && image.Height == viewport.ClientSize.Height,
            name + " matches actual viewport");
        int low = 255, high = 0;
        var pixels = image.Rgba.Span;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int value = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3;
            low = Math.Min(low, value); high = Math.Max(high, value);
        }
        Check(high - low >= 16, name + " contains scene detail");
        if (name.EndsWith("-actual"))
            using (var stream = File.Create(Path.Combine(output, name + ".png"))) image.WritePng(stream);
        return image;
    }

    private static void CompareFresh(PlayerForm form, GameSession session, string output, string phase)
    {
        var actual = ReadFrame(form, session, false, output, phase + "-actual");
        var fresh = ReadFrame(form, session, true, output, phase + "-fresh");
        Check(actual.Rgba.Span.SequenceEqual(fresh.Rgba.Span), phase + " matches fresh temporal history");
    }

    private sealed class NoSaves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }
    private sealed class NoMouse : IPlayerMouseCapture
    {
        public void Begin(Control viewport) { }
        public Vector2 Read(Control viewport) => Vector2.Zero;
        public void End() { }
    }

    private static int Child(string output)
    {
        try
        {
            string package = Environment.GetEnvironmentVariable("LUO_AUDIT_PACKAGE")
                ?? throw new InvalidOperationException("Package path missing");
            nint native = NativeLibrary.Load(Path.Combine(package, "LuoNative.dll"));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly, (n, a, p) => n == "LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH", Path.Combine(package, "Shaders", "Lit.hlsl"));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var project = ProjectFile.Open(Path.Combine(package, "Games", "LUO", "LUO.luoproject"));
            using var form = new PlayerForm(project, "luo.first-level", new NoMouse(), new NoSaves())
                { ClientSize = new System.Drawing.Size(800, 600) };
            Exception? failure = null;
            form.Shown += (_, _) => form.BeginInvoke(async () =>
            {
                try
                {
                    var session = Field<GameSession>(form, "session");
                    var display = Field<HostDisplayControl>(form, "display");
                    session.Update(0);
                    var original = display.Current;
                    for (int i = 0; i < 12; i++)
                    {
                        var bridge = Field<RendererBridge>(form, "renderer");
                        var c = session.Context;
                        var post = c.Rendering.PostProcess ?? new ScenePostProcess();
                        c.Rendering.PostProcess = post with { Antialiasing = SceneAntialiasingMode.Off, FastApproximateAntialiasing = false };
                        c.Rendering.RenderScalePercent = 50;
                        c.Rendering.Upscaling = SceneUpscalingMode.Temporal;
                        c.Overlay.Clear(); c.HudLines.Clear();
                        c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
                        bridge.Render(c, session.Project.Root);
                    }
                    var camera = session.Context.Camera;
                    var rotation = camera.Rotation;
                    camera.Position += Vector3.Transform(new Vector3(1.5f, 0, .5f), rotation);
                    camera.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, .65f) * rotation);
                    var live = ReadFrame(form, session, false, output, "control-live");
                    var fresh = ReadFrame(form, session, true, output, "control-fresh");
                    historyControlPixels = DifferencePixels(live, fresh);
                    Check(historyControlPixels > 0, "control confirms temporal history is active");
                    var smaller = display.Capabilities.Resolutions.First(r => r.Width == 640 && r.Height == 400);
                    Check(display.TryApply(original with { Mode = DisplayWindowMode.Windowed, Resolution = smaller }, out var error),
                        "preview size applied");
                    display.BeginPreview(original, TimeSpan.FromMilliseconds(1500));
                    CompareFresh(form, session, output, "preview");
                    form.Hide();
                    await Task.Delay(2400);
                    Check(display.PreviewExpired && display.Current == original, "hidden window restored by deadline");
                    CompareFresh(form, session, output, "restored");
                    display.EndPreview();
                    Check(!display.PreviewExpired, "deadline ended");
                }
                catch (Exception ex) { failure = ex; }
                finally { form.Close(); }
            });
            Application.Run(form);
            if (failure != null) throw failure;
            if (checks.Count == 0) throw new InvalidOperationException("Probe did not run.");
            File.WriteAllText(Path.Combine(output, "checks.json"),
                JsonSerializer.Serialize(new { passed = true, historyControlPixels, checks }, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(output, "failure.log"), ex.ToString()); return 1; }
    }
}
