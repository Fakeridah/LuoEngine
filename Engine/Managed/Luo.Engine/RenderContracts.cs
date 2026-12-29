using System.Numerics;

namespace Luo.Engine;

public enum SceneLocalLightKind { Point = 0, Spot = 1 }
public readonly record struct SceneLocalLight(Vector3 Position, float Range, Vector3 Color, float Intensity,
    Vector3 Direction, float CosOuter, float CosInner, SceneLocalLightKind Kind);
public readonly record struct SceneAmbientOcclusion(float Radius, float Intensity, float Bias, int Samples);
public sealed record SceneSkybox(string Texture, float RotationDegrees = 0, float Exposure = 0, Vector3? Tint = null);
public sealed record SceneImageBasedLighting(string Texture, float RotationDegrees = 0, float Intensity = 1, Vector3? Tint = null, bool PreserveSceneAmbient = true);
// Views execute in list order before the main camera.
public readonly record struct SceneRenderTarget(string Name, int Width, int Height);
public readonly record struct SceneDecal(Matrix4x4 WorldToLocal, Vector4 Color, string? Texture = null);
public sealed record SceneOverlay(SceneObject Object, CameraState Camera, bool Unlit = false);
public readonly record struct ScenePostProcess(float Exposure = 0, float BloomIntensity = 0,
    float BloomThreshold = 1, float Vignette = 0, bool ToneMapping = false)
{
    public float BloomScatter { get; init; }=0.68f;
    public bool FastApproximateAntialiasing { get; init; }
    // Explicit mode takes precedence over the legacy FXAA flag.
    public SceneAntialiasingMode? Antialiasing { get; init; }
    public bool Dithering { get; init; }
    public SceneBloomFilter BloomFilter { get; init; }
}
public enum SceneBloomFilter { SourceAlpha=0, UrpGaussian=1 }
public enum SceneAntialiasingMode { Off=0, Fxaa=1, Smaa=2, Taa=3 }
// Borders use left, top, right, bottom order. Source values are UV fractions, destination values are design or target pixels.
public readonly record struct SceneSpriteSlice(Vector4 SourceBorder, Vector4 DestinationBorder);
public sealed record SceneScreenSprite(Vector4 Rect,Vector4 Color,string? Texture=null,Vector4? Uv=null,
    Vector2? DesignSize=null,Vector4? CornerOpacity=null,bool FadeOutsideDesign=false,Vector4? ClipRect=null,
    SceneSpriteSlice? Slice=null,bool Mipmapped=false,float RotationDegrees=0);
public enum SceneScreenTextAlign { Near=0, Center=1, Far=2 }
public enum SceneScreenTextLayout { Default=0, Typographic=1, Midline=2 }
public sealed record SceneScreenText(string Text,Vector4 Rect,Vector4 Color,float FontSize,string? FontFile=null,
    string FontFamily="Segoe UI",bool Bold=false,SceneScreenTextAlign Horizontal=SceneScreenTextAlign.Near,
    SceneScreenTextAlign Vertical=SceneScreenTextAlign.Center,Vector2? DesignSize=null,
    float BaselineOffsetEm=0,SceneScreenTextLayout Layout=SceneScreenTextLayout.Default,Vector4? ClipRect=null)
{
    public bool AlignToPixels { get; init; }
}
public enum SceneSurfaceEffectKind { Distort=1, Glitch=2 }
public readonly record struct SceneSurfaceEffect(SceneSurfaceEffectKind Kind,float TimeSeconds,Vector4? TextureScaleOffset=null);
public enum SceneCameraBackgroundFit { Stretch, NoScaling, FitVertically, FitHorizontally, FitInside, FitOutside }
public sealed record SceneCameraBackground(string Texture,float Opacity=1,Vector4? Rect=null,Vector4? Uv=null,
    SceneCameraBackgroundFit Fit=SceneCameraBackgroundFit.Stretch,Vector2? SourceSize=null);
