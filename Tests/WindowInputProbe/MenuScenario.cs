using System.Runtime.InteropServices;
namespace WindowInputProbe;

internal static partial class Program
{
    private const int Down = 0x28, Up = 0x26, Tab = 0x09, Enter = 0x0d;
    private static void Tap(nint window, int key)
    {
        Key(window, key, true);
        Thread.Sleep(70);
        Key(window, key, false);
    }

    private static void ClickDesign(nint viewport, int dx, int dy)
    {
        if (!GetClientRect(viewport, out var r)) throw new InvalidOperationException("Cannot read viewport size.");
        double scale = Math.Min(r.right / 1672.0, r.bottom / 941.0);
        int x = (int)((r.right - 1672 * scale) / 2 + dx * scale);
        int y = (int)((r.bottom - 941 * scale) / 2 + dy * scale);
        nint point = (y << 16) | (x & 0xffff);
        Post(viewport, 0x200, 0, point);
        Post(viewport, 0x201, 1, point);
        Post(viewport, 0x202, 0, point);
    }

    private static State CheckRestoredSettings(nint desktop, string desktopName, string project,
        string shaders, string capture, string root, int expected)
    {
        string output = Path.Combine(root, "menu-restored");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath!;
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
        if (!CreateProcessW(exe, new System.Text.StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not reopen the menu.");
        using var process = System.Diagnostics.Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "reopened window");
            var restored = WaitState(process, output, s => s.Screen == "Main" && s.SavedScale == expected, "restored settings");
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The reopened window did not close cleanly.");
            return restored;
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
    private static object RunMenuScenario(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "menu");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath!;
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
        if (!CreateProcessW(exe, new System.Text.StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not create the menu window.");
        using var process = System.Diagnostics.Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        var states = new Dictionary<string, State>();
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "menu window");
            State Screen(string screen) => WaitState(process, output, s => s.Focus && s.Screen == screen, screen);
            void Home(int index)
            {
                Tap(window, Down);
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == index, "home selection " + index);
            }
            states["main"] = Screen("Main");
            Capture(process, output, "main");
            Home(2); Home(3); Home(4);
            Tap(window, Space);
            states["settings"] = Screen("Settings");
            Capture(process, output, "settings");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.Screen == "Settings" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == 1, "render scale");
            Tap(window, 0x25);
            _ = WaitState(process, output, s => s.DraftScale == "99%", "changed render scale");
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == 0, "settings footer");
            for (int i = 1; i <= 2; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == index, "settings action " + i);
            }
            Tap(window, Enter);
            states["saved"] = WaitState(process, output, s => s.Screen == "Settings" && s.SavedScale == 99, "saved render scale");
            Tap(window, Escape);
            _ = Screen("Main");
            Tap(window, Down); _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 5, "about selection");
            Tap(window, Space);
            states["about"] = Screen("About");
            Tap(window, Escape);
            _ = Screen("Main");
            for (int i = 4; i >= 1; i--)
            {
                Tap(window, Up);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == index, "home " + i);
            }
            Tap(window, Space);
            _ = Screen("CatalogBrowser");
            nint viewport = Viewport(window);
            if (viewport == 0) throw new InvalidOperationException("Menu viewport not found.");
            ClickDesign(viewport, 700, 265);
            Thread.Sleep(150);
            foreach (char c in "D01") Post(window, 0x102, c, 1);
            states["catalog"] = WaitState(process, output,
                s => s.Screen == "CatalogBrowser" && s.Selected == "luo.portal-lab", "demo catalog search");
            Capture(process, output, "catalog");
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 0, "catalog footer");
            for (int i = 1; i <= 3; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == index, "footer " + i);
            }
            Tap(window, Enter);
            states["entry"] = Screen("EntrySettings");
            Tap(window, Escape);
            _ = Screen("CatalogBrowser");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 4, "start action");
            Tap(window, Enter);
            var play = WaitState(process, output, s => s.Level == "luo.portal-lab" && s.Screen == "Play" && s.Captured, "demo entry");
            states["play"] = play;
            Tap(window, Escape);
            var pause = Screen("Pause");
            states["pause"] = pause;
            Capture(process, output, "pause");
            _ = WaitState(process, output, s => s.Screen == "Pause" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == 0, "pause focus");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.Screen == "Pause" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == 1, "restart selection");
            Tap(window, Enter);
            _ = Screen("Confirm");
            Tap(window, Tab); Tap(window, Space);
            var restarted = WaitState(process, output,
                s => s.Screen == "Play" && s.Level == "luo.portal-lab" && s.Generation > pause.Generation, "restart");
            states["restart"] = restarted;
            Tap(window, Escape);
            pause = Screen("Pause");
            const int chapter = 6;
            _ = WaitState(process, output, s => s.Screen == "Pause" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == 0, "pause focus");
            for (int i = 1; i <= chapter; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Pause" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == index, "pause action " + i);
            }
            Tap(window, Enter);
            _ = Screen("Confirm");
            Tap(window, Tab); Tap(window, Space);
            states["returned"] = WaitState(process, output,
                s => s.Level == "luo.main-menu" && s.Screen == "CatalogBrowser" && s.Selected == "luo.portal-lab", "return to chapter");
            Tap(window, Escape);
            _ = Screen("Main");
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The menu test did not close cleanly.");
            states["restored"] = CheckRestoredSettings(desktop, desktopName, project, shaders, capture, root, 99);
            return states;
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


