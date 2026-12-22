// World-space camera-facing billboards. Colors and texture samples are linear.
cbuffer ParticleFrame : register(b7)
{
    row_major float4x4 ViewProjection;
    float3 CameraRight; uint Textured;
    float3 CameraUp; float ParticlePad;
    float4 ClipPlane;
};
Texture2D ParticleImage : register(t0);
SamplerState LinearClamp : register(s0);
struct Instance
{
    float4 CenterRotation : POSITION0;
    float4 Size : TEXCOORD0;
    float4 Tint : COLOR0;
    float4 UvRect : TEXCOORD1;
};
struct Vertex
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float4 color : COLOR0;
    float clip : SV_ClipDistance0;
};
Vertex VSMain(Instance particle,uint id : SV_VertexID)
{
    const float2 corners[6] = {
        float2(0,0),float2(1,0),float2(0,1),
        float2(0,1),float2(1,0),float2(1,1)
    };
    float2 corner=corners[id];
    float2 p=float2(corner.x-.5,.5-corner.y)*particle.Size.xy;
    float s,c; sincos(particle.CenterRotation.w,s,c);
    float2 rotated=float2(p.x*c-p.y*s,p.x*s+p.y*c);
    float3 world=particle.CenterRotation.xyz+CameraRight*rotated.x+CameraUp*rotated.y;
    Vertex o;
    o.position=mul(float4(world,1),ViewProjection);
    o.uv=particle.UvRect.xy+corner*particle.UvRect.zw;
    o.color=particle.Tint;
    o.clip=dot(float4(world,1),ClipPlane);
    return o;
}
float4 PSMain(Vertex input) : SV_Target
{
    float4 sampleColor=Textured ? ParticleImage.Sample(LinearClamp,input.uv) : float4(1,1,1,1);
    return sampleColor*input.color;
}

float4 PSReactive(Vertex input) : SV_Target
{
    clip(PSMain(input).a-.01);
    return float4(0,0,0,-1);
}
