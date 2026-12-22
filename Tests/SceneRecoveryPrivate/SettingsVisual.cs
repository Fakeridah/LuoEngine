using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunSettingsVisual(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "settings-visual");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable.");
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
        if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
        using var process = Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "settings window");
            _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 1, "main menu");
            for (int i = 2; i <= 4; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == index, "home selection");
            }
            Tap(window, Enter);
            var settings = WaitState(process, output, s => s.Screen == "Settings" && s.SettingsTab == "Graphics" &&
                s.SecondaryRegion == "Rows" && s.SecondaryIndex == 0 && s.SavedAntialiasing == 0,
                "graphics settings with antialiasing off");
            Capture(process, output, "settings");
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("Settings window did not close normally.");
            return new { settings, antialiasing = "Off", syntheticInput = true };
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
}
