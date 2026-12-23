// Hierarchical Z occlusion. Depth uses D3D 0 near / 1 far, so HiZ stores the furthest sample.
#pragma pack_matrix(row_major)

cbuffer Occlusion : register(b0)
{
    row_major float4x4 ViewProjection;
    uint Count; uint MipCount; uint Width; uint Height;
    float DepthBias; float3 OcclusionPad;
};

Texture2D<float> SourceDepth : register(t0);
Texture2D<float> HiZ : register(t1);
struct OcclusionItem { float3 Min; float MinPad; float3 Max; float MaxPad; };
StructuredBuffer<OcclusionItem> Items : register(t2);
RWStructuredBuffer<uint> Visible : register(u0);

struct Fullscreen { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Fullscreen VSFull(uint id : SV_VertexID)
{
    Fullscreen o;
    o.uv = float2((id << 1) & 2, id & 2);
    o.position = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}

float PSCopyDepth(Fullscreen input) : SV_Target
{
    return SourceDepth.Load(int3(int2(input.position.xy), 0));
}

float PSReduceHiZ(Fullscreen input) : SV_Target
{
    uint srcW, srcH; SourceDepth.GetDimensions(srcW, srcH);
    uint x0 = min(uint(input.position.x) * 2, srcW - 1);
    uint y0 = min(uint(input.position.y) * 2, srcH - 1);
    uint x1 = min(x0 + 1, srcW - 1);
    uint y1 = min(y0 + 1, srcH - 1);
    float d = SourceDepth.Load(int3(x0, y0, 0));
    d = max(d, SourceDepth.Load(int3(x1, y0, 0)));
    d = max(d, SourceDepth.Load(int3(x0, y1, 0)));
    d = max(d, SourceDepth.Load(int3(x1, y1, 0)));
    return d;
}

bool Occluded(OcclusionItem item)
{
    float minU = 1, minV = 1, maxU = 0, maxV = 0, minZ = 1;
    [unroll] for (int i = 0; i < 8; ++i)
    {
        float3 p = float3((i & 1) ? item.Max.x : item.Min.x,
                          (i & 2) ? item.Max.y : item.Min.y,
                          (i & 4) ? item.Max.z : item.Min.z);
        float4 clip = mul(float4(p, 1), ViewProjection);
        if (clip.w <= 1e-5) return false;
        float3 ndc = clip.xyz / clip.w;
        float2 uv = ndc.xy * float2(.5, -.5) + .5;
        minU = min(minU, uv.x); minV = min(minV, uv.y);
        maxU = max(maxU, uv.x); maxV = max(maxV, uv.y);
        minZ = min(minZ, ndc.z);
    }
    if (minZ <= 0 || maxU < 0 || maxV < 0 || minU > 1 || minV > 1) return false;
    minU = saturate(minU); minV = saturate(minV); maxU = saturate(maxU); maxV = saturate(maxV);
    uint mip = 0, mipW = Width, mipH = Height, x0 = 0, y0 = 0, x1 = 0, y1 = 0;
    [loop] for (;;)
    {
        uint mipLevels = 0; HiZ.GetDimensions(mip, mipW, mipH, mipLevels);
        x0 = min(mipW - 1, uint(minU * mipW));
        y0 = min(mipH - 1, uint(minV * mipH));
        x1 = min(mipW - 1, uint(max(0, ceil(maxU * mipW) - 1)));
        y1 = min(mipH - 1, uint(max(0, ceil(maxV * mipH) - 1)));
        if ((x1 - x0) <= 1 && (y1 - y0) <= 1) break;
        if (mip + 1 >= MipCount) break;
        ++mip;
    }
    float furthest = 0;
    [loop] for (uint y = y0; y <= y1; ++y)
        [loop] for (uint x = x0; x <= x1; ++x)
            furthest = max(furthest, HiZ.Load(int3(x, y, mip)));
    return minZ > furthest + DepthBias;
}

[numthreads(64, 1, 1)]
void CSTest(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= Count) return;
    Visible[id.x] = Occluded(Items[id.x]) ? 0 : 1;
}
