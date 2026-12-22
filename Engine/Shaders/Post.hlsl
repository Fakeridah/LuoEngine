#pragma pack_matrix(row_major)
cbuffer Post : register(b0)
{
    float2 Texel; float Exposure; float BloomIntensity;
    float BloomThreshold; float Vignette; int ToneMapping; int Dithering;
    int FxaaEnabled; uint2 NoiseOffset; int PostPad;
};
Texture2D Scene : register(t0);
Texture2D Bloom : register(t1);
Texture2D<float> BlueNoise : register(t2);
SamplerState LinearClamp : register(s0);
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Fullscreen VSFull(uint id : SV_VertexID)
{
    Fullscreen o;
    o.uv = float2((id << 1) & 2, id & 2);
    o.position = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}
// The source and destination use sRGB views, so sampling interpolates in linear light.
float4 PSUpscale(Fullscreen input) : SV_Target
{
    return Scene.Sample(LinearClamp,input.uv);
}
// Dither in sRGB code values before the render target's sRGB conversion.
float ToSrgb(float x)
{
    return x <= .0031308 ? 12.92*x : 1.055*pow(max(x,0),1.0/2.4)-.055;
}
float FromSrgb(float x)
{
    return x <= .04045 ? x/12.92 : pow(max((x+.055)/1.055,0),2.4);
}
float3 DitherColor(float3 color, float2 pixel)
{
    if (Dithering == 0) return color;
    uint2 coord = (uint2(pixel) + NoiseOffset) & 63u;
    float n = BlueNoise.Load(int3(coord,0))*2-1;
    n = sign(n)*(1-sqrt(max(0,1-abs(n))))/255;
    float3 encoded = float3(ToSrgb(color.r),ToSrgb(color.g),ToSrgb(color.b)) + n;
    return float3(FromSrgb(encoded.r),FromSrgb(encoded.g),FromSrgb(encoded.b));
}
// Two successive 2x passes preserve small bright regions during downsampling.
float4 PSDownsample(Fullscreen input) : SV_Target
{
    float2 d = Texel * .5;
    return (Scene.Sample(LinearClamp, input.uv + float2(d.x, d.y)) +
            Scene.Sample(LinearClamp, input.uv + float2(-d.x, d.y)) +
            Scene.Sample(LinearClamp, input.uv + float2(d.x, -d.y)) +
            Scene.Sample(LinearClamp, input.uv - d)) * .25;
}
float4 PSExtract(Fullscreen input) : SV_Target
{
    float4 c = Scene.Sample(LinearClamp, input.uv);
    return max(c * lerp(1, c.a, .5) - BloomThreshold, 0);
}
// Separable weights and sample distances from the LUO bloom filter.
float3 Blur(float2 uv, float2 offset)
{
    const float weights[4] = { .15, .11, .075, .0525 };
    const float distances[4] = { 1, 2, 3, 6.5 };
    float3 c = Scene.Sample(LinearClamp, uv).rgb * .225;
    [unroll] for (int i = 0; i < 4; ++i)
    {
        float2 d = offset * distances[i];
        c += (Scene.Sample(LinearClamp, uv + d).rgb + Scene.Sample(LinearClamp, uv - d).rgb) * weights[i];
    }
    return c;
}
float4 PSBlurH(Fullscreen input) : SV_Target { return float4(Blur(input.uv, float2(Texel.x, 0)), 1); }
float4 PSBlurV(Fullscreen input) : SV_Target { return float4(Blur(input.uv, float2(0, Texel.y)), 1); }
float4 PSComposite(Fullscreen input) : SV_Target
{
    float4 scene = Scene.Sample(LinearClamp, input.uv);
    float3 c = max(scene.rgb + Bloom.Sample(LinearClamp, input.uv).rgb * BloomIntensity, 0);
    c *= exp2(Exposure);
    if (ToneMapping == 1)
        c = saturate((c * (2.51 * c + .03)) / (c * (2.43 * c + .59) + .14));
    float edge = smoothstep(.25, 1, length(input.uv - .5) * 1.41421356);
    c *= 1 - saturate(Vignette) * edge;
    if (FxaaEnabled == 0) c = DitherColor(c,input.position.xy);
    return float4(c, scene.a);
}

