using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace WindowInputProbe;

internal static partial class Program
{
    private const uint KeyDown = 0x100, KeyUp = 0x101, MouseMove = 0x200, Close = 0x10;
    private const int W = 0x57, D = 0x44, Space = 0x20, Escape = 0x1b;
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
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int left, top, right, bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern bool EnumDesktopWindows(nint desktop, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, nint processSecurity,
        nint threadSecurity, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    private static string Text(nint window)
    {
        var text = new StringBuilder(256);
        GetWindowTextW(window, text, text.Capacity);
        return text.ToString();
    }
    private static nint FindWindow(nint desktop, uint pid)
    {
        nint found = 0;
        EnumDesktopWindows(desktop, (w, _) =>
        {
            GetWindowThreadProcessId(w, out uint id);
            if (id == pid && IsWindowVisible(w) && Text(w).Contains("| LuoEngine")) found = w;
            return found == 0;
        }, 0);
        return found;
    }
    private static nint Viewport(nint window)
    {
        nint found = 0; long area = 0;
        EnumChildWindows(window, (w, _) =>
        {
            if (IsWindowVisible(w) && GetClientRect(w, out var r) && (long)r.right * r.bottom > area)
            { found = w; area = (long)r.right * r.bottom; }
            return true;
        }, 0);
        return found;
    }
    private static void Post(nint window, uint message, nint w, nint l)
    {
        if (window == 0 || !PostMessageW(window, message, w, l))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not send a private-window message.");
    }
    private static void Key(nint window, int key, bool down) =>
        Post(window, down ? KeyDown : KeyUp, key, down ? (nint)0x00010001 : unchecked((nint)(int)0xc0010001));
    private static void Move(nint viewport, int x, int y) =>
        Post(viewport, MouseMove, 0, (nint)((y << 16) | (x & 0xffff)));

    private static void Wait(Process process, string output, Func<bool> condition, string description, int ms = 20000)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < ms)
        {
            string error = Path.Combine(output, "child-error.log");
            if (File.Exists(error)) throw new InvalidOperationException(File.ReadAllText(error));
            if (process.HasExited) throw new InvalidOperationException($"Child exited with {process.ExitCode} while waiting for {description}.");
            try { if (condition()) return; }
            catch (IOException) { }
            catch (JsonException) { }
            Thread.Sleep(40);
        }
        throw new TimeoutException("Timed out waiting for " + description);
    }
    private static string ReadStateText(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadToEnd();
    }
    private static State StateAt(string output) =>
        JsonSerializer.Deserialize<State>(ReadStateText(Path.Combine(output, "state.json")))
            ?? throw new InvalidDataException("Missing state.");
    private static State WaitState(Process p, string output, Func<State, bool> predicate, string description)
    {
        State? result = null;
        Wait(p, output, () =>
        {
            if (!File.Exists(Path.Combine(output, "state.json"))) return false;
            var s = StateAt(output);
            if (!predicate(s)) return false;
            result = s; return true;
        }, description);
        return result!;
    }
    private static void Capture(Process p, string output, string name)
    {
        File.WriteAllText(Path.Combine(output, name + ".request"), "");
        Wait(p, output, () => File.Exists(Path.Combine(output, name + ".png")), "capture " + name);
    }
    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    private static object RunScenario(nint desktop, string desktopName, string project, string shaders,
        string capture, string root, bool portal)
    {
        string output = Path.Combine(root, portal ? "portal" : "wall");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable path.");
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the probe apphost executable.");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.portal-lab" }.Select(Quote));
        if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the private game window.");
        using var process = Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "game window");
            var initial = WaitState(process, output, s => s.Tick > 8 && s.Grounded && s.Focus && s.Captured, "grounded player");
            nint viewport = Viewport(window);
            if (viewport == 0) throw new InvalidOperationException("Viewport not found.");
            Capture(process, output, "spawn");
            var measured = new Dictionary<string, State> { ["spawn"] = initial };
            if (portal)
            {
                Key(window, W, true);
                State crossed, continued;
                try
                {
                    crossed = WaitState(process, output, s => s.Crossings > 0 && s.X > 8, "fixed passage");
                    continued = WaitState(process, output, s => s.Tick > crossed.Tick + 20 &&
                        Math.Abs(s.Z - crossed.Z) > .08f, "movement after passage");
                }
                finally { Key(window, W, false); }
                measured["crossed"] = crossed;
                measured["continued"] = continued;
                Capture(process, output, "exit");
                Move(viewport, 20, 350); Thread.Sleep(150); Move(viewport, 1250, 350);
                _ = WaitState(process, output, s => Math.Abs(s.QW - continued.QW) > .2f, "look back");
                Capture(process, output, "look-back");
            }
            else
            {
                Key(window, Space, true); Thread.Sleep(90); Key(window, Space, false);
                var jump = WaitState(process, output, s => s.Jumps > 0, "jump");
                measured["jump"] = jump;
                Key(window, D, true);
                State side;
                try { side = WaitState(process, output, s => s.X > 1.15f, "side movement"); }
                finally { Key(window, D, false); }
                var stopped = WaitState(process, output, s => Math.Abs(s.VX) < .05f && s.X > 1.1f, "release to stop");
                measured["side"] = side; measured["stopped"] = stopped;
                Capture(process, output, "side");
                Key(window, W, true);
                State wall;
                try
                {
                    _ = WaitState(process, output, s => s.Z > .45f, "approach wall");
                    Thread.Sleep(700);
                }
                finally { Key(window, W, false); }
                wall = WaitState(process, output, s => Math.Abs(s.VZ) < .05f && s.Z > .4f, "wall blocking");
                if (wall.Z > 1.02f || wall.Crossings != 0 || wall.X > 3)
                    throw new InvalidOperationException("The wall did not block the player outside the aperture.");
                measured["wall"] = wall;
                Capture(process, output, "wall");
                Move(viewport, 400, 250); Thread.Sleep(150); Move(viewport, 900, 250);
                var look = WaitState(process, output, s => Math.Abs(s.QY - wall.QY) > .02f, "mouse look");
                measured["look"] = look;
                Capture(process, output, "look");
                Key(window, Escape, true); Key(window, Escape, false);
                var paused = WaitState(process, output, s => s.Paused && !s.Captured, "pause and release");
                measured["paused"] = paused;
                Key(window, Escape, true); Key(window, Escape, false);
                var resumed = WaitState(process, output, s => !s.Paused && s.Captured, "resume and capture");
                measured["resumed"] = resumed;
            }
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The test game did not close cleanly.");
            return measured;
        }
        finally
        {
            if (!process.HasExited)
            {
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
            }
        }
    }
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--focus-contract") return FocusContract.Run(args[1]);
        if (args.Length == 6 && args[0] == "--child") return Child.Run(args[1], args[2], args[3], args[4], args[5]);
        if (args.Length != 5)
        {
            Console.Error.WriteLine("Usage: Luo.WindowInputProbe <lab project> <shader file> <capture DLL> <new output> <run label>");
            return 2;
        }
        string project = Path.GetFullPath(args[0]), shaders = Path.GetFullPath(args[1]);
        string capture = Path.GetFullPath(args[2]), output = Path.GetFullPath(args[3]);
        if (!File.Exists(project) || !File.Exists(shaders) || !File.Exists(capture) || Directory.Exists(output))
        { Console.Error.WriteLine("Inputs must exist and output must be new."); return 2; }
        Directory.CreateDirectory(output);
        string name = "LuoInputCheck_" + Guid.NewGuid().ToString("N");
        nint desktop = CreateDesktopW(name, 0, 0, 0, 0x01ff, 0);
        if (desktop == 0) { Console.Error.WriteLine(new Win32Exception(Marshal.GetLastWin32Error())); return 1; }
        try
        {
            if (args[4] == "scene-recovery-only")
            {
                var recovery = RunSceneLoadRecoveryScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(recovery, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("PASS scene load failure, return and retry");
                return 0;
            }
            if (args[4] == "menu-input-only")
            {
                var input = RunMenuInputScenario(desktop, name, project, shaders, capture, output);
                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(input, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("PASS menu input isolation and fresh movement after resume");
                return 0;
            }
            if (args[4] == "first-only")
            {
                var firstOnly = RunFirstLevelScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(firstOnly, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("PASS first-level catalog, spawn, movement and restart");
                return 0;
            }
            if (args[4] == "settings-only")
            {
                var settingsOnly = RunTemporalSettingsScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(settingsOnly, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("PASS Temporal and TAA settings selection, cancel, apply and restore");
                return 0;
            }
            var menu = RunMenuScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
            Console.WriteLine("PASS window menu, settings, chapter entry, restart and return");
            var temporal = RunTemporalSettingsScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
            Console.WriteLine("PASS Temporal and TAA settings selection, cancel, apply and restore");
            var first = RunFirstLevelScenario(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);
            Console.WriteLine("PASS first-level catalog, spawn, movement and restart");
            var wall = RunScenario(desktop, name, project, shaders, capture, output, false);
            Console.WriteLine("PASS window movement, jump, wall, look, pause and resume");
            var portal = RunScenario(desktop, name, project, shaders, capture, output, true);
            Console.WriteLine("PASS fixed passage and continued movement");
            File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(new { label = args[4], menu, temporal, first, wall, portal },
                new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.log"), ex.ToString());
            Console.Error.WriteLine(ex); return 1;
        }
        finally { CloseDesktop(desktop); }
    }
}


