// Source/Unity portal aperture: stencil mark, then composite the recursive view.
#pragma pack_matrix(row_major)

Texture2D PortalView : register(t0);
SamplerState LinearClamp : register(s0);

cbuffer PortalNearCapGpu : register(b0)
{
    float4x4 InvViewProjection;
    float4x4 ViewProjection;
    float4 PortalCenter; // xyz = center, w = portalOffset
    float4 PortalNormal; // xyz = outward normal, w = clampToAperture (0 = close-eye full half-plane, 1 = regular rect)
    float4 PortalRight;  // xyz = unit right, w = halfWidth
    float4 PortalUp;     // xyz = unit up, w = halfHeight
};

struct FullscreenVertex
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
};

FullscreenVertex VSFull(uint id : SV_VertexID)
{
    float2 uv = float2((id << 1) & 2, id & 2);
    FullscreenVertex output;
    output.position = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
    output.uv = uv;
    return output;
}

// Unity PortalApertureRendererFeature.cs:29-31 overlapFallbackColor = (0, 0.584, 1, 1);
// BasicPortal/PortalPair.prefab:408 orange portal colour = (1, 0.4, 0, 1).
// Unity passes _OverlapColor from GetMostRecentlyPlacedPortalColor() for partial overlaps.
static const float4 OverlapFallbackColor = float4(0.0, 0.58431375, 1.0, 1.0);
static const float4 OverlapColorOrange = float4(1.0, 0.4, 0.0, 1.0);

float4 CompositeSample(FullscreenVertex input, float4 overlapColor) : SV_Target
{
    if (any(input.uv < 0.0) || any(input.uv > 1.0))
        return overlapColor;
    float4 c = PortalView.SampleLevel(LinearClamp, input.uv, 0);
    return any(isnan(c.rgb)) ? overlapColor : c;
}

float4 PSComposite(FullscreenVertex input) : SV_Target
{
    return CompositeSample(input, OverlapFallbackColor);
}

float4 PSCompositeOrange(FullscreenVertex input) : SV_Target
{
    return CompositeSample(input, OverlapColorOrange);
}

float4 PSOverlap(FullscreenVertex input) : SV_Target
{
    return OverlapFallbackColor;
}

float4 PSOverlapOrange(FullscreenVertex input) : SV_Target
{
    return OverlapColorOrange;
}

float PSClearDepth(FullscreenVertex input) : SV_Depth
{
    return 1;
}

// Unity RecursivePortalCamera BuildClosePortalNearPlaneCap / BuildRegularPortalNearPlaneCap:
// Unprojects each pixel on the camera's exact near plane (NDC z = 0) and marks stencil wherever
// the near plane has crossed behind the portal plane, eliminating near-plane hole flicker.
float4 PSNearPlaneCap(FullscreenVertex input) : SV_Target
{
    float2 ndc = float2(input.uv.x * 2.0 - 1.0, 1.0 - input.uv.y * 2.0);
    float4 worldH = mul(float4(ndc, 0.0, 1.0), InvViewProjection);
    float3 nearWorld = worldH.xyz / max(abs(worldH.w), 1e-6);
    float3 rel = nearWorld - PortalCenter.xyz;
    float signedDist = dot(rel, PortalNormal.xyz) - PortalCenter.w;
    if (signedDist > 0.0)
        discard;
    if (PortalNormal.w > 0.5)
    {
        if (abs(dot(rel, PortalRight.xyz)) > PortalRight.w ||
            abs(dot(rel, PortalUp.xyz)) > PortalUp.w)
            discard;
    }
    return 0;
}

bool NearCapCovers(FullscreenVertex input, float3 nearWorld)
{
    float3 rel = nearWorld - PortalCenter.xyz;
    float signedDist = dot(rel, PortalNormal.xyz) - PortalCenter.w;
    if (signedDist > 0.0)
        return false;
    if (PortalNormal.w > 0.5)
    {
        if (abs(dot(rel, PortalRight.xyz)) > PortalRight.w ||
            abs(dot(rel, PortalUp.xyz)) > PortalUp.w)
            return false;
    }
    return true;
}

float PSDepthFixCap(FullscreenVertex input) : SV_Depth
{
    float2 ndc = float2(input.uv.x * 2.0 - 1.0, 1.0 - input.uv.y * 2.0);
    float4 nearH = mul(float4(ndc, 0.0, 1.0), InvViewProjection);
    float4 farH = mul(float4(ndc, 1.0, 1.0), InvViewProjection);
    float3 nearWorld = nearH.xyz / max(abs(nearH.w), 1e-6);
    float3 farWorld = farH.xyz / max(abs(farH.w), 1e-6);
    if (!NearCapCovers(input, nearWorld))
        discard;
    float3 dir = farWorld - nearWorld;
    float denom = dot(dir, PortalNormal.xyz);
    float3 planePoint = PortalCenter.xyz + PortalNormal.xyz * PortalCenter.w;
    float t = abs(denom) > 1e-6 ? dot(planePoint - nearWorld, PortalNormal.xyz) / denom : 0;
    float3 hit = nearWorld + dir * t;
    float4 clip = mul(float4(hit, 1), ViewProjection);
    return clip.z / max(abs(clip.w), 1e-6);
}
