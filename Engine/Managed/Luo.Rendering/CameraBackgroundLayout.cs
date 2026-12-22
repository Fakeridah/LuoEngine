using System.Numerics;

namespace Luo.Rendering;

internal static class CameraBackgroundLayout
{
    private static bool Finite(Vector4 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && float.IsFinite(v.W);
    internal static (Vector4 Rect,Vector4 Uv) Resolve(Vector4 rect,Vector4 uv,CameraBackgroundFit fit,
        Vector2? sourceSize,int width,int height)
    {
        if (!Finite(rect) || !Finite(uv) || rect.Z<=0 || rect.W<=0 || width<=0 || height<=0 ||
            !Enum.IsDefined(fit)) throw new ArgumentException("Invalid camera background layout.");
        if (fit==CameraBackgroundFit.Stretch) return (rect,uv);
        if (sourceSize is not { } source || !float.IsFinite(source.X) || !float.IsFinite(source.Y) ||
            source.X<=0 || source.Y<=0) throw new ArgumentException("A positive source size is required.");
        double targetW=width*(double)rect.Z,targetH=height*(double)rect.W;
        double sx=targetW/source.X,sy=targetH/source.Y;
        double scale=fit switch {
            CameraBackgroundFit.NoScaling => 1,
            CameraBackgroundFit.FitVertically => sy,
            CameraBackgroundFit.FitHorizontally => sx,
            CameraBackgroundFit.FitInside => Math.Min(sx,sy),
            CameraBackgroundFit.FitOutside => Math.Max(sx,sy),
            _ => throw new ArgumentOutOfRangeException(nameof(fit))
        };
        double fx=source.X*scale/targetW,fy=source.Y*scale/targetH;
        if (!double.IsFinite(fx) || !double.IsFinite(fy) || fx<=0 || fy<=0)
            throw new ArgumentException("Invalid camera background scale.");
        double visibleX=Math.Min(1,fx),visibleY=Math.Min(1,fy);
        double uvX=1/Math.Max(1,fx),uvY=1/Math.Max(1,fy);
        var resultRect=new Vector4((float)(rect.X+rect.Z*(1-visibleX)*.5),
            (float)(rect.Y+rect.W*(1-visibleY)*.5),(float)(rect.Z*visibleX),(float)(rect.W*visibleY));
        var resultUv=new Vector4((float)(uv.X+uv.Z*(1-uvX)*.5),(float)(uv.Y+uv.W*(1-uvY)*.5),
            (float)(uv.Z*uvX),(float)(uv.W*uvY));
        if (!Finite(resultRect) || !Finite(resultUv) || resultRect.Z<=0 || resultRect.W<=0)
            throw new ArgumentException("Camera background layout overflow.");
        return (resultRect,resultUv);
    }
}
