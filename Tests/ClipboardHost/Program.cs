using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using LuoPlayer;

namespace ClipboardHost;

internal static class Program
{
    private const uint CreateOnly = 1, WindowStationAccess = 0x000F037F, DesktopAccess = 0x000F01FF;
    private const int ObjectName = 2;
    private const string DesktopName = "ClipboardTest";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int size;
        public string? reserved, desktop, title;
        public int x, y, width, height, xChars, yChars, fill, flags;
        public short show, reservedSize;
        public nint reservedBytes, stdin, stdout, stderr;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public nint process, thread; public uint processId, threadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateWindowStationW(string name, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessWindowStation(nint station);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetProcessWindowStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetThreadDesktop(uint threadId);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool GetUserObjectInformationW(nint handle, int index, StringBuilder info, uint length, out uint needed);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder command, nint processSecurity,
        nint threadSecurity, bool inherit, uint flags, nint environment, string directory,
        ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(nint process, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(nint process, uint code);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    private static Win32Exception NativeError(string operation) => new(Marshal.GetLastWin32Error(), operation);

    private static string GetObjectName(nint handle)
    {
        if (handle == 0) throw NativeError("Get window object handle");
        var name = new StringBuilder(256);
        if (!GetUserObjectInformationW(handle, ObjectName, name, (uint)(name.Capacity * sizeof(char)), out _))
            throw NativeError("GetUserObjectInformationW");
        return name.ToString();
    }

    private static int RunPrivateProcess(string project)
    {
        string stationName = "LuoClipboard_" + Guid.NewGuid().ToString("N");
        nint station = CreateWindowStationW(stationName, CreateOnly, WindowStationAccess, 0);
        if (station == 0) throw NativeError("CreateWindowStationW");
        if (!SetProcessWindowStation(station)) throw NativeError("SetProcessWindowStation");
        nint desktop = CreateDesktopW(DesktopName, 0, 0, 0, DesktopAccess, 0);
        if (desktop == 0) throw NativeError("CreateDesktopW");
        Require(GetObjectName(GetProcessWindowStation()) == stationName, "unique window station created");
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable path.");
        var startup = new StartupInfo { size = Marshal.SizeOf<StartupInfo>(), desktop = stationName + "\\" + DesktopName };
        var command = new StringBuilder("\"" + executable + "\" --child " + stationName + " \"" + project + "\"");
        if (!CreateProcessW(executable, command, 0, 0, false, 0, 0, Environment.CurrentDirectory, ref startup, out var child))
            throw NativeError("CreateProcessW");
        try
        {
            uint wait = WaitForSingleObject(child.process, 45000);
            if (wait == 0x102)
            {
                if (!TerminateProcess(child.process, 1)) throw NativeError("TerminateProcess");
                throw new TimeoutException("Private clipboard test timed out.");
            }
            if (wait != 0) throw NativeError("WaitForSingleObject");
            if (!GetExitCodeProcess(child.process, out uint code)) throw NativeError("GetExitCodeProcess");
            return (int)code;
        }
        finally { CloseHandle(child.thread); CloseHandle(child.process); }
        // The station and desktop live until this process exits.
    }

    private static void TestClipboard(string stationName, string project)
    {
        Require(stationName.StartsWith("LuoClipboard_", StringComparison.Ordinal) &&
            GetObjectName(GetProcessWindowStation()) == stationName, "child window station verified");
        Require(GetObjectName(GetThreadDesktop(GetCurrentThreadId())) == DesktopName, "child private desktop verified");
        // No clipboard access occurs until both objects have been verified.
        var logs = new List<string>();
        void Log(string message) { logs.Add(message); Console.WriteLine(message); }
        const string sample = "LUO 中文 🎮\r\n第二行";
        Require(DesktopClipboard.ReadText(Log) == null, "new clipboard contains no text");
        Require(DesktopClipboard.WriteText(sample, Log), "Unicode write");
        Require(DesktopClipboard.ReadText(Log) == sample, "Unicode round trip");
        Require(!DesktopClipboard.WriteText("", Log), "empty write rejected");
        Require(DesktopClipboard.ReadText(Log) == sample, "empty write leaves text unchanged");
        Require(DesktopClipboard.WriteText("replacement", Log) && DesktopClipboard.ReadText(Log) == "replacement", "replacement round trip");
        Require(logs.Count == 0, "STA operations produce no errors");
        bool mtaWrite = true;
        string? mtaLog = null;
        var thread = new Thread(() => mtaWrite = DesktopClipboard.WriteText("MTA", message => mtaLog = message));
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
        Require(!mtaWrite && mtaLog != null, "unsupported apartment is reported");
        Require(DesktopClipboard.ReadText(Log) == "replacement", "failed write leaves text unchanged");
        MenuClipboard.Test(project, Log);
        Require(logs.Count == 0, "menu clipboard operations produce no errors");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "--child") { TestClipboard(args[1], args[2]); return 0; }
            if (args.Length != 1) throw new ArgumentException("Pass the LUO project path.");
            string project = Path.GetFullPath(args[0]);
            if (!File.Exists(project) || project.Contains('"')) throw new FileNotFoundException("Invalid project path.", project);
            return RunPrivateProcess(project);
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
