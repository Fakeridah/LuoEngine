using System.Numerics;

namespace LUO.Game.Weapons.Ring;

/// <summary>Unity <c>RingElement.prefab</c> — 800×800 canvas, icon <c>y=290</c> from centre.</summary>
internal static class RingMenuLayout
{
    public const float DesignWidth = 800f, DesignHeight = 800f;
    public static Vector2 Design => new(DesignWidth, DesignHeight);
    public const float Center = 0.5f;
    public static float InnerRadius => 150f / DesignWidth;
    public static float OuterRadius => 380f / DesignWidth;
    public static float IconRadius => 290f / DesignWidth;

    public static Vector4 FitStage(int width, int height)
    {
        float scale = MathF.Min(width / DesignWidth, height / DesignHeight);
        float w = DesignWidth * scale / width, h = DesignHeight * scale / height;
        return new((1 - w) * .5f, (1 - h) * .5f, w, h);
    }

    public static Vector2 PointerInDesign(Vector2 viewportNormalized, int width, int height)
    {
        var stage = FitStage(width, height);
        return new(
            (viewportNormalized.X - stage.X) / stage.Z,
            (viewportNormalized.Y - stage.Y) / stage.W);
    }

    public static bool IsFinitePointer(Vector2 viewportNormalized) =>
        float.IsFinite(viewportNormalized.X) && float.IsFinite(viewportNormalized.Y) &&
        viewportNormalized.X is >= 0 and < 1 && viewportNormalized.Y is >= 0 and < 1;
}