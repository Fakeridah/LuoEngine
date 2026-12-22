using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// All windows are created on a private desktop which is never made the input desktop.
internal static class Program
{
    private const uint WmSetText = 0x000C, WmGetText = 0x000D, WmClose = 0x0010;
    private const uint WmCommand = 0x0111, SmtoAbortIfHung = 2;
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
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int left, top, right, bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumDesktopWindows(IntPtr desktop, WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int count);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendText(IntPtr window, uint message, UIntPtr wParam, StringBuilder text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetText(IntPtr window, uint message, UIntPtr wParam, string text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private static string Text(IntPtr window)
    {
        var buffer = new StringBuilder(4096);
        if (SendText(window, WmGetText, (UIntPtr)buffer.Capacity, buffer, SmtoAbortIfHung, 3000, out _) == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read window text");
        return buffer.ToString();
    }
    private static string ClassName(IntPtr window)
    {
        var buffer = new StringBuilder(256);
        GetClassNameW(window, buffer, buffer.Capacity);
        return buffer.ToString();
    }
    private static uint ProcessId(IntPtr window) { GetWindowThreadProcessId(window, out var id); return id; }
    private static List<IntPtr> Windows(IntPtr desktop)
    {
        var result = new List<IntPtr>();
        Marshal.SetLastPInvokeError(0);
        if (!EnumDesktopWindows(desktop, (window, _) => { if (IsWindowVisible(window)) result.Add(window); return true; }, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error, "Could not enumerate the private desktop");
        }
        return result;
    }
    private static List<IntPtr> Children(IntPtr parent)
    {
        var result = new List<IntPtr>();
        EnumChildWindows(parent, (window, _) => { result.Add(window); return true; }, IntPtr.Zero);
        return result;
    }
    private static IntPtr WaitFor(Func<IntPtr> probe, string description)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(45))
        {
            var value = probe();
            if (value != IntPtr.Zero) return value;
            Thread.Sleep(100);
        }
        throw new TimeoutException("Timed out waiting for " + description);
    }
    private static void Click(IntPtr button)
    {
        // WinForms routes the standard button notification through its parent.
        if (!PostMessageW(GetParent(button), WmCommand, (IntPtr)(GetDlgCtrlID(button) & 0xffff), button))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not click the launcher button");
    }
    private static void SetWindowText(IntPtr window, string text)
    {
        if (SetText(window, WmSetText, UIntPtr.Zero, text, SmtoAbortIfHung, 3000, out _) == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not set the project path");
    }
    private static string ReadLogSince(string path, long offset)
    {
        if (!File.Exists(path)) return "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Position = Math.Min(offset, stream.Length);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void ProbeMenu(IntPtr window, Process player)
    {
        // Wait for WinForms docking and the first rendered menu after the resize.
        Thread.Sleep(1500);
        var candidates = Children(window).Where(w => IsWindowVisible(w) && GetClientRect(w, out _))
            .Select(w => { GetClientRect(w, out var r); return (Window: w, Width: r.right, Height: r.bottom); })
            .OrderByDescending(c => (long)c.Width * c.Height).ToArray();
        if (candidates.Length == 0) throw new Exception("No visible viewport");
        var v = candidates[0];
        if (v.Width < 500 || v.Height < 300) throw new Exception("Viewport too small");
        // The home and confirmation layouts use a 1672 by 941 design area.
        const double designWidth = 1672, designHeight = 941;
        double scale = Math.Min(v.Width / designWidth, v.Height / designHeight);
        void ClickDesign(int dx, int dy)
        {
            int x = (int)((v.Width - designWidth * scale) / 2 + dx * scale);
            int y = (int)((v.Height - designHeight * scale) / 2 + dy * scale);
            IntPtr xy = (IntPtr)((y << 16) | (x & 0xffff));
            if (!PostMessageW(v.Window, 0x0200, IntPtr.Zero, xy) ||
                !PostMessageW(v.Window, 0x0201, (IntPtr)1, xy) ||
                !PostMessageW(v.Window, 0x0202, IntPtr.Zero, xy)) throw new Exception("Mouse message failed");
            Thread.Sleep(700);
        }
        ClickDesign(200, 620);
        ClickDesign(660, 483);
        ClickDesign(200, 620);

        void Key(int key)
        {
            if (!PostMessageW(window, 0x0100, (IntPtr)key, (IntPtr)0x00010001) ||
                !PostMessageW(window, 0x0101, (IntPtr)key, unchecked((IntPtr)(int)0xc0010001)))
                throw new Exception("Key message failed");
            Thread.Sleep(500);
        }
        Key(0x09);
        Key(0x20);
        if (!player.WaitForExit(8000)) throw new Exception("Menu confirmation did not exit the game");
        if (player.ExitCode != 0) throw new Exception("Game exited with error");
        Console.WriteLine("PASS menu mouse click and keyboard confirmation");
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Usage: Luo.WindowHost <package directory>"); return 2; }
        string package = Path.GetFullPath(args[0]);
        string exe = Path.Combine(package, "LuoPlayer.exe");
        string project = Path.Combine(package, "Games", "LUO", "LUO.luoproject");
        if (!File.Exists(exe) || !File.Exists(project)) { Console.Error.WriteLine("Package files are missing."); return 2; }
        string desktopName = "LuoWindowCheck_" + Guid.NewGuid().ToString("N");
        IntPtr desktop = CreateDesktopW(desktopName, IntPtr.Zero, IntPtr.Zero, 0, 0x01ff, IntPtr.Zero);
        if (desktop == IntPtr.Zero) { Console.Error.WriteLine(new Win32Exception(Marshal.GetLastWin32Error())); return 1; }
        Process? launcher = null;
        var owned = new HashSet<uint>();
        DirectoryInfo? fixture = null;
        try
        {
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\""), IntPtr.Zero, IntPtr.Zero, false, 0,
                IntPtr.Zero, package, ref startup, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not launch the packaged player");
            owned.Add(info.processId);
            launcher = Process.GetProcessById((int)info.processId);
            _ = launcher.Handle;
            CloseHandle(info.thread); CloseHandle(info.process);
            var launcherWindow = WaitFor(() => Windows(desktop).FirstOrDefault(w => ProcessId(w) == info.processId && Text(w).Contains("项目启动器")), "launcher");
            var controls = Children(launcherWindow);
            var path = controls.FirstOrDefault(w => ClassName(w).Contains(".EDIT.", StringComparison.OrdinalIgnoreCase));
            var run = controls.FirstOrDefault(w => ClassName(w).Contains(".BUTTON.", StringComparison.OrdinalIgnoreCase) && Text(w).Contains("运行游戏"));
            if (path == IntPtr.Zero || run == IntPtr.Zero || !string.Equals(Text(path), project, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Launcher controls or default project path are incorrect.");
            Console.WriteLine("PASS launcher controls and packaged default project");

            SetWindowText(path, Path.Combine(package, "missing-project.luoproject"));
            Click(run);
            var error = WaitFor(() => Windows(desktop).FirstOrDefault(w => ProcessId(w) == info.processId && ClassName(w) == "#32770"), "missing-project dialog");
            PostMessageW(error, WmClose, IntPtr.Zero, IntPtr.Zero);
            WaitFor(() => !IsWindow(error) ? new IntPtr(1) : IntPtr.Zero, "dialog close");
            Console.WriteLine("PASS missing-project error dialog");

            fixture = Directory.CreateTempSubdirectory("LuoLauncherProbe-");
            string invalidProject = Path.Combine(fixture.FullName, "invalid.luoproject");
            File.WriteAllText(invalidProject, "{}");
            SetWindowText(path, invalidProject);
            Click(run);
            var initError = WaitFor(() => Windows(desktop).FirstOrDefault(w =>
                ProcessId(w) != info.processId && ClassName(w) == "#32770" && Text(w) == "LuoEngine"), "initialization error");
            uint failedId = ProcessId(initError);
            using (var failed = Process.GetProcessById((int)failedId))
            {
                _ = failed.Handle;
                if (!string.Equals(failed.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unexpected initialization error process.");
                owned.Add(failedId);
                if (!Children(initError).Any(w => Text(w).Contains("Project ID and module type are required.", StringComparison.Ordinal)))
                    throw new InvalidOperationException("The initialization error does not explain the invalid project.");
                PostMessageW(initError, WmClose, IntPtr.Zero, IntPtr.Zero);
                if (!failed.WaitForExit(10000) || failed.ExitCode != 1 || launcher.HasExited || !IsWindow(launcherWindow))
                    throw new InvalidOperationException("The launcher did not recover from initialization failure.");
                owned.Remove(failedId);
            }
            Console.WriteLine("PASS invalid-project initialization error and launcher recovery");

            SetWindowText(path, project);
            string entry = JsonDocument.Parse(File.ReadAllText(project)).RootElement.GetProperty("entryLevel").GetString()
                ?? throw new InvalidDataException("The project has no entry level.");
            string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LuoEngine", "Logs", "player-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
            long logOffset = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
            Click(run);
            var playerWindow = WaitFor(() => Windows(desktop).FirstOrDefault(w => ProcessId(w) != info.processId && Text(w).Contains("| LuoEngine")), "game window");
            uint playerId = ProcessId(playerWindow);
            owned.Add(playerId);
            using var player = Process.GetProcessById((int)ProcessId(playerWindow));
            _ = player.Handle;
            WaitFor(() => ReadLogSince(logPath, logOffset).Contains("Loaded level " + entry, StringComparison.Ordinal)
                ? new IntPtr(1) : IntPtr.Zero, "game initialization");
            if (!GetClientRect(playerWindow, out var before) || !SetWindowPos(playerWindow, IntPtr.Zero, 0, 0, 900, 600, 0x0016))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not resize the game window");
            WaitFor(() => GetClientRect(playerWindow, out var after) &&
                (after.right != before.right || after.bottom != before.bottom) ? new IntPtr(1) : IntPtr.Zero, "game resize");
            Console.WriteLine("PASS game launch and window resize");
            ProbeMenu(playerWindow, player);
            WaitFor(() => !IsWindow(playerWindow) ? new IntPtr(1) : IntPtr.Zero, "game close");
            if (!player.WaitForExit(10000) || player.ExitCode != 0) throw new InvalidOperationException("Game did not exit cleanly.");
            owned.Remove(playerId);
            PostMessageW(launcherWindow, WmClose, IntPtr.Zero, IntPtr.Zero);
            if (!launcher.WaitForExit(10000) || launcher.ExitCode != 0) throw new InvalidOperationException("Launcher did not exit cleanly.");
            owned.Remove(info.processId);
            Console.WriteLine("PASS game and launcher close");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            try
            {
                foreach (var window in Windows(desktop))
                    if (owned.Contains(ProcessId(window))) PostMessageW(window, WmClose, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Win32Exception ex) { Console.Error.WriteLine(ex.Message); }
            foreach (uint id in owned)
            {
                try
                {
                    using var process = Process.GetProcessById((int)id);
                    if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            launcher?.Dispose();
            CloseDesktop(desktop);
            if (fixture != null)
            {
                try
                {
                    string invalidProject = Path.Combine(fixture.FullName, "invalid.luoproject");
                    if (File.Exists(invalidProject)) File.Delete(invalidProject);
                    fixture.Delete();
                }
                catch (IOException ex) { Console.Error.WriteLine("Fixture cleanup: " + ex.Message); }
            }
        }
    }
}

