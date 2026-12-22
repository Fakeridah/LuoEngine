// FidelityFX FSR 1 EASU and RCAS, using the MIT-licensed AMD headers beside this file.
// Source color is linear through its sRGB view. EASU operates in gamma 2.0 space.
#define A_GPU 1
#define A_HLSL 1
#define FSR_EASU_F 1
#define FSR_RCAS_F 1
#include "ffx_a.hlsl"
#include "ffx_fsr1.hlsl"

Texture2D<float4> Source : register(t0);
SamplerState LinearClamp : register(s0);
cbuffer Upscale : register(b0)
{
    float2 InputSize;
    float2 OutputSize;
};
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };

float4 FsrEasuRF(float2 p) { return sqrt(saturate(Source.GatherRed(LinearClamp,p))); }
float4 FsrEasuGF(float2 p) { return sqrt(saturate(Source.GatherGreen(LinearClamp,p))); }
float4 FsrEasuBF(float2 p) { return sqrt(saturate(Source.GatherBlue(LinearClamp,p))); }
void FsrEasuProcessInput(inout float4 r,inout float4 g,inout float4 b) {}
float4 FsrRcasLoadF(int2 p)
{
    return Source.Load(int3(clamp(p,int2(0,0),int2(OutputSize)-1),0));
}
void FsrRcasInputF(inout float r,inout float g,inout float b) {}

float4 PSEasu(Fullscreen input) : SV_Target
{
    float2 ratio=InputSize/OutputSize, rcp=1.0/InputSize;
    uint4 c0=asuint(float4(ratio,0.5*ratio-0.5));
    uint4 c1=asuint(float4(rcp.x,rcp.y,rcp.x,-rcp.y));
    uint4 c2=asuint(float4(-rcp.x,2*rcp.y,rcp.x,2*rcp.y));
    uint4 c3=asuint(float4(0,4*rcp.y,0,0));
    float3 color;
    FsrEasuF(color,uint2(input.position.xy),c0,c1,c2,c3);
    float alpha=Source.SampleLevel(LinearClamp,input.uv,0).a;
    return float4(color*color,alpha);
}
float4 PSRcas(Fullscreen input) : SV_Target
{
    float3 color;
    // URP's default sharpness is 0.2 stops.
    FsrRcasF(color.r,color.g,color.b,uint2(input.position.xy),uint4(asuint(0.87055056f),0,0,0));
    return float4(color,Source.Load(int3(int2(input.position.xy),0)).a);
}
