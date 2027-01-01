using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Matches Luo.Rendering.Renderer.Frame oblique projection used by portal views.
internal static class PortalCameraMath
{
    private const float PortalNearClipUnity = 0.01905f;
    private const float ExitClipOffsetUnity = 0.0381f;
    private const float ClipCameraClearanceUnity = 0.01905f;

    internal static Vector4 ComputeExitClipPlane(PortalFrame exit, Vector3 cameraWorld)
    {
        Vector3 clipNormal = exit.Normal;
        float planeW = Vector3.Dot(clipNormal, exit.Position) - ExitClipOffsetUnity;
        float camDist = Vector3.Dot(clipNormal, cameraWorld) - planeW;
        if (camDist > -ClipCameraClearanceUnity)
            planeW += camDist + ClipCameraClearanceUnity;
        return new Vector4(clipNormal.X, clipNormal.Y, clipNormal.Z, -planeW);
    }

    internal static Matrix4x4 BuildViewProjection(CameraState camera, float aspect, Vector4 clipPlane)
    {
        Quaternion q = Quaternion.Normalize(camera.Rotation);
        Matrix4x4 view = Matrix4x4.CreateTranslation(-camera.Position) *
            Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(q));
        float near = MathF.Max(camera.Near, PortalNearClipUnity);
        float y = 1 / MathF.Tan(camera.VerticalFov * (MathF.PI / 360f));
        float x = y / aspect;
        float z = camera.Far / (camera.Far - near);
        Matrix4x4 projection = new(x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 1, 0, 0, -near * z, 0);
        if (clipPlane != Vector4.Zero)
            projection = PortalObliqueClip.Apply(view, projection, clipPlane);
        // Unity GL.GetGPUProjectionMatrix(projection, true) flips RenderTexture Y.
        projection.M22 = -projection.M22;
        return view * projection;
    }

    internal static (Vector3 Normal, float Distance)[] BuildFrustumPlanesFromViewProjection(Matrix4x4 vp)
    {
        static (Vector3 Normal, float Distance) NormalizePlane(Vector3 normal, float distance)
        {
            float len = normal.Length();
            if (len < 1e-12f) return (Vector3.UnitY, 0);
            float inv = 1f / len;
            return (normal * inv, distance * inv);
        }

        return
        [
            NormalizePlane(new(vp.M14 + vp.M11, vp.M24 + vp.M21, vp.M34 + vp.M31), vp.M44 + vp.M41),
            NormalizePlane(new(vp.M14 - vp.M11, vp.M24 - vp.M21, vp.M34 - vp.M31), vp.M44 - vp.M41),
            NormalizePlane(new(vp.M14 + vp.M12, vp.M24 + vp.M22, vp.M34 + vp.M32), vp.M44 + vp.M42),
            NormalizePlane(new(vp.M14 - vp.M12, vp.M24 - vp.M22, vp.M34 - vp.M32), vp.M44 - vp.M42),
            NormalizePlane(new(vp.M14 + vp.M13, vp.M24 + vp.M23, vp.M34 + vp.M33), vp.M44 + vp.M43),
            NormalizePlane(new(vp.M14 - vp.M13, vp.M24 - vp.M23, vp.M34 - vp.M33), vp.M44 - vp.M43)
        ];
    }
}
