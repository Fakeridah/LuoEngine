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

    private readonly Form form;
    private readonly Action<bool> applyRenderer;
    private DisplayConfiguration current;
    private string device = "";
    private int refresh;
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
        current = new(DisplayWindowMode.Windowed, default, true, -1);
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
        if (device != screen.DeviceName)
        {
            device = screen.DeviceName;
            var mode = new DisplayMode
            {
                DeviceName = "", FormName = "", Size = checked((ushort)Marshal.SizeOf<DisplayMode>())
            };
            refresh = EnumDisplaySettingsW(device, -1, ref mode) && mode.Frequency > 1 && mode.Frequency <= int.MaxValue
                ? (int)mode.Frequency : 0;
        }
        var kind = form.FormBorderStyle == FormBorderStyle.None ? DisplayWindowMode.Borderless :
            form.WindowState == FormWindowState.Maximized ? DisplayWindowMode.Maximized : DisplayWindowMode.Windowed;
        current = current with
        {
            Mode = kind,
            Resolution = new(form.ClientSize.Width, form.ClientSize.Height, refresh, refresh > 0 ? 1 : 0)
        };
    }

    public DisplayCapabilities Capabilities
    {
        get
        {
            Screen screen = Screen.FromControl(form);
            var sizes = new (int W, int H)[]
            {
                (640,400), (800,600), (1024,768), (1280,720), (1280,800), (1366,768),
                (1600,900), (1920,1080), (2560,1440), (3840,2160),
                (screen.Bounds.Width, screen.Bounds.Height), (current.Resolution.Width, current.Resolution.Height)
            };
            var resolutions = sizes.Distinct()
                .Where(s => s.W > 0 && s.H > 0 && refresh > 0 &&
                    ((s.W <= screen.Bounds.Width && s.H <= screen.Bounds.Height) ||
                     (s.W == current.Resolution.Width && s.H == current.Resolution.Height)))
                .Select(s => new DisplayResolution(s.W, s.H, refresh, 1)).ToArray();
            return new(new[] { DisplayWindowMode.Windowed, DisplayWindowMode.Borderless, DisplayWindowMode.Maximized },
                resolutions, true, true);
        }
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
        if (target.Mode != DisplayWindowMode.Windowed && target.Mode == current.Mode &&
            !target.Resolution.Equivalent(current.Resolution))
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
            bool changeWindow = target.Mode != previous.Mode ||
                (target.Mode == DisplayWindowMode.Windowed && !target.Resolution.Equivalent(previous.Resolution));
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
            current = current with { VSync = target.VSync, FrameRateLimit = target.FrameRateLimit };
            RefreshFromWindow();
            if (current.Mode != target.Mode || (target.Mode == DisplayWindowMode.Windowed &&
                !current.Resolution.Equivalent(target.Resolution)))
                throw new InvalidOperationException("The window did not accept the requested size or mode.");
            applyRenderer(current.VSync);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            try
            {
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