public sealed record SceneVideoTexture(string Name,string Path,bool Loop=true,double StartSeconds=0)
{
    public bool NonBlocking { get; init; }
}
public readonly record struct SceneDebugLine(Vector3 A, Vector3 B);
public sealed class SceneRenderFeatures
{
    // Unity RecursivePortalCamera.useOcclusionCulling=false.
    public bool DisableOcclusionCulling { get; set; }
    public Vector3[]? AmbientProbe { get; set; }
    public SceneCameraBackground? CameraBackground { get; set; }
    public Dictionary<uint,SceneSurfaceEffect> SurfaceEffects { get; } = new();
    public List<SceneScreenSprite> ScreenSprites { get; } = new();
    public List<SceneScreenText> ScreenTexts { get; } = new();
    public HashSet<uint> HiddenObjects { get; } = new();
    public HashSet<uint> UnlitObjects { get; } = new();
    public HashSet<uint> NonShadowCasters { get; } = new();
    public List<SceneDecal> Decals { get; } = new();
    public List<SceneOverlay> Overlays { get; } = new();
    public List<SceneParticleBatch> ParticleBatches { get; } = new();
    public List<SceneDebugLine> DebugLines { get; } = new();
    public void Clear()
    {
        HiddenObjects.Clear(); UnlitObjects.Clear(); NonShadowCasters.Clear(); Decals.Clear(); Overlays.Clear(); ParticleBatches.Clear();
        DebugLines.Clear();
        DisableOcclusionCulling = false;
        AmbientProbe=null; CameraBackground=null; SurfaceEffects.Clear(); ScreenSprites.Clear(); ScreenTexts.Clear();
    }
}
public sealed class SceneRenderView
{
    public bool MatchMainViewportAspect { get; set; }
    public string Target { get; set; } = "";
    public CameraState Camera { get; set; } = new();
    public LevelData? Level { get; set; }
    // Keep points with dot(float4(worldPosition, 1), ClipPlane) >= 0. Zero disables clipping.
    public Vector4 ClipPlane { get; set; }
    public SceneRenderFeatures Features { get; } = new();
    public ScenePostProcess? PostProcess { get; set; }
    // Skip this offscreen view when the portal aperture is outside the source frustum.
    public bool Enabled { get; set; } = true;
    // Copy Target into this named target before rendering, matching Unity recursion fallback blit.
    public string? SnapshotTarget { get; set; }
}
public enum SceneTextureFilter { Point = 0, Bilinear = 1, Trilinear = 2 }
public enum SceneUpscalingMode { Linear = 0, Fsr1 = 1, Temporal = 2 }
public sealed class SceneRenderPlan
{
    // Use a target name as a material's BaseTexture to sample it.
    public List<SceneRenderTarget> Targets { get; } = new();
    public List<SceneVideoTexture> Videos { get; } = new();
    public double VideoTimeSeconds { get; set; }
    public List<SceneRenderView> Views { get; } = new();
    // Scaled game time, matching Unity shader _Time.y.
    public float TimeSeconds { get; set; }
    public SceneRenderFeatures Main { get; } = new();
    public SceneGpuParticleStepQueue GpuParticleSteps { get; } = new();
    public List<SceneGpuParticleDraw> GpuParticleDraws { get; } = new();
    public Vector4 MainClipPlane { get; set; }
    public int Samples { get; set; } = 1;
    // Directional shadow map resolution in pixels.
    public int ShadowResolution { get; set; } = 2048;
    // Main-scene internal render scale as an integer percentage.
    public int RenderScalePercent { get; set; } = 100;
    public SceneUpscalingMode Upscaling { get; set; } = SceneUpscalingMode.Linear;
    public bool AnisotropicFiltering { get; set; } = true;
    // Imported texture paths relative to the content root, with authored levels from 1 through 16.
    public Dictionary<string,int> TextureAnisotropy { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,SceneTextureFilter> TextureFilters { get; } = new(StringComparer.OrdinalIgnoreCase);
    public SceneAmbientOcclusion? AmbientOcclusion { get; set; }
    public List<SceneLocalLight> LocalLights { get; } = new();
    public SceneSkybox? Skybox { get; set; }
    // Quality, lighting environment and local lights apply to every view in this plan.
    public SceneImageBasedLighting? ImageBasedLighting { get; set; }
    public ScenePostProcess? PostProcess { get; set; }
    public void Clear()
    {
        Targets.Clear(); Videos.Clear(); VideoTimeSeconds=0; Views.Clear(); TimeSeconds=0; Main.Clear(); MainClipPlane = default;
        GpuParticleSteps.Clear(); GpuParticleDraws.Clear(); PostProcess = null; Samples = 1; ShadowResolution = 2048;
        RenderScalePercent = 100; Upscaling = SceneUpscalingMode.Linear; AnisotropicFiltering = true;
        TextureAnisotropy.Clear(); TextureFilters.Clear(); AmbientOcclusion = null; LocalLights.Clear(); Skybox = null; ImageBasedLighting = null;
    }
}


