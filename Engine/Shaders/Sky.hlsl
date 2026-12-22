// Equirectangular sky. +Z maps to the image center, +Y to the top.
#pragma pack_matrix(row_major)
cbuffer Sky : register(b0)
{
    row_major float4x4 InverseViewProjection;
    float3 Tint; float Exposure;
    float Rotation; float3 SkyPad;
};
Texture2D SkyMap : register(t0);
SamplerState SkySampler : register(s0);
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
float4 PSMain(Fullscreen input) : SV_Target
{
    float2 ndc = input.uv * float2(2,-2) + float2(-1,1);
    float4 nearH = mul(float4(ndc,0,1), InverseViewProjection);
    float4 farH = mul(float4(ndc,1,1), InverseViewProjection);
    float3 ray = normalize(farH.xyz * nearH.w - nearH.xyz * farH.w);
    float2 uv = float2(atan2(ray.x,ray.z) / 6.28318530718 + .5 + Rotation / 6.28318530718,
                       acos(clamp(ray.y,-1,1)) / 3.14159265359);
    float2 dx = ddx(uv), dy = ddy(uv);
    dx.x -= round(dx.x); dy.x -= round(dy.x);
    float3 color = SkyMap.SampleGrad(SkySampler,uv,dx,dy).rgb;
    return float4(max(color * Tint * exp2(Exposure),0),1);
}
