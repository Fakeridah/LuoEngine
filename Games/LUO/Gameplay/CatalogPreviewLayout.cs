using System.Numerics;

namespace LUO.Game.Gameplay;

// Rectangles use the same top-left design pixels as CatalogBrowserView.
public sealed record CatalogPreviewLayout(
    bool ShowPlaceholder, string? PlaceholderText, Vector4 ImageBounds, Vector4 PlaceholderBounds,
    Vector4 TitleBounds, Vector4 BodyClip, IReadOnlyList<Vector4> Corners)
{
    public const float TitleFontSize = 23.25f;
    public const float BodyFontSize = 18;
    public const float PlaceholderFontSize = 18;

    public static CatalogPreviewLayout Create(bool placeholder, bool english)
    {
        // ShowSecondary scales the Unity preview root by 0.75 in catalog mode.
        static Vector4 Rect(float x, float y, float w, float h) =>
            new(1050 + x * .75f, 244 + y * .75f, w * .75f, h * .75f);
        float top = placeholder ? 456 : 10;
        List<Vector4> corners = [];
        if (placeholder)
        {
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? 0 : 726, y = i < 2 ? 0 : 411;
                corners.Add(Rect(x, i < 2 ? y : 429, i % 2 == 0 ? 20 : 19, 2));
                corners.Add(Rect(i % 2 == 0 ? x : 744, y, 2, 20));
            }
        }
        return new(placeholder, placeholder ? english ? "No preview image" : "预览图未配置" : null,
            Rect(0, 0, 746, 431), Rect(100, 180, 545, 60), Rect(5, top, 736, 48),
            Rect(5, top + 48, 736, MathF.Max(48, 530 - top)), corners);
    }
}
