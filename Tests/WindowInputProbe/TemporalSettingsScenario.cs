using System.Diagnostics;
using System.Runtime.InteropServices;
using LUO.Game.Gameplay;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunTemporalSettingsScenario(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        var states = new Dictionary<string, State>();

        void WithWindow(string label, Action<Process, string, nint> test)
        {
            string output = Path.Combine(root, "temporal-settings", label);
            Directory.CreateDirectory(output);
            string exe = Environment.ProcessPath!;
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
            string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
            if (!CreateProcessW(exe, new System.Text.StringBuilder(command), 0, 0, false, 0x08000000, 0,
                Path.GetDirectoryName(exe)!, ref startup, out var info))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not open settings window.");
            using var process = Process.GetProcessById((int)info.processId);
            _ = process.Handle;
            CloseHandle(info.thread); CloseHandle(info.process);
            nint window = 0;
            try
            {
                Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "settings window");
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 1, "main menu");
                test(process, output, window);
                Post(window, Close, 0, 0);
                if (!process.WaitForExit(10000) || process.ExitCode != 0)
                    throw new InvalidOperationException("Settings window did not close cleanly.");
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

        void OpenGraphics(Process process, string output, nint window)
        {
            for (int i = 2; i <= 4; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == index, "home selection " + i);
            }
            Tap(window, Space);
            _ = WaitState(process, output, s => s.Screen == "Settings" && s.SettingsTab == nameof(SettingsMenuTab.Graphics) &&
                s.SecondaryRegion == "Rows" && s.SecondaryIndex == 0, "graphics settings");
        }

        void MoveRows(Process process, string output, nint window, int from, int to)
        {
            for (int i = from + 1; i <= to; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.Screen == "Settings" && s.SecondaryRegion == "Rows" &&
                    s.SecondaryIndex == index, "graphics row " + i);
            }
        }

        State ChooseTemporal(Process process, string output, nint window)
        {
            MoveRows(process, output, window, 0, 8);
            Tap(window, Enter);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Choice" && s.SecondaryIndex == 1, "upscaling choices");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Choice" && s.SecondaryIndex == 2, "Temporal choice");
            Tap(window, Enter);
            return WaitState(process, output, s => s.SecondaryRegion == "Rows" && s.DraftUpscaling == 2, "Temporal draft");
        }

        WithWindow("cancel", (process, output, window) =>
        {
            OpenGraphics(process, output, window);
            var draft = ChooseTemporal(process, output, window);
            if (draft.SavedUpscaling != 1 || draft.RenderUpscaling != 1)
                throw new InvalidOperationException("The Temporal draft changed active settings before applying.");
            states["draft"] = draft;
            Capture(process, output, "draft");
            Tap(window, Escape);
            states["cancelled"] = WaitState(process, output, s => s.Screen == "Main" && s.SavedUpscaling == 1 &&
                s.DraftUpscaling == -1 && s.RenderUpscaling == 1, "cancelled Temporal draft");
        });

        WithWindow("apply", (process, output, window) =>
        {
            OpenGraphics(process, output, window);
            MoveRows(process, output, window, 0, 2);
            Tap(window, Enter);
            var choice = WaitState(process, output, s => s.SecondaryRegion == "Choice", "anti-aliasing choices");
            for (int i = 0; choice.SecondaryIndex != 3 && i < 4; i++)
            {
                int next = (choice.SecondaryIndex + 1) % 4;
                Tap(window, Down);
                choice = WaitState(process, output, s => s.SecondaryRegion == "Choice" && s.SecondaryIndex == next, "TAA choice");
            }
            if (choice.SecondaryIndex != 3) throw new InvalidOperationException("TAA choice was unavailable.");
            Tap(window, Enter);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Rows" && s.DraftAntialiasing == 3, "TAA draft");
            MoveRows(process, output, window, 2, 8);
            Tap(window, Enter);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Choice" && s.SecondaryIndex == 1, "upscaling choices");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Choice" && s.SecondaryIndex == 2, "Temporal choice");
            Tap(window, Enter);
            var draft = WaitState(process, output, s => s.SecondaryRegion == "Rows" && s.DraftUpscaling == 2 &&
                s.DraftAntialiasing == 3, "independent TAA and Temporal draft");
            if (draft.SavedUpscaling != 1 || draft.RenderUpscaling != 1)
                throw new InvalidOperationException("Draft settings were applied early.");
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == 0, "settings footer");
            for (int i = 1; i <= 2; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.SecondaryRegion == "Footer" && s.SecondaryIndex == index, "settings action " + i);
            }
            Tap(window, Enter);
            states["applied"] = WaitState(process, output, s => s.Screen == "Settings" && s.SavedUpscaling == 2 &&
                s.RenderUpscaling == 2 && s.SavedAntialiasing == 3 && s.RenderAntialiasing == 3, "applied settings");
            Capture(process, output, "applied");
        });

        WithWindow("restored", (process, output, window) =>
        {
            states["restored"] = WaitState(process, output, s => s.Screen == "Main" && s.SavedUpscaling == 2 &&
                s.RenderUpscaling == 2 && s.SavedAntialiasing == 3 && s.RenderAntialiasing == 3, "restored settings");
        });
        return states;
    }
}
