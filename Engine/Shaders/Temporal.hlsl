// Temporal reconstruction operates on linear, post-composited color before dithering.
#pragma pack_matrix(row_major)
cbuffer TemporalResolve : register(b0)
{
    row_major float4x4 InverseCurrentViewProjection;
    row_major float4x4 PreviousViewProjection;
    float2 InvSize; float HistoryValid; float HistoryWeight;
    float RejectBackground; float SkyEnabled; float2 TemporalPadding;
    float4 JitterUv; // Current and previous jitter in input UV units.
};
Texture2D<float4> CurrentColor : register(t0);
Texture2D<float4> PreviousColor : register(t1);
Texture2D<float4> Motion : register(t2);
Texture2D<float> CurrentDepth : register(t3);
Texture2D<float> PreviousDepth : register(t4);
SamplerState LinearClamp : register(s0);
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
float3 ToYCoCg(float3 c) { return float3(dot(c,float3(.25,.5,.25)),(c.r-c.b)*.5,(-c.r+2*c.g-c.b)*.25); }
float3 FromYCoCg(float3 c) { return float3(c.x+c.y-c.z,c.x+c.z,c.x-c.y-c.z); }
int2 InputSize() { return int2(round(1/InvSize)); }
int2 InputPixel(float2 uv) { return clamp(int2(uv*InputSize()),int2(0,0),InputSize()-1); }
float PSDepth(Fullscreen input) : SV_Target
{
    return CurrentDepth.Load(int3(int2(input.position.xy),0));
}
float PSUpscaleDepth(Fullscreen input) : SV_Target
{
    uint w,h; CurrentDepth.GetDimensions(w,h);
    int2 pixel=clamp(int2((input.uv+JitterUv.xy)*float2(w,h)),int2(0,0),int2(w,h)-1);
    return CurrentDepth.Load(int3(pixel,0));
}
float4 CubicWeights(float t)
{
    float t2=t*t, t3=t2*t;
    return float4(-.5*t+t2-.5*t3,1-2.5*t2+1.5*t3,.5*t+2*t2-1.5*t3,-.5*t2+.5*t3);
}
float4 Reconstruct(float2 uv)
{
    float2 p=uv*InputSize()-.5;
    int2 base=int2(floor(p)); float2 f=frac(p);
    float4 wx=CubicWeights(f.x), wy=CubicWeights(f.y);
    float4 value=0, low=1e20, high=-1e20;
    [unroll] for(int y=0;y<4;y++) [unroll] for(int x=0;x<4;x++)
    {
        int2 pixel=clamp(base+int2(x-1,y-1),int2(0,0),InputSize()-1);
        float4 c=CurrentColor.Load(int3(pixel,0));
        value+=c*wx[x]*wy[y]; low=min(low,c); high=max(high,c);
    }
    return clamp(value,low,high);
}
float4 ResolveTemporal(Fullscreen input,bool upscale)
{
    float2 sampleUv=upscale ? input.uv+JitterUv.xy : input.uv;
    int2 pixel=upscale ? InputPixel(sampleUv) : int2(input.position.xy);
    float4 current=upscale ? Reconstruct(sampleUv) : CurrentColor.Load(int3(pixel,0));
    if(HistoryValid<.5 || any(sampleUv<0) || any(sampleUv>1)) return current;
    float depth=CurrentDepth.Load(int3(pixel,0));
    float4 motion=Motion.Load(int3(pixel,0));
    float2 previousUv;
    float expectedDepth;
    if(motion.w>.999)
    {
        previousUv=sampleUv+motion.xy-(upscale ? JitterUv.zw : float2(0,0));
        expectedDepth=motion.z;
    }
    else if(abs(motion.w)<1e-5 && depth>=.999999)
    {
        // Camera backgrounds and changed skies can vary independently of the view.
        if(RejectBackground>.5) return current;
        float2 ndc=sampleUv*float2(2,-2)+float2(-1,1);
        if(SkyEnabled>.5)
        {
            // The sky is at infinity. Reproject its direction to remove translation.
            float4 nearH=mul(float4(ndc,0,1),InverseCurrentViewProjection);
            float4 farH=mul(float4(ndc,1,1),InverseCurrentViewProjection);
            float3 direction=farH.xyz*nearH.w-nearH.xyz*farH.w;
            float4 old=mul(float4(direction,0),PreviousViewProjection);
            if(old.w<=1e-6) return current;
            previousUv=(old.xy/old.w)*float2(.5,-.5)+.5-(upscale ? JitterUv.zw : float2(0,0));
            expectedDepth=1;
        }
        else
        {
            float4 world=mul(float4(ndc,1,1),InverseCurrentViewProjection);
            if(abs(world.w)<1e-8) return current;
            world/=world.w;
            float4 old=mul(world,PreviousViewProjection);
            if(old.w<=1e-6) return current;
            float3 p=old.xyz/old.w;
            previousUv=p.xy*float2(.5,-.5)+.5-(upscale ? JitterUv.zw : float2(0,0));
            expectedDepth=p.z;
        }
    }
    else return current;
    if(any(previousUv<0) || any(previousUv>1) || expectedDepth<0 || expectedDepth>1.00001) return current;
    uint ow,oh; PreviousDepth.GetDimensions(ow,oh);
    int2 oldPixel=clamp(int2(previousUv*float2(ow,oh)),int2(0,0),int2(ow,oh)-1);
    float oldDepth=PreviousDepth.Load(int3(oldPixel,0));
    if(abs(oldDepth-expectedDepth)>max(.0002,.002*abs(expectedDepth))) return current;
    float3 low=ToYCoCg(current.rgb), high=low;
    [unroll] for(int y=-1;y<=1;y++) [unroll] for(int x=-1;x<=1;x++)
    {
        float3 c=ToYCoCg(CurrentColor.Load(int3(clamp(pixel+int2(x,y),int2(0,0),InputSize()-1),0)).rgb);
        low=min(low,c); high=max(high,c);
    }
    float4 old=PreviousColor.SampleLevel(LinearClamp,previousUv,0);
    float3 clipped=clamp(ToYCoCg(old.rgb),low,high);
    float speed=length((previousUv-input.uv)/InvSize);
    float weight=HistoryWeight*lerp(1,.5,saturate(speed/32));
    return float4(lerp(current.rgb,FromYCoCg(clipped),weight),current.a);
}
float4 PSResolve(Fullscreen input) : SV_Target { return ResolveTemporal(input,false); }
float4 PSUpscale(Fullscreen input) : SV_Target { return ResolveTemporal(input,true); }
