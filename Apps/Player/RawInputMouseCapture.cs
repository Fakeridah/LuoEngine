using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace LuoPlayer;

// Reads raw mouse counts via WM_INPUT instead of cursor screen position.
// Unity's Input.GetAxisRaw("Mouse X") on Windows uses the same raw-count unit,
// which is what ProjectData.MouseRadiansPerPixel (0.1 deg per count) is calibrated for.
internal sealed class RawInputMouseCapture : IPlayerMouseCapture
{
    private const uint RidInput = 0x10000003;
    private const int RimTypeMouse = 0;
    private const ushort HidGeneric = 0x01;
    private const ushort HidMouse = 0x02;
    private const uint RidevInputSink = 0x00000100;
    private const uint RidevRemove = 0x00000001;

    private readonly ProjectData project;
    private readonly object gate = new();
    private int deltaX, deltaY;
    private bool registered;
    private Win32Window? target;
    private DesktopMouseCapture? fallback;
    private bool loggedFirst;

    public bool HandlesRawInput => true;

    public RawInputMouseCapture(ProjectData project) => this.project = project;

    public void Begin(Win32Window viewport)
    {
        if (registered || fallback is not null) return;
        var device = new RAWINPUTDEVICE
        {
            UsUsagePage = HidGeneric, UsUsage = HidMouse,
            DwFlags = RidevInputSink, HwndTarget = viewport.Handle
        };
        if (!RegisterRawInputDevices(new[] { device }, 1, Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            fallback = new DesktopMouseCapture(project);
            fallback.Begin(viewport);
            return;
        }
        lock (gate) { deltaX = 0; deltaY = 0; }
        target = viewport;
        registered = true;
        viewport.CursorHidden = true;
        Win32.HideCursor();
        Pin(viewport);
    }

    private static Win32.Point Center(Win32Window viewport)
    {
        var (w, h) = viewport.ClientSize;
        var (sx, sy) = viewport.ClientToScreen(w / 2, h / 2);
        return new Win32.Point(sx, sy);
    }

    // Raw input does not need the OS cursor, but the hidden cursor still follows
    // the mouse and can wander onto the desktop, where Windows shows it again.
    // Clip it to the viewport and pin it at the center every frame.
    private static void Pin(Win32Window viewport)
    {
        try
        {
            if (!Win32.IsWindow(viewport.Handle)) return;
            var (w, h) = viewport.ClientSize;
            if (w <= 0 || h <= 0) return;
            var p1 = viewport.ClientToScreen(0, 0);
            var rect = new Win32.Rect { Left = p1.X, Top = p1.Y, Right = p1.X + w, Bottom = p1.Y + h };
            Win32.ClipCursor(ref rect);
            var center = Center(viewport);
            Win32.SetCursorPos(center.X, center.Y);
        }
        catch { }
    }

    public void OnRawInput(IntPtr lParam)
    {
        uint size = 0;
        GetRawInputData(lParam, RidInput, IntPtr.Zero, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
        if (size == 0 || size > 1024) return;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            uint got = GetRawInputData(lParam, RidInput, buffer, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
            if (got != size) return;
            var raw = Marshal.PtrToStructure<RAWINPUT>(buffer);
            if (raw.Header.DwType != RimTypeMouse) return;
            if (!loggedFirst)
            {
                loggedFirst = true;
                Program.Log($"RawInput: first mouse packet dx={raw.Mouse.LastX} dy={raw.Mouse.LastY} size={size}");
            }
            lock (gate) { deltaX += raw.Mouse.LastX; deltaY += raw.Mouse.LastY; }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public Vector2 Read(Win32Window viewport)
    {
        if (fallback is not null) return fallback.Read(viewport);
        int dx, dy;
        lock (gate) { dx = deltaX; dy = deltaY; deltaX = 0; deltaY = 0; }
        if (registered) Pin(viewport);
        return project.MouseLookFromPixels(new Vector2(dx, dy));
    }

    public void End()
    {
        if (fallback is not null) { fallback.End(); fallback = null; return; }
        if (!registered) return;
        var device = new RAWINPUTDEVICE
        {
            UsUsagePage = HidGeneric, UsUsage = HidMouse,
            DwFlags = RidevInputSink | RidevRemove, HwndTarget = IntPtr.Zero
        };
        RegisterRawInputDevices(new[] { device }, 1, Marshal.SizeOf<RAWINPUTDEVICE>());
        lock (gate) { deltaX = 0; deltaY = 0; }
        registered = false;
        if (target is { IsDisposed: false } viewport) viewport.CursorHidden = false;
        // Release the clip entirely (null rect) rather than constraining to the
        // virtual screen, so the cursor can move freely over the Start menu / desktop.
        try { Win32.ClipCursor(IntPtr.Zero); }
        catch { }
        Win32.ShowCursorNow();
        if (target is { IsDisposed: false } viewport2)
        {
            try { var center = Center(viewport2); Win32.SetCursorPos(center.X, center.Y); }
            catch { }
        }
        target = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort UsUsagePage, UsUsage;
        public uint DwFlags;
        public IntPtr HwndTarget;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint DwType, DwSize;
        public IntPtr HDevice, WParam;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct RAWMOUSE
    {
        public ushort UsFlags;
        public uint UlButtons, UlRawButtons;
        public int LastX, LastY;
        public uint UlExtraInformation;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUT
    {
        public RAWINPUTHEADER Header;
        public RAWMOUSE Mouse;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, int size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data,
        ref uint size, uint headerSize);
}
