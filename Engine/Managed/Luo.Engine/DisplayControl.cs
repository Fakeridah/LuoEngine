using System.Text.Json.Serialization;

namespace Luo.Engine;

// A provider is optional. All operations run on the simulation and window thread.
public enum DisplayWindowMode { Exclusive, Borderless, Maximized, Windowed }

public readonly record struct DisplayResolution(int Width, int Height, int RefreshNumerator, int RefreshDenominator)
{
    [JsonIgnore] public bool IsValid => Width > 0 && Height > 0 && RefreshNumerator > 0 && RefreshDenominator > 0;
    [JsonIgnore] public double Hertz => RefreshDenominator > 0 ? RefreshNumerator / (double)RefreshDenominator : 0;
    public bool Equivalent(DisplayResolution other) => IsValid && other.IsValid &&
        Width == other.Width && Height == other.Height &&
        (long)RefreshNumerator * other.RefreshDenominator == (long)other.RefreshNumerator * RefreshDenominator;
}

public readonly record struct DisplayConfiguration(DisplayWindowMode Mode, DisplayResolution Resolution,
    bool VSync, int FrameRateLimit);

public sealed record DisplayCapabilities(IReadOnlyList<DisplayWindowMode> WindowModes,
    IReadOnlyList<DisplayResolution> Resolutions, bool SupportsVSync, bool SupportsFrameRateLimit);

public interface IDisplayControl
{
    DisplayConfiguration Current { get; }
    DisplayCapabilities Capabilities { get; }
    // On failure Current is unchanged. On success Current reports the actual applied values.
    // A frame limit of -1 means unlimited. Window creation and device changes belong to the host.
    bool TryApply(DisplayConfiguration configuration, out string? error);
}

// Optional host service. All calls and the restoration callback run on the
// window thread, including while game updates are suspended for lack of focus.
public interface IDisplayPreviewControl
{
    TimeSpan PreviewRemaining { get; }
    bool PreviewExpired { get; }
    void BeginPreview(DisplayConfiguration restoreTo, TimeSpan timeout);
    void EndPreview();
}
