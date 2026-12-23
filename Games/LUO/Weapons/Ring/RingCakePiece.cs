using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons.Ring;

/// <summary>Unity <c>RingCakePiece</c> — one radial segment mesh (ring.png radial fill).</summary>
public static class RingCakePiece
{
    public const string RingTexture = "Content/UI/Weapons/ring.png";

    /// <param name="rotationZDegrees">Unity cake <c>localRotation.z</c> (-step/2 + gap/2 - i*step).</param>
    /// <param name="fillAmount">Unity <c>1f / segmentCount - gapWidthDegree / 360f</c>.</param>
    public static void Draw(SceneRenderFeatures output, float cx, float cy, float innerR, float outerR,
        int segmentIndex, int segmentCount, float gapWidthDegree, float rotationZDegrees, float fillAmount, Vector4 color)
    {
        float step = 360f / segmentCount;
        float arcDeg = fillAmount * 360f;
        float rotZ = rotationZDegrees;
        float start = 90f - rotZ;
        float end = start - arcDeg;
        FillAnnulusArc(output, cx, cy, innerR, outerR, start, end, color);
    }

    public static void DrawIcon(SceneRenderFeatures output, float cx, float cy, float iconRadius, int segmentIndex,
        int segmentCount, RingSprite sprite)
    {
        float step = 360f / segmentCount;
        float rad = (-segmentIndex * step) * MathF.PI / 180f;
        float ix = cx + MathF.Sin(rad) * iconRadius;
        float iy = cy - MathF.Cos(rad) * iconRadius;
        const float size = .065f;
        output.ScreenSprites.Add(new(new(ix - size * .5f, iy - size * .5f, size, size), Vector4.One,
            sprite.Texture, sprite.Uv));
    }

    private static void FillAnnulusArc(SceneRenderFeatures output, float cx, float cy, float r0, float r1,
        float startDeg, float endDeg, Vector4 color)
    {
        if (r1 <= r0) return;
        const float slice = 0.9f;
        if (startDeg > endDeg)
        {
            for (float d = startDeg; d > endDeg; d -= slice)
            {
                float a0 = d * MathF.PI / 180f;
                float a1 = MathF.Max(d - slice, endDeg) * MathF.PI / 180f;
                AddQuad(output, cx, cy, r0, r1, a0, a1, color, RingTexture);
            }
            return;
        }
        for (float d = startDeg; d < endDeg; d += slice)
        {
            float a0 = d * MathF.PI / 180f;
            float a1 = MathF.Min(d + slice, endDeg) * MathF.PI / 180f;
            AddQuad(output, cx, cy, r0, r1, a0, a1, color, RingTexture);
        }
    }

    private static void AddQuad(SceneRenderFeatures output, float cx, float cy, float r0, float r1,
        float a0, float a1, Vector4 color, string texture)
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
        output.ScreenSprites.Add(new(new(minX, minY, maxX - minX, maxY - minY), color, texture));
    }
}