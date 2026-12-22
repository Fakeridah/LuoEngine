using System.Diagnostics;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace LuoPlayer;

// Window and renderer operations stay on the host's UI thread. No system
// display mode is changed by this provider.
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

    private readonly Form form;
    private readonly Action<bool> applyRenderer;
    private DisplayConfiguration current;
    private string device = "";
    private int refresh;
    private bool exclusiveActive;
    private DisplayMode? desktopMode;
    private DisplayResolution[] cachedResolutions = [];
    private long resolutionsAt;
    private System.Windows.Forms.Timer? previewTimer;
    private long previewStarted;
    private TimeSpan previewTimeout;
    internal bool IsApplying { get; private set; }
    public DisplayConfiguration Current => current;
    public TimeSpan PreviewRemaining
    {
        get
        {
            if (previewTimer == null) return TimeSpan.Zero;
            TimeSpan remaining = previewTimeout - Stopwatch.GetElapsedTime(previewStarted);
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }
    public bool PreviewExpired => previewTimer != null && PreviewRemaining == TimeSpan.Zero;

    public HostDisplayControl(Form form, Action<bool> applyRenderer)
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

    private void WindowChanged(object? sender, EventArgs e)
    {
        if (!IsApplying) RefreshFromWindow();
    }

    private void RefreshFromWindow()
    {
        if (form.WindowState == FormWindowState.Minimized || form.ClientSize.Width <= 0 || form.ClientSize.Height <= 0) return;
        Screen screen = Screen.FromControl(form);
        if (device != screen.DeviceName) device = screen.DeviceName;
        {
            var mode = new DisplayMode
            {
                DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
            };
            refresh = EnumDisplaySettingsW(device, -1, ref mode) && mode.Frequency > 1 && mode.Frequency <= int.MaxValue
                ? (int)mode.Frequency : 0;
        }
        var kind = exclusiveActive ? DisplayWindowMode.Exclusive :
            form.FormBorderStyle == FormBorderStyle.None ? DisplayWindowMode.Borderless :
            form.WindowState == FormWindowState.Maximized ? DisplayWindowMode.Maximized : DisplayWindowMode.Windowed;
        current = current with
        {
            Mode = kind,
            Resolution = new(form.ClientSize.Width, form.ClientSize.Height, refresh, refresh > 0 ? 1 : 0)
        };
    }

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
        var oldBorder = form.FormBorderStyle;
        var oldState = form.WindowState;
        var oldBounds = oldState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
        var screen = Screen.FromControl(form);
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
                form.SuspendLayout();
                try
                {
                    form.WindowState = FormWindowState.Normal;
                    form.FormBorderStyle = FormBorderStyle.None;
                    var bounds = Screen.FromControl(form).Bounds;
                    form.Bounds = new System.Drawing.Rectangle(bounds.X, bounds.Y,
                        target.Resolution.Width, target.Resolution.Height);
                }
                finally { form.ResumeLayout(true); }
            }
            else
            {
                if (exclusiveActive) RestoreDesktopMode();
                bool changeWindow = target.Mode != previous.Mode ||
                    (target.Mode == DisplayWindowMode.Windowed && !sameSize);
                if (changeWindow)
                {
                    form.SuspendLayout();
                    try
                    {
                        form.WindowState = FormWindowState.Normal;
                        form.FormBorderStyle = target.Mode == DisplayWindowMode.Borderless ? FormBorderStyle.None : FormBorderStyle.Sizable;
                        if (target.Mode == DisplayWindowMode.Borderless) form.Bounds = screen.Bounds;
                        else if (target.Mode == DisplayWindowMode.Maximized) form.WindowState = FormWindowState.Maximized;
                        else
                        {
                            form.ClientSize = new System.Drawing.Size(target.Resolution.Width, target.Resolution.Height);
                            var area = screen.WorkingArea;
                            form.Location = new System.Drawing.Point(
                                Math.Clamp(form.Left, area.Left, Math.Max(area.Left, area.Right - form.Width)),
                                Math.Clamp(form.Top, area.Top, Math.Max(area.Top, area.Bottom - form.Height)));
                        }
                    }
                    finally { form.ResumeLayout(true); }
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
                form.WindowState = FormWindowState.Normal;
                form.FormBorderStyle = oldBorder;
                form.Bounds = oldBounds;
                form.WindowState = oldState;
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
        if (previewTimer != null) throw new InvalidOperationException("A display preview is already active.");
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(timeout));
        var timer = new System.Windows.Forms.Timer { Interval = Math.Max(1, (int)Math.Ceiling(timeout.TotalMilliseconds)) };
        timer.Tick += (_, _) =>
        {
            if (!PreviewExpired)
            {
                double remaining = (previewTimeout - Stopwatch.GetElapsedTime(previewStarted)).TotalMilliseconds;
                timer.Interval = Math.Max(1, (int)Math.Ceiling(remaining));
                return;
            }
            timer.Stop();
            try
            {
                if (!TryApply(restoreTo, out var error)) Program.Log("Display preview restore failed: " + error);
            }
            catch (Exception error) { Program.Log("Display preview restore failed: " + error); }
        };
        previewStarted = Stopwatch.GetTimestamp();
        previewTimeout = timeout;
        previewTimer = timer;
        try { timer.Start(); }
        catch { EndPreview(); throw; }
    }

    public void EndPreview()
    {
        var timer = previewTimer;
        previewTimer = null;
        timer?.Stop();
        timer?.Dispose();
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
            // the display refresh (180 Hz here); sleeping here used to cost a
            // whole 15.6 ms tick and pinned the host near 60 FPS.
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
