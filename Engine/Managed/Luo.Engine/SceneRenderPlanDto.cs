using System.Numerics;

namespace Luo.Engine;

/// <summary>JSON-serializable render plan for Web/Three.js (W4).</summary>
public sealed class SceneRenderPlanDto
{
    public int SchemaVersion { get; set; } = 1;
    public CameraStateDto? Camera { get; set; }
    public List<RenderViewDto> Views { get; set; } = new();
    public List<RenderTargetDto> Targets { get; set; } = new();
    public List<DrawableDto> Drawables { get; set; } = new();
    public Dictionary<string, ProcMeshBufferDto> Meshes { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, LitMaterialDto> Materials { get; set; } = new(StringComparer.Ordinal);
    public List<LocalLightDto> LocalLights { get; set; } = new();
    public HudDto Hud { get; set; } = new();
    public int ShadowResolution { get; set; } = 2048;
    public int RenderScalePercent { get; set; } = 100;
    public Vector3 Ambient { get; set; } = new(.22f);
    public Vector3 LightDirection { get; set; } = new(.3f, -1f, .4f);
    public Vector3 LightColor { get; set; } = Vector3.One;
    public float LightIntensity { get; set; } = 1f;
}

public sealed class CameraStateDto
{
    public float[] Position { get; set; } = { 0, 1.6f, 0 };
    public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
    public float VerticalFov { get; set; } = 74f;
    public float Near { get; set; } = .01f;
    public float Far { get; set; } = 1000f;
}

public sealed class RenderViewDto
{
    public bool IsMain { get; set; }
    public string Target { get; set; } = "";
    public CameraStateDto Camera { get; set; } = new();
    public float[] ClipPlane { get; set; } = { 0, 0, 0, 0 };
    public bool Enabled { get; set; } = true;
    public string? SnapshotTarget { get; set; }
    public List<DrawableDto> Drawables { get; set; } = new();
}

public sealed class RenderTargetDto
{
    public string Name { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class DrawableDto
{
    public uint ObjectId { get; set; }
    public string MeshKey { get; set; } = "";
    public string MaterialKey { get; set; } = "";
    public float[] WorldMatrix { get; set; } = Array.Empty<float>();
}

public sealed class ProcMeshBufferDto
{
    public float[] Positions { get; set; } = Array.Empty<float>();
    public float[] Normals { get; set; } = Array.Empty<float>();
    public float[] Uvs { get; set; } = Array.Empty<float>();
    public uint[] Indices { get; set; } = Array.Empty<uint>();
    public string CacheKey { get; set; } = "";
}

public sealed class LitMaterialDto
{
    public float[] BaseColor { get; set; } = { 1, 1, 1, 1 };
    public float Metallic { get; set; }
    public float Smoothness { get; set; } = .5f;
    public bool DoubleSided { get; set; }
    public string BaseTexture { get; set; } = "";
    public bool ScreenProjection { get; set; }
    public float[] Emission { get; set; } = { 0, 0, 0 };
    public bool AlphaClip { get; set; }
    public float AlphaCutoff { get; set; } = .5f;
    public bool Transparent { get; set; }
    public bool PortalFringe { get; set; }
}

public sealed class LocalLightDto
{
    public float[] Position { get; set; } = Array.Empty<float>();
    public float Range { get; set; }
    public float[] Color { get; set; } = { 1, 1, 1 };
    public float Intensity { get; set; } = 1f;
}

public sealed class HudDto
{
    public List<ScreenTextDto> ScreenTexts { get; set; } = new();
    public List<object> ScreenSprites { get; set; } = new();
}

public sealed class ScreenTextDto
{
    public string Text { get; set; } = "";
    public float[] Rect { get; set; } = Array.Empty<float>();
    public float[] Color { get; set; } = { 1, 1, 1, 1 };
    public float FontSize { get; set; } = 16f;
}