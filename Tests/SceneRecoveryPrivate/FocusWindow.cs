using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunFocusWindow(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "focus-window");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable.");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.first-level" }.Select(Quote));
        if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
        using var process = Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        bool held = false;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "first-level window");
            var initial = WaitState(process, output, s => s.Level == "luo.first-level" && s.Focus && s.Captured && s.Grounded,
                "focused first level");
            Key(window, W, true); held = true;
            var moving = WaitState(process, output, s => s.Focus && s.Captured && Math.Abs(s.VX) > .5f,
                "movement before focus loss");
            File.WriteAllText(Path.Combine(output, "focus-open.flag"), "");
            var lost = WaitState(process, output, s => !s.Focus && !s.Captured, "focus and capture released");
            File.WriteAllText(Path.Combine(output, "focus-close.flag"), "");
            var restored = WaitState(process, output, s => s.Focus && s.Captured && s.Tick > lost.Tick,
                "focus and capture restored");
            var stopped = WaitState(process, output, s => s.Tick > restored.Tick + 10 && Math.Abs(s.VX) < .05f && Math.Abs(s.VZ) < .05f,
                "movement stopped after focus loss");
            var settled = WaitState(process, output, s => s.Tick > stopped.Tick + 25, "no stale movement after restore");
            if (Math.Abs(settled.X - stopped.X) > .05f || Math.Abs(settled.Z - stopped.Z) > .05f)
                throw new InvalidOperationException("Movement continued after focus was restored.");
            Key(window, W, false); held = false;
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("Game window did not close normally.");
            return new { initial, moving, lost, restored, stopped, settled, syntheticKeyboard = true,
                focusScope = "Two windows on the private desktop in one process" };
        }
        finally
        {
            if (!process.HasExited)
            {
                if (held && window != 0) Key(window, W, false);
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
            }
        }
    }
}
