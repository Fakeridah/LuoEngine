// SMAA 1x, high preset. The upstream reference shader is MIT licensed.
#define SMAA_CUSTOM_SL 1
#define SMAA_PRESET_HIGH 1
#define SMAA_RT_METRICS Metrics
#define SMAATexture2D(tex) Texture2D tex
#define SMAATexturePass2D(tex) tex
#define SMAASampleLevelZero(tex, coord) tex.SampleLevel(LinearClamp, coord, 0)
#define SMAASampleLevelZeroPoint(tex, coord) tex.SampleLevel(PointClamp, coord, 0)
#define SMAASampleLevelZeroOffset(tex, coord, offset) tex.SampleLevel(LinearClamp, coord, 0, offset)
#define SMAASample(tex, coord) tex.Sample(LinearClamp, coord)
#define SMAASamplePoint(tex, coord) tex.Sample(PointClamp, coord)
#define SMAASampleOffset(tex, coord, offset) tex.Sample(LinearClamp, coord, offset)
#define SMAA_FLATTEN [flatten]
#define SMAA_BRANCH [branch]
#define SMAATexture2DMS2(tex) Texture2DMS<float4, 2> tex
#define SMAALoad(tex, pos, sample) tex.Load(pos, sample)

cbuffer Smaa : register(b0) { float4 Metrics; };
Texture2D Color : register(t0);
Texture2D Edges : register(t1);
Texture2D Area : register(t2);
Texture2D Search : register(t3);
Texture2D Weights : register(t4);
SamplerState LinearClamp : register(s0);
SamplerState PointClamp : register(s1);
#include "SMAA.hlsl"
struct SmaaFullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };

float3 EncodeSrgb(float3 c)
{
    c=max(c,0);
    return float3(c.r<=.0031308 ? 12.92*c.r : 1.055*pow(c.r,1.0/2.4)-.055,
                  c.g<=.0031308 ? 12.92*c.g : 1.055*pow(c.g,1.0/2.4)-.055,
                  c.b<=.0031308 ? 12.92*c.b : 1.055*pow(c.b,1.0/2.4)-.055);
}
// Edge detection uses perceptual color. Blending uses the original linear color.
float4 PSGamma(SmaaFullscreen input) : SV_Target
{
    float2 uv=input.uv;
    return float4(saturate(EncodeSrgb(Color.SampleLevel(LinearClamp,uv,0).rgb)),1);
}
float4 PSEdges(SmaaFullscreen input) : SV_Target
{
    float2 uv=input.uv;
    float4 offsets[3]; SMAAEdgeDetectionVS(uv,offsets);
    return float4(SMAAColorEdgeDetectionPS(uv,offsets,Color),0,0);
}
float4 PSWeights(SmaaFullscreen input) : SV_Target
{
    float2 uv=input.uv;
    float2 pixel; float4 offsets[3];
    SMAABlendingWeightCalculationVS(uv,pixel,offsets);
    return SMAABlendingWeightCalculationPS(uv,pixel,offsets,Edges,Area,Search,0);
}
float4 PSNeighborhood(SmaaFullscreen input) : SV_Target
{
    float2 uv=input.uv;
    float4 offset; SMAANeighborhoodBlendingVS(uv,offset);
    return SMAANeighborhoodBlendingPS(uv,offset,Color,Weights);
}
