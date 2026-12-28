using System.Runtime.InteropServices;
using System.Text;

namespace LuoPlayer;

// Native Win32 window host. Replaces System.Windows.Forms so the player can be
// published with NativeAOT as a single executable that needs no .NET runtime
// installed on the target machine.
internal static class Win32
{
    internal const int WmNull = 0x0000;
    internal const int WmDestroy = 0x0002;
    internal const int WmMove = 0x0003;
    internal const int WmSize = 0x0005;
    internal const int WmActivate = 0x0006;
    internal const int WmSetFocus = 0x0007;
    internal const int WmKillFocus = 0x0008;
    internal const int WmClose = 0x0010;
    internal const int WmQuit = 0x0012;
    internal const int WmGetMinMaxInfo = 0x0024;
    internal const int WmSetText = 0x000C;
    internal const int WmInput = 0x00FF;
    internal const int WmKeyDown = 0x0100;
    internal const int WmKeyUp = 0x0101;
    internal const int WmChar = 0x0102;
    internal const int WmSysKeyDown = 0x0104;
    internal const int WmSysKeyUp = 0x0105;
    internal const int WmMouseMove = 0x0200;
    internal const int WmLButtonDown = 0x0201;
    internal const int WmLButtonUp = 0x0202;
    internal const int WmLButtonDblClk = 0x0203;
    internal const int WmRButtonDown = 0x0204;
    internal const int WmRButtonUp = 0x0205;
    internal const int WmRButtonDblClk = 0x0206;
    internal const int WmMButtonDown = 0x0207;
    internal const int WmMButtonUp = 0x0208;
    internal const int WmMButtonDblClk = 0x0209;
    internal const int WmMouseWheel = 0x020A;
    internal const int WmNcCalcSize = 0x0083;
    internal const int WmSetCursor = 0x0020;

    internal const uint WsOverlapped = 0x00000000;
    internal const uint WsCaption = 0x00C00000;
    internal const uint WsSysMenu = 0x00080000;
    internal const uint WsThickFrame = 0x00040000;
    internal const uint WsMinimizeBox = 0x00020000;
    internal const uint WsMaximizeBox = 0x00010000;
    internal const uint WsVisible = 0x10000000;
    internal const uint WsOverlappedWindow = WsCaption | WsSysMenu | WsThickFrame | WsMinimizeBox | WsMaximizeBox;
    internal const uint WsPopup = 0x80000000;
    internal const uint WsExLeftRight = 0x00000000;
    internal const uint WsExTopLevel = 0x00000000;
    internal const uint WsExWindowEdge = 0x00000100;
    internal const uint WsExClientEdge = 0x00000200;

    internal const int SwHide = 0;
    internal const int SwShow = 5;
    internal const int SwMinimize = 6;
    internal const int SwMaximize = 3;
    internal const int SwRestore = 9;

    internal const int GwlStyle = -16;
    internal const int GwlExStyle = -20;
    internal const int GwlpUserData = -4;

    internal const int MkLButton = 0x0001;
    internal const int MkRButton = 0x0002;
    internal const int MkShift = 0x0004;
    internal const int MkControl = 0x0008;
    internal const int MkMButton = 0x0010;

    internal const int VkShift = 0x10;
    internal const int VkControl = 0x11;
    internal const int VkMenu = 0x12;

