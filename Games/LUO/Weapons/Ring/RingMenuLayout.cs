using System.Numerics;

namespace LUO.Game.Weapons.Ring;

/// <summary>
/// Unity Game view 1920×1080, Canvas Constant Pixel Size: ChoiceMenu 800×800,
/// icon 100×100 at y=290. Other resolutions scale with min(w/1920, h/1080).
/// </summary>
internal static class RingMenuLayout
{
    public const float ReferenceWidth = 1920f, ReferenceHeight = 1080f;
    public const float CanvasPx = 800f;
    public const float IconPx = 100f;
    public const float IconRadiusPx = 290f;

    public static float Scale(int width, int height) =>
        MathF.Min(width / ReferenceWidth, height / ReferenceHeight);

    public static float CanvasSize(int width, int height) => CanvasPx * Scale(width, height);

    public static Vector4 CanvasRect(int width, int height)
    {
        float size = CanvasSize(width, height);
        return new((width - size) * .5f / width, (height - size) * .5f / height, size / width, size / height);
    }

    public static Vector2 PointerInCanvas(Vector2 viewportNormalized, int width, int height)
    {
        var canvas = CanvasRect(width, height);
        float size = CanvasSize(width, height);
        return new(
            (viewportNormalized.X - canvas.X) / canvas.Z * size,
            (viewportNormalized.Y - canvas.Y) / canvas.W * size);
    }

    public static bool IsFinitePointer(Vector2 viewportNormalized) =>
        float.IsFinite(viewportNormalized.X) && float.IsFinite(viewportNormalized.Y) &&
        viewportNormalized.X is >= 0 and <= 1 && viewportNormalized.Y is >= 0 and <= 1;
}
