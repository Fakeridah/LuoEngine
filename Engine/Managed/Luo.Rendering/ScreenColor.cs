using System.Numerics;

namespace Luo.Rendering;

public static class ScreenColor
{
    // Converts a normalized sRGB color to the linear tint expected by ScreenSprite.
    // Alpha remains linear. Byte quantization models colors stored in UI vertex colors.
    public static Vector4 FromSrgb(Vector4 color, bool quantizeToBytes = false)
    {
        if (!Valid(color.X) || !Valid(color.Y) || !Valid(color.Z) || !Valid(color.W))
            throw new ArgumentOutOfRangeException(nameof(color), "sRGB and alpha must be finite values from 0 to 1.");
        float Quantize(float x) => quantizeToBytes ? MathF.Round(x*255,MidpointRounding.AwayFromZero)/255 : x;
        float Linear(float x) => x<=.04045f ? x/12.92f : MathF.Pow((x+.055f)/1.055f,2.4f);
        return new Vector4(Linear(Quantize(color.X)),Linear(Quantize(color.Y)),
            Linear(Quantize(color.Z)),Quantize(color.W));
    }

    private static bool Valid(float x) => float.IsFinite(x) && x>=0 && x<=1;
}
