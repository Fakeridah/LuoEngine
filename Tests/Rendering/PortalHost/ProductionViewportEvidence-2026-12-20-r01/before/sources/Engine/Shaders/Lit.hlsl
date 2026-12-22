// Linear-light forward shading. Matrices use System.Numerics row-vector order.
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
    float2 TargetSize; float2 TargetPad;
};

// The coefficients multiply a quadratic basis of the unit world normal.
cbuffer AmbientProbe : register(b5)
{
    float4 AmbientCoefficients[9];
    float AmbientProbeEnabled; float3 AmbientProbePad;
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

struct LocalLight
{
    float3 position; float range;
    float3 color; float intensity;
    float3 direction; float cosOuter;
    float cosInner; uint type; float2 pad;
};
cbuffer LocalLighting : register(b2)
{
    LocalLight Lights[32];
    uint LightCount; float3 LightPad;
};

// Base and emission use sRGB views. Normal, metallic/smoothness and occlusion
// use linear views. Metallic is R, smoothness is A, occlusion is G.
Texture2D BaseMap : register(t0);
Texture2D NormalMap : register(t1);
Texture2D MetalSmoothMap : register(t2);
Texture2D OcclusionMap : register(t3);
Texture2D EmissionMap : register(t4);
Texture2D ShadowMap : register(t5);
Texture2D<float> ScreenOcclusion : register(t6);
Texture2D<float4> DiffuseEnvironment : register(t7);
Texture2D<float4> SpecularEnvironment : register(t8);
Texture2D LightmapColor : register(t9);
Texture2D LightmapDirection : register(t10);
SamplerState ClampSampler : register(s3);
SamplerState EnvironmentSampler : register(s2);
cbuffer EnvironmentLighting : register(b3)
{
    float3 EnvironmentTint; float EnvironmentIntensity;
    float EnvironmentRotation; float3 EnvironmentPad;
};
SamplerState MaterialSampler : register(s0);
SamplerComparisonState ShadowSampler : register(s1);

static const uint Transparent = 1;
static const uint AlphaClip = 2;
static const uint ScreenTexture = 32;
static const uint PreserveTransparentSpecular = 64;
static const uint HasBase = 1;
static const uint HasNormal = 2;
static const uint HasMetalSmooth = 4;
static const uint HasOcclusion = 8;
static const uint HasEmission = 16;
static const float Pi = 3.14159265359;

struct VertexInput
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
};
struct PixelInput
{
    float4 position : SV_Position;
    float3 worldPosition : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float2 uv : TEXCOORD2;
    float clipDistance : SV_ClipDistance0;
    float2 lightUv : TEXCOORD3;
};

PixelInput VSMain(VertexInput input)
{
    PixelInput output;
    float4 position = mul(float4(input.position, 1), World);
    output.position = mul(position, ViewProjection);
    output.worldPosition = position.xyz;
    output.normal = mul(float4(input.normal, 0), NormalMatrix).xyz;
    output.uv = input.uv;
    output.lightUv = 0;
    output.clipDistance = dot(position, ClipPlane);
    return output;
}

struct LightmappedInput
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
    float2 lightUv : TEXCOORD1;
};
PixelInput VSLightmapped(LightmappedInput input)
{
    VertexInput vertex; vertex.position = input.position; vertex.normal = input.normal; vertex.uv = input.uv;
    PixelInput output = VSMain(vertex);
    float2 atlasUv = input.lightUv * LightmapScaleOffset.xy + LightmapScaleOffset.zw;
    output.lightUv = float2(atlasUv.x, 1 - atlasUv.y);
    return output;
}

struct ShadowInput
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float clipDistance : SV_ClipDistance0;
};
ShadowInput VSShadow(VertexInput input)
{
    ShadowInput output;
    float4 position = mul(float4(input.position, 1), World);
    output.position = mul(position, LightViewProjection);
    output.uv = input.uv;
    output.clipDistance = dot(position, ClipPlane);
    return output;
}
struct SkinInput
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    float2 uv : TEXCOORD0;
    uint4 joints : BLENDINDICES0;
    float4 weights : BLENDWEIGHT0;
};
cbuffer Skin : register(b4)
{
    row_major float4x4 BoneMatrices[128];
    row_major float4x4 BoneNormals[128];
};
VertexInput SkinVertex(SkinInput input)
{
    VertexInput output; output.position = 0; output.normal = 0; output.uv = input.uv;
    [unroll] for (uint i=0;i<4;++i)
    {
        if (input.weights[i] > 0)
        {
            output.position += mul(float4(input.position,1),BoneMatrices[input.joints[i]]).xyz*input.weights[i];
            output.normal += mul(float4(input.normal,0),BoneNormals[input.joints[i]]).xyz*input.weights[i];
        }
    }
    return output;
}
PixelInput VSSkinned(SkinInput input) { return VSMain(SkinVertex(input)); }
ShadowInput VSShadowSkinned(SkinInput input) { return VSShadow(SkinVertex(input)); }

