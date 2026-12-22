// Opaque surface attributes and indirect lighting. Direct lighting is evaluated in screen space.
#include "Lit.hlsl"
struct GBufferOutput
{
    float4 base : SV_Target0;
    float4 normalSmooth : SV_Target1;
    float4 indirectMetal : SV_Target2;
    float pixelDepth : SV_Target3;
};
GBufferOutput EncodeSurface(PixelInput input,bool frontFace)
{
    Surface s=ReadSurface(input,frontFace);
    GBufferOutput o;
    o.base=s.base;
    o.pixelDepth=input.position.z;
    o.normalSmooth=float4(s.normal,s.smooth);
    float3 indirect=(MaterialFlags & 8) ? s.base.rgb+s.emission
        : SurfaceIndirect(input,s,ViewDirection(input.worldPosition),1);
    o.indirectMetal=float4(indirect,s.metal);
    return o;
}
GBufferOutput PSGBuffer(PixelInput input,bool frontFace : SV_IsFrontFace)
{
    return EncodeSurface(input,frontFace);
}
struct GBufferTemporalOutput
{
    float4 base : SV_Target0;
    float4 normalSmooth : SV_Target1;
    float4 indirectMetal : SV_Target2;
    float pixelDepth : SV_Target3;
    float4 motion : SV_Target4;
};
GBufferTemporalOutput PSGBufferTemporal(PixelInput input,bool frontFace : SV_IsFrontFace)
{
    GBufferOutput g=EncodeSurface(input,frontFace);
    GBufferTemporalOutput o;
    o.base=g.base; o.normalSmooth=g.normalSmooth; o.indirectMetal=g.indirectMetal; o.pixelDepth=g.pixelDepth;
    o.motion=TemporalMotion(input);
    return o;
}
Texture2D<float4> GBase : register(t11);
Texture2D<float4> GNormal : register(t12);
Texture2D<float4> GIndirect : register(t13);
Texture2D<float> GDepth : register(t14);
Texture2DMS<float4> MSBase : register(t15);
Texture2DMS<float4> MSNormal : register(t16);
Texture2DMS<float4> MSIndirect : register(t17);
Texture2DMS<float> MSDepth : register(t18);
cbuffer DeferredView : register(b8) { row_major float4x4 InverseViewProjection; };
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
float4 ShadeGBuffer(float2 uv,float depth,float4 base,float4 normalSmooth,float4 indirectMetal)
{
    if(depth>=1) discard;
    float3 n=normalSmooth.xyz;
    if(dot(n,n)<.5) return float4(indirectMetal.rgb,base.a);
    float4 world=mul(float4(uv*float2(2,-2)+float2(-1,1),depth,1),InverseViewProjection);
    float3 position=world.xyz/world.w;
    float3 v=ViewDirection(position);
    float3 direct=SurfaceDirect(position,normalize(n),v,base.rgb,indirectMetal.a,normalSmooth.a,1);
    return float4(max(direct+indirectMetal.rgb,0),base.a);
}
float4 PSDeferred(Fullscreen input) : SV_Target
{
    int3 pixel=int3(int2(input.position.xy),0);
    return ShadeGBuffer(input.uv,GDepth.Load(pixel),GBase.Load(pixel),GNormal.Load(pixel),GIndirect.Load(pixel));
}
float4 PSDeferredMS(Fullscreen input,uint sample : SV_SampleIndex) : SV_Target
{
    int2 pixel=int2(input.position.xy);
    return ShadeGBuffer((float2(pixel)+.5)/TargetSize,MSDepth.Load(pixel,sample),MSBase.Load(pixel,sample),
        MSNormal.Load(pixel,sample),MSIndirect.Load(pixel,sample));
}
