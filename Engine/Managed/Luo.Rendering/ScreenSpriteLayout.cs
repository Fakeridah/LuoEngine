using System.Numerics;

namespace Luo.Rendering;

public static class ScreenSpriteLayout
{
    // Fits a centered reference canvas inside the target. Rect is normalized to
    // that canvas, using the same top-left origin as ScreenSprite.
    public static Vector4 FitRect(Vector4 rect, Vector2 designSize, int targetWidth, int targetHeight)
    {
        if (targetWidth <= 0) throw new ArgumentOutOfRangeException(nameof(targetWidth));
        if (targetHeight <= 0) throw new ArgumentOutOfRangeException(nameof(targetHeight));
        if (!float.IsFinite(designSize.X) || !float.IsFinite(designSize.Y) ||
            designSize.X <= 0 || designSize.Y <= 0)
            throw new ArgumentOutOfRangeException(nameof(designSize), "Canvas and target dimensions must be positive and finite.");
        if (!float.IsFinite(rect.X) || !float.IsFinite(rect.Y) ||
            !float.IsFinite(rect.Z) || !float.IsFinite(rect.W) || rect.Z <= 0 || rect.W <= 0)
            throw new ArgumentOutOfRangeException(nameof(rect), "Rectangle must have finite coordinates and positive dimensions.");
        double scale = Math.Min(targetWidth / (double)designSize.X, targetHeight / (double)designSize.Y);
        float x = (float)(designSize.X * scale / targetWidth);
        float y = (float)(designSize.Y * scale / targetHeight);
        return new Vector4((1-x)*.5f + rect.X*x, (1-y)*.5f + rect.Y*y, rect.Z*x, rect.W*y);
    }

