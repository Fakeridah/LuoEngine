// Screen-space, straight-alpha sprites. The output target is an sRGB RTV.
cbuffer Sprite : register(b0)
{
    float4 Rect;
    float4 UvRect;
    float4 Tint;
    uint Textured;
    float RotationRadians;
    float TargetWidth;
    float TargetHeight;
    float4 CornerOpacity;
};
Texture2D SpriteImage : register(t0);
SamplerState LinearClamp : register(s0);
struct Vertex { float4 position : SV_Position; float2 uv : TEXCOORD0; float opacity : TEXCOORD1; };
Vertex VSMain(uint id : SV_VertexID)
{
    const float2 corners[6] = {
        float2(0,0), float2(1,0), float2(0,1),
        float2(0,1), float2(1,0), float2(1,1)
    };
    float2 corner = corners[id];
    float2 p = Rect.xy + corner * Rect.zw;
    float2 center = Rect.xy + Rect.zw * .5;
    float2 pixelOffset = (p - center) * float2(TargetWidth, TargetHeight);
    float sine = sin(RotationRadians), cosine = cos(RotationRadians);
    float2 rotatedPixelOffset = float2(
        cosine * pixelOffset.x + sine * pixelOffset.y,
        -sine * pixelOffset.x + cosine * pixelOffset.y);
    p = center + rotatedPixelOffset / float2(TargetWidth, TargetHeight);
    Vertex o;
    o.position = float4(p.x * 2 - 1, 1 - p.y * 2, 0, 1);
    o.uv = UvRect.xy + corner * UvRect.zw;
    o.opacity = corner.y < .5 ? (corner.x < .5 ? CornerOpacity.x : CornerOpacity.y)
                              : (corner.x < .5 ? CornerOpacity.z : CornerOpacity.w);
    return o;
}
float4 PSMain(Vertex input) : SV_Target
{
    // Bit 0 enables the texture. Bit 1 enables derivative-based mip sampling.
    float4 c = float4(1,1,1,1);
    if (Textured & 1u)
        c = (Textured & 2u) ? SpriteImage.Sample(LinearClamp, input.uv)
                            : SpriteImage.SampleLevel(LinearClamp, input.uv, 0);
    return float4(c.rgb * Tint.rgb, c.a * Tint.a * input.opacity);
}
