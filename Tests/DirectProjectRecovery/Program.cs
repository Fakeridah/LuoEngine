using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// The test never switches the input desktop. Only its own processes receive messages.
internal static class Program
{
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? reserved, desktop, title;
        public int x, y, xSize, ySize, xChars, yChars, fill, flags;
        public short show, reservedSize;
        public IntPtr reservedBytes, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public IntPtr process, thread; public uint processId, threadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumDesktopWindows(IntPtr desktop, WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int count);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetText(IntPtr window, uint message, UIntPtr wParam, StringBuilder text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetText(IntPtr window, uint message, UIntPtr wParam, string text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private static uint ProcessId(IntPtr window) { GetWindowThreadProcessId(window, out uint id); return id; }
    private static string Text(IntPtr window)
    {
        var buffer = new StringBuilder(4096);
        GetText(window, 0x000D, (UIntPtr)buffer.Capacity, buffer, 2, 3000, out _);
        return buffer.ToString();
    }
    private static string Class(IntPtr window)
    {
        var buffer = new StringBuilder(256);
        GetClassNameW(window, buffer, buffer.Capacity);
        return buffer.ToString();
    }
    private static List<IntPtr> Children(IntPtr window)
    {
        var result = new List<IntPtr>();
        EnumChildWindows(window, (child, _) => { result.Add(child); return true; }, IntPtr.Zero);
        return result;
    }
    private static List<IntPtr> Windows(IntPtr desktop)
    {
        var result = new List<IntPtr>();
        Marshal.SetLastPInvokeError(0);
        if (!EnumDesktopWindows(desktop, (window, _) => { if (IsWindowVisible(window)) result.Add(window); return true; }, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error);
        }
        return result;
    }
    private static IntPtr WaitFor(Func<IntPtr> probe, string description)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            IntPtr value = probe();
            if (value != IntPtr.Zero) return value;
            Thread.Sleep(100);
        }
        throw new TimeoutException(description);
    }
    private static void Require(bool value, string description)
    {
        if (!value) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }
    private static void Close(IntPtr window)
    {
        if (!PostMessageW(window, 0x0010, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static int Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Provide player executable, valid project and a new evidence directory.");
        string exe = Path.GetFullPath(args[0]), valid = Path.GetFullPath(args[1]), evidence = Path.GetFullPath(args[2]);
        if (Directory.Exists(evidence)) throw new IOException("Evidence directory must be new.");
        Directory.CreateDirectory(evidence);
        string invalid = Path.Combine(evidence, "invalid.luoproject"), missing = Path.Combine(evidence, "missing.luoproject");
        File.WriteAllText(invalid, "{}");
        string desktopName = "LuoDirectRecovery_" + Guid.NewGuid().ToString("N");
        IntPtr desktop = CreateDesktopW(desktopName, IntPtr.Zero, IntPtr.Zero, 0, 0x01ff, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        var owned = new Dictionary<uint, Process>();
        Process Start(params string[] arguments)
        {
            // All fixture paths are absolute Windows file paths without embedded quotes.
            string command = "\"" + exe + "\" " + string.Join(" ", arguments.Select(a => "\"" + a + "\""));
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            if (!CreateProcessW(exe, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0,
                IntPtr.Zero, Path.GetDirectoryName(exe)!, ref startup, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(info.thread); CloseHandle(info.process);
            var process = Process.GetProcessById((int)info.processId);
            _ = process.Handle;
            owned.Add(info.processId, process);
            return process;
        }
        IntPtr Find(uint id, string title, string? className = null) => Windows(desktop).FirstOrDefault(w =>
            ProcessId(w) == id && Text(w).Contains(title, StringComparison.Ordinal) && (className == null || Class(w) == className));
        void Finish(Process process)
        {
            Require(process.WaitForExit(10000) && process.ExitCode == 1, "failed startup exits with code 1 after launcher closes");
            owned.Remove((uint)process.Id);
            process.Dispose();
        }
        try
        {
            foreach (var (project, level) in new[] { (missing, (string?)null), (invalid, null), (valid, "missing-level-for-recovery") })
            {
                var process = level == null ? Start("--project", project) : Start("--project", project, "--level", level);
                uint id = (uint)process.Id;
                IntPtr error = WaitFor(() => Find(id, "LuoEngine", "#32770"), "startup error dialog");
                if (level != null)
                    Require(Children(error).Any(w => Text(w).Contains("Unknown level: " + level, StringComparison.Ordinal)),
                        "initial session reports the requested missing level");
                Close(error);
                IntPtr launcher = WaitFor(() => Find(id, "项目启动器"), "recovered launcher");
                var controls = Children(launcher);
                IntPtr path = controls.FirstOrDefault(w => Class(w).Contains(".EDIT.", StringComparison.OrdinalIgnoreCase));
                Require(path != IntPtr.Zero && Text(path) == project, "launcher preserves requested project after startup failure");
                Close(launcher);
                Finish(process);
            }

            var failedSession = Start("--from-launcher", "--project", valid, "--level", "missing-level-for-recovery");
            uint sessionId = (uint)failedSession.Id;
            Close(WaitFor(() => Find(sessionId, "LuoEngine", "#32770"), "launcher session error"));
            Require(failedSession.WaitForExit(10000) && failedSession.ExitCode == 1 &&
                Find(sessionId, "项目启动器") == IntPtr.Zero, "launcher child exits after initial session failure");
            owned.Remove(sessionId);
            failedSession.Dispose();

            var parent = Start("--project", invalid);
            uint parentId = (uint)parent.Id;
            Close(WaitFor(() => Find(parentId, "LuoEngine", "#32770"), "initial error"));
            IntPtr parentWindow = WaitFor(() => Find(parentId, "项目启动器"), "parent launcher");
            IntPtr run = Children(parentWindow).FirstOrDefault(w => Class(w).Contains(".BUTTON.", StringComparison.OrdinalIgnoreCase) && Text(w).Contains("运行游戏"));
            Require(run != IntPtr.Zero, "recovered launcher has a run button");
            if (!PostMessageW(GetParent(run), 0x0111, (IntPtr)(GetDlgCtrlID(run) & 0xffff), run)) throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr childError = WaitFor(() => Windows(desktop).FirstOrDefault(w => ProcessId(w) != parentId &&
                Class(w) == "#32770" && Text(w) == "LuoEngine"), "launcher child error");
            uint childId = ProcessId(childError);
            using (var child = Process.GetProcessById((int)childId))
            {
                _ = child.Handle;
                Require(string.Equals(child.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase), "child belongs to tested executable");
                Close(childError);
                Require(child.WaitForExit(10000) && child.ExitCode == 1, "launcher child exits on invalid project");
            }
            Require(!parent.HasExited && IsWindow(parentWindow) && Windows(desktop).Count(w => Text(w).Contains("项目启动器")) == 1,
                "original launcher survives without a duplicate launcher");
            Close(parentWindow);
            Finish(parent);
            return 0;
        }
        finally
        {
            foreach (var process in owned.Values)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                process.Dispose();
            }
            CloseDesktop(desktop);
        }
    }
}
