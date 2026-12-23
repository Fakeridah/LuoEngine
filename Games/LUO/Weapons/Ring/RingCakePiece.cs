using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons.Ring;

/// <summary>Unity Radial360 cake: one baked wedge of <c>ring.png</c> per segment, 800 px canvas.</summary>
public static class RingCakePiece
{
    private static readonly string[] SegmentTextures =
    [
        "Content/UI/Weapons/ring_segments/wedge_0.png",
        "Content/UI/Weapons/ring_segments/wedge_1.png",
        "Content/UI/Weapons/ring_segments/wedge_2.png",
        "Content/UI/Weapons/ring_segments/wedge_3.png",
        "Content/UI/Weapons/ring_segments/wedge_4.png",
        "Content/UI/Weapons/ring_segments/wedge_5.png",
        "Content/UI/Weapons/ring_segments/wedge_6.png",
        "Content/UI/Weapons/ring_segments/wedge_7.png",
    ];

    public static void DrawRingBase(SceneRenderFeatures output, int width, int height, int segmentCount, int activeElementCount, int hoverIndex)
    {
        var canvas = RingMenuLayout.CanvasRect(width, height);
        int count = Math.Min(segmentCount, SegmentTextures.Length);
        for (int i = 0; i < count; i++)
        {
            float a = (i < activeElementCount && i == hoverIndex) ? .75f : .5f;
            output.ScreenSprites.Add(new(canvas, new Vector4(1, 1, 1, a), SegmentTextures[i], new Vector4(0, 0, 1, 1)));
        }
    }

    public static void DrawIcon(SceneRenderFeatures output, int width, int height, int segmentIndex,
        int segmentCount, RingSprite sprite, Vector4 color)
    {
        float scale = RingMenuLayout.Scale(width, height);
        var canvas = RingMenuLayout.CanvasRect(width, height);
        float deg = RingGeometry.IconClockwiseDegrees(segmentIndex, segmentCount);
        float rad = deg * MathF.PI / 180f;
        float cx = canvas.X + canvas.Z * .5f;
        float cy = canvas.Y + canvas.W * .5f;
        float radius = RingMenuLayout.IconRadiusPx * scale;
        float ix = cx + MathF.Sin(rad) * radius / width;
        float iy = cy - MathF.Cos(rad) * radius / height;
        float iw = RingMenuLayout.IconPx * scale / width;
        float ih = RingMenuLayout.IconPx * scale / height;
        output.ScreenSprites.Add(new(new(ix - iw * .5f, iy - ih * .5f, iw, ih), color, sprite.Texture, sprite.Uv));
    }

    public static void DrawEmptyIcon(SceneRenderFeatures output, int width, int height, int segmentIndex, int segmentCount)
    {
        float scale = RingMenuLayout.Scale(width, height);
        var canvas = RingMenuLayout.CanvasRect(width, height);
        float deg = RingGeometry.IconClockwiseDegrees(segmentIndex, segmentCount);
        float rad = deg * MathF.PI / 180f;
        float cx = canvas.X + canvas.Z * .5f;
        float cy = canvas.Y + canvas.W * .5f;
        float radius = RingMenuLayout.IconRadiusPx * scale;
        float ix = cx + MathF.Sin(rad) * radius / width;
        float iy = cy - MathF.Cos(rad) * radius / height;
        float iw = RingMenuLayout.IconPx * scale / width;
        float ih = RingMenuLayout.IconPx * scale / height;
        output.ScreenSprites.Add(new(new(ix - iw * .5f, iy - ih * .5f, iw, ih), Vector4.One));
    }
}
