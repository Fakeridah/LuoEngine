using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunSettingsPointer(nint desktop, string desktopName, string project,
        string shaders, string capture, string root)
    {
        string output = Path.Combine(root, "settings-pointer");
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
            var initial = WaitState(process, output, s => s.Screen == "Settings" && s.SettingsTab == "Graphics" &&
                s.DraftScale == "100%" && s.SavedScale == 100, "initial graphics settings");
            nint viewport = Viewport(window);
            if (viewport == 0 || !GetClientRect(viewport, out var bounds))
                throw new InvalidOperationException("Viewport not found.");
            double scale = Math.Min(bounds.right / 1672.0, bounds.bottom / 941.0);
            nint Point(int x, int y) => (nint)((int)((bounds.bottom - 941 * scale) / 2 + y * scale) << 16 |
                ((int)((bounds.right - 1672 * scale) / 2 + x * scale) & 0xffff));
            int Percent(State s) => int.TryParse(s.DraftScale.TrimEnd('%'), out int n) ? n : -1;

            // The render-scale track is in the second row of the graphics page.
            nint first = Point(540, 353), second = Point(640, 353), outside = Point(900, 430);
            void MoveHeld(nint point)
            {
                // WinForms obtains the button state from the desktop. Deliver the managed
                // event on the child UI thread without changing the physical mouse state.
                string request = Path.Combine(output, "pointer-move.request");
                File.WriteAllText(request + ".tmp", ((int)point).ToString());
                File.Move(request + ".tmp", request);
            }
            Post(viewport, 0x200, 0, first);
            Post(viewport, 0x201, 1, first);
            var clicked = WaitState(process, output, s => Percent(s) is >= 62 and <= 66 && s.SavedScale == 100, "slider click");
            MoveHeld(second);
            var dragged = WaitState(process, output, s => Percent(s) is >= 86 and <= 90 && s.SavedScale == 100, "slider drag");
            MoveHeld(outside);
            var clamped = WaitState(process, output, s => Percent(s) == 100 && s.SavedScale == 100, "drag beyond track");
            Post(viewport, 0x202, 0, outside);
            Post(viewport, 0x200, 0, first);
            Thread.Sleep(350);
            var released = StateAt(output);
            if (Percent(released) != 100 || released.SavedScale != 100)
                throw new InvalidOperationException("Released pointer changed the slider.");
            Tap(window, Escape);
            _ = WaitState(process, output, s => s.Screen == "Main", "cancel settings");
            Tap(window, Enter);
            var reopened = WaitState(process, output, s => s.Screen == "Settings" && s.DraftScale == "100%" &&
                s.SavedScale == 100, "reopened settings");
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("Settings window did not close normally.");
            return new { initial, clicked, dragged, clamped, released, reopened, syntheticInput = true };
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
