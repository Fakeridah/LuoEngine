// Unity Portals/RecursivePortalMask.shader — offscreen recursive apertures only.
#pragma pack_matrix(row_major)

cbuffer Frame : register(b0)
{
    row_major float4x4 ViewProjection;
    float3 CameraPosition; float ScreenOcclusionEnabled;
    float3 LightDirection; float LightIntensity;
    float3 LightColor; float ShadowEnabled;
    float3 Ambient; float EnvironmentEnabled;
    row_major float4x4 LightViewProjection;
    float4 ClipPlane;
    float2 TargetSize; float ShadowTexelSize; float FramePad;
};

cbuffer Object : register(b1)
{
    row_major float4x4 World;
    row_major float4x4 NormalMatrix;
    float4 BaseColor;
    float Metallic; float Smoothness; float AlphaCutoff; float NormalStrength;
    float3 Emission; float OcclusionStrength;
    uint MaterialFlags; uint TextureFlags; float2 ObjectPad;
    float4 LightmapScaleOffset;
    uint LightmapEnabled; uint DirectionalLightmap; uint LightmapEncoding; float LightmapMultiplier;
};

Texture2D BaseMap : register(t0);
SamplerState MaterialSampler : register(s0);

struct VertexInput
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
};

struct PixelInput
{
    float4 position : SV_Position;
    float4 screenPos : TEXCOORD0;
    float clipDistance : SV_ClipDistance0;
};

float4 ComputeScreenPos(float4 clipPos)
{
    float4 o = clipPos * 0.5;
    o.y = -o.y;
    o.xy += o.w;
    // UnityCG.cginc restores the full clip-space zw after building screen xy.
    // Keeping the half-scaled w makes the later division produce UVs in 0..2.
    o.zw = clipPos.zw;
    return o;
}

PixelInput VSMain(VertexInput input)
{
    PixelInput output;
    float4 world = mul(float4(input.position, 1), World);
    float4 clip = mul(world, ViewProjection);
    output.position = clip;
    output.screenPos = ComputeScreenPos(clip);
    output.clipDistance = dot(world, ClipPlane);
    return output;
}

float4 PSMain(PixelInput input) : SV_Target
{
    float2 uv = input.screenPos.xy / max(input.screenPos.w, 1e-6);
    // ComputeScreenPos already converts D3D11 NDC to the top-left texture
    // origin used by Luo's render targets. Unity's conditional RenderTexture
    // flip is not needed for these native D3D11 targets.
    return BaseMap.Sample(MaterialSampler, uv);
}
