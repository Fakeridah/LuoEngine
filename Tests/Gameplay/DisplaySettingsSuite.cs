using Luo.Engine;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

public sealed class TestDisplayControl : IDisplayControl
{
    public static DisplayConfiguration Default => new(DisplayWindowMode.Windowed, new(1920, 1080, 60, 1), true, -1);
    public DisplayConfiguration Current { get; private set; } = Default;
    public DisplayCapabilities Capabilities { get; set; } = new(
        [DisplayWindowMode.Windowed, DisplayWindowMode.Borderless, DisplayWindowMode.Maximized],
        [new(1920, 1080, 60, 1), new(1920, 1080, 60000, 1001), new(1920, 1080, 120, 2),
         new(1280, 720, 60, 1), new(1280, 720, 144, 1)], true, true);
    public bool FailNext { get; set; }
    public int Applies { get; private set; }

    public bool TryApply(DisplayConfiguration configuration, out string? error)
    {
        Applies++;
        if (FailNext) { FailNext = false; error = "Test rejection"; return false; }
        if (!DisplaySettingsPolicy.Valid(configuration, Capabilities, Current))
        { error = "Unsupported"; return false; }
        Current = configuration; error = null; return true;
    }
}

public sealed class TestDeadlineDisplayControl : IDisplayControl, IDisplayPreviewControl
{
    private readonly TestDisplayControl display = new();
    private DisplayConfiguration restoreTo;
    public DisplayConfiguration Current => display.Current;
    public DisplayCapabilities Capabilities => display.Capabilities;
    public TimeSpan PreviewRemaining { get; private set; }
    public bool PreviewExpired { get; private set; }
    public bool FailBegin { get; set; }
    public bool FailRestoreOnBegin { get; set; }
    public bool Active { get; private set; }
    public int EndCount { get; private set; }
    public int Applies => display.Applies;
    public bool TryApply(DisplayConfiguration value, out string? error) => display.TryApply(value, out error);
    public void BeginPreview(DisplayConfiguration original, TimeSpan timeout)
    {
        if (FailBegin || Active)
        {
            if (FailRestoreOnBegin) display.FailNext = true;
            throw new InvalidOperationException("Deadline unavailable");
        }
        restoreTo = original; PreviewRemaining = timeout; PreviewExpired = false; Active = true;
    }
    public void SetRemaining(TimeSpan remaining) => PreviewRemaining = remaining;
    public void Expire(bool restore)
    {
        PreviewRemaining = TimeSpan.Zero; PreviewExpired = true;
        if (restore && !display.TryApply(restoreTo, out _)) throw new Exception("Test restore failed");
    }
    public void EndPreview()
    {
        Active = false; PreviewExpired = false; PreviewRemaining = TimeSpan.Zero; EndCount++;
    }
}

public static class DisplaySettingsSuite
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(Action<string, Action> run)
    {
        run("display modes preserve rational rates and capabilities", () =>
        {
            var host = new TestDisplayControl();
            var choices = DisplaySettingsPolicy.Resolutions(host.Capabilities, host.Current.Resolution);
            Check(choices.Length == 4 && choices.Count(r => r.Width == 1920) == 2, "rational deduplication");
            Check(new DisplayResolution(1920, 1080, 60, 1).Equivalent(new(1920, 1080, 120, 2)) &&
                !new DisplayResolution(1920, 1080, 60, 1).Equivalent(new(1920, 1080, 60000, 1001)), "rate equality");
            var selected = DisplaySettingsPolicy.SelectSize(choices, 1280, 720, new(1920, 1080, 144, 1));
            Check(selected.RefreshNumerator == 144, "nearest rate");
            Check(!DisplaySettingsPolicy.Valid(host.Current with { Mode = DisplayWindowMode.Exclusive }, host.Capabilities, host.Current) &&
                !DisplaySettingsPolicy.Valid(host.Current with { Resolution = new(1, 1, 0, 1) }, host.Capabilities, host.Current),
                "unsupported configuration");
            var limited = host.Capabilities with { SupportsVSync = false, SupportsFrameRateLimit = false };
            Check(!DisplaySettingsPolicy.Valid(host.Current with { VSync = false }, limited, host.Current) &&
                !DisplaySettingsPolicy.Valid(host.Current with { FrameRateLimit = 60 }, limited, host.Current), "optional controls");
        });
        run("display preview timeout and failed restore", () =>
        {
            var host = new TestDisplayControl();
            var original = host.Current;
            var target = original with { Mode = DisplayWindowMode.Borderless, Resolution = new(1280, 720, 60, 1) };
            host.FailNext = true;
            Check(DisplayPreview.Begin(host, target, out _) == null && host.Current == original, "failed begin");
            var preview = DisplayPreview.Begin(host, target, out _) ?? throw new Exception("preview did not start");
            Check(host.Current == target && !preview.Advance(float.NaN) && !preview.Advance(14), "preview");
            Check(preview.Advance(1) && !preview.Advance(20), "timeout once");
            host.FailNext = true;
            Check(!preview.Restore(out _) && preview.Active && host.Current == target, "restore failure retained");
            Check(preview.Restore(out _) && !preview.Active && host.Current == original, "restore retry");
            preview = DisplayPreview.Begin(host, target, out _)!;
            int count = host.Applies;
            preview.Accept();
            Check(!preview.Active && preview.Restore(out _) && host.Current == target && host.Applies == count, "accepted preview");
        });
        run("display preview host deadline and cancellation", () =>
        {
            var host = new TestDeadlineDisplayControl();
            var original = host.Current;
            var target = original with { Mode = DisplayWindowMode.Borderless, Resolution = new(1280, 720, 60, 1) };
            host.FailBegin = true;
            Check(DisplayPreview.Begin(host, target, out var error) == null && host.Current == original &&
                error?.Contains("Deadline unavailable") == true, "failed deadline must restore the display");
            host.FailRestoreOnBegin = true;
            var recovery = DisplayPreview.Begin(host, target, out error);
            Check(recovery?.RecoveryRequired == true && host.Current == target && error?.Contains("Restore failed") == true,
                "failed rollback must retain a recovery path");
            Check(recovery!.Restore(out _) && host.Current == original, "rollback retry");
            host.FailRestoreOnBegin = false;
            host.FailBegin = false;
            var preview = DisplayPreview.Begin(host, target, out _) ?? throw new Exception("begin failed");
            Check(host.Active && host.PreviewRemaining.TotalSeconds == 15, "host deadline was not started");
            host.SetRemaining(TimeSpan.FromSeconds(8));
            Check(!preview.Advance(100) && preview.Remaining == 8, "simulation time changed host deadline");
            host.Expire(true);
            int applies = host.Applies;
            Check(preview.Expired && preview.Advance(0) && !preview.Advance(1), "host expiry not detected once");
            Check(preview.Restore(out _) && host.Current == original && host.Applies == applies &&
                !host.Active && host.EndCount == 1, "already restored display was reapplied");
            preview = DisplayPreview.Begin(host, target, out _)!;
            preview.Accept();
            Check(!host.Active && host.EndCount == 2 && host.Current == target, "accept did not cancel deadline");
        });
    }
}
