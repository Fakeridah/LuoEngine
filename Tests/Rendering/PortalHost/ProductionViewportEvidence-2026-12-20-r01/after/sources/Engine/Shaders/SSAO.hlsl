#pragma pack_matrix(row_major)
cbuffer AmbientOcclusion : register(b0)
{
    row_major float4x4 ViewProjection;
    row_major float4x4 InverseViewProjection;
    float3 CameraPosition; float Radius;
    float Intensity; float Bias; uint SampleCount; float AoPad;
    float2 Texel; float2 Direction;
};
Texture2D<float> SceneDepth : register(t0);
Texture2D<float4> SceneNormals : register(t1);
Texture2D<float> OcclusionSource : register(t2);
Texture2DMS<float> MultisampleDepth : register(t3);
struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };

float3 WorldAt(float2 uv, float depth)
{
    float2 ndc = uv * float2(2, -2) + float2(-1, 1);
    float4 p = mul(float4(ndc, depth, 1), InverseViewProjection);
    return p.xyz / p.w;
}
float Noise(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(.06711056, .00583715))));
}
float PSOcclusion(Fullscreen input) : SV_Target
{
    int2 pixel = int2(input.position.xy);
    float depth = SceneDepth.Load(int3(pixel, 0));
    if (depth >= 1) return 1;
    float3 p = WorldAt(input.uv, depth);
    uint width, height; SceneDepth.GetDimensions(width, height);
    float3 n = normalize(SceneNormals.Load(int3(pixel, 0)).xyz);
    float3 helper = abs(n.y) < .9 ? float3(0,1,0) : float3(1,0,0);
    float3 tangent = normalize(cross(helper, n)), bitangent = cross(n, tangent);
    float rotation = Noise(input.position.xy) * 6.283185307;
    float occlusion = 0, count = 0;
    [loop] for (uint i = 0; i < SampleCount; ++i)
    {
        float u = (i + .5) / SampleCount;
        float phi = i * 2.39996323 + rotation;
        float ring = sqrt(saturate(1 - u * u));
        float scale = lerp(.25, 1, frac((i + 1) * .61803399));
        float3 direction = tangent * (cos(phi) * ring) + bitangent * (sin(phi) * ring) + n * u;
        float3 samplePosition = p + direction * (Radius * scale);
        float4 projected = mul(float4(samplePosition, 1), ViewProjection);
        if (projected.w <= 0) continue;
        float2 uv = projected.xy / projected.w * float2(.5, -.5) + .5;
        if (any(uv < 0) || any(uv >= 1)) continue;
        int2 q = clamp(int2(uv / Texel), int2(0,0), int2(width-1,height-1));
        float otherDepth = SceneDepth.Load(int3(q, 0));
        ++count;
        if (otherDepth >= 1) continue;
        float3 other = WorldAt((float2(q) + .5) * Texel, otherDepth);
        float3 delta = other - p;
        float distance = length(delta);
        float rise = dot(n, delta);
        float3 projectionW = float3(ViewProjection[0][3], ViewProjection[1][3], ViewProjection[2][3]);
        float3 depthAxis = normalize(float3(ViewProjection[0][2], ViewProjection[1][2], ViewProjection[2][2]));
        bool inFront = dot(projectionW, projectionW) < 1e-8
            ? dot(other - CameraPosition, depthAxis) + Bias < dot(samplePosition - CameraPosition, depthAxis)
            : length(other - CameraPosition) + Bias < length(samplePosition - CameraPosition);
        if (inFront && rise > Bias && distance < Radius)
            occlusion += (1 - smoothstep(Radius * .2, Radius, distance)) *
                         smoothstep(Bias, Bias * 2 + 1e-5, rise);
    }
    return saturate(1 - Intensity * occlusion / max(count, 1));
}
float PSBlur(Fullscreen input) : SV_Target
{
    int2 pixel = int2(input.position.xy);
    uint width, height; SceneDepth.GetDimensions(width, height);
    float depth = SceneDepth.Load(int3(pixel, 0));
    if (depth >= 1) return 1;
    float3 p = WorldAt(input.uv, depth);
    float3 n = normalize(SceneNormals.Load(int3(pixel, 0)).xyz);
    float sum = 0, weights = 0;
    const float kernel[5] = { 1, 4, 6, 4, 1 };
    [unroll] for (int i = -2; i <= 2; ++i)
    {
        int2 q = clamp(pixel + int2(Direction) * i, int2(0,0), int2(width-1,height-1));
        float d = SceneDepth.Load(int3(q, 0));
        if (d >= 1) continue;
        float3 other = WorldAt((float2(q) + .5) * Texel, d);
        float3 normal = normalize(SceneNormals.Load(int3(q, 0)).xyz);
        float weight = kernel[i+2] * exp(-length(other-p) / max(Radius * .2, 1e-5)) *
                       pow(saturate(dot(n,normal)), 8);
        sum += OcclusionSource.Load(int3(q,0)) * weight; weights += weight;
    }
    return sum / max(weights, 1e-5);
}
float PSResolveDepth(Fullscreen input) : SV_Depth
{
    uint width, height, samples; MultisampleDepth.GetDimensions(width, height, samples);
    float depth = 1;
    [loop] for (uint i = 0; i < samples; ++i)
        depth = min(depth, MultisampleDepth.Load(int2(input.position.xy), i));
    return depth;
}
