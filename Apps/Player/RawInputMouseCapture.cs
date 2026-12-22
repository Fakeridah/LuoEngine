using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace LuoPlayer;

// Reads raw mouse counts via WM_INPUT instead of cursor screen position.
// Unity's Input.GetAxisRaw("Mouse X") on Windows uses the same raw-count unit,
// which is what ProjectData.MouseRadiansPerPixel (0.1 deg per count) is calibrated for.
// Cursor.Position-based capture is polluted by the OS pointer-acceleration curve
// and DPI scaling, which is why it feels inconsistent.
internal sealed class RawInputMouseCapture : IPlayerMouseCapture
{
    private const int WmInput = 0x00FF;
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
    private Control? target;
    private DesktopMouseCapture? fallback;
    private bool loggedFirst;

    public bool HandlesRawInput => true;

    public RawInputMouseCapture(ProjectData project) => this.project = project;

    public void Begin(Control viewport)
    {
        if (registered || fallback is not null) return;
        var device = new RAWINPUTDEVICE
        {
            UsUsagePage = HidGeneric, UsUsage = HidMouse,
            DwFlags = RidevInputSink, HwndTarget = viewport.Handle
        };
        if (!RegisterRawInputDevices(new[] { device }, 1, Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            // Raw input unavailable: fall back to the cursor-recenter capture.
            fallback = new DesktopMouseCapture(project);
            fallback.Begin(viewport);
            return;
        }
        lock (gate) { deltaX = 0; deltaY = 0; }
        target = viewport;
        registered = true;
        Cursor.Hide();
        Pin(viewport);
    }

    private static Point Center(Control viewport) =>
        viewport.PointToScreen(new Point(viewport.ClientSize.Width / 2, viewport.ClientSize.Height / 2));

    // Raw input does not need the OS cursor, but the hidden cursor still follows
    // the mouse and can wander onto the desktop, where Windows shows it again.
    // Clip it to the viewport and pin it at the center every frame.
    private static void Pin(Control viewport)
    {
        try
        {
            if (viewport.IsDisposed || !viewport.IsHandleCreated) return;
            Rectangle rect = viewport.RectangleToScreen(viewport.ClientRectangle);
            if (rect.Width > 0 && rect.Height > 0) Cursor.Clip = rect;
            Cursor.Position = Center(viewport);
        }
        catch { }
    }

    public void OnRawInput(Message message)
    {
        uint size = 0;
        GetRawInputData(message.LParam, RidInput, IntPtr.Zero, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
        if (size == 0 || size > 1024) return;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            uint got = GetRawInputData(message.LParam, RidInput, buffer, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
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

    public Vector2 Read(Control viewport)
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
        try { Cursor.Clip = SystemInformation.VirtualScreen; } catch { }
        Cursor.Show();
        // Recenter the (now visible) cursor so the menu is usable.
        if (target is { IsDisposed: false } viewport)
        {
            try { Cursor.Position = Center(viewport); }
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
