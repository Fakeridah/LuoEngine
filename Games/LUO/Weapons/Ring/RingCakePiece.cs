using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons.Ring;

/// <summary>Unity <c>RingCakePiece</c> — annulus wedge (solid white; ring.png is uniform white, no texture tiles).</summary>
public static class RingCakePiece
{
    public static void Draw(SceneRenderFeatures output, float cx, float cy, float innerR, float outerR,
        int segmentIndex, int segmentCount, float gapWidthDegree, Vector4 color)
    {
        float startDeg = RingGeometry.SegmentArcStartDegrees(segmentIndex, segmentCount, gapWidthDegree);
        float endDeg = startDeg + RingGeometry.SegmentArcSpanDegrees(segmentCount, gapWidthDegree);
        FillAnnulusArc(output, cx, cy, innerR, outerR, startDeg, endDeg, color);
    }

    public static void DrawIcon(SceneRenderFeatures output, float cx, float cy, float iconRadius, int segmentIndex,
        int segmentCount, RingSprite sprite)
    {
        float deg = RingGeometry.IconClockwiseDegrees(segmentIndex, segmentCount);
        float rad = deg * MathF.PI / 180f;
        float ix = cx + MathF.Sin(rad) * iconRadius;
        float iy = cy - MathF.Cos(rad) * iconRadius;
        float iconSize = 100f / RingMenuLayout.DesignWidth;
        output.ScreenSprites.Add(new(
            new(ix - iconSize * .5f, iy - iconSize * .5f, iconSize, iconSize), Vector4.One,
            sprite.Texture, sprite.Uv, DesignSize: RingMenuLayout.Design));
    }

    private static void FillAnnulusArc(SceneRenderFeatures output, float cx, float cy, float r0, float r1,
        float startDeg, float endDeg, Vector4 color)
    {
        if (r1 <= r0 || endDeg <= startDeg) return;
        const float slice = 0.9f;
        for (float d = startDeg; d < endDeg; d += slice)
        {
            float a0 = d * MathF.PI / 180f;
            float a1 = MathF.Min(d + slice, endDeg) * MathF.PI / 180f;
            AddQuad(output, cx, cy, r0, r1, a0, a1, color);
        }
    }

    private static void AddQuad(SceneRenderFeatures output, float cx, float cy, float r0, float r1,
        float a0, float a1, Vector4 color)
    {
        static Vector2 P(float cx, float cy, float r, float a) =>
            new(cx + MathF.Sin(a) * r, cy - MathF.Cos(a) * r);
        var p0 = P(cx, cy, r0, a0);
        var p1 = P(cx, cy, r0, a1);
        var p2 = P(cx, cy, r1, a1);
        var p3 = P(cx, cy, r1, a0);
        float minX = MathF.Min(MathF.Min(p0.X, p1.X), MathF.Min(p2.X, p3.X));
        float minY = MathF.Min(MathF.Min(p0.Y, p1.Y), MathF.Min(p2.Y, p3.Y));
        float maxX = MathF.Max(MathF.Max(p0.X, p1.X), MathF.Max(p2.X, p3.X));
        float maxY = MathF.Max(MathF.Max(p0.Y, p1.Y), MathF.Max(p2.Y, p3.Y));
        if (maxX - minX < 1e-5f || maxY - minY < 1e-5f) return;
        output.ScreenSprites.Add(new(new(minX, minY, maxX - minX, maxY - minY), color, DesignSize: RingMenuLayout.Design));
    }
}