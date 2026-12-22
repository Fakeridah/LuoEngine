using System.Numerics;

namespace LUO.Game.Gameplay;

public enum MenuTextLayout { Default, Typographic, Midline }
public sealed record MenuTextSpec(string Text, Vector4 Rect, Vector4 Color, float FontSize,
    string FontFile, bool Bold, bool Center, float BaselineOffsetEm = 0, MenuTextLayout Layout = MenuTextLayout.Default);
public sealed record MenuSpriteSpec(string Texture, Vector4 Rect, bool FadeOutsideDesign = false, Vector4? Tint = null);

// Coordinates from the approved view's 1672 by 941 design area.
public static class MenuArtwork
{
    public const string WhitePixelPath = "Content/UI/WhitePixel.png";
    public const string BrandPath = "Content/UI/HomeBrand.png";
    public const string ImagePath = "Content/UI/ApprovedMenuArtwork.png";
    public const string RegularFont = "Content/UI/NotoSansCJKsc-Regular.otf";
    public const string BoldFont = "Content/UI/NotoSansCJKsc-Bold.otf";
    public const string SdfFont = "Content/UI/LuoApprovedSans.luofont";
    public static string FontFor(string text, bool bold = false) =>
        bold ? BoldFont : MenuFontCoverage.Contains(text) ? SdfFont : RegularFont;
    public const float DesignWidth = 1672, DesignHeight = 941;
    public const int HomeItemCount = 7;
    private static readonly Vector4 White = new(.97f, .97f, .96f, 1);
    private static readonly Vector4 Orange = new(1, .42f, 0, 1);
    private static readonly Vector4 Disabled = new(.54f, .54f, .54f, 1);
    private static readonly Vector4 AccessibleDisabled = new(.82f, .82f, .82f, 1);
    // Unity UI vertex colors are byte-quantized sRGB. Render tints are linear.
    private static Vector4 LinearTint(Vector4 srgb)
    {
        float Channel(float value)
        {
            float q = MathF.Round(value * 255, MidpointRounding.AwayFromZero) / 255;
            return q <= .04045f ? q / 12.92f : MathF.Pow((q + .055f) / 1.055f, 2.4f);
        }
        return new(Channel(srgb.X), Channel(srgb.Y), Channel(srgb.Z), srgb.W);
    }
    internal static readonly Vector4[] HomeTrailPixels =
    [
        new(1, 23, 5, 5), new(0, 36, 6, 5), new(0, 49, 6, 6),
        new(13, 23, 6, 6), new(13, 36, 6, 5), new(13, 50, 3, 2),
        new(26, 23, 5, 5), new(26, 37, 4, 4), new(44, 23, 3, 3),
        new(44, 37, 3, 3), new(59, 5, 3, 4), new(59, 23, 3, 3)
    ];
    internal static Vector4 HomeTrailTint(float alpha) => LinearTint(Orange with { W = alpha });
    private static readonly float[] StageCenters = [514, 654, 798, 944, 1090, 1237, 1387, 1536];
    private static readonly float[] StageOffsets = [-1, -1, .5f, 1, 2, 1, -.5f, 1.5f];

    public static string[] HomeLabels(bool english = false) => english
        ? ["Continue", "Chapter Select", "Render Atlas", "Records", "Game Settings", "About", "Quit"]
        : ["继续游戏", "章节选择", "渲染图鉴", "游戏记录", "游戏设置", "关于游戏", "退出游戏"];

    // Rectangles use a top-left origin and normalized viewport coordinates.
    public static Vector4 FitStage(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        float scale = MathF.Min(width / DesignWidth, height / DesignHeight);
        float w = DesignWidth * scale / width, h = DesignHeight * scale / height;
        return new((1 - w) * .5f, (1 - h) * .5f, w, h);
    }

    public static Vector4 StageRect(Vector4 stage, Vector4 designRect) => new(
        stage.X + designRect.X / DesignWidth * stage.Z,
        stage.Y + designRect.Y / DesignHeight * stage.W,
        designRect.Z / DesignWidth * stage.Z, designRect.W / DesignHeight * stage.W);

