// Portable versions of the two unlit surface shaders used by the Test1 scene.
// Source locations and limitations are recorded in Tests/Rendering/SurfaceEffects/README.md.
cbuffer SurfaceEffect : register(b6)
{
    float4 SurfaceUvScaleOffset;
    float SurfaceTime; int SurfaceKind; float2 SurfacePad;
};
float3 SurfaceMod289(float3 x) { return x - floor(x / 289.0) * 289.0; }
float2 SurfaceMod289(float2 x) { return x - floor(x / 289.0) * 289.0; }
float3 SurfacePermute(float3 x) { return SurfaceMod289(x*x*34.0+x); }
float SurfaceSimplex(float2 v)
{
    float2 i = floor((v.x+v.y)*.36602540378443+v);
    float2 x0 = (i.x+i.y)*.211324865405187+v-i;
    float s = step(x0.x,x0.y);
    float2 j = float2(1.0-s,s);
    float2 x1 = x0-j+.211324865405187, x3 = x0-.577350269189626;
    i = SurfaceMod289(i);
    float3 p = SurfacePermute(SurfacePermute(i.y+float3(0,j.y,1))+i.x+float3(0,j.x,1));
    float3 m = max(.5-float3(dot(x0,x0),dot(x1,x1),dot(x3,x3)),0);
    float3 x = frac(p*.024390243902439)*2-1;
    float3 h = abs(x)-.5, a0 = x-floor(x+.5);
    return .5+65*dot(pow(m,4)*(-.85373472095314*(a0*a0+h*h)+1.79284291400159),
        a0*float3(x0.x,x1.x,x3.x)+h*float3(x0.y,x1.y,x3.y));
}
float SurfaceRandom(float2 p)
{
    float t = floor(SurfaceTime*20)/10;
    return frac(sin(dot(p,float2(t*12.9898,t*78.233)))*43758.5453);
}
float SurfaceNoise(float2 uv)
{
    float2 lv=frac(uv), id=floor(uv);
    float n1=SurfaceRandom(id), n2=SurfaceRandom(id+float2(1,0));
    float n3=SurfaceRandom(id+float2(0,1)), n4=SurfaceRandom(id+float2(1,1));
    float2 u=smoothstep(0.0,3.0,lv);
    return lerp(lerp(n1,n2,u.x),lerp(n3,n4,u.x),u.y);
}
float SurfaceFbm(float2 uv,int count)
{
    float val=0, amp=.5;
    [loop] for (int i=0;i<count;++i) { val+=amp*SurfaceNoise(uv); amp*=.5; uv*=4; }
    return val;
}
float4 SurfaceSample(float2 unityUv)
{
    if (!(TextureFlags & HasBase)) return 1.0.xxxx;
    return BaseMap.Sample(MaterialSampler,float2(unityUv.x,1-unityUv.y));
}
float4 PSSurfaceEffect(PixelInput input) : SV_Target
{
    float2 uv=float2(input.uv.x,1-input.uv.y)*SurfaceUvScaleOffset.xy+SurfaceUvScaleOffset.zw;
    if (SurfaceKind == 1)
    {
        uv=uv/1.1+.05;
        float t=SurfaceTime*.8, s=smoothstep(.5,1,uv.x);
        uv.y+=s*sin(t+uv.x*5)*.05;
        uv.x+=s*SurfaceSimplex(uv*(4.3*(s/3.7+1.2))-float2(t*1.2,0));
        return SurfaceSample(uv);
    }
    float2 a=float2(uv.x*(TargetSize.x/TargetSize.y),uv.y);
    float2 uv2=float2(a.x/TargetSize.x,exp(a.y)), id=floor(uv*8);
    float shift=.2*pow(SurfaceFbm(uv2,(int)(SurfaceRandom(id)*6)),10);
    shift=smoothstep(.00001,.2,shift);
    float randomShift=SurfaceRandom(id)*shift;
    float3 color=SurfaceSample(float2(uv.x-shift,uv.y)).rgb*(1-shift)+randomShift;
    return float4(color,1);
}
