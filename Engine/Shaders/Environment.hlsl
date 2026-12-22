// Equirectangular environment convolution. Diffuse stores cosine-weighted radiance / pi.
static const float Pi = 3.14159265359;
Texture2D<float4> Source : register(t0);
SamplerState SourceSampler : register(s0);
cbuffer Build : register(b0) { float Roughness; float3 BuildPad; };
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
float3 Direction(float2 uv)
{
    float phi = (uv.x-.5)*2*Pi, theta = uv.y*Pi;
    return float3(sin(phi)*sin(theta),cos(theta),cos(phi)*sin(theta));
}
float2 DirectionUv(float3 d)
{
    return float2(atan2(d.x,d.z)/(2*Pi)+.5,acos(clamp(d.y,-1,1))/Pi);
}
float2 Hammersley(uint i)
{
    return float2((i+.5)/128.0, float(reversebits(i))*2.3283064365386963e-10);
}
float3 ToWorld(float3 local, float3 n)
{
    float3 up = abs(n.y)<.999 ? float3(0,1,0) : float3(1,0,0);
    float3 t = normalize(cross(up,n)), b = cross(n,t);
    return normalize(t*local.x+b*local.y+n*local.z);
}
float SourceLod(float pdf)
{
    uint w,h,levels; Source.GetDimensions(0,w,h,levels);
    float texel = 4*Pi/max(float(w)*float(h),1);
    float sampleArea = 1/(128*max(pdf,1e-6));
    return clamp(.5*log2(sampleArea/texel),0,float(levels-1));
}
float4 PSDiffuse(Fullscreen input) : SV_Target
{
    float3 n = Direction(input.uv), sum = 0;
    [loop] for (uint i=0;i<128;++i)
    {
        float2 xi = Hammersley(i);
        float r = sqrt(xi.x), phi = 2*Pi*xi.y, z = sqrt(1-xi.x);
        float3 l = ToWorld(float3(r*cos(phi),r*sin(phi),z),n);
        sum += Source.SampleLevel(SourceSampler,DirectionUv(l),SourceLod(z/Pi)).rgb / 128;
    }
    return float4(sum,1);
}
float4 PSSpecular(Fullscreen input) : SV_Target
{
    float3 n = Direction(input.uv);
    if (Roughness < .001) return float4(Source.SampleLevel(SourceSampler,DirectionUv(n),0).rgb,1);
    float perceptual = (1.7-sqrt(max(0,2.89-2.8*Roughness)))/1.4; float a = perceptual*perceptual, a2 = a*a;
    float3 sum = 0; float weight = 0;
    [loop] for (uint i=0;i<128;++i)
    {
        float2 xi = Hammersley(i);
        float phi = 2*Pi*xi.x;
        float cosTheta = sqrt((1-xi.y)/(1+(a2-1)*xi.y));
        float sinTheta = sqrt(max(1-cosTheta*cosTheta,0));
        float3 h = ToWorld(float3(cos(phi)*sinTheta,sin(phi)*sinTheta,cosTheta),n);
        float3 l = normalize(2*dot(n,h)*h-n);
        float nl = saturate(dot(n,l));
        if (nl > 0)
        {
            float nh = saturate(dot(n,h));
            float d = nh*nh*(a2-1)+1;
            float distribution = a2 / max(Pi*d*d,1e-7);
            float pdf = distribution*.25;
            sum += Source.SampleLevel(SourceSampler,DirectionUv(l),SourceLod(pdf)).rgb*nl;
            weight += nl;
        }
    }
    return float4(sum/max(weight,1e-5),1);
}
