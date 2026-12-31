// Unity PortalWhite.shadergraph / PortalBlack.shadergraph + VFX.cginc CircleGlow4_float (verbatim)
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
    uint MaterialFlags; uint TextureFlags; float FringeTime; float ObjectPad1;
    float4 LightmapScaleOffset;
    uint LightmapEnabled; uint DirectionalLightmap; uint LightmapEncoding; float LightmapMultiplier;
};

Texture2D NoiseMap : register(t0);
SamplerState MaterialSampler : register(s0);

struct PixelInput
{
    float4 position : SV_Position;
    float3 worldPosition : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float2 uv : TEXCOORD2;
    float clipDistance : SV_ClipDistance0;
    float2 lightUv : TEXCOORD3;
    float4 previousClip : TEXCOORD4;
};

static const float Pi = 3.1415926535;

float RidahMod(float n, float d)
{
    float a = n - d * (int)(n / d);
    return a < 0.0 ? a + d : a;
}

float Noise(float2 p)
{
    return NoiseMap.Sample(MaterialSampler, p * 0.05).x;
}

float Fbm(float2 p)
{
    float a = 1.0;
    float f = 1.0;
    return a * Noise(p)
        + a * 0.5 * Noise(p * f * 2.0)
        + a * 0.25 * Noise(p * f * 4.0)
        + a * 0.1 * Noise(p * f * 8.0);
}

float Circle(float2 p)
{
    float r = length(p);
    float radius = 0.4;
    float height = 1.0;
    float width = 150.0;
    return height - pow(r - radius, 2.0) * width;
}

void CircleGlow4_float(float2 uv, float scale, float fbmMultiplier, out float4 fragColor)
{
    uv -= 0.5;
    uv *= scale;
    float2 st = float2(atan2(uv.y, uv.x), length(uv) * 1.0 + FringeTime * 0.1);
    st.x += st.y * 1.1;
    st.x = RidahMod(st.x, 2.0 * Pi);
    float n = Fbm(st) * 1.5 * fbmMultiplier - 1.0;
    n = max(n, 0.1);
    float circleVal = max(1.0 - Circle(uv), 0.0);
    float colorVal = n / circleVal;
    float mask = smoothstep(0.48, 0.4, length(uv));
    colorVal *= mask;
    float3 rez = float3(1.0, 0.5, 0.25) * colorVal;
    fragColor = float4(rez, 1.0);
}

float4 PSMain(PixelInput input) : SV_Target
{
    float scale = max(Smoothness, 0.01);
    float intensity = max(max(Emission.x, Emission.y), Emission.z);
    float fbmMultiplier = intensity > 1e-4 ? 0.8 : 0.9;
    float4 circleGlow;
    // MeshGeometry flips OBJ V. Unity portal 2 UVs keep V upward, so both portals spin clockwise.
    CircleGlow4_float(float2(input.uv.x, 1.0 - input.uv.y), scale, fbmMultiplier, circleGlow);
    float alpha;
    float3 rgb;
    if (intensity > 1e-4)
    {
        // Fixed white portal tuning: Power1=1.5 (Alpha), Power2=1.0 (BaseColor), fbm multiplier=0.8; black uses 0.9.
        float alphaShape = pow(max(circleGlow.x, 0.0), 1.5);
        float colorShape = pow(max(circleGlow.x, 0.0), 1.0);
        alpha = saturate(alphaShape);
        rgb = min(colorShape, intensity).xxx;
        rgb *= alpha; // PortalWhite.shadergraph AlphaMode Premultiply
    }
    else
    {
        // PortalBlack.shadergraph: Power(circleGlow, 1.6) -> Vector4-to-Vector1 Alpha takes .x directly.
        float alphaPower = max(Metallic, 1.0);
        alpha = saturate(pow(max(circleGlow.x, 0.0), alphaPower));
        rgb = float3(0.0, 0.0, 0.0);
    }
    clip(alpha - AlphaCutoff);
    return float4(rgb, alpha);
}
