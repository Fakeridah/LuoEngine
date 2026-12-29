using System.Numerics;

namespace Luo.Engine;

// Unity RecursivePortalCamera.ConfigurePortalCamera (:1083-1091): world clip plane
// through Transpose(Inverse(worldToCameraMatrix)) before CalculateObliqueMatrix.
public static class PortalObliqueClip
{
    public static Vector4 WorldPlaneToCamera(Matrix4x4 view, Vector4 worldPlane)
    {
        if (!Matrix4x4.Invert(view, out var invView))
            return worldPlane;
        var invTranspose = Matrix4x4.Transpose(invView);
        return new Vector4(
            invTranspose.M11 * worldPlane.X + invTranspose.M21 * worldPlane.Y + invTranspose.M31 * worldPlane.Z +
            invTranspose.M41 * worldPlane.W,
            invTranspose.M12 * worldPlane.X + invTranspose.M22 * worldPlane.Y + invTranspose.M32 * worldPlane.Z +
            invTranspose.M42 * worldPlane.W,
            invTranspose.M13 * worldPlane.X + invTranspose.M23 * worldPlane.Y + invTranspose.M33 * worldPlane.Z +
            invTranspose.M43 * worldPlane.W,
            invTranspose.M14 * worldPlane.X + invTranspose.M24 * worldPlane.Y + invTranspose.M34 * worldPlane.Z +
            invTranspose.M44 * worldPlane.W);
    }

    public static Matrix4x4 ApplyNear(Matrix4x4 projection, Vector4 cameraPlane)
    {
        if (cameraPlane.LengthSquared() < 1e-12f)
            return projection;
        // D3D11 uses a [0, 1] clip-depth range. Pick the far clip-space
        // corner and map it back through this projection, so the replacement
        // near plane still meets the original far plane. Using the OpenGL
        // z=-1 corner here reverses the aligned near plane and drops straight-
        // on recursive portal views.
        if (!Matrix4x4.Invert(projection, out Matrix4x4 inverseProjection))
            return projection;
        Vector4 farCorner = new(
            cameraPlane.X < 0f ? -1f : 1f,
            cameraPlane.Y < 0f ? -1f : 1f,
            1f,
            1f);
        Vector4 q = Vector4.Transform(farCorner, inverseProjection);
        float denom = Vector4.Dot(cameraPlane, q);
        if (MathF.Abs(denom) < 1e-8f)
            return projection;
        Vector4 c = cameraPlane * (1f / denom);
        projection.M13 = c.X;
        projection.M23 = c.Y;
        projection.M33 = c.Z;
        projection.M43 = c.W;
        return projection;
    }

    public static Matrix4x4 Apply(Matrix4x4 view, Matrix4x4 projection, Vector4 worldClipPlane)
    {
        if (worldClipPlane == Vector4.Zero)
            return projection;
        return ApplyNear(projection, WorldPlaneToCamera(view, worldClipPlane));
    }
}
