using System.Diagnostics;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace LuoPlayer;

// Window and renderer operations stay on the host's UI thread. No system
// display mode is changed by this provider unless exclusive fullscreen is applied.
internal sealed class HostDisplayControl : IDisplayControl, IDisplayPreviewControl, IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int PositionX, PositionY;
        public uint Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPixel, Width, Height, Flags, Frequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string device, int mode, ref DisplayMode settings);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ChangeDisplaySettingsExW(string? deviceName, ref DisplayMode devMode, IntPtr hwnd, uint flags, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ChangeDisplaySettingsExW(string? deviceName, IntPtr devMode, IntPtr hwnd, uint flags, IntPtr lParam);
    private const uint DmBitsPerPixel = 0x00040000, DmPelsWidth = 0x00080000, DmPelsHeight = 0x00100000, DmDisplayFrequency = 0x00400000;
    private const uint CdsFullscreen = 0x00000004;
    private const int DispChangeSuccessful = 0;

    private readonly Win32Window form;
    private readonly Action<bool> applyRenderer;
    private DisplayConfiguration current;
    private string device = "";
    private int refresh;
    private bool exclusiveActive;
    private DisplayMode? desktopMode;
    private DisplayResolution[] cachedResolutions = [];
    private long resolutionsAt;
    private bool previewActive;
    private long previewStarted;
    private TimeSpan previewTimeout;
    internal bool IsApplying { get; private set; }
    public DisplayConfiguration Current => current;
    public TimeSpan PreviewRemaining
    {
        get
        {
            if (!previewActive) return TimeSpan.Zero;
            TimeSpan remaining = previewTimeout - Stopwatch.GetElapsedTime(previewStarted);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }
    public bool PreviewExpired => previewActive && PreviewRemaining == TimeSpan.Zero;

    public HostDisplayControl(Win32Window form, Action<bool> applyRenderer)
    {
        this.form = form;
        this.applyRenderer = applyRenderer;
        // Default matches the reference project's Editor feel: no VSync cap and
        // no frame-rate limit. Both remain adjustable in the display settings.
        current = new(DisplayWindowMode.Windowed, default, false, -1);
        RefreshFromWindow();
        form.ClientSizeChanged += WindowChanged;
        form.LocationChanged += WindowChanged;
    }

    private void WindowChanged()
    {
        if (!IsApplying) RefreshFromWindow();
    }

    private void RefreshFromWindow()
    {
        // EnumDisplaySettingsW needs a real device name (e.g. \\.\DISPLAY1);
        // the original WinForms host used Screen.FromControl(form).DeviceName.
        // An empty device makes enumeration fail, leaving only one option and
        // greying out Resolution / Refresh rate (and reporting 0 Hz).
        string monitorDevice = Win32.MonitorDeviceName(form.Handle);
        if (!string.IsNullOrEmpty(monitorDevice) && monitorDevice != device)
        {
            device = monitorDevice;
            resolutionsAt = 0;
        }
        var (cw, ch) = form.ClientSize;
        if (form.IsMinimized || cw <= 0 || ch <= 0) return;
        {
            var mode = new DisplayMode
            {
                DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
            };
            refresh = EnumDisplaySettingsW(device, -1, ref mode) && mode.Frequency > 1 && mode.Frequency <= int.MaxValue
                ? (int)mode.Frequency : 0;
        }
        uint style = unchecked((uint)Win32.GetWindowLongPtr(form.Handle, Win32.GwlStyle).ToInt64());
        var kind = exclusiveActive ? DisplayWindowMode.Exclusive :
            (style & Win32.WsCaption) == 0 ? DisplayWindowMode.Borderless :
            form.IsMaximized ? DisplayWindowMode.Maximized : DisplayWindowMode.Windowed;
        current = current with
        {
            Mode = kind,
            Resolution = new(cw, ch, refresh, refresh > 0 ? 1 : 0)
        };
    }

    // Called once per frame from the player loop; replaces the WinForms timer.
    public void TickPreview()
    {
        if (!previewActive || !PreviewExpired) return;
        EndPreview();
        try
        {
            if (!TryApply(previewRestore.Value, out var error)) Program.Log("Display preview restore failed: " + error);
        }
        catch (Exception error) { Program.Log("Display preview restore failed: " + error); }
    }

    private DisplayConfiguration? previewRestore;

    private DisplayResolution[] AvailableResolutions()
    {
        // The settings screen rebuilds its rows every frame and asks for
        // capabilities several times; enumerating ~200 display modes through
        // Win32 each time made the Display tab crawl. Cache for a second and
        // invalidate on every applied mode change.
        long now = Stopwatch.GetTimestamp();
        if (cachedResolutions.Length > 0 && now - resolutionsAt < Stopwatch.Frequency * 1)
            return cachedResolutions;
        var seen = new HashSet<(int, int, int)>();
        var list = new List<DisplayResolution>();
        for (int i = 0; i < 8192; i++)
        {
            var mode = new DisplayMode
            {
                DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
            };
            if (!EnumDisplaySettingsW(device, i, ref mode)) break;
            if (mode.BitsPerPixel < 32 || mode.Width == 0 || mode.Height == 0 ||
                mode.Frequency <= 1 || mode.Frequency > 1000) continue;
            if (seen.Add(((int)mode.Width, (int)mode.Height, (int)mode.Frequency)))
                list.Add(new DisplayResolution((int)mode.Width, (int)mode.Height, (int)mode.Frequency, 1));
        }
        if (current.Resolution.IsValid && !list.Any(r => r.Equivalent(current.Resolution))) list.Add(current.Resolution);
        cachedResolutions = list.ToArray();
        resolutionsAt = now;
        return cachedResolutions;
    }

    public DisplayCapabilities Capabilities
    {
        get
        {
            var resolutions = AvailableResolutions();
            return new(new[] { DisplayWindowMode.Windowed, DisplayWindowMode.Borderless,
                DisplayWindowMode.Maximized, DisplayWindowMode.Exclusive }, resolutions, true, true);
        }
    }

    private bool SetDisplayMode(int width, int height, int hz)
    {
        for (int i = 0; i < 8192; i++)
        {
            var mode = new DisplayMode
            {
                DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
            };
            if (!EnumDisplaySettingsW(device, i, ref mode)) break;
            if (mode.Width != width || mode.Height != height || mode.Frequency != hz || mode.BitsPerPixel < 32) continue;
            mode.Fields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency | DmBitsPerPixel;
            if (ChangeDisplaySettingsExW(device, ref mode, IntPtr.Zero, CdsFullscreen, IntPtr.Zero) != DispChangeSuccessful) continue;
            resolutionsAt = 0;
            return true;
        }
        return false;
    }

    private void RestoreDesktopMode()
    {
        if (!exclusiveActive) return;
        exclusiveActive = false;
        resolutionsAt = 0;
        if (desktopMode is { } dm)
        {
            dm.Fields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency | DmBitsPerPixel;
            ChangeDisplaySettingsExW(device, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        }
        else ChangeDisplaySettingsExW(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
    }

    private const uint NormalStyle = Win32.WsOverlappedWindow | Win32.WsVisible;
    private const uint NormalExStyle = Win32.WsExWindowEdge;
    private const uint BorderlessStyle = Win32.WsPopup | Win32.WsVisible;
    private const uint BorderlessExStyle = Win32.WsExWindowEdge;

    public bool TryApply(DisplayConfiguration target, out string? error)
    {
        error = null;
        if (IsApplying) { error = "A display change is already in progress."; return false; }
        var caps = Capabilities;
        if (!caps.WindowModes.Contains(target.Mode) || !target.Resolution.IsValid ||
            !caps.Resolutions.Any(r => r.Equivalent(target.Resolution)) ||
            (target.FrameRateLimit != -1 && (target.FrameRateLimit < 1 || target.FrameRateLimit > 1000)))
        {
            error = "The requested display configuration is unavailable.";
            return false;
        }
        bool targetExclusive = target.Mode == DisplayWindowMode.Exclusive;
        bool sameSize = current.Resolution.Width == target.Resolution.Width &&
            current.Resolution.Height == target.Resolution.Height;
        if (!targetExclusive && target.Mode == current.Mode && target.Mode != DisplayWindowMode.Windowed && !sameSize)
        {
            error = "Choose windowed mode to change the window size.";
            return false;
        }

        var previous = current;
        var oldBounds = form.RestoreBounds;
        var oldMaximized = form.IsMaximized;
        uint oldStyle = unchecked((uint)Win32.GetWindowLongPtr(form.Handle, Win32.GwlStyle).ToInt64());
        uint oldExStyle = unchecked((uint)Win32.GetWindowLongPtr(form.Handle, Win32.GwlExStyle).ToInt64());
        IsApplying = true;
        try
        {
            if (targetExclusive)
            {
                if (!exclusiveActive)
                {
                    var currentDesktop = new DisplayMode
                    {
                        DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
                    };
                    desktopMode = EnumDisplaySettingsW(device, -1, ref currentDesktop) ? currentDesktop : null;
                    exclusiveActive = true;
                }
                if (!SetDisplayMode(target.Resolution.Width, target.Resolution.Height,
                        (int)Math.Round(target.Resolution.Hertz)))
                    throw new InvalidOperationException("The display rejected the requested mode.");
                var bounds = Win32.MonitorBounds(form.Handle);
                form.SetStyle(BorderlessStyle, 0);
                form.SetBounds(bounds.Left, bounds.Top, target.Resolution.Width, target.Resolution.Height);
                form.Focus();
            }
            else
            {
                if (exclusiveActive) RestoreDesktopMode();
                bool changeWindow = target.Mode != previous.Mode ||
                    (target.Mode == DisplayWindowMode.Windowed && !sameSize);
                if (changeWindow)
                {
                    if (target.Mode == DisplayWindowMode.Borderless)
                    {
                        var bounds = Win32.MonitorBounds(form.Handle);
                        form.SetWindowState(Win32.SwRestore);
                        form.SetStyle(BorderlessStyle, BorderlessExStyle);
                        form.SetBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
                    }
                    else if (target.Mode == DisplayWindowMode.Maximized)
                    {
                        form.SetStyle(NormalStyle, NormalExStyle);
                        form.SetWindowState(Win32.SwMaximize);
                    }
                    else
                    {
                        form.SetWindowState(Win32.SwRestore);
                        form.SetStyle(NormalStyle, NormalExStyle);
                        form.SetClientSize(target.Resolution.Width, target.Resolution.Height);
                        var area = Win32.MonitorWorkArea(form.Handle);
                        var bounds = form.RestoreBounds;
                        int x = Math.Clamp(bounds.Left, area.Left, Math.Max(area.Left, area.Right - bounds.Width));
                        int y = Math.Clamp(bounds.Top, area.Top, Math.Max(area.Top, area.Bottom - bounds.Height));
                        form.SetBounds(x, y, bounds.Width, bounds.Height);
                    }
                    form.Focus();
                }
            }
            current = current with { VSync = target.VSync, FrameRateLimit = target.FrameRateLimit };
            RefreshFromWindow();
            bool sizeAccepted = current.Resolution.Width == target.Resolution.Width &&
                current.Resolution.Height == target.Resolution.Height;
            if (current.Mode != target.Mode || !sizeAccepted)
                throw new InvalidOperationException("The window did not accept the requested size or mode.");
            applyRenderer(current.VSync);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            try
            {
                if (previous.Mode == DisplayWindowMode.Exclusive)
                {
                    exclusiveActive = true;
                    SetDisplayMode(previous.Resolution.Width, previous.Resolution.Height,
                        (int)Math.Round(previous.Resolution.Hertz));
                }
                else RestoreDesktopMode();
                form.SetWindowState(Win32.SwRestore);
                form.SetStyle(oldStyle, oldExStyle);
                form.SetBounds(oldBounds.Left, oldBounds.Top, oldBounds.Width, oldBounds.Height);
                if (oldMaximized) form.SetWindowState(Win32.SwMaximize);
                current = previous;
                RefreshFromWindow();
                applyRenderer(previous.VSync);
            }
            catch (Exception restore) { error += " Restore failed: " + restore.Message; }
            return false;
        }
        finally { IsApplying = false; }
    }

    public void BeginPreview(DisplayConfiguration restoreTo, TimeSpan timeout)
    {
        if (previewActive) throw new InvalidOperationException("A display preview is already active.");
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(timeout));
        previewStarted = Stopwatch.GetTimestamp();
        previewTimeout = timeout;
        previewRestore = restoreTo;
        previewActive = true;
    }

    public void EndPreview()
    {
        previewActive = false;
        previewRestore = null;
    }

    public void Dispose()
    {
        EndPreview();
        RestoreDesktopMode();
        form.ClientSizeChanged -= WindowChanged;
        form.LocationChanged -= WindowChanged;
    }
}

internal static class FramePacer
{
    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint milliseconds);

    // Raise the OS timer resolution so Thread.Sleep(1) really sleeps ~1 ms
    // instead of a full 15.6 ms tick when a frame limit is active.
    static FramePacer() { try { timeBeginPeriod(1); } catch { } }

    internal static void Wait(long frameStart, int limit)
    {
        if (limit <= 0)
        {
            // No engine-side limit. With VSync on, Present already blocks until
            // the display refresh; sleeping here used to cost a whole 15.6 ms tick.
            Thread.Sleep(0);
            return;
        }
        double targetMs = 1000.0 / limit;
        double remaining = targetMs - Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds;
        if (remaining >= 1) Thread.Sleep((int)Math.Floor(remaining));
        while (Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds < targetMs)
            Thread.SpinWait(64);
    }
}