float4 ReadBase(float2 uv, float2 pixel)
{
    float4 sampleColor = 1.0.xxxx;
    if (TextureFlags & HasBase)
        sampleColor = (MaterialFlags & ScreenTexture) ? BaseMap.Sample(ClampSampler, pixel / TargetSize)
                                                     : BaseMap.Sample(MaterialSampler, uv);
    return BaseColor * sampleColor;
}
void PSShadow(ShadowInput input)
{
    if (MaterialFlags & AlphaClip)
        clip(ReadBase(input.uv, input.position.xy).a - AlphaCutoff);
}

float3 SurfaceNormal(PixelInput input, bool frontFace)
{
    float3 n = normalize(input.normal);
    if (!frontFace) n = -n;
    if (!(TextureFlags & HasNormal)) return n;
    float3 dp1 = ddx(input.worldPosition), dp2 = ddy(input.worldPosition);
    float2 dt1 = ddx(input.uv), dt2 = ddy(input.uv);
    float determinant = dt1.x * dt2.y - dt1.y * dt2.x;
    if (abs(determinant) < 1e-8) return n;
    float3 tangent = (dp1 * dt2.y - dp2 * dt1.y) / determinant;
    float3 bitangent = (dp2 * dt1.x - dp1 * dt2.x) / determinant;
    tangent -= n * dot(n, tangent);
    if (dot(tangent, tangent) < 1e-10) return n;
    tangent = normalize(tangent);
    float sign = dot(cross(n, tangent), bitangent) < 0 ? -1 : 1;
    bitangent = cross(n, tangent) * sign;
    float3 sampleNormal = NormalMap.Sample(MaterialSampler, input.uv).xyz * 2 - 1;
    sampleNormal.xy *= NormalStrength;
    sampleNormal = normalize(sampleNormal);
    return normalize(tangent * sampleNormal.x + bitangent * sampleNormal.y + n * sampleNormal.z);
}
float4 PSNormals(PixelInput input, bool frontFace : SV_IsFrontFace) : SV_Target
{
    if (MaterialFlags & AlphaClip) clip(ReadBase(input.uv, input.position.xy).a - AlphaCutoff);
    return float4(SurfaceNormal(input, frontFace), 1);
}
float Shadow(float3 position, float3 normal, float3 toLight)
{
    if (ShadowEnabled < .5) return 1;
    float4 projected = mul(float4(position, 1), LightViewProjection);
    float3 p = projected.xyz / projected.w;
    float2 uv = p.xy * float2(.5, -.5) + .5;
    if (any(uv < 0) || any(uv > 1) || p.z < 0 || p.z > 1) return 1;
    float bias = max(.00035, .0015 * (1 - saturate(dot(normal, toLight))));
    float result = 0;
    [unroll] for (int y = -1; y <= 1; ++y)
        [unroll] for (int x = -1; x <= 1; ++x)
            result += ShadowMap.SampleCmpLevelZero(ShadowSampler, uv + float2(x, y) / 2048.0, p.z - bias);
    return result / 9;
}
float3 EvaluateAmbientProbe(float3 n)
{
    float3 value = AmbientCoefficients[0].rgb*n.x + AmbientCoefficients[1].rgb*n.y +
        AmbientCoefficients[2].rgb*n.z + AmbientCoefficients[3].rgb +
        AmbientCoefficients[4].rgb*(n.x*n.y) + AmbientCoefficients[5].rgb*(n.y*n.z) +
        AmbientCoefficients[6].rgb*(n.z*n.z) + AmbientCoefficients[7].rgb*(n.z*n.x) +
        AmbientCoefficients[8].rgb*(n.x*n.x-n.y*n.y);
    return max(value, 0);
}
float2 EnvironmentUv(float3 direction)
{
    direction = normalize(direction);
    return float2(atan2(direction.x,direction.z) / 6.28318530718 + .5 + EnvironmentRotation / 6.28318530718,
                  acos(clamp(direction.y,-1,1)) / 3.14159265359);
}
// URP metallic workflow uses a 4% dielectric reflectance. The direct
// specular term is its compact GGX approximation, in Unity light units.
float3 EvaluateDirect(float3 base, float metal, float smooth, float diffuseAlpha, float3 n, float3 v, float3 l)
{
    float nl = saturate(dot(n, l));
    float3 h = (v + l) * rsqrt(max(dot(v + l, v + l), 1e-8));
    float nh = saturate(dot(n, h));
    float lh = saturate(dot(l, h));
    float a = max((1-smooth)*(1-smooth), .0078125);
    float a2 = max(a*a, .00006103515625);
    float d = nh*nh*(a2-1) + 1.00001;
    float spec = a2 / (d*d * max(.1, lh*lh) * (4*a+2));
    float3 diffuse = base * (.96*(1-metal));
    float3 f0 = lerp(.04.xxx, base, metal);
    return (diffuse * diffuseAlpha + f0 * spec) * nl;
}
float4 PSMain(PixelInput input, bool frontFace : SV_IsFrontFace) : SV_Target
{
    float4 base = ReadBase(input.uv, input.position.xy);
    if (MaterialFlags & AlphaClip) clip(base.a - AlphaCutoff);
    float metal = saturate(Metallic);
    float smooth = saturate(Smoothness);
    if (TextureFlags & HasMetalSmooth)
    {
        float4 ms = MetalSmoothMap.Sample(MaterialSampler, input.uv);
        metal = saturate(ms.r);
        smooth = saturate(ms.a * Smoothness);
    }
    float ao = 1;
    if (TextureFlags & HasOcclusion)
        ao = lerp(1, OcclusionMap.Sample(MaterialSampler, input.uv).g, saturate(OcclusionStrength));
    float3 emission = Emission;
    if (TextureFlags & HasEmission) emission *= EmissionMap.Sample(MaterialSampler, input.uv).rgb;
    if (MaterialFlags & 8) return float4(base.rgb + emission, base.a);
    float3 n = SurfaceNormal(input, frontFace);
    // An orthographic projection has a constant homogeneous W. Its view rays
    // are parallel to the negative world-space depth axis.
    float3 projectionW = float3(ViewProjection[0][3], ViewProjection[1][3], ViewProjection[2][3]);
    float3 v = dot(projectionW, projectionW) < 1e-8
        ? -normalize(float3(ViewProjection[0][2], ViewProjection[1][2], ViewProjection[2][2]))
        : normalize(CameraPosition - input.worldPosition);
    float3 l = normalize(-LightDirection);
    float diffuseAlpha = (MaterialFlags & PreserveTransparentSpecular) ? base.a : 1;
    float3 direct = EvaluateDirect(base.rgb, metal, smooth, diffuseAlpha, n, v, l) *
        LightColor * max(LightIntensity, 0) * Shadow(input.worldPosition, n, l);
    [loop] for (uint i = 0; i < LightCount; ++i)
    {
        LocalLight light = Lights[i];
        float3 delta = light.position - input.worldPosition;
        float distanceSquared = dot(delta, delta);
        if (distanceSquared < 1e-6 || distanceSquared >= light.range * light.range) continue;
        float distance = sqrt(distanceSquared);
        float3 toLight = delta / distance;
        float ratio = distance / light.range;
        float falloff = saturate(1 - ratio * ratio * ratio * ratio);
        float attenuation = falloff * falloff / max(distanceSquared, .01);
        if (light.type == 1)
            attenuation *= smoothstep(light.cosOuter, light.cosInner, dot(-toLight, light.direction));
        direct += EvaluateDirect(base.rgb, metal, smooth, diffuseAlpha, n, v, toLight) * light.color * light.intensity * attenuation;
    }
    if (ScreenOcclusionEnabled > .5) ao *= ScreenOcclusion.Load(int3(int2(input.position.xy), 0));
    float3 diffuseBase = base.rgb * (.96 * (1 - metal)) * diffuseAlpha;
    float3 ambient = (AmbientProbeEnabled > .5 ? EvaluateAmbientProbe(n) : Ambient) * diffuseBase;
    if (LightmapEnabled)
    {
        float4 encoded = LightmapColor.Sample(ClampSampler, input.lightUv);
        float3 baked = encoded.rgb * LightmapMultiplier * (LightmapEncoding == 1 ? encoded.a : 1);
        if (DirectionalLightmap)
        {
            float4 direction = LightmapDirection.Sample(ClampSampler, input.lightUv);
            float halfLambert = dot(n, direction.xyz - 0.5) + 0.5;
            baked *= max(0, halfLambert) / max(1e-4, direction.w);
        }
        ambient = baked * diffuseBase;
    }
    if (EnvironmentEnabled > .5)
    {
        float perceptualRoughness = 1-smooth;
        float roughness = max(perceptualRoughness*perceptualRoughness, .0078125);
        float nv = saturate(dot(n,v));
        float3 f0 = lerp(.04.xxx,base.rgb,metal);
        float grazing = saturate(smooth + 1 - .96*(1-metal));
        float fresnel = pow(1-nv,4);
        float3 diffuse = DiffuseEnvironment.SampleLevel(EnvironmentSampler,EnvironmentUv(n),0).rgb;
        float3 specular = SpecularEnvironment.SampleLevel(EnvironmentSampler,EnvironmentUv(reflect(-v,n)),perceptualRoughness*6).rgb;
        float3 environmentSpecular = lerp(f0, grazing.xxx, fresnel) / (1+roughness*roughness);
        ambient += ((LightmapEnabled || AmbientProbeEnabled > .5 ? 0 : diffuse * diffuseBase) + specular * environmentSpecular)
            * EnvironmentTint * EnvironmentIntensity;
    }
    return float4(max(direct + ambient * ao + emission, 0), base.a);
}

#include "SurfaceEffects.hlsl"