// URP Gaussian bloom uses a max-channel soft knee, a half-size prefilter,
// separable downsampling and bilinear upsampling. Source alpha is ignored.
float4 PSUrpPrefilter(Fullscreen input) : SV_Target
{
    float3 c = min(Scene.Sample(LinearClamp, input.uv).rgb, 65472.0);
    float brightness = max(c.r, max(c.g, c.b));
    float knee = BloomThreshold * .5;
    float soft = clamp(brightness - BloomThreshold + knee, 0, 2*knee);
    soft = soft*soft / (4*knee + .0001);
    c *= max(brightness - BloomThreshold, soft) / max(brightness, .0001);
    return float4(max(c, 0), 1);
}
float4 PSUrpHorizontal(Fullscreen input) : SV_Target
{
    float2 d = float2(Texel.x*2, 0);
    float3 c = Scene.Sample(LinearClamp, input.uv).rgb * .22702703;
    const float weights[4] = { .19459459, .12162162, .05405405, .01621622 };
    [unroll] for (int i=0; i<4; ++i)
        c += (Scene.Sample(LinearClamp,input.uv+d*(i+1)).rgb +
              Scene.Sample(LinearClamp,input.uv-d*(i+1)).rgb) * weights[i];
    return float4(c, 1);
}
float4 PSUrpVertical(Fullscreen input) : SV_Target
{
    float2 d = float2(0, Texel.y);
    float3 c = Scene.Sample(LinearClamp,input.uv).rgb * .22702703;
    c += (Scene.Sample(LinearClamp,input.uv+d*1.38461538).rgb +
          Scene.Sample(LinearClamp,input.uv-d*1.38461538).rgb) * .31621622;
    c += (Scene.Sample(LinearClamp,input.uv+d*3.23076923).rgb +
          Scene.Sample(LinearClamp,input.uv-d*3.23076923).rgb) * .07027027;
    return float4(c, 1);
}
float4 PSUrpUpsample(Fullscreen input) : SV_Target
{
    float3 high = Scene.Sample(LinearClamp,input.uv).rgb;
    float3 low = Bloom.Sample(LinearClamp,input.uv).rgb;
    return float4(lerp(high,low,.68), 1); // URP default scatter 0.7
}

// FXAA quality filtering, based on Timothy Lottes' FXAA 3.11 algorithm.
// Thresholds and search distances match the URP preset used by the source camera.
float FxaaLuma(float2 uv)
{
    return dot(Scene.SampleLevel(LinearClamp, uv, 0).rgb, float3(.299, .587, .114));
}
float FxaaSearch(float2 origin, float2 stepUV, float average, float limit, out float delta)
{
    const float distances[4] = { 1, 2.5, 4.5, 8.5 };
    delta = 0;
    [unroll] for (int i=0; i<4; ++i)
    {
        delta = FxaaLuma(origin + stepUV * distances[i]) - average;
        if (abs(delta) >= limit) return distances[i];
    }
    return 20.5;
}
float4 PSFxaa(Fullscreen input) : SV_Target
{
    float2 uv = input.uv;
    float4 color = Scene.SampleLevel(LinearClamp, uv, 0);
    float m = dot(color.rgb, float3(.299, .587, .114));
    float n = FxaaLuma(uv - float2(0,Texel.y));
    float s = FxaaLuma(uv + float2(0,Texel.y));
    float w = FxaaLuma(uv - float2(Texel.x,0));
    float e = FxaaLuma(uv + float2(Texel.x,0));
    float high = max(m,max(max(n,s),max(w,e)));
    float low = min(m,min(min(n,s),min(w,e)));
    float range = high-low;
    if (range < max(.03,high*.15)) return float4(DitherColor(color.rgb,input.position.xy),color.a);
    float nw = FxaaLuma(uv-Texel);
    float ne = FxaaLuma(uv+float2(Texel.x,-Texel.y));
    float sw = FxaaLuma(uv+float2(-Texel.x,Texel.y));
    float se = FxaaLuma(uv+Texel);
    float horizontal = abs(n+s-2*m)*2 + abs(ne+se-2*e) + abs(nw+sw-2*w);
    float vertical = abs(w+e-2*m)*2 + abs(nw+ne-2*n) + abs(sw+se-2*s);
    bool alongX = horizontal >= vertical;
    float negative = alongX ? n : w;
    float positive = alongX ? s : e;
    bool useNegative = abs(negative-m) >= abs(positive-m);
    float neighbour = useNegative ? negative : positive;
    float gradient = abs(neighbour-m);
    float2 normal = alongX ? float2(0,Texel.y) : float2(Texel.x,0);
    normal *= useNegative ? -1 : 1;
    float2 tangent = alongX ? float2(Texel.x,0) : float2(0,Texel.y);
    float2 edgeOrigin = uv + normal*.5;
    float average = (m+neighbour)*.5;
    float deltaN, deltaP;
    float distanceN = FxaaSearch(edgeOrigin,-tangent,average,gradient*.25,deltaN);
    float distanceP = FxaaSearch(edgeOrigin, tangent,average,gradient*.25,deltaP);
    float delta = distanceN < distanceP ? deltaN : deltaP;
    bool valid = (delta < 0) != (m < average);
    float edgeOffset = valid ? .5-min(distanceN,distanceP)/(distanceN+distanceP) : 0;
    float neighbourMean = (2*(n+s+w+e)+nw+ne+sw+se)/12;
    float sub = saturate(abs(neighbourMean-m)/range);
    sub = sub*sub*(3-2*sub);
    float offset = max(edgeOffset,sub*sub*.65);
    float3 filtered = Scene.SampleLevel(LinearClamp,uv+normal*offset,0).rgb;
    return float4(DitherColor(filtered,input.position.xy),color.a);
}

float4 PSDitherOnly(Fullscreen input) : SV_Target
{
    float4 c=Scene.Sample(LinearClamp,input.uv);
    return float4(DitherColor(c.rgb,input.position.xy),c.a);
}
