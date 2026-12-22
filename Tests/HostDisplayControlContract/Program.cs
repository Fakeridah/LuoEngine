using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;
using LuoPlayer;

internal static class DisplayContract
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

    private static int Child(string output)
    {
        try
        {
            string path = Path.Combine(output, "fixture.luoproject");
            var data = new ProjectData
            {
                ProjectId = "host-display-probe", Name = "Display probe",
                ModuleType = typeof(DisplayProbeModule).AssemblyQualifiedName!,
                EntryLevel = "one", Levels = new() { ["one"] = "one.json", ["two"] = "two.json" }
            };
            File.WriteAllText(path, JsonSerializer.Serialize(data, LuoJson.Options));
            foreach (string id in data.Levels.Keys)
                File.WriteAllText(Path.Combine(output, id + ".json"), JsonSerializer.Serialize(new LevelData { Id = id }, LuoJson.Options));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var form = new PlayerForm(ProjectFile.Open(path), null, mouseCapture: new NoMouse(), saves: new NoSaves());
            Exception? failure = null;
            form.Shown += (_, _) => form.BeginInvoke(async () =>
            {
                try
                {
                    var session = Field<GameSession>(form, "session");
                    var display = Field<HostDisplayControl>(form, "display");
                    var bridge = Field<RendererBridge>(form, "renderer");
                    Check(ReferenceEquals(session.Context.Display, display), "provider reaches game initialization");
                    Check(display.Current.Resolution.IsValid, "current desktop refresh is available");
                    var original = display.Current;
                    Check(display.Capabilities.WindowModes.Contains(DisplayWindowMode.Borderless) &&
                        !display.Capabilities.WindowModes.Contains(DisplayWindowMode.Exclusive), "supported modes reported");
                    Check(display.TryApply(original with { VSync = false, FrameRateLimit = 30 }, out _), "apply sync and frame limit");
                    Check(!bridge.VSync && display.Current.FrameRateLimit == 30, "renderer receives VSync");
                    Check(!display.TryApply(display.Current with { Mode = DisplayWindowMode.Exclusive }, out _) &&
                        display.Current.FrameRateLimit == 30, "unsupported mode leaves state unchanged");
                    var smaller = display.Capabilities.Resolutions.First(r => r.Width == 640 && r.Height == 400);
                    Check(display.TryApply(display.Current with { Mode = DisplayWindowMode.Windowed, Resolution = smaller }, out _),
                        "windowed size applied");
                    Check(form.ClientSize.Width == 640 && form.ClientSize.Height == 400, "window client dimensions match");
                    Capture(form, session, "windowed frame captured");
                    Check(display.TryApply(display.Current with { Mode = DisplayWindowMode.Borderless }, out _), "borderless applied");
                    Check(form.FormBorderStyle == FormBorderStyle.None && display.Current.Mode == DisplayWindowMode.Borderless,
                        "borderless state reported");
                    Capture(form, session, "borderless frame captured");
                    Check(display.TryApply(display.Current with { Mode = DisplayWindowMode.Maximized }, out _), "maximized applied");
                    Check(form.WindowState == FormWindowState.Maximized && display.Current.Mode == DisplayWindowMode.Maximized,
                        "maximized state reported");
                    Capture(form, session, "maximized frame captured");
                    Check(display.TryApply(original, out _), "original display restored");
                    Check(Field<RendererBridge>(form, "renderer").VSync == original.VSync && display.Current == original,
                        "restored renderer and configuration");
                    Capture(form, session, "restored frame captured");
                    Check(display.TryApply(original with { Mode = DisplayWindowMode.Borderless }, out _), "preview mode applied");
                    display.BeginPreview(original, TimeSpan.FromMilliseconds(150));
                    form.Hide();
                    Check(!form.ContainsFocus, "window is unfocused during preview");
                    await Task.Delay(600);
                    Check(display.PreviewExpired && display.PreviewRemaining == TimeSpan.Zero && display.Current == original,
                        "expired preview restores on window thread");
                    display.EndPreview();
                    Check(!display.PreviewExpired, "ending preview clears deadline");
                    form.Show();
                    Check(display.TryApply(original with { Mode = DisplayWindowMode.Borderless }, out _), "second preview applied");
                    display.BeginPreview(original, TimeSpan.FromMilliseconds(150));
                    display.EndPreview();
                    await Task.Delay(400);
                    Check(display.Current.Mode == DisplayWindowMode.Borderless, "accepted preview remains applied");
                    Check(display.TryApply(original, out _), "restore after accepted preview");
                    session.Context.RequestLevel("two");
                    Check(session.ApplyPendingLevel() && ReferenceEquals(session.Context.Display, display),
                        "provider survives level transition");
                    using (var rollbackWindow = new Form { ClientSize = new System.Drawing.Size(800, 600) })
                    {
                        rollbackWindow.Show();
                        int callbacks = 0;
                        using var rollback = new HostDisplayControl(rollbackWindow, _ =>
                        {
                            if (++callbacks == 1) throw new InvalidOperationException("simulated renderer failure");
                        });
                        var before = rollback.Current;
                        Check(!rollback.TryApply(before with { Mode = DisplayWindowMode.Borderless, VSync = false }, out var error) &&
                            error != null, "renderer failure reported");
                        Check(rollback.Current == before && rollbackWindow.FormBorderStyle != FormBorderStyle.None && callbacks == 2,
                            "renderer failure restores window and configuration");
                        rollbackWindow.Close();
                    }
                    long start = Stopwatch.GetTimestamp();
                    FramePacer.Wait(start, 30);
                    Check(Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 25, "frame limit waits");
                }
                catch (Exception ex) { failure = ex; }
                finally { form.Close(); }
            });
            Application.Run(form);
            if (failure != null) throw failure;
            if (checks.Count == 0) throw new InvalidOperationException("Display probe did not run.");
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(output, "failure.log"), ex.ToString()); return 1; }
    }

    private sealed class NoSaves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }
    private sealed class NoMouse : IPlayerMouseCapture
    {
        public void Begin(Control viewport) { }
        public System.Numerics.Vector2 Read(Control viewport) => System.Numerics.Vector2.Zero;
        public void End() { }
    }
}

public sealed class DisplayProbeModule : IGameModule
{
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
