using Luo.Engine;

namespace LUO.Game.Gameplay;

public static class DisplaySettingsPolicy
{
    public static bool Valid(DisplayConfiguration value, DisplayCapabilities capabilities, DisplayConfiguration current)
    {
        if (!Enum.IsDefined(value.Mode) || !capabilities.WindowModes.Contains(value.Mode) || !value.Resolution.IsValid ||
            (value.FrameRateLimit != -1 && value.FrameRateLimit <= 0)) return false;
        if (!capabilities.SupportsVSync && value.VSync != current.VSync) return false;
        if (!capabilities.SupportsFrameRateLimit && value.FrameRateLimit != current.FrameRateLimit) return false;
        return value.Mode == DisplayWindowMode.Windowed || value.Resolution.Equivalent(current.Resolution) ||
            capabilities.Resolutions.Any(r => r.Equivalent(value.Resolution));
    }

    public static bool SameVideoMode(DisplayConfiguration a, DisplayConfiguration b) =>
        a.Mode == b.Mode && a.Resolution.Equivalent(b.Resolution);

    public static DisplayResolution[] Resolutions(DisplayCapabilities capabilities, DisplayResolution current)
    {
        var result = new List<DisplayResolution>();
        foreach (var r in capabilities.Resolutions.Append(current).Where(r => r.IsValid)
            .OrderBy(r => r.Width).ThenBy(r => r.Height).ThenBy(r => r.Hertz))
            if (!result.Any(x => x.Equivalent(r))) result.Add(r);
        return result.ToArray();
    }

    public static DisplayResolution SelectSize(IEnumerable<DisplayResolution> choices, int width, int height,
        DisplayResolution previous) => choices.Where(r => r.Width == width && r.Height == height)
        .OrderBy(r => Math.Abs(r.Hertz - previous.Hertz)).ThenBy(r => r.Hertz).FirstOrDefault();

    public static readonly IReadOnlyList<int> FrameLimits = Array.AsReadOnly(new[] { -1, 30, 60, 90, 120, 144, 165, 240, 360 });
}

// Preview lifetime is independent of the simulation pause state.
public sealed class DisplayPreview
{
    public const float ConfirmSeconds = 15;
    private readonly IDisplayControl host;
    private readonly IDisplayPreviewControl? deadline;
    private bool timeoutIssued;
    public DisplayConfiguration Original { get; }
    public DisplayConfiguration Applied => host.Current;
    public float Remaining { get; private set; } = ConfirmSeconds;
    public bool Active { get; private set; } = true;
    public bool RecoveryRequired { get; private init; }
    public bool Expired => timeoutIssued || deadline?.PreviewExpired == true;

    private DisplayPreview(IDisplayControl host, DisplayConfiguration original, IDisplayPreviewControl? deadline)
    {
        this.host = host; Original = original; this.deadline = deadline;
    }

    public static DisplayPreview? Begin(IDisplayControl host, DisplayConfiguration target, out string? error)
    {
        var original = host.Current;
        if (!DisplaySettingsPolicy.Valid(target, host.Capabilities, original))
        {
            error = "Unsupported display configuration.";
            return null;
        }
        if (!host.TryApply(target, out error)) return null;
        var deadline = host as IDisplayPreviewControl;
        if (deadline != null)
        {
            try { deadline.BeginPreview(original, TimeSpan.FromSeconds(ConfirmSeconds)); }
            catch (Exception ex)
            {
                error = "Display preview deadline failed: " + ex.Message;
                if (!host.TryApply(original, out var restoreError))
                {
                    error += " Restore failed: " + restoreError;
                    // Keep the original configuration available for a manual retry.
                    return new(host, original, null) { RecoveryRequired = true, Remaining = 0 };
                }
                return null;
            }
        }
        return new(host, original, deadline);
    }

    public bool Advance(float dt)
    {
        if (!Active || timeoutIssued || RecoveryRequired) return false;
        if (deadline != null)
        {
            Remaining = Math.Clamp((float)deadline.PreviewRemaining.TotalSeconds, 0, ConfirmSeconds);
            if (!deadline.PreviewExpired) return false;
            timeoutIssued = true;
            return true;
        }
        if (!float.IsFinite(dt) || dt <= 0) return false;
        Remaining = MathF.Max(0, Remaining - dt);
        if (Remaining > 0) return false;
        timeoutIssued = true;
        return true;
    }

    public void Accept()
    {
        if (!Active) return;
        deadline?.EndPreview();
        Active = false;
    }

    public bool Restore(out string? error)
    {
        error = null;
        if (!Active) return true;
        var current = host.Current;
        if (!(DisplaySettingsPolicy.SameVideoMode(current, Original) && current.VSync == Original.VSync &&
            current.FrameRateLimit == Original.FrameRateLimit) && !host.TryApply(Original, out error)) return false;
        deadline?.EndPreview();
        Active = false;
        return true;
    }
}
