using System.Numerics;
using System.Diagnostics;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Luo.Engine;
using Luo.Runtime;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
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
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine($"PASS {++assertions}: {message}");
    }

    private static void Raise(Control control, string method, EventArgs args) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1) return RunOnPrivateDesktop(Path.GetFullPath(args[0]));
        if (args.Length != 3 || args[0] != "--child") { Console.Error.WriteLine("Expected project path."); return 2; }
        using var log = new StreamWriter(args[2]) { AutoFlush = true };
        Console.SetOut(log);
        Console.SetError(log);
        try
        {
            var playerType = Assembly.Load("LuoPlayer").GetType("LuoPlayer.PlayerForm", true)!;
            using var form = (Form)Activator.CreateInstance(playerType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, [ProjectFile.Open(args[1]), null, null, null], null)!;
            var fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var viewport = (Control)playerType.GetField("viewport", fields)!.GetValue(form)!;
            var presentation = (ScreenPresentation)playerType.GetField("presentation", fields)!.GetValue(form)!;
            _ = form.Handle;
            _ = viewport.Handle;
            viewport.Size = new Size(800, 600);
            var releases = new List<(Vector2 Point, bool Cancelled)>();
            var moves = new List<Vector2>();
            int clicks = 0;
            presentation.Enabled = presentation.MenuVisible = true;
            presentation.PointerClick = _ => clicks++;
            presentation.PointerDrag = p => moves.Add(p);
            presentation.PointerRelease = (p, c) => releases.Add((p, c));
            void Down(int x, int y) => Raise(viewport, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            void Up(int x, int y) => Raise(viewport, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            void Move(int x, int y) => Raise(viewport, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, x, y, 0));

            Down(100, 150);
            Check(clicks == 1 && viewport.Capture && releases.Count == 0, "press captures and preserves the existing click callback");
            Move(220, 210);
            Check(moves.Count == 1 && Vector2.Distance(moves[0], new(.275f, .35f)) < .001f, "drag delivers normalized coordinates");
            presentation.PointerRelease = null;
            Up(840, -30);
            Check(releases.Count == 1 && !releases[0].Cancelled && Vector2.Distance(releases[0].Point, new(1.05f, -.05f)) < .001f,
                "release uses the captured callback and retains out-of-bounds coordinates");
            Check(!viewport.Capture, "normal release ends capture");
            Up(100, 150);
            Check(releases.Count == 1, "duplicate release is ignored");

            presentation.PointerRelease = (p, c) => releases.Add((p, c));
            Down(160, 120);
            viewport.Capture = false;
            Check(releases.Count == 2 && releases[1].Cancelled, "capture loss cancels exactly once");
            Up(160, 120);
            Check(releases.Count == 2, "release after capture loss is ignored");

            Down(200, 180);
            typeof(Form).GetMethod("OnDeactivate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [EventArgs.Empty]);
            Check(releases.Count == 3 && releases[2].Cancelled && !viewport.Capture, "focus loss cancels and ends capture");

            presentation.Reset();
            Check(presentation.PointerRelease == null && !presentation.Enabled && !presentation.MenuVisible, "presentation reset clears optional callback");
            presentation.Enabled = presentation.MenuVisible = true;
            presentation.PointerClick = _ => clicks++;
            int before = clicks;
            Down(100, 100);
            Up(100, 100);
            Check(clicks == before + 1 && releases.Count == 3 && !viewport.Capture, "legacy click works without opting in");
            Console.WriteLine($"PASS {assertions} assertions");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static int RunOnPrivateDesktop(string project)
    {
        string name = "LuoPointerContract-" + Guid.NewGuid().ToString("N");
        IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x01ff, IntPtr.Zero);
        if (desktop == IntPtr.Zero) { Console.Error.WriteLine(new Win32Exception(Marshal.GetLastWin32Error())); return 1; }
        string log = Path.Combine(AppContext.BaseDirectory, "pointer-child.log");
        try
        {
            string exe = Environment.ProcessPath!;
            var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = name };
            var command = new StringBuilder($"\"{exe}\" --child \"{project}\" \"{log}\"");
            if (!CreateProcessW(exe, command, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero,
                AppContext.BaseDirectory, ref startup, out var info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                using var child = Process.GetProcessById((int)info.processId);
                _ = child.Handle;
                if (!child.WaitForExit(15000)) { child.Kill(); child.WaitForExit(); throw new TimeoutException("Pointer contract probe timed out."); }
                if (File.Exists(log)) Console.Write(File.ReadAllText(log));
                return child.ExitCode;
            }
            finally { CloseHandle(info.thread); CloseHandle(info.process); }
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { CloseDesktop(desktop); }
    }
}