    internal static Vector4 HomeTargetRect(int index, int focusedIndex)
    {
        if ((uint)index >= HomeItemCount || focusedIndex < -1 || focusedIndex >= HomeItemCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return new(73, 195 + index * 57.5f + (focusedIndex >= 0 && index > focusedIndex ? 54 : 0),
            360, index == focusedIndex ? 114 : 57.5f);
    }

    // Settled layout. Use HomeMenuPresentation for animated rows and hit testing.
    public static Vector4 HomeItemRect(Vector4 stage, int index, int focusedIndex = 1) =>
        StageRect(stage, HomeTargetRect(index, focusedIndex));

    public static int HitHomeItem(Vector2 pointer, int width, int height, bool canContinue, int focusedIndex = 1)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(pointer.X) || !float.IsFinite(pointer.Y) ||
            pointer.X < 0 || pointer.Y < 0 || pointer.X >= 1 || pointer.Y >= 1) return -1;
        Vector4 stage = FitStage(width, height);
        for (int i = HomeItemCount - 1; i >= 0; i--)
        {
            Vector4 r = HomeItemRect(stage, i, focusedIndex);
            if (pointer.X >= r.X && pointer.X < r.X + r.Z && pointer.Y >= r.Y && pointer.Y < r.Y + r.W)
                return i == 0 && !canContinue ? -1 : i;
        }
        return -1;
    }

    // Rectangles returned here are normalized to the design area.
    public static IReadOnlyList<MenuSpriteSpec> HomeSprites()
    {
        List<MenuSpriteSpec> sprites = [new(ImagePath, new(0, 0, 1, 1), true)];
        Vector4 stage = new(0, 0, 1, 1);
        void Pixel(Vector4 rect, Vector4 tint) => sprites.Add(new(WhitePixelPath, StageRect(stage, rect), false, LinearTint(tint)));
        void Outline(float x, float y, float w, float h)
        {
            const float line = 1.5f;
            Pixel(new(x, y, w, line), White); Pixel(new(x, y + h - line, w, line), White);
            Pixel(new(x, y, line, h), White); Pixel(new(x + w - line, y, line, h), White);
        }
        sprites.Add(new(BrandPath, StageRect(stage, new(72, 91, 145, 49)), false, LinearTint(White)));
        Outline(231, 74, 23, 23); Outline(244, 64, 22, 22);
        Pixel(new(245, 75, 9, 9), Orange);
        for (int i = 0; i < StageCenters.Length; i++)
        {
            float x = (StageCenters[i] - 38) * DesignWidth / 1670;
            sprites.Add(new($"Content/UI/HomeStage{i:00}.png",
                StageRect(new(0, 0, 1, 1), new(x, 797, 76 * DesignWidth / 1670, 74))));
        }
        return sprites;
    }

    internal static MenuTextSpec HomeLabel(int index, bool canContinue, float focus, Vector4 row,
        bool english, bool selected, Func<MenuTextSpec, float>? measure = null, bool highContrast = false)
    {
        bool enabled = index != 0 || canContinue;
        float size = 32 + 35 * focus;
        var color = enabled ? Vector4.Lerp(White, Orange, focus) : highContrast ? AccessibleDisabled : Disabled;
        bool bold = focus > .5f;
        var rect = StageRect(new(0, 0, 1, 1), new(row.X, row.Y, 350, row.W));
        string label = HomeLabels(english)[index];
        var text = new MenuTextSpec(label, rect, LinearTint(color), size,
            FontFor(label, bold), bold, false, Layout: MenuTextLayout.Midline);
        if (selected && measure != null)
        {
            float preferred = measure(text);
            if (!float.IsFinite(preferred) || preferred < 0)
                throw new ArgumentException("Invalid text width", nameof(measure));
            if (preferred > 300) text = text with { FontSize = size * 300 / preferred };
        }
        return text;
    }

    public static IReadOnlyList<MenuTextSpec> HomeTexts(bool canContinue, int focusedIndex = 1,
        bool english = false, float focusProgress = 1)
    {
        if (focusedIndex < -1 || focusedIndex >= HomeItemCount || !float.IsFinite(focusProgress))
            throw new ArgumentOutOfRangeException(nameof(focusedIndex));
        float focus = 1 - MathF.Pow(1 - Math.Clamp(focusProgress, 0, 1), 3);
        List<MenuTextSpec> texts = [];
        for (int i = 0; i < HomeItemCount; i++)
            texts.Add(HomeLabel(i, canContinue, i == focusedIndex ? focus : 0,
                HomeTargetRect(i, focusedIndex), english, i == focusedIndex));
        texts.AddRange(StageTexts(english));
        return texts;
    }

    internal static IReadOnlyList<MenuTextSpec> StageTexts(bool english)
    {
        List<MenuTextSpec> texts = [];
        string[] captions = english
            ? ["Vertex", "Mesh", "Raster", "Normals", "Depth", "Lighting", "Refraction", "Present"]
            : ["顶点", "网格", "光栅化", "法线", "深度", "光照", "折射", "呈现"];
        for (int i = 0; i < captions.Length; i++)
        {
            float x = StageCenters[i] * DesignWidth / 1670 - 65 + StageOffsets[i];
            texts.Add(new(captions[i], StageRect(new(0, 0, 1, 1), new(x, 866, 130, 36)),
                LinearTint(i == 2 ? Orange : White), 20, FontFor(captions[i]), false, true,
                FontFor(captions[i]) == SdfFont ? 0 : .056f));
        }
        return texts;
    }
}
