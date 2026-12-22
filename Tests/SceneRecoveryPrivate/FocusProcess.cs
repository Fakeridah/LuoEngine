using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WindowInputProbe;

internal static partial class Program
{
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool AttachThreadInput(uint source, uint target, bool attach);
    [DllImport("user32.dll")] private static extern nint SetActiveWindow(nint window);
    [DllImport("user32.dll")] private static extern nint SetFocus(nint window);

    private static int RunFocusHelper(string output, string gameWindow, string gamePid)
    {
        ApplicationConfiguration.Initialize();
        using var window = new Form { Text = "Luo isolated focus helper", ShowInTaskbar = false };
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        var clock = Stopwatch.StartNew();
        void Record(string value) => File.AppendAllText(Path.Combine(output, "focus-helper.log"), value + Environment.NewLine);
        nint target = (nint)long.Parse(gameWindow);
        uint targetThread = GetWindowThreadProcessId(target, out uint actualPid), ownThread = GetCurrentThreadId();
        if (targetThread == 0 || actualPid != uint.Parse(gamePid) || targetThread == ownThread)
        { Record("invalid test window"); return 1; }
        _ = window.Handle;
        if (!AttachThreadInput(ownThread, targetThread, true))
        { Record("attach failed " + Marshal.GetLastWin32Error()); return 1; }
        window.Activated += (_, _) => Record("activated");
        window.Deactivate += (_, _) => Record("deactivated");
        window.Shown += (_, _) =>
        {
            window.Activate();
            SetActiveWindow(window.Handle);
            SetFocus(window.Handle);
            File.WriteAllText(Path.Combine(output, "focus-helper-ready.flag"), "");
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            if (File.Exists(Path.Combine(output, "focus-helper-close.flag")) || clock.Elapsed.TotalSeconds > 35)
            { timer.Stop(); window.Close(); }
        };
        try { Application.Run(window); Record("closed"); return 0; }
        finally { AttachThreadInput(ownThread, targetThread, false); }
    }

    private static object RunFocusProcess(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "focus-process");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable.");
        Process StartPrivate(params string[] arguments)
        {
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            string command = string.Join(" ", new[] { exe }.Concat(arguments).Select(Quote));
            if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
                Path.GetDirectoryName(exe)!, ref startup, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var child = Process.GetProcessById((int)info.processId);
            _ = child.Handle;
            CloseHandle(info.thread); CloseHandle(info.process);
            return child;
        }
        using var game = StartPrivate("--child", project, shaders, capture, output, "luo.first-level");
        Process? helper = null;
        nint window = 0;
        bool held = false;
        try
        {
            Wait(game, output, () => (window = FindWindow(desktop, (uint)game.Id)) != 0, "game window");
            var initial = WaitState(game, output, s => s.Level == "luo.first-level" && s.Focus && s.Captured && s.Grounded,
                "focused first level");
            Key(window, W, true); held = true;
            var moving = WaitState(game, output, s => s.Focus && s.Captured && Math.Abs(s.VX) > .5f, "movement before focus loss");
            helper = StartPrivate("--focus-helper", output, ((long)window).ToString(), game.Id.ToString());
            Wait(game, output, () =>
            {
                if (helper.HasExited) throw new InvalidOperationException("Focus helper exited early.");
                return File.Exists(Path.Combine(output, "focus-helper-ready.flag"));
            }, "independent focus helper");
            var lost = WaitState(game, output, s => !s.Focus && !s.Captured, "cross-process focus loss");
            File.WriteAllText(Path.Combine(output, "focus-helper-close.flag"), "");
            if (!helper.WaitForExit(5000) || helper.ExitCode != 0) throw new InvalidOperationException("Focus helper did not close normally.");
            File.WriteAllText(Path.Combine(output, "focus-close.flag"), "");
            var restored = WaitState(game, output, s => s.Focus && s.Captured && s.Tick > lost.Tick, "focus restored");
            var stopped = WaitState(game, output, s => s.Tick > restored.Tick + 10 && Math.Abs(s.VX) < .05f && Math.Abs(s.VZ) < .05f,
                "movement stopped");
            var settled = WaitState(game, output, s => s.Tick > stopped.Tick + 25, "no stale movement");
            if (Math.Abs(settled.X - stopped.X) > .05f || Math.Abs(settled.Z - stopped.Z) > .05f)
                throw new InvalidOperationException("Movement continued after focus restoration.");
            Key(window, W, false); held = false;
            Post(window, Close, 0, 0);
            if (!game.WaitForExit(10000) || game.ExitCode != 0) throw new InvalidOperationException("Game did not close normally.");
            return new { initial, moving, lost, restored, stopped, settled, syntheticKeyboard = true,
                focusScope = "Two processes on the private desktop with attached test input queues" };
        }
        finally
        {
            if (helper != null)
            {
                if (!helper.HasExited)
                {
                    File.WriteAllText(Path.Combine(output, "focus-helper-close.flag"), "");
                    if (!helper.WaitForExit(3000)) helper.Kill(entireProcessTree: true);
                }
                helper.Dispose();
            }
            if (!game.HasExited)
            {
                if (held && window != 0) Key(window, W, false);
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!game.WaitForExit(3000)) game.Kill(entireProcessTree: true);
            }
        }
    }
}
