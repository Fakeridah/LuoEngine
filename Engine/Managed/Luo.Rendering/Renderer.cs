using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.ProcMesh;
using Luo.ProcMesh.Compat;

namespace Luo.Rendering;

public enum TextureFilterMode { Point = 0, Bilinear = 1, Trilinear = 2 }

public readonly record struct ProjectedDecal(Matrix4x4 WorldToLocal, Vector4 Color, string? Texture = null);
public sealed record OverlayObject(SceneObject Object, CameraState Camera, bool Unlit = false, float? OrthographicSize = null);
// Rect and UV use top-left coordinates. Color is linear RGBA with straight alpha.
public sealed record ScreenSprite(Vector4 Rect, Vector4 Color, string? Texture = null, Vector4? Uv = null,
    Vector2? DesignSize = null, Vector4? CornerOpacity = null, bool FadeOutsideDesign = false,
    Vector4? ClipRect = null, SceneSpriteSlice? Slice = null, bool Mipmapped = false, float RotationDegrees = 0);
public enum ScreenTextAlign { Near = 0, Center = 1, Far = 2 }
// Midline centers the visible glyph bounds vertically and requires Vertical=Center.
public enum ScreenTextLayout { Default = 0, Typographic = 1, Midline = 2 }
// Rect is normalized with a top-left origin. FontSize is in target pixels or design pixels.
// BaselineOffsetEm is an optional downward offset in font-size units.
public sealed record ScreenText(string Text, Vector4 Rect, Vector4 Color, float FontSize,
    string? FontFile = null, string FontFamily = "Segoe UI", bool Bold = false,
    ScreenTextAlign Horizontal = ScreenTextAlign.Near, ScreenTextAlign Vertical = ScreenTextAlign.Center,
    Vector2? DesignSize = null, float BaselineOffsetEm = 0, ScreenTextLayout Layout = ScreenTextLayout.Default,
    Vector4? ClipRect = null)
{
    public bool AlignToPixels { get; init; }
}
// Camera background is drawn behind scene geometry, before post-processing. Rect and UV use top-left coordinates.
public enum CameraBackgroundFit { Stretch, NoScaling, FitVertically, FitHorizontally, FitInside, FitOutside }
// SourceSize is optional for an open video and required for other textures when fitting.
public sealed record CameraBackground(string Texture, float Opacity = 1, Vector4? Rect = null, Vector4? Uv = null,
    CameraBackgroundFit Fit = CameraBackgroundFit.Stretch, Vector2? SourceSize = null);
public enum SurfaceEffectKind { Distort = 1, Glitch = 2 }
// TextureScaleOffset uses Unity UV coordinates with scale in XY and offset in ZW.
public readonly record struct SurfaceEffect(SurfaceEffectKind Kind, float TimeSeconds, Vector4? TextureScaleOffset = null);
public enum BloomFilter { SourceAlpha = 0, UrpGaussian = 1 }
public readonly record struct PostSettings(float Exposure = 0, float BloomIntensity = 0,
    float BloomThreshold = 1, float Vignette = 0, bool ToneMapping = false,
    BloomFilter Filter = BloomFilter.SourceAlpha, bool FastApproximateAntialiasing = false, bool Dithering = false,
    float BloomScatter = 0.68f);
public static class SampleCounts
{
    // One sample is the non-MSAA setting. Select the greatest supported count at or below the request.
    public static int SelectSupported(int requested, IReadOnlyCollection<int> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        if (requested is not (1 or 2 or 4 or 8)) throw new ArgumentOutOfRangeException(nameof(requested));
        int selected=0;
        foreach (int count in supported)
        {
            if (count is not (1 or 2 or 4 or 8)) throw new ArgumentException("Invalid sample count.",nameof(supported));
            if (count<=requested && count>selected) selected=count;
        }
        return selected!=0 ? selected : throw new InvalidOperationException("No compatible sample count.");
    }
}
public enum LocalLightKind { Point = 0, Spot = 1 }
public readonly record struct LocalLight(Vector3 Position, float Range, Vector3 Color, float Intensity,
    Vector3 Direction, float CosOuter, float CosInner, LocalLightKind Kind);
public readonly record struct AmbientOcclusionSettings(float Radius, float Intensity, float Bias, int Samples)
{
    public static AmbientOcclusionSettings Default => new(.5f, 1.5f, .015f, 16);
}
public sealed class RenderOptions
{
    // Use the main viewport's projection aspect for a differently sized offscreen target.
    // Screen-projected surfaces require this when the target and viewport aspects differ.
    public bool MatchMainViewportAspect { get; init; }
    // Unity portal cameras set Camera.useOcclusionCulling=false.
    public bool DisableOcclusionCulling { get; init; }
    // Scaled game time, supplied to shaders that use Unity _Time.y.
    public float TimeSeconds { get; init; }
    public CameraBackground? CameraBackground { get; init; }
    // Half the vertical span in world units. Null selects perspective projection.
    public float? OrthographicSize { get; init; }
    // Object IDs are local to the supplied level.
    public IReadOnlySet<uint>? UnlitObjects { get; init; }
    // Optional unlit transparent surface effects, keyed by object ID.
    public IReadOnlyDictionary<uint, SurfaceEffect>? SurfaceEffects { get; init; }
    public IReadOnlySet<uint>? NonShadowCasters { get; init; }
    public IReadOnlyList<ProjectedDecal>? Decals { get; init; }
    public IReadOnlyList<OverlayObject>? Overlays { get; init; }
    // World-space, camera-facing billboards, sorted with transparent meshes.
    public IReadOnlyList<ParticleBatch>? ParticleBatches { get; init; }
    // Engine-native batches avoid rebuilding wrapper particles in the player bridge.
    public IReadOnlyList<SceneParticleBatch>? SceneParticleBatches { get; init; }
    // Shared GPU pool batches, reused across every scene view.
    public IReadOnlyList<SceneGpuParticleDraw>? GpuParticleDraws { get; init; }
    // Drawn in order after scene post-processing, in normalized target coordinates.
    public IReadOnlyList<ScreenSprite>? ScreenSprites { get; init; }
    // Text is drawn in order after all screen sprites.
    public IReadOnlyList<ScreenText>? ScreenTexts { get; init; }
    // Debug: overlay every collider as an unlit green wireframe.
    public bool ShowColliders { get; init; }
    // Live collision edges, including portal-carved brushes. Drawn when present.
    public IReadOnlyList<(Vector3 A, Vector3 B)>? DebugLines { get; init; }
    // Keys are object IDs in the supplied level. Meshes must be registered with UV2.
    public IReadOnlyDictionary<uint, BakedLightmap>? Lightmaps { get; init; }
    // Linear RGB coefficients for x, y, z, 1, xy, yz, zz, zx, xx-yy.
    // Replaces diffuse environment lighting for this view. Nine values are required.
    public Vector3[]? AmbientProbe { get; init; }
}