    // Borders are ordered left, top, right, bottom. Source borders are fractions
    // of the UV rectangle. Destination borders are design pixels, or target pixels
    // when no design canvas is supplied. Borders shrink proportionally if needed.
    public static IReadOnlyList<ScreenSprite> Slice(ScreenSprite sprite, int targetWidth, int targetHeight)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        if (sprite.Slice is not { } slice) return new[] { sprite };
        if (MathF.IEEERemainder(sprite.RotationDegrees, 360f) != 0)
            throw new ArgumentException("A rotated sprite cannot be sliced without changing its rotation pivot.", nameof(sprite));
        if (sprite.FadeOutsideDesign)
            throw new ArgumentException("A sliced sprite cannot also extend outside its design canvas.", nameof(sprite));
        Vector2 design = sprite.DesignSize ?? new Vector2(targetWidth, targetHeight);
        _ = FitRect(sprite.Rect, design, targetWidth, targetHeight);
        static bool ValidBorder(Vector4 b) => float.IsFinite(b.X) && float.IsFinite(b.Y) &&
            float.IsFinite(b.Z) && float.IsFinite(b.W) && b.X >= 0 && b.Y >= 0 && b.Z >= 0 && b.W >= 0;
        Vector4 src = slice.SourceBorder, dst = slice.DestinationBorder;
        if (!ValidBorder(src) || !ValidBorder(dst) || src.X + src.Z > 1 || src.Y + src.W > 1)
            throw new ArgumentException("Sprite borders must be finite and nonnegative, and source borders must fit the UV rectangle.", nameof(sprite));
        Vector4 uv = sprite.Uv ?? new Vector4(0, 0, 1, 1), rect = sprite.Rect;
        if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y) || !float.IsFinite(uv.Z) || !float.IsFinite(uv.W))
            throw new ArgumentException("Sprite UV coordinates must be finite.", nameof(sprite));
        static (float first, float last) Fractions(float first, float last, double size)
        {
            double a = first / size, b = last / size, sum = a + b;
            if (sum >= 1)
            {
                float split = (float)(a / sum);
                return (split, split);
            }
            return ((float)a, (float)(1 - b));
        }
        var (left, right) = Fractions(dst.X, dst.Z, (double)design.X * rect.Z);
        var (top, bottom) = Fractions(dst.Y, dst.W, (double)design.Y * rect.W);
        float[] fx = { 0, left, right, 1 };
        float[] fy = { 0, top, bottom, 1 };
        float[] ux = { 0, src.X, Math.Max(src.X, 1 - src.Z), 1 },
            uy = { 0, src.Y, Math.Max(src.Y, 1 - src.W), 1 };
        float Opacity(float x, float y)
        {
            Vector4 c = sprite.CornerOpacity!.Value;
            float a = c.X + (c.Y - c.X) * x, b = c.Z + (c.W - c.Z) * x;
            return a + (b - a) * y;
        }
        var cells = new List<ScreenSprite>(9);
        for (int y = 0; y < 3; ++y) for (int x = 0; x < 3; ++x)
        {
            float w = fx[x+1] - fx[x], h = fy[y+1] - fy[y];
            if (w <= 0 || h <= 0) continue;
            cells.Add(sprite with
            {
                Rect = new Vector4(rect.X + rect.Z * fx[x], rect.Y + rect.W * fy[y], rect.Z * w, rect.W * h),
                Uv = new Vector4(uv.X + uv.Z * ux[x], uv.Y + uv.W * uy[y],
                    uv.Z * (ux[x+1] - ux[x]), uv.W * (uy[y+1] - uy[y])),
                CornerOpacity = sprite.CornerOpacity is null ? null : new Vector4(
                    Opacity(fx[x], fy[y]), Opacity(fx[x+1], fy[y]),
                    Opacity(fx[x], fy[y+1]), Opacity(fx[x+1], fy[y+1])),
                Slice = null
            });
        }
        return cells;
    }

    // Extends the canvas image to the target edges and fades it to transparent.
    // The source rectangle must cover the entire design canvas.
    public static IReadOnlyList<ScreenSprite> FitWithBleed(ScreenSprite sprite, int targetWidth, int targetHeight)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        if (MathF.IEEERemainder(sprite.RotationDegrees, 360f) != 0)
            throw new ArgumentException("A rotated sprite cannot use design bleed.", nameof(sprite));
        if (sprite.DesignSize is not { } design || sprite.Rect != new Vector4(0,0,1,1) ||
            sprite.CornerOpacity != null)
            throw new ArgumentException("Bleed requires a full design canvas without a separate opacity gradient.",nameof(sprite));
        Vector4 stage=FitRect(sprite.Rect,design,targetWidth,targetHeight);
        if (stage.Z<=0 || stage.W<=0) throw new ArgumentException("Design canvas is too small.",nameof(sprite));
        float[] xs={0,Math.Clamp(stage.X,0,1),Math.Clamp(stage.X+stage.Z,0,1),1};
        float[] ys={0,Math.Clamp(stage.Y,0,1),Math.Clamp(stage.Y+stage.W,0,1),1};
        Vector4? clip=sprite.ClipRect is { } bounds ? FitRect(bounds,design,targetWidth,targetHeight) : null;
        Vector4 uv=sprite.Uv ?? new Vector4(0,0,1,1);
        float U(float x) => uv.X + Math.Clamp((x-stage.X)/stage.Z,0,1)*uv.Z;
        float V(float y) => uv.Y + Math.Clamp((y-stage.Y)/stage.W,0,1)*uv.W;
        float Opacity(int x,int y)
        {
            bool edgeX=(x==0 && xs[1]>xs[0]) || (x==3 && xs[3]>xs[2]);
            bool edgeY=(y==0 && ys[1]>ys[0]) || (y==3 && ys[3]>ys[2]);
            return edgeX || edgeY ? 0 : 1;
        }
        var cells=new List<ScreenSprite>();
        for (int y=0;y<3;++y) for (int x=0;x<3;++x)
        {
            float w=xs[x+1]-xs[x], h=ys[y+1]-ys[y];
            if (w<=.000001f || h<=.000001f) continue;
            float u=U(xs[x]), v=V(ys[y]);
            cells.Add(new ScreenSprite(new Vector4(xs[x],ys[y],w,h),sprite.Color,sprite.Texture,
                new Vector4(u,v,U(xs[x+1])-u,V(ys[y+1])-v),CornerOpacity:new Vector4(
                    Opacity(x,y),Opacity(x+1,y),Opacity(x,y+1),Opacity(x+1,y+1)),ClipRect:clip,Mipmapped:sprite.Mipmapped));
        }
        return cells;
    }
}
