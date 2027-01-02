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
    float4 OverlapColor; // Unity _OverlapColor (stencil=12 composite / fallback)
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

// Unity PortalApertureRendererFeature.cs:202-205 passes _OverlapColor from
// GetMostRecentlyPlacedPortalColor(); fallback is (0, 0.58431375, 1, 1).
float4 CompositeSample(FullscreenVertex input) : SV_Target
{
    // Unity PortalApertureComposite flips V when sampling a RenderTexture
    // whose GPU projection was flipped for render-into-texture.
    float2 uv = input.uv;
    uv.y = 1.0 - uv.y;
    return PortalView.SampleLevel(LinearClamp, uv, 0);
}

float4 PSComposite(FullscreenVertex input) : SV_Target
{
    return CompositeSample(input);
}

// EXE LuoNative (slot-1 stencil ref 8) compiles these entry points separately.
float4 PSCompositeOrange(FullscreenVertex input) : SV_Target
{
    return CompositeSample(input);
}

float4 PSOverlap(FullscreenVertex input) : SV_Target
{
    return OverlapColor;
}

float4 PSOverlapOrange(FullscreenVertex input) : SV_Target
{
    return OverlapColor;
}

float PSClearDepth(FullscreenVertex input) : SV_Depth
{
    return 1;
}

// Unity RecursivePortalCamera.cs:23 NearCapClipOverlapUnity / :32 NearCapViewportMargin.
static const float NearCapClipOverlapUnity = 0.005715;
static const float NearCapProjectionOffsetUnity = 0.0001905;
static const float NearCapViewportMargin = 0.005;

float3 UnprojectNdc(float2 ndc, float z)
{
    float4 worldH = mul(float4(ndc, z, 1.0), InvViewProjection);
    return worldH.xyz / max(abs(worldH.w), 1e-6);
}

// Unity ViewportToWorldPoint(depth=near+offset) offsets every point along
// camera forward, not along each perspective ray. Derive camera forward from
// the center ray so off-axis portal cap edges land on the same plane.
float3 NearCapPoint(float2 uv, float cameraDepthOffset)
{
    float2 ndc = float2(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    float3 nearWorld = UnprojectNdc(ndc, 0.0);
    float3 centerNear = UnprojectNdc(float2(0.0, 0.0), 0.0);
    float3 centerAhead = UnprojectNdc(float2(0.0, 0.0), 0.01);
    float3 centerDir = centerAhead - centerNear;
    float len = length(centerDir);
    return len > 1e-6 ? nearWorld + centerDir * (cameraDepthOffset / len) : nearWorld;
}

float3 NearCapDepthPoint(float2 uv)
{
    return NearCapPoint(uv, NearCapProjectionOffsetUnity);
}

float3 NearCapClipTestPoint(float2 uv)
{
    // Unity's regular cap clips against near + overlap, while its close-eye
    // cap starts at the camera near plane and only gets the small projection
    // offset after clipping. Keep those two screen-space cut depths distinct.
    float clipDepthOffset = PortalNormal.w < 0.5 ? 0.0 : NearCapClipOverlapUnity;
    return NearCapPoint(uv, clipDepthOffset);
}

bool NearCapIntersectsAperture(float2 uv, float3 nearWorld)
{
    float2 ndc = float2(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0);
    float3 farWorld = UnprojectNdc(ndc, 1.0);
    float3 ray = farWorld - nearWorld;
    float denom = dot(ray, PortalNormal.xyz);
    if (abs(denom) <= 1e-6)
        return false;

    float3 planePoint = PortalCenter.xyz + PortalNormal.xyz * PortalCenter.w;
    float t = dot(planePoint - nearWorld, PortalNormal.xyz) / denom;
    // The cap covers the part of the portal in front of the camera near
    // plane. Its valid ray-plane intersection is behind nearWorld (t <= 0).
    if (t > 0.0 || denom >= -1e-6)
        return false;

    float3 rel = nearWorld + ray * t - PortalCenter.xyz;
    float x = dot(rel, PortalRight.xyz) / max(abs(PortalRight.w), 1e-6);
    float y = dot(rel, PortalUp.xyz) / max(abs(PortalUp.w), 1e-6);
    return x * x + y * y <= 1.0;
}

bool NearCapCoversPoint(float3 sampleWorld)
{
    float3 rel = sampleWorld - PortalCenter.xyz;
    float signedDist = dot(rel, PortalNormal.xyz) - PortalCenter.w;
    // Unity BuildClosePortalNearPlaneCap clips the expanded near-plane quad
    // against the portal plane only. The close-eye cap intentionally covers
    // the viewport half-plane; adding an aperture test here leaves a gap while
    // the camera crosses the portal.
    return signedDist <= 0.0;
}

bool NearCapCovers(FullscreenVertex input, float3 nearWorld)
{
    if (PortalNormal.w < 0.5)
        return NearCapCoversPoint(nearWorld);

    // Unity builds the regular stencil cap from the portal aperture corners,
    // clips that polygon against the camera frustum, then projects it onto
    // the near plane. Test the equivalent screen ray against the actual portal
    // plane and elliptical aperture; a width/height bounds test is rectangular.
    return NearCapIntersectsAperture(input.uv, nearWorld);
}

// Unity RecursivePortalCamera BuildClosePortalNearPlaneCap / BuildRegularPortalNearPlaneCap.
float4 PSNearPlaneCap(FullscreenVertex input) : SV_Target
{
    if (PortalNormal.w < 0.5)
    {
        if (input.uv.x < -NearCapViewportMargin || input.uv.x > 1.0 + NearCapViewportMargin ||
            input.uv.y < -NearCapViewportMargin || input.uv.y > 1.0 + NearCapViewportMargin)
            discard;
    }
    if (!NearCapCovers(input, NearCapClipTestPoint(input.uv)))
        discard;
    return 0;
}

float PSDepthFixCap(FullscreenVertex input) : SV_Depth
{
    float3 nearWorld = NearCapClipTestPoint(input.uv);
    if (!NearCapCovers(input, nearWorld))
        discard;
    // Keep the depth-fix cap just beyond the near plane. The actual portal
    // plane can be closer than the camera near clip and outside clip space.
    float3 capPoint = NearCapDepthPoint(input.uv);
    float4 clip = mul(float4(capPoint, 1), ViewProjection);
    return clip.z / max(abs(clip.w), 1e-6);
}
