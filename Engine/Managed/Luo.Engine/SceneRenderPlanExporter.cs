using System.Numerics;
using System.Text.Json;

namespace Luo.Engine;

public static class SceneRenderPlanExporter
{
    public static SceneRenderPlanDto Export(GameContext context, Func<SceneObject, ProcMeshBufferDto?>? resolveProcMesh = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var level = context.Level;
        var plan = context.Rendering;
        var dto = new SceneRenderPlanDto
        {
            ShadowResolution = plan.ShadowResolution,
            RenderScalePercent = plan.RenderScalePercent,
            Ambient = level.Ambient,
            LightDirection = Vector3.Normalize(level.LightDirection),
            LightColor = level.LightColor,
            LightIntensity = level.LightIntensity,
            Camera = ToCamera(context.Camera)
        };
        foreach (var light in plan.LocalLights)
            dto.LocalLights.Add(new LocalLightDto
            {
                Position = V(light.Position), Range = light.Range, Color = V(light.Color), Intensity = light.Intensity
            });
        foreach (var txt in plan.Main.ScreenTexts)
            dto.Hud.ScreenTexts.Add(new ScreenTextDto
            {
                Text = txt.Text, Rect = new[] { txt.Rect.X, txt.Rect.Y, txt.Rect.Z, txt.Rect.W },
                Color = new[] { txt.Color.X, txt.Color.Y, txt.Color.Z, txt.Color.W }, FontSize = txt.FontSize
            });
        foreach (var hud in context.HudLines)
            dto.Hud.ScreenTexts.Add(new ScreenTextDto { Text = hud, Rect = new[] { 16f, 48f + dto.Hud.ScreenTexts.Count * 20f, 600f, 24f }, FontSize = 14f });

        dto.Views.Add(new RenderViewDto { IsMain = true, Camera = dto.Camera!, ClipPlane = V(plan.MainClipPlane) });
        foreach (var view in plan.Views)
            dto.Views.Add(new RenderViewDto
            {
                Target = view.Target,
                Camera = ToCamera(view.Camera),
                ClipPlane = V(view.ClipPlane)
            });

        foreach (var obj in level.Objects)
        {
            if (!obj.Visible || plan.Main.HiddenObjects.Contains(obj.Id)) continue;
            string meshKey;
            if (resolveProcMesh is not null && resolveProcMesh(obj) is { } buffer)
            {
                meshKey = "procmesh:" + buffer.CacheKey;
                dto.Meshes.TryAdd(meshKey, buffer);
            }
            else
                meshKey = "legacy:" + obj.Mesh.ToLowerInvariant();

            string matKey = "mat:" + obj.Id;
            dto.Materials.TryAdd(matKey, ToMaterial(obj.Material));
            Matrix4x4 world = Matrix4x4.CreateScale(obj.Scale) *
                Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(obj.Rotation)) *
                Matrix4x4.CreateTranslation(obj.Position);
            dto.Drawables.Add(new DrawableDto { ObjectId = obj.Id, MeshKey = meshKey, MaterialKey = matKey, WorldMatrix = M(world) });
        }
        return dto;
    }

    public static string ExportJson(GameContext context, Func<SceneObject, ProcMeshBufferDto?>? resolveProcMesh = null) =>
        JsonSerializer.Serialize(Export(context, resolveProcMesh), LuoJson.Options);

    private static CameraStateDto ToCamera(CameraState c) => new()
    {
        Position = V(c.Position),
        Rotation = new[] { c.Rotation.X, c.Rotation.Y, c.Rotation.Z, c.Rotation.W },
        VerticalFov = c.VerticalFov, Near = c.Near, Far = c.Far
    };

    private static LitMaterialDto ToMaterial(LitMaterial m) => new()
    {
        BaseColor = new[] { m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z, m.BaseColor.W },
        Metallic = m.Metallic, Smoothness = m.Smoothness, DoubleSided = m.DoubleSided
    };

    private static float[] V(Vector3 v) => new[] { v.X, v.Y, v.Z };
    private static float[] V(Vector4 v) => new[] { v.X, v.Y, v.Z, v.W };

    private static float[] M(Matrix4x4 m) =>
    [
        m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24,
        m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44
    ];
}