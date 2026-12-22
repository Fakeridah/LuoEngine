namespace LUO.Game.Gameplay;

// The saved Unity control uses a 0.01–2 slider and maps it to 3x + 0.1.
public static class LookSensitivity
{
    public const float Default = .3f;
    public const float Minimum = .01f;
    public const float Maximum = 2f;

    public static float Normalize(float value) => float.IsFinite(value)
        ? Math.Clamp(value, Minimum, Maximum) : Default;

    public static float Scale(float value) => Normalize(value) * 3f + .1f;

    public static float Adjust(float value, float step) =>
        Normalize(MathF.Round((Normalize(value) + step) * 100f) / 100f);
}
