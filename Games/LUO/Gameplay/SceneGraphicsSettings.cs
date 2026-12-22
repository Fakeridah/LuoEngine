using Luo.Engine;

namespace LUO.Game.Gameplay;

// Capture the authored scene settings before applying user overrides.
public readonly record struct SceneGraphicsDefaults(ScenePostProcess? Post, SceneAmbientOcclusion? Ao, int ShadowResolution)
{
    // A scene without an authored post-process uses the current SMAA default.
    public SceneAntialiasingMode Antialiasing => Post?.Antialiasing ??
        (Post == null ? SceneAntialiasingMode.Smaa :
         Post.Value.FastApproximateAntialiasing ? SceneAntialiasingMode.Fxaa : SceneAntialiasingMode.Off);
    public bool Fxaa => Antialiasing == SceneAntialiasingMode.Fxaa;
    public bool AoEnabled => Ao is { Intensity: > 0 };
    public bool BloomEnabled => Post?.BloomIntensity > 0;
    public static SceneGraphicsDefaults Capture(SceneRenderPlan plan) => new(plan.PostProcess, plan.AmbientOcclusion, plan.ShadowResolution);
}

public static class SceneGraphicsSettings
{
    // Unity project quality level 2 uses the High pipeline and its 4096px main shadow map.
    public const int OriginalDefaultShadowResolution = 4096;
    public const int DefaultQualityLevel = 2;
    // Existing settings use 0 for linear and 1 for FSR1. Temporal is an engine option.
    public static int NormalizeUpscalingMode(int value) => value is >= 0 and <= 2 ? value : 1;
    public static SceneAntialiasingMode Antialiasing(GameSettings settings, SceneGraphicsDefaults defaults) =>
        settings.AntialiasingMode ?? (settings.FastApproximateAntialiasing is { } fxaa
            ? fxaa ? SceneAntialiasingMode.Fxaa : SceneAntialiasingMode.Off : defaults.Antialiasing);
    public static int NormalizeQualityLevel(int value) => value is >= 0 and <= 2 ? value : DefaultQualityLevel;
    // The three reference quality levels resolve to the same 4096px pipeline and disabled SSAO.
    // Selecting a level clears the same overrides as LuoGameUI.Approved.
    public static void SelectQualityLevel(GameSettings settings, int level)
    {
        if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
        settings.QualityLevel = level;
        settings.ShadowQuality = null;
        settings.AmbientOcclusion = null;
        settings.Bloom = null;
    }
    public static bool DiffersFromQualityLevel(GameSettings settings, SceneGraphicsDefaults defaults) =>
        (settings.ShadowQuality is >= 0 and <= 2 && ShadowResolution(settings.ShadowQuality.Value) != defaults.ShadowResolution) ||
        (settings.AmbientOcclusion is { } ao && ao != defaults.AoEnabled) ||
        (settings.Bloom is { } bloom && bloom != defaults.BloomEnabled);
    public static int ShadowResolution(int quality) => quality switch { 0 => 1024, 1 => 2048, 2 => 4096, _ => throw new ArgumentOutOfRangeException(nameof(quality)) };
    // Bloom follows the source's behavior of using the scene intensity, or 1 when none is authored.
    // The native AO parameters are the renderer defaults and need visual comparison with URP.
    public static void Apply(SceneRenderPlan plan, SceneGraphicsDefaults defaults, GameSettings settings)
    {
        plan.ShadowResolution = settings.ShadowQuality is >= 0 and <= 2
            ? ShadowResolution(settings.ShadowQuality.Value) : defaults.ShadowResolution;
        plan.RenderScalePercent = Math.Clamp(settings.RenderScalePercent, 50, 100);
        plan.Upscaling = NormalizeUpscalingMode(settings.UpscalingMode) switch
        {
            0 => SceneUpscalingMode.Linear,
            2 => SceneUpscalingMode.Temporal,
            _ => SceneUpscalingMode.Fsr1
        };
        plan.AnisotropicFiltering = settings.AnisotropicFiltering;
        var post = defaults.Post;
        if (post.HasValue || defaults.Antialiasing != SceneAntialiasingMode.Off ||
            settings.FastApproximateAntialiasing.HasValue || settings.AntialiasingMode.HasValue || settings.Bloom == true)
        {
            var value = post ?? new ScenePostProcess(0, 0, 1, 0, false);
            if (!post.HasValue || settings.AntialiasingMode.HasValue || settings.FastApproximateAntialiasing.HasValue)
            {
                var aa = Antialiasing(settings, defaults);
                value = value with { Antialiasing = aa, FastApproximateAntialiasing = aa == SceneAntialiasingMode.Fxaa };
            }
            if (settings.Bloom is { } bloom)
                value = value with
                {
                    BloomIntensity = bloom ? (value.BloomIntensity > 0 ? value.BloomIntensity : 1) : 0,
                    BloomFilter = bloom && value.BloomIntensity <= 0 ? SceneBloomFilter.UrpGaussian : value.BloomFilter
                };
            post = value;
        }
        plan.PostProcess = post;
        plan.AmbientOcclusion = settings.AmbientOcclusion switch
        {
            true => defaults.Ao ?? new SceneAmbientOcclusion(.5f, 1.5f, .015f, 16),
            false => null,
            null => defaults.Ao
        };
    }
}
