using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunMenuInputScenario(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "menu-input");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable path.");
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the probe apphost executable.");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.first-level" }.Select(Quote));
        if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the private game window.");
        using var process = Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        bool holding = false;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "game window");
            var spawn = WaitState(process, output, s => s.Level == "luo.first-level" && s.Screen == "Play" &&
                s.Tick > 8 && s.Grounded && s.Focus && s.Captured, "grounded player");
            Tap(window, Escape);
            var pause = WaitState(process, output, s => s.Screen == "Pause" && s.Paused && !s.Captured, "pause");
            Key(window, W, true); holding = true;
            Tap(window, Escape);
            var resumed = WaitState(process, output, s => s.Screen == "Play" && !s.Paused && s.Captured &&
                s.Tick > pause.Tick + 48, "resume with menu key held");
            float Distance(State a, State b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
            if (Distance(pause, resumed) > .03f)
                throw new InvalidOperationException($"Menu key moved the player after resume: {Distance(pause, resumed):F4} m.");
            Key(window, W, false); holding = false;
            Key(window, W, true); holding = true;
            var moved = WaitState(process, output, s => s.Tick > resumed.Tick && Distance(resumed, s) > .3f,
                "fresh movement after key release");
            Key(window, W, false); holding = false;
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The private game window did not close cleanly.");
            return new { spawn, pause, resumed, moved, menuDisplacement = Distance(pause, resumed),
                freshDisplacement = Distance(resumed, moved) };
        }
        finally
        {
            if (holding && window != 0) Post(window, KeyUp, W, unchecked((nint)(int)0xc0010001));
            if (!process.HasExited)
            {
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
            }
        }
    }
}
