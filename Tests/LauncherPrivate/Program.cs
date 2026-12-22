using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// All messages target windows on the desktop created for this test.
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
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    private static extern nint GetText(nint window, uint message, nuint w, StringBuilder text, uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SetText(nint window, uint message, nuint w, string text, uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, nint processSecurity,
        nint threadSecurity, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);

    private static string Class(nint w) { var b = new StringBuilder(256); GetClassNameW(w, b, b.Capacity); return b.ToString(); }
    private static string Title(nint w) { var b = new StringBuilder(512); GetWindowTextW(w, b, b.Capacity); return b.ToString(); }
    private static uint Pid(nint w) { GetWindowThreadProcessId(w, out uint p); return p; }
    private static string Read(nint w)
    {
        var b = new StringBuilder(4096);
        if (GetText(w, 0x000D, (nuint)b.Capacity, b, 2, 3000, out _) == 0) throw new Win32Exception();
        return b.ToString();
    }
    private static void Write(nint w, string text)
    {
        if (SetText(w, 0x000C, 0, text, 2, 3000, out _) == 0) throw new Win32Exception();
    }
    private static void Post(nint w, uint message, nint a = 0, nint b = 0)
    {
        if (w == 0 || !PostMessageW(w, message, a, b)) throw new Win32Exception();
    }
    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }
    private static nint Wait(Func<nint> check, string description)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            nint value = check();
            if (value != 0) return value;
            Thread.Sleep(80);
        }
        throw new TimeoutException(description);
    }

    public static int Main(string[] args)
    {
        bool cleanRuntime = args.Length == 4 && args[3] == "--clean-runtime";
        bool initFailure = args.Length == 5 && args[3] == "--initialization-failure";
        if (args.Length != 3 && !cleanRuntime && !initFailure)
            throw new ArgumentException("Provide executable, project, a new result path and optional test arguments.");
        string exe = Path.GetFullPath(args[0]), project = Path.GetFullPath(args[1]), result = Path.GetFullPath(args[2]);
        if (!File.Exists(exe) || !File.Exists(project) || File.Exists(result)) throw new IOException("Invalid test paths.");
        string name = "LuoLauncherPrivate_" + Guid.NewGuid().ToString("N");
        nint desktop = CreateDesktopW(name, 0, 0, 0, 0x01ff, 0);
        if (desktop == 0) throw new Win32Exception();
        var owned = new List<Process>();
        var runtimeModules = new Dictionary<string, string>();
        void CheckRuntime(Process process, string label)
        {
            if (!cleanRuntime) return;
            foreach (string name in new[] { "hostfxr.dll", "coreclr.dll" })
            {
                string? actual = process.Modules.Cast<ProcessModule>()
                    .FirstOrDefault(m => string.Equals(m.ModuleName, name, StringComparison.OrdinalIgnoreCase))?.FileName;
                string expected = Path.Combine(Path.GetDirectoryName(exe)!, name);
                Require(string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase), label + " loads package-local " + name);
                runtimeModules[label + "/" + name] = actual!;
            }
        }
        List<nint> Windows()
        {
            var list = new List<nint>();
            EnumDesktopWindows(desktop, (w, _) => { if (IsWindowVisible(w)) list.Add(w); return true; }, 0);
            return list;
        }
        nint Find(Func<nint, bool> predicate) => Windows().FirstOrDefault(predicate);
        nint Control(nint parent, Func<nint, bool> predicate)
        {
            nint found = 0;
            EnumChildWindows(parent, (w, _) => { if (predicate(w)) found = w; return found == 0; }, 0);
            return found;
        }
        try
        {
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = name };
            nint environment = 0;
            ProcessInfo info;
            try
            {
                if (cleanRuntime)
                {
                    string work = Path.Combine(Path.GetDirectoryName(result)!, "isolated-environment");
                    string temp = Directory.CreateDirectory(Path.Combine(work, "temp")).FullName;
                    string profile = Directory.CreateDirectory(Path.Combine(work, "profile")).FullName;
                    string windows = Environment.GetEnvironmentVariable("SystemRoot")!;
                    var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["SystemRoot"] = windows, ["WINDIR"] = windows,
                        ["SystemDrive"] = Path.GetPathRoot(windows)!.TrimEnd('\\'),
                        ["ComSpec"] = Path.Combine(windows, "System32", "cmd.exe"),
                        ["PATH"] = Path.Combine(windows, "System32"), ["PATHEXT"] = ".COM;.EXE;.BAT;.CMD",
                        ["TEMP"] = temp, ["TMP"] = temp, ["USERPROFILE"] = profile,
                        ["DOTNET_ROOT"] = Path.Combine(work, "missing-dotnet")
                    };
                    string block = string.Join('\0', variables.Select(pair => pair.Key + "=" + pair.Value)) + "\0\0";
                    environment = Marshal.StringToHGlobalUni(block);
                }
                if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\""), 0, 0, false,
                    cleanRuntime ? 0x400u : 0u, environment, Path.GetDirectoryName(exe)!, ref startup, out info))
                    throw new Win32Exception();
            }
            finally { if (environment != 0) Marshal.FreeHGlobal(environment); }
            CloseHandle(info.thread); CloseHandle(info.process);
            var launcher = Process.GetProcessById((int)info.processId);
            _ = launcher.Handle; owned.Add(launcher);
            nint window = Wait(() => Find(w => Pid(w) == info.processId && Title(w).Contains("项目启动器")), "launcher");
            CheckRuntime(launcher, "launcher");
            nint path = Control(window, w => Class(w).Contains(".EDIT.", StringComparison.OrdinalIgnoreCase));
            nint run = Control(window, w => Class(w).Contains(".BUTTON.", StringComparison.OrdinalIgnoreCase) && Title(w).Contains("运行游戏"));
            Require(path != 0 && run != 0, "launcher has project field and run button");
            Require(string.Equals(Path.GetFullPath(Read(path)), project, StringComparison.OrdinalIgnoreCase), "relocated launcher selects its local project");
            Write(path, Path.Combine(Path.GetDirectoryName(project)!, "不存在.luoproject"));
            Post(window, 0x0111, GetDlgCtrlID(run) & 0xffff, run);
            nint error = Wait(() => Find(w => Pid(w) == info.processId && Class(w) == "#32770"), "missing project error");
            Post(error, 0x0010);
            Require(!launcher.HasExited, "launcher survives a missing project");
            Write(path, project);
            Require(string.Equals(Read(path), project, StringComparison.OrdinalIgnoreCase), "project field accepts the selected path");
            if (initFailure)
            {
                string shader = Path.Combine(Path.GetDirectoryName(exe)!, "Shaders", "Lit.hlsl");
                Require(File.ReadAllText(shader) == "invalid shader fixture\n", "isolated shader failure fixture is active");
                Post(window, 0x0111, GetDlgCtrlID(run) & 0xffff, run);
                nint errorDialog = Wait(() => Find(w => Pid(w) != info.processId && Class(w) == "#32770" &&
                    Title(w) == "LuoEngine"), "renderer initialization error");
                var failedGame = Process.GetProcessById((int)Pid(errorDialog));
                _ = failedGame.Handle; owned.Add(failedGame);
                nint message = Control(errorDialog, w => Class(w).Equals("Static", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(Read(w)));
                Require(message != 0, "initialization error contains a readable message");
                Post(errorDialog, 0x0010);
                Require(failedGame.WaitForExit(15000) && failedGame.ExitCode == 1, "failed game exits");
                Require(!launcher.HasExited, "launcher survives initialization failure");
                Require(File.Exists(args[4]), "original shader fixture exists");
                File.Copy(args[4], shader, true);
            }
            Post(window, 0x0111, GetDlgCtrlID(run) & 0xffff, run);
            nint gameWindow = Wait(() => Find(w => Pid(w) != info.processId && Title(w).Contains("| LuoEngine")), "game window");
            uint gameId = Pid(gameWindow);
            var game = Process.GetProcessById((int)gameId);
            _ = game.Handle; owned.Add(game);
            CheckRuntime(game, "game");
            Require(string.Equals(game.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase), "game runs from the relocated executable");
            Require(!launcher.HasExited, "launcher remains open while the game runs");
            Post(gameWindow, 0x0010);
            Require(game.WaitForExit(15000) && game.ExitCode == 0, "game closes normally");
            Post(window, 0x0010);
            Require(launcher.WaitForExit(10000) && launcher.ExitCode == 0, "launcher closes normally");
            File.WriteAllText(result, JsonSerializer.Serialize(new { status = "passed", exe, project,
                privateDesktop = true, syntheticWindowMessages = true, cleanRuntime, initFailure, runtimeModules,
                gameExit = game.ExitCode, launcherExit = launcher.ExitCode },
                new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        finally
        {
            foreach (var process in owned)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                process.Dispose();
            }
            CloseDesktop(desktop);
        }
    }
}
