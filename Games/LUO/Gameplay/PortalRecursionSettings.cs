namespace LUO.Game.Gameplay;

public static class PortalRecursionSettings
{
    public const int MinimumDepth = 1;
    public const int MaximumDepth = 12;
    public const int DefaultDepth = 2;
    public const float MinimumTextureScale = 0.25f;
    public const float MaximumTextureScale = 1f;
    public const float DefaultTextureScale = 0.75f;

    public static int NormalizeDepth(int value) => Math.Clamp(value, MinimumDepth, MaximumDepth);

    public static int ResolveDepth(int? overrideDepth, int sceneDepth) =>
        NormalizeDepth(overrideDepth ?? sceneDepth);

    public static float NormalizeTextureScale(float value) => float.IsFinite(value)
        ? Math.Clamp(value, MinimumTextureScale, MaximumTextureScale)
        : DefaultTextureScale;
}