    internal const uint MbOk = 0x00000000;
    internal const uint MbIconError = 0x00000010;
    internal const uint MbIconInformation = 0x00000040;
    internal const uint MfByPosition = 0x00000000;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WndClassEx
    {
        public uint CbSize;
        public uint Style;
        public IntPtr LpfnWndProc;
        public int CbClsExtra;
        public int CbWndExtra;
        public IntPtr HInstance;
        public IntPtr HIcon;
        public IntPtr HCursor;
        public IntPtr HbrBackground;
        public string? LpszMenuName;
        public string LpszClassName;
        public IntPtr HIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MinMaxInfo
    {
        public Point PtReserved, PtMaxSize, PtMaxPosition, PtMinTrackSize, PtMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfo
    {
        public uint CbSize;
        public Rect RcMonitor;
        public Rect RcWork;
        public uint DwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string SzDevice;
    }

    internal delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern ushort RegisterClassExW(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true, EntryPoint = "CreateWindowExW")]
    internal static extern IntPtr CreateWindowExAtom(uint dwExStyle, IntPtr lpClassName, string? lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu,
        IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    internal static extern IntPtr CreateWindowExW(uint dwExStyle, string lpClassName, string? lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu,
        IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PeekMessageW(out Msg msg, IntPtr hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int GetMessageW(out Msg msg, IntPtr hwnd, uint min, uint max);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TranslateMessage(ref Msg msg);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr DispatchMessageW(ref Msg msg);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern bool SetWindowTextW(IntPtr hwnd, string text);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool ShowWindow(IntPtr hwnd, int cmdShow);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool UpdateWindow(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool ClientToScreen(IntPtr hwnd, ref Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool ScreenToClient(IntPtr hwnd, ref Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool MoveWindow(IntPtr hwnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern bool AdjustWindowRectEx(ref Rect rect, uint style, bool hasMenu, uint exStyle);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int GetWindowLongW(IntPtr hwnd, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int SetWindowLongW(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern short GetKeyState(int key);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr LoadCursorW(IntPtr instance, IntPtr cursorName);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr SetCursor(IntPtr cursor);

    // ShowCursor is a reference-counted display counter, not a boolean: Windows
    // itself adjusts it on Start-menu / Alt+Tab / focus / fullscreen transitions,
    // so a single toggle drifts and the cursor can stay hidden after Esc or Win.
    // Force the counter to a known state instead of toggling once.
    // ShowCursor returns the NEW counter value; the cursor is visible iff >= 0.
    internal static void HideCursor()
    {
        for (int i = 0; i < 64; i++)
            if (ShowCursor(false) < 0) break;
    }

    internal static void ShowCursorNow()
    {
        for (int i = 0; i < 64; i++)
            if (ShowCursor(true) >= 0) break;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool show);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClipCursor(ref Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClipCursor(IntPtr rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetCursorPos(int x, int y);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    internal static extern IntPtr GetModuleHandleW(string? moduleName);

    internal static IntPtr GetWindowLongPtr(IntPtr hwnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtrW(hwnd, index) : new IntPtr(GetWindowLongW(hwnd, index));

    internal static IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value) =>
        IntPtr.Size == 8 ? SetWindowLongPtrW(hwnd, index, value) : new IntPtr(SetWindowLongW(hwnd, index, value.ToInt32()));

    internal static uint LowWord(IntPtr value) => (uint)(value.ToInt64() & 0xFFFF);
    internal static int SignedHighWord(IntPtr value) => unchecked((short)((value.ToInt64() >> 16) & 0xFFFF));
    internal static bool ButtonDown(IntPtr wParam, int mask) => (LowWord(wParam) & mask) != 0;
    internal static bool KeyDownFlag(IntPtr lParam) => (lParam.ToInt64() & (1L << 30)) == 0;

    internal static string MonitorDeviceName(IntPtr hwnd)
    {
        IntPtr monitor = MonitorFromWindow(hwnd, 0x00000002); // MONITOR_DEFAULTTONEAREST
        var info = new MonitorInfo { CbSize = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(monitor, ref info) ? info.SzDevice : "";
    }

    internal static Rect MonitorBounds(IntPtr hwnd)
    {
        IntPtr monitor = MonitorFromWindow(hwnd, 0x00000002); // MONITOR_DEFAULTTONEAREST
        var info = new MonitorInfo { CbSize = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(monitor, ref info) ? info.RcMonitor : new Rect { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
    }

    internal static Rect MonitorWorkArea(IntPtr hwnd)
    {
        IntPtr monitor = MonitorFromWindow(hwnd, 0x00000002);
        var info = new MonitorInfo { CbSize = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(monitor, ref info) ? info.RcWork : MonitorBounds(hwnd);
    }

    internal static void ShowError(IntPtr hwnd, string message) =>
        MessageBoxW(hwnd, message, "LuoEngine", MbOk | MbIconError);

    // Names match System.Windows.Forms.Keys.ToString() so gameplay key bindings,
    // saved settings and the in-game binding menu stay compatible.
    internal static string KeyName(int vk, IntPtr lParam)
    {
        switch (vk)
        {
            case 0x08: return "Back";
            case 0x09: return "Tab";
            case 0x0C: return "Clear";
            case 0x0D: return "Return";
            case 0x10: return (lParam.ToInt64() & (1L << 24)) != 0 ? "RShiftKey" : "ShiftKey";
            case 0x11: return (lParam.ToInt64() & (1L << 24)) != 0 ? "RControlKey" : "ControlKey";
            case 0x12: return (lParam.ToInt64() & (1L << 24)) != 0 ? "RMenu" : "Menu";
            case 0x13: return "Pause";
            case 0x14: return "CapsLock";
            case 0x1B: return "Escape";
            case 0x20: return "Space";
            case 0x21: return "PageUp";
            case 0x22: return "PageDown";
            case 0x23: return "End";
            case 0x24: return "Home";
            case 0x25: return "Left";
            case 0x26: return "Up";
            case 0x27: return "Right";
            case 0x28: return "Down";
            case 0x2C: return "Snapshot";
            case 0x2D: return "Insert";
            case 0x2E: return "Delete";
            case 0x5B: return "LWin";
            case 0x5C: return "RWin";
            case 0x5D: return "Apps";
            case 0x90: return "NumLock";
            case 0x91: return "ScrollLock";
        }
        if (vk >= '0' && vk <= '9') return "D" + (char)vk;
        if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x70 + 1);
        if (vk >= 0x60 && vk <= 0x69) return "NumPad" + (vk - 0x60);
        return vk switch
        {
            0x6A => "Multiply",
            0x6B => "Add",
            0x6C => "Separator",
            0x6D => "Subtract",
            0x6E => "Decimal",
            0x6F => "Divide",
            0xBA => "OemSemicolon",
            0xBB => "Oemplus",
            0xBC => "Oemcomma",
            0xBD => "OemMinus",
            0xBE => "OemPeriod",
            0xBF => "OemQuestion",
            0xC0 => "Oemtilde",
            0xDB => "OemOpenBrackets",
            0xDC => "OemPipe",
            0xDD => "OemCloseBrackets",
            0xDE => "OemQuotes",
            0xDF => "OemBackslash",
            0xE2 => "Oem8",
            _ => "VK_" + vk.ToString()
        };
    }

    internal static string PresentationKeyName(int vk, IntPtr lParam)
    {
        string name = KeyName(vk, lParam);
        if (name == "Return") name = "Enter";
        bool editing = name is "Left" or "Right" or "Home" or "End" or "Back" or "Delete";
        bool shortcut = (GetKeyState(VkControl) & 0x8000) != 0 && name is "A" or "C" or "X" or "V";
        if (!editing && !shortcut) return name;
        return ((GetKeyState(VkControl) & 0x8000) != 0 ? "Ctrl+" : "") +
               ((GetKeyState(VkShift) & 0x8000) != 0 && editing ? "Shift+" : "") + name;
    }
}

internal class Win32Window : IDisposable
{
    internal readonly record struct KeyArgs(string Name, string PresentationName, bool Alt, bool Control, bool Shift, bool Repeat);
    internal readonly record struct CharArgs(char KeyChar);
    internal readonly record struct MouseArgs(int X, int Y, string Button, int Delta, bool IsWheel);

    private static readonly Win32.WndProcDelegate wndProc = Dispatch;
    private static readonly Dictionary<IntPtr, Win32Window> windows = new();
    private const string ClassName = "LuoPlayerNativeWindow";

    internal event Action? Shown;
    internal event Action? Deactivate;
    internal event Action<KeyArgs>? KeyDown;
    internal event Action<KeyArgs>? KeyUp;
    internal event Action<CharArgs>? KeyPress;
    internal event Action<MouseArgs>? MouseDown;
    internal event Action<MouseArgs>? MouseUp;
    internal event Action<MouseArgs>? MouseMove;
    internal event Action<MouseArgs>? MouseWheel;
    internal event Action<IntPtr>? RawInput;
    internal event Action? ClientSizeChanged;
    internal event Action? LocationChanged;
    internal event Action? Closed;

    internal IntPtr Handle { get; private set; }
    internal bool IsDisposed { get; private set; }
    // While the game holds the mouse, force a null cursor on WM_SETCURSOR so
    // Windows cannot re-show the arrow over the client area. When released,
    // restore the arrow explicitly.
    internal bool CursorHidden { get; set; }
    internal bool ContainsFocus => Handle != IntPtr.Zero && Win32.GetForegroundWindow() == Handle;
    internal bool IsMinimized => Handle != IntPtr.Zero && Win32.IsIconic(Handle);
    internal bool IsMaximized => Handle != IntPtr.Zero && Win32.IsZoomed(Handle);
    internal uint Style { get; set; } = Win32.WsOverlappedWindow;
    internal uint ExStyle { get; set; } = Win32.WsExWindowEdge;
    internal Win32.Rect RestoreBounds { get; private set; }

    private int minWidth = 640, minHeight = 400;
    private int lastX = int.MinValue, lastY = int.MinValue, lastW, lastH;

    internal Win32Window(string title, int clientWidth, int clientHeight, bool visible = true)
    {
        IntPtr module = Win32.GetModuleHandleW(null);
        var wc = new Win32.WndClassEx
        {
            CbSize = (uint)Marshal.SizeOf<Win32.WndClassEx>(),
            Style = 0x00000002 | 0x00000001, // CS_HREDRAW | CS_VREDRAW (no CS_DBLCLKS: rapid clicks must stay WM_LBUTTONDOWN)
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc),
            HInstance = module,
            HCursor = Win32.LoadCursorW(IntPtr.Zero, new IntPtr(32512)), // IDC_ARROW
            HbrBackground = new IntPtr(6), // (HBRUSH)(COLOR_WINDOW+1)
            LpszClassName = ClassName
        };
        ushort atom = Win32.RegisterClassExW(ref wc);
        int classErr = Marshal.GetLastWin32Error();
        if (atom == 0 && classErr != 1410) // ERROR_CLASS_ALREADY_EXISTS
            throw new InvalidOperationException("Failed to register native window class: " + classErr);
        IntPtr classAtom = (IntPtr)atom; // MAKEINTATOM

        var rect = new Win32.Rect { Left = 0, Top = 0, Right = clientWidth, Bottom = clientHeight };
        Win32.AdjustWindowRectEx(ref rect, Style, false, ExStyle);
        int width = rect.Width, height = rect.Height;
        var monitor = Win32.MonitorWorkArea(IntPtr.Zero);
        int x = monitor.Left + Math.Max(0, (monitor.Width - width) / 2);
        int y = monitor.Top + Math.Max(0, (monitor.Height - height) / 2);
        Handle = Win32.CreateWindowExAtom(ExStyle, classAtom, title, Style | (visible ? Win32.WsVisible : 0),
            x, y, width, height, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
        if (Handle == IntPtr.Zero)
            throw new InvalidOperationException("Failed to create native window: " + Marshal.GetLastWin32Error());
        lock (windows) windows[Handle] = this;
        lastX = x; lastY = y; lastW = width; lastH = height;
        RestoreBounds = new Win32.Rect { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }

    internal string Title
    {
        set { if (Handle != IntPtr.Zero) Win32.SetWindowTextW(Handle, value); }
    }

    internal (int Width, int Height) ClientSize
    {
        get
        {
            if (Handle == IntPtr.Zero || !Win32.GetClientRect(Handle, out var r)) return (0, 0);
            return (r.Width, r.Height);
        }
        set => SetClientSize(value.Item1, value.Item2);
    }

    internal void SetMinimumSize(int width, int height) { minWidth = width; minHeight = height; }

    internal void SetClientSize(int width, int height)
    {
        if (Handle == IntPtr.Zero || width <= 0 || height <= 0) return;
        var r = new Win32.Rect { Left = 0, Top = 0, Right = width, Bottom = height };
        uint style = unchecked((uint)Win32.GetWindowLongPtr(Handle, Win32.GwlStyle).ToInt64());
        uint ex = unchecked((uint)Win32.GetWindowLongPtr(Handle, Win32.GwlExStyle).ToInt64());
        Win32.AdjustWindowRectEx(ref r, style, false, ex);
        Win32.SetWindowPos(Handle, IntPtr.Zero, 0, 0, r.Width, r.Height, 0x0001 | 0x0002 | 0x0004); // NOSIZE|NOMOVE|NOZORDER
    }

    internal void SetBounds(int x, int y, int width, int height) =>
        Win32.MoveWindow(Handle, x, y, width, height, true);

    internal void SetStyle(uint style, uint exStyle)
    {
        Style = style; ExStyle = exStyle;
        Win32.SetWindowLongPtr(Handle, Win32.GwlStyle, new IntPtr(unchecked((int)style)));
        Win32.SetWindowLongPtr(Handle, Win32.GwlExStyle, new IntPtr(unchecked((int)exStyle)));
        Win32.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0020); // SWP_FRAMECHANGED
    }

    internal void SetWindowState(int state) => Win32.ShowWindow(Handle, state);

    internal void Focus() => Win32.SetForegroundWindow(Handle);

    internal void Show() => Win32.ShowWindow(Handle, Win32.SwShow);

    internal void Close() { if (Handle != IntPtr.Zero) Win32.DestroyWindow(Handle); }

    internal (int X, int Y) ClientToScreen(int x, int y)
    {
        var p = new Win32.Point(x, y);
        Win32.ClientToScreen(Handle, ref p);
        return (p.X, p.Y);
    }

    internal (int X, int Y) ScreenToClient(int x, int y)
    {
        var p = new Win32.Point(x, y);
        Win32.ScreenToClient(Handle, ref p);
        return (p.X, p.Y);
    }

    internal void ShowError(string message) => Win32.ShowError(Handle, message);

    internal static void RunMessageLoop(ref bool running)
    {
        while (running && Win32.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessageW(ref msg);
        }
    }

    internal static bool PumpOneMessage(out Win32.Msg msg) => Win32.PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1);

    internal static void DispatchPendingMessages()
    {
        while (Win32.PeekMessageW(out var msg, IntPtr.Zero, 0, 0, 1))
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessageW(ref msg);
        }
    }

    private static IntPtr Dispatch(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        Win32Window? self;
        lock (windows) windows.TryGetValue(hwnd, out self);
        if (self == null || self.IsDisposed) return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
        return self.OnMessage(hwnd, msg, wParam, lParam);
    }

    private IntPtr OnMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Win32.WmDestroy:
                IsDisposed = true;
                Closed?.Invoke();
                Win32.PostQuitMessage(0);
                return IntPtr.Zero;
            case Win32.WmClose:
                Win32.DestroyWindow(hwnd);
                return IntPtr.Zero;
            case Win32.WmActivate:
                if (Win32.LowWord(wParam) == 0) Deactivate?.Invoke();
                return IntPtr.Zero;
            case Win32.WmKillFocus:
                Deactivate?.Invoke();
                return IntPtr.Zero;
            case Win32.WmSetFocus:
                return IntPtr.Zero;
            case Win32.WmSize:
            {
                if (!IsMinimized && Win32.GetWindowRect(hwnd, out var wr)) RestoreBounds = wr;
                ClientSizeChanged?.Invoke();
                return IntPtr.Zero;
            }
            case Win32.WmMove:
                if (Win32.GetWindowRect(hwnd, out var r))
                {
                    if (r.Left != lastX || r.Top != lastY || r.Width != lastW || r.Height != lastH)
                    {
                        lastX = r.Left; lastY = r.Top; lastW = r.Width; lastH = r.Height;
                        RestoreBounds = r;
                        LocationChanged?.Invoke();
                    }
                }
                return IntPtr.Zero;
            case Win32.WmGetMinMaxInfo:
            {
                var info = Marshal.PtrToStructure<Win32.MinMaxInfo>(lParam);
                var client = new Win32.Rect { Left = 0, Top = 0, Right = minWidth, Bottom = minHeight };
                uint style = unchecked((uint)Win32.GetWindowLongPtr(hwnd, Win32.GwlStyle).ToInt64());
                uint ex = unchecked((uint)Win32.GetWindowLongPtr(hwnd, Win32.GwlExStyle).ToInt64());
                Win32.AdjustWindowRectEx(ref client, style, false, ex);
                info.PtMinTrackSize = new Win32.Point(client.Width, client.Height);
                Marshal.StructureToPtr(info, lParam, false);
                return IntPtr.Zero;
            }
            case Win32.WmSetCursor:
                // lParam low word is the hit-test code; HTCLIENT = 1.
                if (CursorHidden && Win32.LowWord(lParam) == 1)
                {
                    Win32.SetCursor(IntPtr.Zero);
                    return IntPtr.Zero;
                }
                return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
            case Win32.WmInput:
                RawInput?.Invoke(lParam);
                return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
            case Win32.WmKeyDown:
            case Win32.WmSysKeyDown:
            {
                int vk = (int)Win32.LowWord(wParam);
                // Alt+F4 and the Alt key itself belong to Windows (Unity passes
                // them through); swallowing WM_SYSKEYDOWN breaks Alt+F4 close.
                if (msg == Win32.WmSysKeyDown && (vk == 0x73 || vk == Win32.VkMenu))
                    return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
                // Windows key belongs to the shell: let DefWindowProc handle it so
                // the Start menu / focus loss fires normally and releases the mouse.
                if (vk == 0x5B || vk == 0x5C || vk == 0x5D)
                    return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
                var args = new KeyArgs(Win32.KeyName(vk, lParam), Win32.PresentationKeyName(vk, lParam),
                    (Win32.GetKeyState(Win32.VkMenu) & 0x8000) != 0,
                    (Win32.GetKeyState(Win32.VkControl) & 0x8000) != 0,
                    (Win32.GetKeyState(Win32.VkShift) & 0x8000) != 0,
                    (lParam.ToInt64() & (1L << 30)) != 0);
                KeyDown?.Invoke(args);
                return IntPtr.Zero;
            }
            case Win32.WmKeyUp:
            case Win32.WmSysKeyUp:
            {
                int vk = (int)Win32.LowWord(wParam);
                if (vk == 0x5B || vk == 0x5C || vk == 0x5D || (msg == Win32.WmSysKeyUp && vk == Win32.VkMenu))
                    return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
                var args = new KeyArgs(Win32.KeyName(vk, lParam), Win32.PresentationKeyName(vk, lParam),
                    (Win32.GetKeyState(Win32.VkMenu) & 0x8000) != 0,
                    (Win32.GetKeyState(Win32.VkControl) & 0x8000) != 0,
                    (Win32.GetKeyState(Win32.VkShift) & 0x8000) != 0, false);
                KeyUp?.Invoke(args);
                return IntPtr.Zero;
            }
            case Win32.WmChar:
                KeyPress?.Invoke(new CharArgs((char)Win32.LowWord(wParam)));
                return IntPtr.Zero;
            case Win32.WmLButtonDown:
            case Win32.WmRButtonDown:
            case Win32.WmMButtonDown:
            case Win32.WmLButtonDblClk:
            case Win32.WmRButtonDblClk:
            case Win32.WmMButtonDblClk:
                MouseDown?.Invoke(MouseEvent(lParam, msg is Win32.WmLButtonDown or Win32.WmLButtonDblClk ? "MouseLeft" :
                    msg is Win32.WmRButtonDown or Win32.WmRButtonDblClk ? "MouseRight" : "MouseMiddle", 0, false));
                return IntPtr.Zero;
            case Win32.WmLButtonUp:
            case Win32.WmRButtonUp:
            case Win32.WmMButtonUp:
                MouseUp?.Invoke(MouseEvent(lParam, msg == Win32.WmLButtonUp ? "MouseLeft" :
                    msg == Win32.WmRButtonUp ? "MouseRight" : "MouseMiddle", 0, false));
                return IntPtr.Zero;
            case Win32.WmMouseMove:
                MouseMove?.Invoke(MouseEvent(lParam, "", 0, false));
                return IntPtr.Zero;
            case Win32.WmMouseWheel:
                MouseWheel?.Invoke(MouseEvent(lParam, "", Win32.SignedHighWord(wParam), true));
                return IntPtr.Zero;
            default:
                return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    private MouseArgs MouseEvent(IntPtr lParam, string button, int delta, bool isWheel)
    {
        int x = unchecked((short)(lParam.ToInt64() & 0xFFFF));
        int y = unchecked((short)((lParam.ToInt64() >> 16) & 0xFFFF));
        return new MouseArgs(x, y, button, delta, isWheel);
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        if (Handle != IntPtr.Zero)
        {
            lock (windows) windows.Remove(Handle);
            Win32.DestroyWindow(Handle);
            Handle = IntPtr.Zero;
        }
    }

    internal void RaiseShown() => Shown?.Invoke();
}
