using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

[StructLayout(LayoutKind.Sequential)]
internal struct Vertex
{
    public Vector3 Position, Normal;
    public float U, V;
    public Vertex(Vector3 p, Vector3 n, float u, float v) { Position = p; Normal = n; U = u; V = v; }
}
[StructLayout(LayoutKind.Sequential)]
internal struct SurfaceEffectData
{
    public Vector4 UvScaleOffset;
    public float TimeSeconds;
    public int Kind;
    public float Pad0, Pad1;
}
[StructLayout(LayoutKind.Sequential)]
internal struct LightmapData
{
    public uint ColorTexture, DirectionTexture;
    public Vector4 ScaleOffset;
    public float Multiplier;
    public int Encoding;
}
[StructLayout(LayoutKind.Sequential)]
internal struct MaterialData
{
    public Vector4 BaseColor;
    public float Metallic, Smoothness;
    public Vector3 Emission;
    public float AlphaCutoff;
    public uint BaseTexture, NormalTexture, MetalSmoothTexture, OcclusionTexture, EmissionTexture;
    public float NormalStrength, OcclusionStrength;
    public uint Flags;
}
[StructLayout(LayoutKind.Sequential)]
internal struct FrameData
{
    public Matrix4x4 ViewProjection;
    public Vector3 CameraPosition; public float Padding0;
    public Vector3 LightDirection; public float LightIntensity;
    public Vector3 LightColor; public float Padding1;
    public Vector3 Ambient; public float Padding2;
    public Vector4 ClearColor;
    public uint Target;
    public Vector4 PortalOverlapColor;
    public uint PortalOverlapFlags;
}
[StructLayout(LayoutKind.Sequential)]
internal struct DrawData
{
    public Matrix4x4 World, NormalMatrix;
    public uint Mesh;
    public MaterialData Material;
}
[StructLayout(LayoutKind.Sequential)]
internal struct DecalData
{
    public Matrix4x4 WorldToLocal;
    public Vector4 Color;
    public uint Texture;
}
[StructLayout(LayoutKind.Sequential)]
internal struct EnvironmentData
{
    public uint Texture; public float RotationRadians, Intensity, Pad0;
    public Vector3 Tint; public float Pad1;
}
[StructLayout(LayoutKind.Sequential)]
internal struct SkyboxData
{
    public uint Texture; public float RotationRadians, Exposure;
    public Vector3 Tint; public float Pad0, Pad1;
}
[StructLayout(LayoutKind.Sequential)]
internal struct LocalLightData
{
    public Vector3 Position; public float Range;
    public Vector3 Color; public float Intensity;
    public Vector3 Direction; public float CosOuter;
    public float CosInner; public int Type; public float Pad0, Pad1;
}
[StructLayout(LayoutKind.Sequential)]
internal struct AoData { public float Radius, Intensity, Bias; public int Samples; }
[StructLayout(LayoutKind.Sequential)]
internal struct ScreenSpriteData
{
    public Vector4 Rect, Uv, Color;
    public uint Texture;
    public float RotationRadians;
}
[StructLayout(LayoutKind.Sequential)]
internal struct PostData
{
    public float Exposure, BloomIntensity, BloomThreshold, Vignette;
    public int ToneMapping;
}
internal static unsafe class Native
{
    private const string Library = "LuoNative";
    private const CallingConvention Call = CallingConvention.Cdecl;
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern nint LuoRendererCreate(nint hwnd, int width, int height, string shaderPath);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern void LuoRendererDestroy(nint renderer);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererResize(nint renderer, int width, int height);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateMesh(nint renderer, Vertex* vertices, int vertexCount, uint* indices, int indexCount);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateLightmappedMesh(nint renderer, LightmapVertex* vertices, int vertexCount,
        uint* indices, int indexCount);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawLightmapped(nint renderer, in DrawData draw, in LightmapData lightmap);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateSkinnedMesh(nint renderer, SkinVertex* vertices, int vertexCount,
        uint* indices, int indexCount, int boneCount);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetSkinPose(nint renderer, uint mesh, Matrix4x4* bones, int boneCount);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern void LuoRendererDestroyMesh(nint renderer, uint mesh);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateTexture(nint renderer, int width, int height, byte* rgba, int srgb);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern void LuoRendererDestroyTexture(nint renderer, uint texture);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateTarget(nint renderer, int width, int height);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern void LuoRendererDestroyTarget(nint renderer, uint target);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererCopyTarget(nint renderer, uint source, uint destination);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererBegin(nint renderer, in FrameData frame);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDraw(nint renderer, in DrawData draw);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawTracked(nint renderer, in DrawData draw, uint id,
        LightmapData* lightmap, SurfaceEffectData* surface);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererResetTemporalHistory(nint renderer, uint target);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawSurfaceEffect(nint renderer, in DrawData draw, in SurfaceEffectData effect);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawScreenSprite(nint renderer, in ScreenSpriteData sprite);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawScreenSpriteGradient(nint renderer, in ScreenSpriteData sprite, in Vector4 opacity);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawScreenSpriteClipped(nint renderer, in ScreenSpriteData sprite,
        in Vector4 opacity, in Vector4 clip);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawScreenSpriteMipmapped(nint renderer, in ScreenSpriteData sprite,
        in Vector4 opacity, in Vector4 clip, int clipped);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern void LuoRendererEnd(nint renderer);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererReadMainPixels(nint renderer, byte* rgba, nuint capacity);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererPresent(nint renderer, int vsync);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetClipPlane(nint renderer, Vector4 plane);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetSamples(nint renderer, int samples);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetMaterialAnisotropy(nint renderer, int maxAnisotropy);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetShadowResolution(nint renderer, int resolution);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetRenderScale(nint renderer, int percent);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetUpscalingMode(nint renderer, int mode);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetTextureAnisotropy(nint renderer, uint texture, int anisotropy);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetTextureFilter(nint renderer, uint texture, int filter);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererGetSupportedSamples(nint renderer);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetLocalLights(nint renderer, LocalLightData* lights, int count);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetAmbientProbe(nint renderer, Vector3* coefficients, int count);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetSkybox(nint renderer, in SkyboxData settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, EntryPoint = "LuoRendererSetSkybox")]
    internal static extern int LuoRendererDisableSkybox(nint renderer, nint settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern uint LuoRendererCreateExrTexture(nint renderer, string path);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern uint LuoRendererCreateHdrTexture(nint renderer, int width, int height, float* rgba);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetEnvironmentLighting(nint renderer, in EnvironmentData settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, EntryPoint = "LuoRendererSetEnvironmentLighting")]
    internal static extern int LuoRendererDisableEnvironmentLighting(nint renderer, nint settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetAmbientOcclusion(nint renderer, in AoData settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, EntryPoint = "LuoRendererSetAmbientOcclusion")]
    internal static extern int LuoRendererDisableAmbientOcclusion(nint renderer, nint settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetPostProcess(nint renderer, in PostData settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetBloomFilter(nint renderer, int filter);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetBloomScatter(nint renderer, float scatter);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetFastApproximateAntialiasing(nint renderer, int enabled);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetAntialiasingMode(nint renderer, int mode);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererSetDithering(nint renderer, int enabled);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true, EntryPoint = "LuoRendererSetPostProcess")]
    internal static extern int LuoRendererDisablePostProcess(nint renderer, nint settings);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawDecal(nint renderer, in DecalData decal);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern int LuoRendererDrawOverlay(nint renderer, in DrawData draw, in FrameData view);
    [DllImport(Library, CallingConvention = Call, ExactSpelling = true)]
    internal static extern nint LuoLastError();
    internal static string Error() => Marshal.PtrToStringUTF8(LuoLastError()) ?? "Unknown native renderer error";
}
