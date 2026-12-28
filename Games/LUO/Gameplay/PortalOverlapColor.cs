using System.Globalization;
using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

/// <summary>
/// Unity <c>Portal.GetOverlapMaterialColor</c> (:400-425) and
/// <c>RecursivePortalCamera.GetMostRecentlyPlacedPortalColor</c> (:482-492).
/// The desktop engine has no Unity Material/Renderer objects, so the same
/// serialized property values are carried on portal markers/definitions and
/// resolved in the exact Unity priority order.
/// </summary>
public readonly record struct PortalColorSources
{
    // Unity PortalApertureRendererFeature.cs:29-31 (overlapFallbackColor).
    public static readonly Vector4 UnityFallback = new(0f, 0.58431375f, 1f, 1f);

    // Unity Portal.portalColour (Portal.cs:247-248, serialized on prefabs).
    public Vector4 PortalColour { get; init; }
    // Unity outlineRenderer.sharedMaterial._OutlineColour (Portal.cs:405-410).
    public Vector4 OutlineColour { get; init; }
    public bool HasOutlineMaterialProperty { get; init; }
    // Unity Renderer.sharedMaterial _BaseColor / _Color / _Colour (Portal.cs:412-422).
    public Vector4 BaseColor { get; init; }
    public bool HasBaseColorProperty { get; init; }
    public Vector4 Color { get; init; }
    public bool HasColorProperty { get; init; }
    public Vector4 Colour { get; init; }
    public bool HasColourProperty { get; init; }

    /// <summary>Unity Portal.HasUsableColor (:660-665): achromatic white/black are valid; alpha gates usability.</summary>
    public static bool HasUsableColor(Vector4 color) => color.W > 0.01f;

    /// <summary>Unity Portal.GetOverlapMaterialColor (:400-425).</summary>
    public Vector4 GetOverlapMaterialColor(Vector4 fallback)
    {
        if (HasUsableColor(PortalColour))
            return PortalColour;

        if (HasOutlineMaterialProperty && HasUsableColor(OutlineColour))
            return OutlineColour;

        if (HasBaseColorProperty && HasUsableColor(BaseColor))
            return BaseColor;
        if (HasColorProperty && HasUsableColor(Color))
            return Color;
        if (HasColourProperty && HasUsableColor(Colour))
            return Colour;

        return fallback;
    }

    /// <summary>
    /// Reads the Unity serialized color properties attached to a portal marker.
    /// Property keys are Unity's exact names: portalColour, _OutlineColour,
    /// _BaseColor, _Color, _Colour. Missing keys mean Unity HasProperty == false.
    /// </summary>
    public static PortalColorSources FromSceneObject(SceneObject marker)
    {
        var props = marker.Properties;
        bool hasOutline = ParseIfPresent(props, "_OutlineColour", out var outline);
        bool hasPortalColour = ParseIfPresent(props, "portalColour", out var portalColour);
        return new PortalColorSources
        {
            PortalColour = hasPortalColour ? portalColour : Vector4.Zero,
            HasOutlineMaterialProperty = hasOutline,
            OutlineColour = outline,
            HasBaseColorProperty = ParseIfPresent(props, "_BaseColor", out var baseColor),
            BaseColor = baseColor,
            HasColorProperty = ParseIfPresent(props, "_Color", out var color),
            Color = color,
            HasColourProperty = ParseIfPresent(props, "_Colour", out var colour),
            Colour = colour,
        };
    }

    private static bool ParseIfPresent(Dictionary<string, string> props, string key, out Vector4 color)
    {
        color = Vector4.Zero;
        if (!props.TryGetValue(key, out string? text)) return false;
        string[] parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is < 3 or > 4) return false;
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ||
            !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) ||
            !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
            return false;
        float a = parts.Length == 4
            ? (float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedA)
                ? parsedA : 0f)
            : 1f;
        color = new Vector4(r, g, b, a);
        return true;
    }
}
