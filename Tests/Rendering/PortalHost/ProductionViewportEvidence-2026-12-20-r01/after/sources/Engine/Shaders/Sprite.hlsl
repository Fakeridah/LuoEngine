// Screen-space, straight-alpha sprites. The output target is an sRGB RTV.
cbuffer Sprite : register(b0)
{
    float4 Rect;
    float4 UvRect;
    float4 Tint;
    uint Textured;
    float3 SpritePad;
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
    Vertex o;
    o.position = float4(p.x * 2 - 1, 1 - p.y * 2, 0, 1);
    o.uv = UvRect.xy + corner * UvRect.zw;
    o.opacity = corner.y < .5 ? (corner.x < .5 ? CornerOpacity.x : CornerOpacity.y)
                              : (corner.x < .5 ? CornerOpacity.z : CornerOpacity.w);
    return o;
}
float4 PSMain(Vertex input) : SV_Target
{
    // Screen UI uses the source mip level, matching the menu textures with mipmaps disabled.
    float4 c = Textured ? SpriteImage.SampleLevel(LinearClamp, input.uv, 0) : float4(1,1,1,1);
    return float4(c.rgb * Tint.rgb, c.a * Tint.a * input.opacity);
}
