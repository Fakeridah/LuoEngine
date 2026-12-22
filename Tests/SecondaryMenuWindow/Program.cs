using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;
using LuoPlayer;
using LUO.Game;
using LUO.Game.Gameplay;

namespace SecondaryMenuWindow;

internal sealed record State(string Kind, bool Choice, float Scroll, float ChoiceScroll, float ChoiceMax);

internal sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, string> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value)
        ? JsonSerializer.Deserialize<T>(value, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}

internal sealed class NoMouseCapture : IPlayerMouseCapture
{
    public void Begin(Control viewport) => throw new InvalidOperationException("Unexpected gameplay.");
    public System.Numerics.Vector2 Read(Control viewport) => System.Numerics.Vector2.Zero;
    public void End() { }
}

internal static class Program
{
    private delegate bool WindowCallback(nint window, nint data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? reserved, desktop, title;
        public int x, y, xSize, ySize, xChars, yChars, fill, flags;
        public short show, reservedSize;
        public nint reservedBytes, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public nint process, thread; public uint processId, threadId; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern bool EnumDesktopWindows(nint desktop, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string app, StringBuilder command, nint processSecurity,
        nint threadSecurity, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    private static T Field<T>(object target, string name) =>
        (T)(target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target)
            ?? throw new MissingFieldException(target.GetType().Name, name));

    private static int Child(string project, string output)
    {
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var saves = new MemorySaves();
            saves.Write("luo.settings.v1", new GameSettings { MasterVolume = 0, UiVolume = 0, EffectsVolume = 0, MusicVolume = 0 });
            using var form = new PlayerForm(ProjectFile.Open(project), null, new NoMouseCapture(), saves);
            using var timer = new System.Windows.Forms.Timer { Interval = 60 };
            bool opened = false, settingsChecked = false;
            timer.Tick += (_, _) =>
            {
                try
                {
                    var session = Field<GameSession>(form, "session");
                    var game = Field<LuoGameModule>(session, "module");
                    var presentation = Field<ScreenPresentation>(form, "presentation");
                    if (!presentation.Enabled) return;
                    var sidebar = Field<Control>(form, "sidebar");
                    var hud = Field<Control>(form, "hud");
                    var viewport = Field<Control>(form, "viewport");
                    if (!form.Visible || !presentation.MenuVisible || sidebar.Visible || hud.Visible ||
                        viewport.Width <= 0 || viewport.Width != form.ClientSize.Width)
                        throw new InvalidOperationException("The LUO menu must fill the window without fallback panels.");
                    void WritePresentation(string name)
                    {
                        var sample = new { presentationEnabled = presentation.Enabled, menuVisible = presentation.MenuVisible,
                            sidebarVisible = sidebar.Visible, hudVisible = hud.Visible, viewportWidth = viewport.Width,
                            clientWidth = form.ClientSize.Width };
                        File.WriteAllText(Path.Combine(output, name + "-presentation.json"), JsonSerializer.Serialize(sample,
                            new JsonSerializerOptions { WriteIndented = true }));
                    }
                    if (!opened)
                    {
                        WritePresentation("home");
                        if (!game.ActivateHomeMenu(session.Context, 4) ||
                            !game.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs, (int)SettingsMenuTab.Controls)) ||
                            !game.ActivateSecondaryMenuFocus(session.Context) ||
                            !game.ActivateSecondaryMenuAction(session.Context, SecondaryMenuAction.SettingsBindings))
                            throw new InvalidOperationException("Could not open bindings.");
                        opened = true;
                    }
                    string request = Path.Combine(output, "open-choice.request");
                    if (File.Exists(request))
                    {
                        game.SetSecondaryMenuScroll(0);
                        if (!game.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, 0)) ||
                            !game.ActivateSecondaryMenuFocus(session.Context))
                            throw new InvalidOperationException("Could not open the choice.");
                        File.Delete(request);
                    }
                    var view = game.BuildSecondaryMenuView((text, size) => text.Length * size * .6f);
                    if (!settingsChecked && view?.Kind.ToString() == "Bindings")
                    {
                        WritePresentation("settings");
                        settingsChecked = true;
                    }
                    var state = new State(view?.Kind.ToString() ?? "", view?.Choice != null,
                        view?.ScrollOffset ?? 0, view?.Choice?.ScrollOffset ?? 0, view?.Choice?.MaxScroll ?? 0);
                    string path = Path.Combine(output, "state.json");
                    File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(state));
                    File.Move(path + ".tmp", path, true);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(output, "child-error.log"), ex.ToString());
                    timer.Stop();
                    form.Close();
                }
            };
            form.FormClosed += (_, _) => timer.Stop();
            timer.Start();
            Application.Run(form);
            return File.Exists(Path.Combine(output, "child-error.log")) ? 1 : 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "child-error.log"), ex.ToString());
            return 1;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--child") return Child(args[1], args[2]);
        if (args.Length != 2) throw new ArgumentException("Provide project and new output directory.");
        string project = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
        if (!File.Exists(project) || Directory.Exists(output)) throw new IOException("Invalid test paths.");
        Directory.CreateDirectory(output);
        string desktopName = "LuoSecondaryWheel_" + Guid.NewGuid().ToString("N");
        nint desktop = CreateDesktopW(desktopName, 0, 0, 0, 0x01ff, 0);
        if (desktop == 0) throw new Win32Exception();
        Process? process = null;
        nint window = 0;
        try
        {
            string exe = Environment.ProcessPath!;
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            string command = $"\"{exe}\" --child \"{project}\" \"{output}\"";
            if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
                Path.GetDirectoryName(exe)!, ref startup, out var info)) throw new Win32Exception();
            CloseHandle(info.thread); CloseHandle(info.process);
            process = Process.GetProcessById((int)info.processId);
            _ = process.Handle;
            void Wait(Func<bool> condition, string label)
            {
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 20000)
                {
                    string error = Path.Combine(output, "child-error.log");
                    if (File.Exists(error)) throw new InvalidOperationException(File.ReadAllText(error));
                    if (process.HasExited) throw new InvalidOperationException("Child exited during " + label);
                    try { if (condition()) return; }
                    catch (IOException) { }
                    catch (JsonException) { }
                    Thread.Sleep(30);
                }
                throw new TimeoutException(label);
            }
            Wait(() =>
            {
                EnumDesktopWindows(desktop, (w, _) =>
                {
                    GetWindowThreadProcessId(w, out uint id);
                    if (id == info.processId && IsWindowVisible(w)) window = w;
                    return true;
                }, 0);
                return window != 0;
            }, "private window");
            State Read()
            {
                using var stream = new FileStream(Path.Combine(output, "state.json"), FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                return JsonSerializer.Deserialize<State>(stream)!;
            }
            var samples = new List<State>();
            State Observe(Func<State, bool> condition, string label)
            {
                State? value = null;
                Wait(() =>
                {
                    if (!File.Exists(Path.Combine(output, "state.json"))) return false;
                    var state = Read();
                    if (!condition(state)) return false;
                    value = state; return true;
                }, label);
                samples.Add(value!);
                return value!;
            }
            void Wheel(int delta)
            {
                if (!PostMessageW(window, 0x020A, (nint)(delta << 16), 0)) throw new Win32Exception();
            }
            Observe(s => s.Kind == "Bindings" && !s.Choice && s.Scroll == 0, "bindings");
            if (!File.Exists(Path.Combine(output, "home-presentation.json")) ||
                !File.Exists(Path.Combine(output, "settings-presentation.json")))
                throw new InvalidOperationException("Missing menu presentation evidence.");
            Wheel(-120); Observe(s => s.Scroll == 100, "list first wheel");
            Wheel(-120); Observe(s => s.Scroll == 200, "list second wheel");
            File.WriteAllText(Path.Combine(output, "open-choice.request"), "");
            Observe(s => s.Choice && s.ChoiceMax > 400 && s.ChoiceScroll == 0, "choice");
            Wheel(-120); Observe(s => s.ChoiceScroll == 100, "choice first wheel");
            Wheel(-120); Observe(s => s.ChoiceScroll == 200, "choice second wheel");
            Wheel(-120); Wheel(-120); Observe(s => s.ChoiceScroll == 400, "choice burst");
            Wheel(120); Observe(s => s.ChoiceScroll == 300, "choice reverse");
            Wheel(-12000); Observe(s => s.ChoiceScroll == s.ChoiceMax, "choice boundary");
            if (!PostMessageW(window, 0x0010, 0, 0) || !process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("Private window did not close normally.");
            File.WriteAllText(Path.Combine(output, "window-result.json"), JsonSerializer.Serialize(
                new { status = "passed", privateDesktop = true, syntheticWheelMessages = true, sidebarContract = true, samples },
                new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        finally
        {
            if (process != null)
            {
                if (!process.HasExited)
                {
                    if (window != 0) PostMessageW(window, 0x0010, 0, 0);
                    if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
                }
                process.Dispose();
            }
            CloseDesktop(desktop);
        }
    }
}
