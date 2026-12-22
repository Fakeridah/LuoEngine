#pragma pack_matrix(row_major)
cbuffer Decal : register(b0)
{
    row_major float4x4 InverseViewProjection;
    row_major float4x4 WorldToLocal;
    float4 Color;
    uint HasTexture; float3 DecalPad;
};
Texture2D<float> SceneDepth : register(t0);
Texture2D DecalTexture : register(t1);
SamplerState LinearClamp : register(s0);
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Fullscreen VSFull(uint id : SV_VertexID)
{
    Fullscreen o;
    o.uv = float2((id << 1) & 2, id & 2);
    o.position = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}
float4 PSDecal(Fullscreen input) : SV_Target
{
    float depth = SceneDepth.Load(int3(int2(input.position.xy), 0));
    if (depth >= 1) discard;
    float2 ndc = input.uv * float2(2, -2) + float2(-1, 1);
    float4 world = mul(float4(ndc, depth, 1), InverseViewProjection);
    if (abs(world.w) < 1e-8) discard;
    world /= world.w;
    float3 local = mul(world, WorldToLocal).xyz;
    if (any(abs(local) > .5)) discard;
    float2 uv = float2(local.x + .5, .5 - local.y);
    return Color * (HasTexture ? DecalTexture.Sample(LinearClamp, uv) : 1.0.xxxx);
}

float4 PSReactive(Fullscreen input) : SV_Target
{
    clip(PSDecal(input).a-.01);
    return float4(0,0,0,-1);
}
