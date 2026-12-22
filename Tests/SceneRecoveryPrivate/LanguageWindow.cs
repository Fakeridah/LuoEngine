
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LUO.Game.Gameplay;
namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunLanguageWindow(nint desktop, string desktopName, string project, string shaders, string capture, string root)
    {
        var states = new Dictionary<string, State>();
        void WithWindow(string label, Action<Process, string, nint> test)
        {
            string output = Path.Combine(root, "language", label);
            Directory.CreateDirectory(output);
            string exe = Environment.ProcessPath!;
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
            if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
                Path.GetDirectoryName(exe)!, ref startup, out var info))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            using var process = Process.GetProcessById((int)info.processId);
            _ = process.Handle;
            CloseHandle(info.thread); CloseHandle(info.process);
            nint window = 0;
            try
            {
                Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "language window");
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 1, "main menu");
                test(process, output, window);
                Post(window, Close, 0, 0);
                if (!process.WaitForExit(10000) || process.ExitCode != 0) throw new InvalidOperationException("Window close failed.");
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
        void OpenInterface(Process process, string output, nint window)
        {
            for (int i = 2; i <= 4; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == index, "home " + i);
            }
            Tap(window, Enter);
            var state = WaitState(process, output, s => s.Screen == "Settings", "settings");
            Capture(process, output, "settings");
            for (int i = 0; state.SecondaryRegion != "Tabs" && i < 4; i++)
            {
                string previous = state.SecondaryRegion;
                Tap(window, Tab);
                state = WaitState(process, output, s => s.Screen == "Settings" && s.SecondaryRegion != previous, "next settings region");
            }
            if (state.SecondaryRegion != "Tabs") throw new InvalidOperationException("Tabs were unavailable.");
            for (int i = 0; state.SettingsTab != nameof(SettingsMenuTab.Interface) && i < 6; i++)
            {
                string previous = state.SettingsTab;
                Tap(window, Down);
                state = WaitState(process, output, s => s.SecondaryRegion == "Tabs" && s.SettingsTab != previous, "next settings tab");
            }
            if (state.SettingsTab != nameof(SettingsMenuTab.Interface)) throw new InvalidOperationException("Interface tab unavailable.");
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Rows" && s.SecondaryIndex == 0, "language row");
        }
        State Toggle(Process process, string output, nint window) 
        {
            Tap(window, Enter);
            return WaitState(process, output, s => s.Screen == "Settings" && s.DraftEnglish == true && s.Title == "Game Settings"
                && s.FirstRow == "Language", "English draft preview");
        }
        WithWindow("cancel", (process, output, window) =>
        {
            OpenInterface(process, output, window);
            states["draft"] = Toggle(process, output, window);
            if (states["draft"].SavedEnglish) throw new InvalidOperationException("Draft saved early.");
            Tap(window, Escape);
            states["cancelled"] = WaitState(process, output, s => s.Screen == "Main" && !s.SavedEnglish && s.DraftEnglish == null, "cancelled language");
        });
        WithWindow("apply", (process, output, window) =>
        {
            OpenInterface(process, output, window);
            _ = Toggle(process, output, window);
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == 0, "settings footer");
            for (int i = 1; i <= 2; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == index, "footer " + i);
            }
            Tap(window, Enter);
            states["applied"] = WaitState(process, output, s => s.Screen == "Settings" && s.SavedEnglish && s.DraftEnglish == true
                && s.Title == "Game Settings", "applied English");
        });
        WithWindow("restored", (process, output, window) =>
        {
            states["restored"] = WaitState(process, output, s => s.Screen == "Main" && s.SavedEnglish, "restored English");
            OpenInterface(process, output, window);
            states["restoredInterface"] = WaitState(process, output, s => s.Screen == "Settings" && s.SavedEnglish &&
                s.DraftEnglish == true && s.Title == "Game Settings" && s.FirstRow == "Language", "restored interface");
        });
        return states;
    }
}