public sealed partial class Renderer : IDisposable
{
    private nint handle;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private int width, height;
    private readonly Dictionary<string, uint> meshes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, uint> skinnedMeshes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, uint> lightmappedMeshes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Path, bool Srgb), uint> textures = new();
    private readonly Dictionary<string,int> textureAnisotropy = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,TextureFilterMode> textureFilters = new(StringComparer.OrdinalIgnoreCase);
    private readonly record struct TextKey(string Text, int Width, int Height, float Size, string? File,
        string Family, bool Bold, ScreenTextAlign Horizontal, ScreenTextAlign Vertical, float BaselineOffsetEm, ScreenTextLayout Layout,
        float LayoutWidth, float LayoutHeight, float OffsetX, float OffsetY);
    private readonly Dictionary<TextKey, (uint Texture, long Use)> textTextures = new();
    private TextRasterizer? textRasterizer;
    private readonly record struct MeasureKey(string Text,float Size,string? File,string Family,bool Bold);
    private readonly Dictionary<MeasureKey,float> measuredWidths=new();
    private long textUse, textBytes;
    private readonly Dictionary<uint, (int Width, int Height)> targets = new();
    private readonly Dictionary<uint, object> temporalLevels = new();
    private readonly Dictionary<uint, long> temporalRevisions = new();
    private bool temporalAntialiasing, temporalUpscaling;
    private readonly Dictionary<string, uint> targetNames = new(StringComparer.Ordinal);
    public bool VSync { get; set; } = true;

    public Renderer(nint hwnd, int width, int height, string shaderPath)
    {
        if (Marshal.SizeOf<Vertex>() != 32 || Marshal.SizeOf<MaterialData>() != 72 ||
            Marshal.SizeOf<FrameData>() != 168 || Marshal.SizeOf<DrawData>() != 204 ||
            Marshal.SizeOf<DecalData>() != 84 || Marshal.SizeOf<PostData>() != 20 || Marshal.SizeOf<AoData>() != 16 || Marshal.SizeOf<LocalLightData>() != 64 || Marshal.SizeOf<SkyboxData>() != 32 || Marshal.SizeOf<EnvironmentData>() != 32 || Marshal.SizeOf<SkinVertex>() != 64 || Marshal.SizeOf<LightmapVertex>() != 40 || Marshal.SizeOf<LightmapData>() != 32 || Marshal.SizeOf<ScreenSpriteData>() != 56 || Marshal.SizeOf<SurfaceEffectData>() != 32)
            throw new TypeLoadException("Renderer ABI layout does not match the native interface.");
        handle = Native.LuoRendererCreate(hwnd, width, height, shaderPath);
        if (handle == 0) throw new InvalidOperationException(Native.Error());
        this.width = width; this.height = height;
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException("Renderer must be used on its window thread.");
        if (handle == 0) throw new ObjectDisposedException(nameof(Renderer));
    }
    private static void Check(int result)
    {
        if (result == 0) throw new InvalidOperationException(Native.Error());
    }
    private static uint CheckHandle(uint result) => result != 0 ? result : throw new InvalidOperationException(Native.Error());

    // Returns the unwrapped typographic width in the same units as fontSize.
    // Resolve a game-relative font path against the content root before calling.
    public float MeasureTextWidth(string text,float fontSize,string? fontFile=null,
        string fontFamily="Segoe UI",bool bold=false)
    {
        CheckThread();
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length>32767 || !float.IsFinite(fontSize) || fontSize<=0 || fontSize>4096)
            throw new ArgumentOutOfRangeException(nameof(fontSize),"Invalid text size or length.");
        string? file=null;
        if (!string.IsNullOrWhiteSpace(fontFile))
        {
            file=Path.GetFullPath(fontFile);
            if (!File.Exists(file)) throw new FileNotFoundException("Font file not found.",file);
        }
        else if (string.IsNullOrWhiteSpace(fontFamily))
            throw new ArgumentException("A font family or file is required.",nameof(fontFamily));
        if (text.Length==0) return 0;
        var key=new MeasureKey(text,fontSize,file,file is null ? fontFamily : "",bold);
        if (measuredWidths.TryGetValue(key,out float width)) return width;
        textRasterizer ??= new TextRasterizer();
        width=textRasterizer.MeasureWidth(text,fontSize,file,fontFamily,bold);
        if (measuredWidths.Count>=512) measuredWidths.Clear();
        measuredWidths.Add(key,width);
        return width;
    }

    // Width is the unwrapped text advance. Height is the font line advance
    // multiplied by the number of lines, in the same units as fontSize.
    public Vector2 MeasureText(string text,float fontSize,string? fontFile=null,
        string fontFamily="Segoe UI",bool bold=false)
    {
        float width=MeasureTextWidth(text,fontSize,fontFile,fontFamily,bold);
        string? file=string.IsNullOrWhiteSpace(fontFile) ? null : Path.GetFullPath(fontFile);
        textRasterizer ??= new TextRasterizer();
        float advance=textRasterizer.LineAdvance(file,fontFamily,bold)*fontSize;
        int lines=1;
        for (int i=0;i<text.Length;i++)
        {
            if (text[i]=='\r') { lines++; if (i+1<text.Length && text[i+1]=='\n') i++; }
            else if (text[i]=='\n') lines++;
        }
        return new Vector2(width,advance*lines);
    }

    public void Resize(int width, int height)
    {
        CheckThread();
        if (this.width == width && this.height == height) return;
        Check(Native.LuoRendererResize(handle, width, height));
        this.width = width; this.height = height; temporalLevels.Remove(0); temporalRevisions.Remove(0);
    }
    public uint CreateTarget(int width, int height)
    {
        CheckThread(); uint id = CheckHandle(Native.LuoRendererCreateTarget(handle, width, height));
        targets.Add(id, (width, height)); return id;
    }
    public void BindTarget(string name, uint target)
    {
        CheckThread();
        if (string.IsNullOrWhiteSpace(name) || !targets.ContainsKey(target)) throw new ArgumentException("Invalid target binding.");
        targetNames[name] = target;
    }
    public void DestroyTarget(uint target)
    {
        CheckThread();
        if (!targets.ContainsKey(target)) throw new ArgumentException("Unknown render target.", nameof(target));
        Native.LuoRendererDestroyTarget(handle, target); CheckNativeVoid();
        targets.Remove(target); temporalLevels.Remove(target); temporalRevisions.Remove(target);
        foreach (string name in targetNames.Where(x => x.Value == target).Select(x => x.Key).ToArray()) targetNames.Remove(name);
    }
    public void CopyTarget(uint source, uint destination)
    {
        CheckThread();
        if (!targets.ContainsKey(source) || !targets.ContainsKey(destination))
            throw new ArgumentException("Unknown render target.");
        Check(Native.LuoRendererCopyTarget(handle, source, destination));
    }
    private static void CheckNativeVoid()
    {
        string error = Native.Error();
        if (error.Length != 0) throw new InvalidOperationException(error);
    }
    public void SetImageBasedLighting(string? texture, float rotationDegrees = 0, float intensity = 1,
        Vector3? tint = null, string contentRoot = "")
    {
        CheckThread();
        if (string.IsNullOrEmpty(texture)) { Check(Native.LuoRendererDisableEnvironmentLighting(handle, 0)); return; }
        var data = new EnvironmentData { Texture = Texture(texture, contentRoot, true),
            RotationRadians = rotationDegrees * (MathF.PI / 180), Intensity = intensity, Tint = tint ?? Vector3.One };
        Check(Native.LuoRendererSetEnvironmentLighting(handle, in data));
    }
    public void SetSkybox(string? texture, float rotationDegrees = 0, float exposure = 0,
        Vector3? tint = null, string contentRoot = "")
    {
        CheckThread();
        if (string.IsNullOrEmpty(texture)) { Check(Native.LuoRendererDisableSkybox(handle, 0)); return; }
        var data = new SkyboxData { Texture = Texture(texture, contentRoot, true),
            RotationRadians = rotationDegrees * (MathF.PI / 180), Exposure = exposure, Tint = tint ?? Vector3.One };
        Check(Native.LuoRendererSetSkybox(handle, in data));
    }
    public unsafe void SetLocalLights(ReadOnlySpan<LocalLight> lights)
    {
        CheckThread();
        if (lights.Length > 32) throw new ArgumentOutOfRangeException(nameof(lights));
        LocalLightData* data = stackalloc LocalLightData[lights.Length];
        for (int i = 0; i < lights.Length; i++)
        {
            var l = lights[i];
            data[i] = new LocalLightData { Position = l.Position, Range = l.Range, Color = l.Color,
                Intensity = l.Intensity, Direction = l.Direction, CosOuter = l.CosOuter,
                CosInner = l.CosInner, Type = (int)l.Kind };
        }
        Check(Native.LuoRendererSetLocalLights(handle, data, lights.Length));
    }
    private unsafe void SetAmbientProbe(Vector3[]? coefficients)
    {
        if (coefficients == null) { Check(Native.LuoRendererSetAmbientProbe(handle, null, 0)); return; }
        if (coefficients.Length != 9) throw new ArgumentException("Ambient probe requires nine coefficients.", nameof(coefficients));
        fixed (Vector3* data = coefficients)
            Check(Native.LuoRendererSetAmbientProbe(handle, data, coefficients.Length));
    }

    public int[] GetSupportedSamples()
    {
        CheckThread();
        uint mask=CheckHandle(Native.LuoRendererGetSupportedSamples(handle));
        return new[] { 1, 2, 4, 8 }.Where(count => (mask & (uint)count)!=0).ToArray();
    }
    public void SetSamples(int samples)
    {
        CheckThread(); Check(Native.LuoRendererSetSamples(handle, samples));
    }
    // Main view upscaling. 0 is linear, 1 is FSR 1, 2 is temporal reconstruction.
    public void SetUpscalingMode(int mode)
    {
        CheckThread(); Check(Native.LuoRendererSetUpscalingMode(handle, mode));
        if (temporalUpscaling != (mode == 2)) { temporalLevels.Remove(0); temporalRevisions.Remove(0); }
        temporalUpscaling = mode == 2;
    }
    // Main scene resolution as a percentage of the window, before screen UI.
    public void SetRenderScale(int percent)
    {
        CheckThread(); Check(Native.LuoRendererSetRenderScale(handle, percent));
    }
    // 0 is off, 1 is FXAA, 2 is SMAA 1x high, and 3 is temporal AA.
    // Call after SetPostProcess, which also applies its legacy FXAA setting.
    public void SetAntialiasingMode(int mode)
    {
        CheckThread(); Check(Native.LuoRendererSetAntialiasingMode(handle, mode));
        bool enabled = mode == 3;
        if (temporalAntialiasing != enabled) { temporalLevels.Clear(); temporalRevisions.Clear(); }
        temporalAntialiasing = enabled;
    }
    // Call before rendering a camera cut or another discontinuity in the same level.
    public void ResetTemporalHistory(uint target = 0)
    {
        CheckThread(); Check(Native.LuoRendererResetTemporalHistory(handle, target));
        temporalLevels.Remove(target); temporalRevisions.Remove(target);
    }
    private unsafe void DrawTracked(in DrawData draw, uint id, LightmapData? lightmap, SurfaceEffectData? surface)
    {
        var map = lightmap.GetValueOrDefault(); var effect = surface.GetValueOrDefault();
        Check(Native.LuoRendererDrawTracked(handle, in draw, id,
            lightmap.HasValue ? &map : null, surface.HasValue ? &effect : null));
    }
    // Directional shadow map resolution in pixels.
    public void SetShadowResolution(int resolution)
    {
        CheckThread(); Check(Native.LuoRendererSetShadowResolution(handle, resolution));
    }
    // Cap authored texture anisotropy. A cap of 1 disables it, while 16 preserves authored levels.
    public void SetMaterialAnisotropy(int maxAnisotropy)
    {
        CheckThread(); Check(Native.LuoRendererSetMaterialAnisotropy(handle, maxAnisotropy));
    }
    // Register imported texture metadata. Existing linear and sRGB views are updated together.
    public void SetTextureAnisotropy(string texture, int anisotropy, string contentRoot = "")
    {
        CheckThread();
        if (string.IsNullOrWhiteSpace(texture)) throw new ArgumentException("Texture path is required.", nameof(texture));
        if (anisotropy < 1 || anisotropy > 16) throw new ArgumentOutOfRangeException(nameof(anisotropy));
        string path=Path.GetFullPath(Path.Combine(contentRoot,texture));
        if (textureAnisotropy.TryGetValue(path,out int previous) && previous==anisotropy) return;
        foreach (bool srgb in new[] {false,true})
            if (textures.TryGetValue((path,srgb),out uint id))
                Check(Native.LuoRendererSetTextureAnisotropy(handle,id,anisotropy));
        textureAnisotropy[path]=anisotropy;
    }
    // Register a material texture's filter for existing and subsequently loaded views.
    public void SetTextureFilter(string texture, TextureFilterMode filter, string contentRoot = "")
    {
        CheckThread();
        if (string.IsNullOrWhiteSpace(texture)) throw new ArgumentException("Texture path is required.", nameof(texture));
        if (filter is < TextureFilterMode.Point or > TextureFilterMode.Trilinear)
            throw new ArgumentOutOfRangeException(nameof(filter));
        string path=Path.GetFullPath(Path.Combine(contentRoot,texture));
        if (textureFilters.TryGetValue(path,out var previous) && previous==filter) return;
        foreach (bool srgb in new[] {false,true})
            if (textures.TryGetValue((path,srgb),out uint id))
                Check(Native.LuoRendererSetTextureFilter(handle,id,(int)filter));
        textureFilters[path]=filter;
    }
    public void SetAmbientOcclusion(AmbientOcclusionSettings? settings)
    {
        CheckThread();
        if (settings is not { } a) { Check(Native.LuoRendererDisableAmbientOcclusion(handle, 0)); return; }
        var data = new AoData { Radius = a.Radius, Intensity = a.Intensity, Bias = a.Bias, Samples = a.Samples };
        Check(Native.LuoRendererSetAmbientOcclusion(handle, in data));
    }
    public void SetPostProcess(PostSettings? settings)
    {
        CheckThread();
        if (settings is not { } p)
        {
            Check(Native.LuoRendererDisablePostProcess(handle, 0));
            temporalAntialiasing = false; return;
        }
        if (!Enum.IsDefined(p.Filter)) throw new ArgumentOutOfRangeException(nameof(settings), "Invalid bloom filter");
        if (!float.IsFinite(p.BloomScatter) || p.BloomScatter<0 || p.BloomScatter>1)
            throw new ArgumentOutOfRangeException(nameof(settings), "Bloom scatter must be between zero and one.");
        var data = new PostData { Exposure = p.Exposure, BloomIntensity = p.BloomIntensity,
            BloomThreshold = p.BloomThreshold, Vignette = p.Vignette, ToneMapping = p.ToneMapping ? 1 : 0 };
        Check(Native.LuoRendererSetPostProcess(handle, in data));
        Check(Native.LuoRendererSetBloomScatter(handle,p.BloomScatter));
        Check(Native.LuoRendererSetBloomFilter(handle, (int)p.Filter));
        Check(Native.LuoRendererSetFastApproximateAntialiasing(handle, p.FastApproximateAntialiasing ? 1 : 0));
        temporalAntialiasing = false;
        Check(Native.LuoRendererSetDithering(handle, p.Dithering ? 1 : 0));
    }
    public unsafe void RegisterLightmappedMesh(string name, ReadOnlySpan<LightmapVertex> vertices, ReadOnlySpan<uint> indices)
    {
        CheckThread();
        if (string.IsNullOrWhiteSpace(name) || Primitive(name) || skinnedMeshes.ContainsKey(name) || lightmappedMeshes.ContainsKey(name))
            throw new ArgumentException("Invalid or duplicate lightmapped mesh name.", nameof(name));
        fixed (LightmapVertex* v = vertices)
        fixed (uint* i = indices)
            lightmappedMeshes.Add(name, CheckHandle(Native.LuoRendererCreateLightmappedMesh(handle, v, vertices.Length, i, indices.Length)));
    }
    public void UnregisterLightmappedMesh(string name)
    {
        CheckThread();
        if (!lightmappedMeshes.TryGetValue(name, out uint mesh)) throw new ArgumentException("Unknown lightmapped mesh.", nameof(name));
        Native.LuoRendererDestroyMesh(handle, mesh); CheckNativeVoid(); lightmappedMeshes.Remove(name);
    }
    private LightmapData Lightmap(BakedLightmap map, string root)
    {
        if (string.IsNullOrWhiteSpace(map.Color) || !Enum.IsDefined(map.Encoding) || !float.IsFinite(map.Multiplier) ||
            map.Multiplier <= 0 || !float.IsFinite(map.ScaleOffset.X) || !float.IsFinite(map.ScaleOffset.Y) ||
            !float.IsFinite(map.ScaleOffset.Z) || !float.IsFinite(map.ScaleOffset.W))
            throw new ArgumentException("Invalid baked lightmap.", nameof(map));
        return new LightmapData { ColorTexture = Texture(map.Color, root, map.ColorSrgb),
            DirectionTexture = Texture(map.Direction, root, false), ScaleOffset = map.ScaleOffset,
            Multiplier = map.Multiplier, Encoding = (int)map.Encoding };
    }
    public unsafe void RegisterSkinnedMesh(string name, ReadOnlySpan<SkinVertex> vertices, ReadOnlySpan<uint> indices, int boneCount)
    {
        CheckThread();
        if (string.IsNullOrWhiteSpace(name) || Primitive(name) || skinnedMeshes.ContainsKey(name) || lightmappedMeshes.ContainsKey(name))
            throw new ArgumentException("Invalid or duplicate skinned mesh name.", nameof(name));
        fixed (SkinVertex* v = vertices)
        fixed (uint* i = indices)
            skinnedMeshes.Add(name, CheckHandle(Native.LuoRendererCreateSkinnedMesh(handle, v, vertices.Length, i, indices.Length, boneCount)));
    }
    public unsafe void SetSkinPose(string name, ReadOnlySpan<Matrix4x4> bones)
    {
        CheckThread();
        if (!skinnedMeshes.TryGetValue(name, out uint mesh)) throw new ArgumentException("Unknown skinned mesh.", nameof(name));
        fixed (Matrix4x4* p = bones) Check(Native.LuoRendererSetSkinPose(handle, mesh, p, bones.Length));
    }
    public void UnregisterSkinnedMesh(string name)
    {
        CheckThread();
        if (!skinnedMeshes.TryGetValue(name, out uint mesh)) throw new ArgumentException("Unknown skinned mesh.", nameof(name));
        Native.LuoRendererDestroyMesh(handle, mesh); CheckNativeVoid(); skinnedMeshes.Remove(name);
    }
    private static bool Primitive(string name) => name.Equals("cube", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("plane", StringComparison.OrdinalIgnoreCase) || name.Equals("cylinder", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("sphere", StringComparison.OrdinalIgnoreCase);

    private unsafe uint Mesh(SceneObject obj, string root)
    {
        var name = obj.Mesh;
        if (skinnedMeshes.TryGetValue(name, out uint skinned)) return skinned;
        if (lightmappedMeshes.TryGetValue(name, out uint lightmapped)) return lightmapped;
        if (LegacyPrimitiveMap.TryCreateRequest(name, obj.Proc, obj.Name, out var procRequest))
        {
            var result = global::Luo.ProcMesh.ProcMesh.Generate(procRequest);
            string key = "procmesh:" + result.CacheKey;
            if (meshes.TryGetValue(key, out uint cachedProc)) return cachedProc;
            var g = ProcMeshGpuAdapter.ToGeometry(result.Visual);
            fixed (Vertex* v = g.Vertices)
            fixed (uint* i = g.Indices)
                cachedProc = CheckHandle(Native.LuoRendererCreateMesh(handle, v, g.Vertices.Length, i, g.Indices.Length));
            meshes.Add(key, cachedProc);
            return cachedProc;
        }
        string assetKey = Path.GetFullPath(Path.Combine(root, name));
        if (meshes.TryGetValue(assetKey, out uint id)) return id;
        if (!string.Equals(Path.GetExtension(assetKey), ".obj", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Only OBJ meshes are supported: " + assetKey);
        var assetGeo = MeshGeometry.LoadObj(assetKey);
        fixed (Vertex* v = assetGeo.Vertices)
        fixed (uint* i = assetGeo.Indices)
            id = CheckHandle(Native.LuoRendererCreateMesh(handle, v, assetGeo.Vertices.Length, i, assetGeo.Indices.Length));
        meshes.Add(assetKey, id); return id;
    }
    private unsafe uint Texture(string? name, string root, bool srgb)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        if (targetNames.TryGetValue(name, out uint target))
        {
            if (!srgb) throw new ArgumentException("A render target is an sRGB color texture: " + name);
            return target;
        }
        string path = Path.GetFullPath(Path.Combine(root, name));
        string extension = Path.GetExtension(path);
        bool hdr = string.Equals(extension, ".hdr", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".exr", StringComparison.OrdinalIgnoreCase);
        bool srgbView = srgb && !hdr;
        if (textures.TryGetValue((path, srgbView), out uint id)) return id;
        if (string.Equals(extension, ".exr", StringComparison.OrdinalIgnoreCase))
        {
            id = CheckHandle(Native.LuoRendererCreateExrTexture(handle, path));
        }
        else if (hdr)
        {
            var image = RadianceHdr.Decode(path);
            fixed (float* data = image.Rgba)
                id = CheckHandle(Native.LuoRendererCreateHdrTexture(handle, image.Width, image.Height, data));
        }
        else
        {
            var image = ImageDecoder.Decode(path);
            fixed (byte* data = image.Rgba)
                id = CheckHandle(Native.LuoRendererCreateTexture(handle, image.Width, image.Height, data, srgbView ? 1 : 0));
        }
        if (textureAnisotropy.TryGetValue(path,out int anisotropy))
            Check(Native.LuoRendererSetTextureAnisotropy(handle,id,anisotropy));
        if (textureFilters.TryGetValue(path,out var filter))
            Check(Native.LuoRendererSetTextureFilter(handle,id,(int)filter));
        textures.Add((path, srgbView), id); return id;
    }
    // ClipRect uses the same normalized canvas coordinates as Rect.
    private static Vector4? ScreenClip(Vector4? clip, Vector2? design, int width, int height) =>
        clip is { } rect ? ScreenSpriteLayout.FitRect(rect,design ?? new Vector2(width,height),width,height) : null;

    private unsafe ScreenSpriteData TextSprite(ScreenText text, string root, int width, int height)
    {
        if (text.Text.Length > 32767 || !float.IsFinite(text.FontSize) || text.FontSize <= 0 ||
            !float.IsFinite(text.BaselineOffsetEm) ||
            !Enum.IsDefined(text.Horizontal) || !Enum.IsDefined(text.Vertical) || !Enum.IsDefined(text.Layout) ||
            (text.Layout==ScreenTextLayout.Midline && text.Vertical!=ScreenTextAlign.Center) ||
            !float.IsFinite(text.Color.X) || !float.IsFinite(text.Color.Y) ||
            !float.IsFinite(text.Color.Z) || !float.IsFinite(text.Color.W) ||
            text.Color.X < 0 || text.Color.Y < 0 || text.Color.Z < 0 || text.Color.W < 0 || text.Color.W > 1)
            throw new ArgumentOutOfRangeException(nameof(text), "Invalid text settings.");
        Vector2 design=text.DesignSize ?? new Vector2(width,height);
        Vector4 rect=ScreenSpriteLayout.FitRect(text.Rect,design,width,height);
        double w=rect.Z*width, h=rect.W*height;
        double scale=Math.Min(width/(double)design.X,height/(double)design.Y);
        double fontSize=text.FontSize*scale;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w>4096 || h>4096 ||
            !double.IsFinite(fontSize) || fontSize>4096 || fontSize<.1 ||
            Math.Abs(fontSize*text.BaselineOffsetEm)>4096)
            throw new ArgumentOutOfRangeException(nameof(text), "Text texture or font is too large or small.");
        int tw=Math.Max(1,(int)Math.Round(w)), th=Math.Max(1,(int)Math.Round(h));
        if ((long)tw*th>8_388_608) throw new ArgumentOutOfRangeException(nameof(text), "Text texture is too large.");
        string? file=null;
        if (!string.IsNullOrWhiteSpace(text.FontFile))
        {
            file=Path.IsPathFullyQualified(text.FontFile) ? Path.GetFullPath(text.FontFile)
                : Path.GetFullPath(text.FontFile,Path.GetFullPath(root));
            if (!File.Exists(file)) throw new FileNotFoundException("Font file not found.",file);
        }
        else if (string.IsNullOrWhiteSpace(text.FontFamily))
            throw new ArgumentException("A font family or file is required.",nameof(text));
        string family=file is null ? text.FontFamily : "";
        Vector4 drawRect=rect;
        float layoutW=tw, layoutH=th, offsetX=0, offsetY=0;
        if (text.AlignToPixels && file is not null && string.Equals(Path.GetExtension(file),".luofont",StringComparison.OrdinalIgnoreCase) && w>0 && h>0)
        {
            double left=(double)rect.X*width, top=(double)rect.Y*height;
            double pixelLeft=Math.Floor(left), pixelTop=Math.Floor(top);
            tw=Math.Max(1,checked((int)(Math.Ceiling(left+w)-pixelLeft)));
            th=Math.Max(1,checked((int)(Math.Ceiling(top+h)-pixelTop)));
            if (tw>4096 || th>4096 || (long)tw*th>8_388_608)
                throw new ArgumentOutOfRangeException(nameof(text), "Text texture is too large.");
            layoutW=(float)w; layoutH=(float)h; offsetX=(float)(left-pixelLeft); offsetY=(float)(top-pixelTop);
            drawRect=new Vector4((float)(pixelLeft/width),(float)(pixelTop/height),(float)tw/width,(float)th/height);
        }
        var key=new TextKey(text.Text,tw,th,(float)fontSize,file,family,text.Bold,text.Horizontal,text.Vertical,text.BaselineOffsetEm,text.Layout,
            layoutW,layoutH,offsetX,offsetY);
        if (!textTextures.TryGetValue(key,out var cached))
        {
            textRasterizer ??= new TextRasterizer();
            byte[] rgba=textRasterizer.Rasterize(key.Text,tw,th,key.Size,file,family,key.Bold,key.Horizontal,key.Vertical,
                key.Size*key.BaselineOffsetEm,key.Layout,key.LayoutWidth,key.LayoutHeight,key.OffsetX,key.OffsetY);
            uint texture;
            fixed (byte* data=rgba)
                texture=CheckHandle(Native.LuoRendererCreateTexture(handle,tw,th,data,1));
            cached=(texture,++textUse);
            textTextures.Add(key,cached); textBytes+=(long)tw*th*4;
        }
        else
        {
            cached=(cached.Texture,++textUse);
            textTextures[key]=cached;
        }
        return new ScreenSpriteData { Rect=drawRect, Uv=new Vector4(0,0,1,1), Color=text.Color, Texture=cached.Texture };
    }
    private void TrimTextTextures()
    {
        if (textTextures.Count<=128 && textBytes<=64L*1024*1024) return;
        foreach (var item in textTextures.OrderBy(p=>p.Value.Use).ToArray())
        {
            if (textTextures.Count<=128 && textBytes<=64L*1024*1024) break;
            Native.LuoRendererDestroyTexture(handle,item.Value.Texture);
            textTextures.Remove(item.Key); textBytes-=(long)item.Key.Width*item.Key.Height*4;
        }
        CheckNativeVoid();
    }
    private DrawData Draw(SceneObject obj, string root, bool unlit = false, bool noShadow = false)
    {
        if (obj.Rotation.LengthSquared() < 1e-12f) throw new InvalidDataException("Invalid rotation: " + obj.Name);
        Matrix4x4 world = Matrix4x4.CreateScale(obj.Scale) *
            Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(obj.Rotation)) * Matrix4x4.CreateTranslation(obj.Position);
        if (!Matrix4x4.Invert(world, out var inverse)) throw new InvalidDataException("Singular transform: " + obj.Name);
        var m = obj.Material ?? throw new InvalidDataException("Missing material: " + obj.Name);
        bool screenTexture = obj.Properties.TryGetValue("baseTextureProjection", out string? projection) &&
            string.Equals(projection, "screen", StringComparison.OrdinalIgnoreCase);
        bool preserveSpecular = false;
        if (obj.Properties.TryGetValue("transparentBlend", out string? blend))
        {
            if (!string.Equals(blend, "premultipliedSpecular", StringComparison.Ordinal))
                throw new InvalidDataException("Unknown transparent blend: " + blend);
            if (!m.Transparent || m.AlphaClip || unlit || screenTexture)
                throw new InvalidDataException("Preserved specular requires a transparent lit material: " + obj.Name);
            preserveSpecular = true;
        }
        // Flag 64 is defined in renderer_transparency.h.
        bool portalSlot1 = obj.Properties.TryGetValue("portalSlot", out var portalSlot) &&
            string.Equals(portalSlot, "1", StringComparison.Ordinal);
        bool portalFringe = obj.Properties.ContainsKey("portalFringe");
        bool portalFringeRenderAfterPartner = portalFringe &&
            obj.Properties.TryGetValue("portalFringeRenderAfterPartner", out var fringeSortOrder) &&
            string.Equals(fringeSortOrder, "1", StringComparison.Ordinal);
        bool portalFringeRenderBeforePartner = portalFringe &&
            obj.Properties.TryGetValue("portalFringeRenderBeforePartner", out var fringeBeforeSortOrder) &&
            string.Equals(fringeBeforeSortOrder, "1", StringComparison.Ordinal);
        bool portalGunStencil = false;
        uint portalBatchFlags = 0;
        if (obj.Properties.TryGetValue("portalCompositeBatch", out string? batchText) &&
            uint.TryParse(batchText, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint batchId))
        {
            portalGunStencil = true;
            if ((batchId & 1u) != 0) portalBatchFlags |= 4096u;
            if ((batchId & 2u) != 0) portalBatchFlags |= 8192u;
            if ((batchId & 4u) != 0) portalBatchFlags |= 16384u;
            if ((batchId & 8u) != 0) portalBatchFlags |= 32768u;
        }
        else if (obj.Properties.ContainsKey("weaponGunAperture"))
            portalGunStencil = true;
        uint flags = (m.Transparent ? 1u : 0u) | (m.AlphaClip ? 2u : 0u) | (m.DoubleSided ? 4u : 0u) |
            (unlit ? 8u : 0u) | ((noShadow || unlit) ? 16u : 0u) | (screenTexture ? 32u : 0u) |
            (preserveSpecular ? 64u : 0u) | (portalFringeRenderAfterPartner ? 128u : 0u) |
            (portalFringeRenderBeforePartner ? 512u : 0u) |
            (portalSlot1 ? 256u : 0u) |
            (portalFringe ? 1024u : 0u) | (portalGunStencil ? 2048u : 0u) | portalBatchFlags;
        // Unity Noise4.psd importer: sRGB off — sample as linear data.
        bool fringeNoise = portalFringe && !string.IsNullOrEmpty(m.BaseTexture);
        return new DrawData
        {
            World = world, NormalMatrix = Matrix4x4.Transpose(inverse), Mesh = Mesh(obj, root),
            Material = new MaterialData
            {
                BaseColor = m.BaseColor, Metallic = m.Metallic, Smoothness = m.Smoothness, Emission = m.Emission,
                AlphaCutoff = m.AlphaCutoff, NormalStrength = m.NormalStrength, OcclusionStrength = m.OcclusionStrength,
                BaseTexture = Texture(m.BaseTexture, root, !fringeNoise), NormalTexture = Texture(m.NormalTexture, root, false),
                MetalSmoothTexture = Texture(m.MetalSmoothTexture, root, false),
                OcclusionTexture = Texture(m.OcclusionTexture, root, false), EmissionTexture = Texture(m.EmissionTexture, root, true),
                Flags = flags
            }
        };
    }
    private static SurfaceEffectData SurfaceData(SurfaceEffect effect)
    {
        Vector4 uv=effect.TextureScaleOffset ?? new Vector4(1,1,0,0);
        if (effect.Kind is not (SurfaceEffectKind.Distort or SurfaceEffectKind.Glitch) ||
            !float.IsFinite(effect.TimeSeconds) || effect.TimeSeconds<0 ||
            !float.IsFinite(uv.X) || !float.IsFinite(uv.Y) || !float.IsFinite(uv.Z) || !float.IsFinite(uv.W))
            throw new ArgumentException("Invalid surface effect.",nameof(effect));
        return new SurfaceEffectData { UvScaleOffset=uv, TimeSeconds=effect.TimeSeconds, Kind=(int)effect.Kind };
    }
    // Unity RecursivePortalCamera.ConfigurePortalCamera: camera-space plane then CalculateObliqueMatrix.
    // Engine projection is D3D [0,1] row-vector, so the Lengyel scale is 1 rather than Unity's OpenGL 2.
    private static Matrix4x4 ApplyObliqueNearPlane(CameraState camera, Matrix4x4 view, Matrix4x4 projection, Vector4 clipPlane)
    {
        Vector3 worldNormal = new(clipPlane.X, clipPlane.Y, clipPlane.Z);
        Vector3 cameraNormal = Vector3.TransformNormal(worldNormal, view);
        float cameraD = clipPlane.W + Vector3.Dot(worldNormal, camera.Position);
        Vector4 cameraPlane = new(cameraNormal, cameraD);
        if (cameraPlane.LengthSquared() < 1e-12f) return projection;
        Vector4 q = new(
            (MathF.Sign(cameraPlane.X) + projection.M13) / projection.M11,
            (MathF.Sign(cameraPlane.Y) + projection.M23) / projection.M22,
            -1f,
            (1f + projection.M33) / projection.M43);
        float denom = Vector4.Dot(cameraPlane, q);
        if (MathF.Abs(denom) < 1e-8f) return projection;
        Vector4 c = cameraPlane * (1f / denom);
        projection.M13 = c.X;
        projection.M23 = c.Y;
        projection.M33 = c.Z;
        projection.M43 = c.W;
        return projection;
    }
    private static FrameData Frame(LevelData level, CameraState camera, int width, int height, uint target,
        float? projectionAspect = null, float? orthographicSize = null, Vector4 clipPlane = default,
        bool disableOcclusionCulling = false, float timeSeconds = 0)
    {
        float rotationLength = camera.Rotation.LengthSquared();
        if (width <= 0 || height <= 0 || !float.IsFinite(camera.Near) || !float.IsFinite(camera.Far) ||
            camera.Far <= camera.Near || !float.IsFinite(rotationLength) || rotationLength < 1e-12f ||
            !float.IsFinite(camera.Position.X) || !float.IsFinite(camera.Position.Y) || !float.IsFinite(camera.Position.Z) ||
            (orthographicSize is { } size
                ? !float.IsFinite(size) || size <= 0
                : !float.IsFinite(camera.VerticalFov) || camera.VerticalFov <= 0 || camera.VerticalFov >= 179 || camera.Near <= 0))
            throw new ArgumentException("Invalid camera or viewport.");
        Quaternion q = Quaternion.Normalize(camera.Rotation);
        Matrix4x4 view = Matrix4x4.CreateTranslation(-camera.Position) * Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(q));
        float aspect = projectionAspect ?? (float)width / height;
        Matrix4x4 projection;
        if (orthographicSize is { } halfHeight)
        {
            float y = 1 / halfHeight, x = y / aspect, z = 1 / (camera.Far - camera.Near);
            projection = new(x, 0, 0, 0, 0, y, 0, 0,
                0, 0, z, 0, 0, 0, -camera.Near * z, 1);
        }
        else
        {
            float y = 1 / MathF.Tan(camera.VerticalFov * (MathF.PI / 360));
            float x = projectionAspect is { } matched ? y / matched : y * height / width;
            float z = camera.Far / (camera.Far - camera.Near);
            projection = new(x, 0, 0, 0, 0, y, 0, 0,
                0, 0, z, 1, 0, 0, -camera.Near * z, 0);
            if (clipPlane != Vector4.Zero)
                projection = ApplyObliqueNearPlane(camera, view, projection, clipPlane);
        }
        return new FrameData { ViewProjection = view * projection, CameraPosition = camera.Position,
            Flags = disableOcclusionCulling ? 1u : 0u,
            LightDirection = level.LightDirection, LightIntensity = level.LightIntensity, LightColor = level.LightColor,
            TimeSeconds = timeSeconds, Ambient = level.Ambient, ClearColor = level.ClearColor, Target = target,
            PortalOverlapColor = level.PortalOverlapColor, PortalOverlapFlags = level.PortalOverlapFlags };
    }
    public void Render(LevelData level, CameraState camera, string contentRoot)
    {
        Render(level, camera, contentRoot, null);
    }
    public void Render(LevelData level, CameraState camera, string contentRoot, RenderOptions? options)
    {
        RenderView(level, camera, contentRoot, options: options); Present();
    }
    // Render all offscreen views first. A target can then be bound by name in a material's BaseTexture.
    public void RenderView(LevelData level, CameraState camera, string contentRoot, uint target = 0,
        Vector4 clipPlane = default, RenderOptions? options = null, object? temporalHistoryKey = null)
    {
        CheckThread();
        var size = target == 0 ? (Width: width, Height: height) :
            targets.TryGetValue(target, out var t) ? t : throw new ArgumentException("Unknown render target.", nameof(target));
        float? projectionAspect = options?.MatchMainViewportAspect == true && target != 0
            ? (float)width / height : null;
        FrameData frame = Frame(level, camera, size.Width, size.Height, target, projectionAspect,
            options?.OrthographicSize, clipPlane, options?.DisableOcclusionCulling == true,
            options?.TimeSeconds ?? 0);
        var draws = new List<(DrawData Draw, LightmapData? Lightmap, SurfaceEffectData? Surface, uint Id)>();
        foreach (var obj in level.Objects)
        {
            if (!obj.Visible || string.IsNullOrWhiteSpace(obj.Mesh)) continue;
            LightmapData? lightmap = null;
            if (options?.Lightmaps?.TryGetValue(obj.Id, out var map) == true)
            {
                if (!lightmappedMeshes.ContainsKey(obj.Mesh)) throw new ArgumentException("Lightmap requires a registered UV2 mesh: " + obj.Mesh);
                lightmap = Lightmap(map, contentRoot);
            }
            SurfaceEffectData? surface=null;
            if (options?.SurfaceEffects?.TryGetValue(obj.Id,out var effect)==true)
            {
                if (lightmap.HasValue) throw new ArgumentException("A surface effect cannot use a lightmap.");
                if (obj.Properties.ContainsKey("transparentBlend")) throw new ArgumentException("A surface effect cannot use a lit transparent blend.");
                surface=SurfaceData(effect);
            }
            draws.Add((Draw(obj, contentRoot, options?.UnlitObjects?.Contains(obj.Id) == true,
                options?.NonShadowCasters?.Contains(obj.Id) == true), lightmap, surface, obj.Id));
        }
        if (options?.DebugLines is { Count: > 0 } debugLines)
            ColliderWireframe.AppendLines(debugLines, contentRoot, (name, root) =>
                Mesh(new SceneObject { Mesh = name, Name = "collider-wire", Material = new LitMaterial() }, root), draws);
        else if (options?.ShowColliders == true)
            ColliderWireframe.Append(level.Objects, contentRoot, (name, root) =>
                Mesh(new SceneObject { Mesh = name, Name = "collider-wire", Material = new LitMaterial() }, root), draws);
        var decals = new List<DecalData>();
        if (options?.Decals != null)
            foreach (var d in options.Decals)
                decals.Add(new DecalData { WorldToLocal = d.WorldToLocal, Color = d.Color, Texture = Texture(d.Texture, contentRoot, true) });
        var overlays = new List<(DrawData Draw, FrameData Frame)>();
        if (options?.Overlays != null)
            foreach (var o in options.Overlays)
                overlays.Add((Draw(o.Object, contentRoot, unlit: o.Unlit, noShadow: true),
                    Frame(level, o.Camera, size.Width, size.Height, target, projectionAspect,
                        o.OrthographicSize, timeSeconds: options.TimeSeconds)));

        var particles=PrepareParticles(options?.ParticleBatches,options?.SceneParticleBatches,contentRoot);
        if(options?.GpuParticleDraws is { } gpuDraws)
            for(int i=0;i<gpuDraws.Count;i++) ParticleTexture(gpuDraws[i].Texture,contentRoot,true);
        var sprites = new List<(ScreenSpriteData Data, Vector4? Opacity, Vector4? Clip, bool Mipmapped)>();
        if (options?.ScreenSprites != null)
            foreach (var source in options.ScreenSprites)
            {
                if (!float.IsFinite(source.RotationDegrees))
                    throw new ArgumentOutOfRangeException(nameof(options), "Screen sprite rotation must be finite.");
                IReadOnlyList<ScreenSprite> expanded=source.Slice is not null
                    ? ScreenSpriteLayout.Slice(source,size.Width,size.Height)
                    : source.FadeOutsideDesign ? ScreenSpriteLayout.FitWithBleed(source,size.Width,size.Height) : new[] { source };
                foreach (var s in expanded)
                    sprites.Add((new ScreenSpriteData { Rect=s.DesignSize is { } design
                        ? ScreenSpriteLayout.FitRect(s.Rect,design,size.Width,size.Height) : s.Rect,
                        Uv=s.Uv ?? new Vector4(0,0,1,1),
                        Color=s.Color, Texture=Texture(s.Texture,contentRoot,true),
                        RotationRadians=MathF.IEEERemainder(s.RotationDegrees,360f)*(MathF.PI/180f) },s.CornerOpacity,
                        ScreenClip(s.ClipRect,s.DesignSize,size.Width,size.Height),s.Mipmapped));
            }

        try
        {
            if (options?.ScreenTexts != null)
                foreach (var text in options.ScreenTexts)
                    if (!string.IsNullOrEmpty(text.Text))
                    {
                        var clip=ScreenClip(text.ClipRect,text.DesignSize,size.Width,size.Height);
                        sprites.Add((TextSprite(text,contentRoot,size.Width,size.Height),null,clip,false));
                    }

            SetCameraBackground(options?.CameraBackground,contentRoot,size.Width,size.Height);
            SetAmbientProbe(options?.AmbientProbe);
            Check(Native.LuoRendererSetClipPlane(handle, clipPlane));
            bool temporal = temporalAntialiasing || (temporalUpscaling && target == 0);
            if (temporal)
            {
                if (!temporalLevels.TryGetValue(target, out var previous) ||
                    !ReferenceEquals(previous, temporalHistoryKey ?? level) ||
                    !temporalRevisions.TryGetValue(target, out long previousRevision) ||
                    previousRevision != camera.TemporalHistoryRevision)
                    Check(Native.LuoRendererResetTemporalHistory(handle, target));
            }
            temporalLevels.Remove(target);
            temporalRevisions.Remove(target);
            Check(Native.LuoRendererBegin(handle, in frame));
            try
            {
                foreach (var d in draws)
                {
                    if (temporal && d.Id != 0) DrawTracked(in d.Draw, d.Id, d.Lightmap, d.Surface);
                    else if (d.Surface is { } surface) Check(Native.LuoRendererDrawSurfaceEffect(handle,in d.Draw,in surface));
                    else if (d.Lightmap is { } map) Check(Native.LuoRendererDrawLightmapped(handle, in d.Draw, in map));
                    else Check(Native.LuoRendererDraw(handle, in d.Draw));
                }
                QueueParticles(particles,camera);
                QueueGpuParticles(options?.GpuParticleDraws,camera,frame,contentRoot);
                foreach (var d in decals) Check(Native.LuoRendererDrawDecal(handle, in d));
                foreach (var o in overlays) Check(Native.LuoRendererDrawOverlay(handle, in o.Draw, in o.Frame));
                foreach (var (data, opacity, clip, mipmapped) in sprites)
                {
                    var sprite=data;
                    if (mipmapped)
                    {
                        var alpha=opacity ?? Vector4.One;
                        var bounds=clip ?? Vector4.Zero;
                        Check(Native.LuoRendererDrawScreenSpriteMipmapped(handle,in sprite,in alpha,in bounds,clip.HasValue ? 1 : 0));
                    }
                    else if (clip is { } bounds)
                    {
                        var clippedOpacity=opacity ?? Vector4.One;
                        Check(Native.LuoRendererDrawScreenSpriteClipped(handle,in sprite,in clippedOpacity,in bounds));
                    }
                    else if (opacity is { } alpha) Check(Native.LuoRendererDrawScreenSpriteGradient(handle,in sprite,in alpha));
                    else Check(Native.LuoRendererDrawScreenSprite(handle,in sprite));
                }
            }
            finally { Native.LuoRendererEnd(handle); }
            CheckNativeVoid();
            if (temporal)
            {
                temporalLevels[target] = temporalHistoryKey ?? level;
                temporalRevisions[target] = camera.TemporalHistoryRevision;
            }
        }
        finally { TrimTextTextures(); }
    }
    // Call after rendering the main view and before Present.
    public FrameImage ReadMainFrame()
    {
        CheckThread();
        var pixels=new byte[checked(width*height*4)];
        unsafe
        {
            fixed (byte* p=pixels) Check(Native.LuoRendererReadMainPixels(handle,p,(nuint)pixels.Length));
        }
        // The window displays RGB regardless of the swap-chain alpha channel.
        for (int i=3;i<pixels.Length;i+=4) pixels[i]=255;
        return new FrameImage(width,height,pixels);
    }
    public void Present()
    {
        CheckThread(); Check(Native.LuoRendererPresent(handle, VSync ? 1 : 0));
    }
    public void Dispose()
    {
        if (handle == 0) return;
        CheckThread();
        foreach (var video in videos.ToArray()) CloseVideo(video);
        textRasterizer?.Dispose(); textRasterizer=null; measuredWidths.Clear();
        Native.LuoRendererDestroy(handle); handle = 0;
        textTextures.Clear(); textBytes=0;
        meshes.Clear(); skinnedMeshes.Clear(); lightmappedMeshes.Clear(); textures.Clear(); targets.Clear(); targetNames.Clear(); temporalLevels.Clear(); temporalRevisions.Clear();
        GC.SuppressFinalize(this);
    }
}
