using Luo.Engine;

namespace LUO.Game.Gameplay;

// Scene-authored renderer flags apply to static objects in every view.
// Dynamic portal surfaces and paint marks retain their independently assigned flags.
public static class SceneLighting
{
    public static void Apply(LevelData level, SceneRenderPlan plan)
    {
        plan.TextureAnisotropy.Clear();
        foreach (var (path, anisotropy) in level.TextureAnisotropy)
            plan.TextureAnisotropy.Add(path, anisotropy);
        plan.TextureFilters.Clear();
        foreach (var (path, filter) in level.TextureFilters)
            plan.TextureFilters.Add(path, filter);
        Apply(level.Objects, plan.Main);
        UnityTestEnvironment.Apply(level, plan);
        if (level.Id == LuoGameModule.FirstLevel)
        {
            // The first scene uses Unity's default procedural sky. The shared
            // Test_A capture approximates its sky and ambient probe.
            plan.Skybox = new(UnityTestEnvironment.SkyTexture);
            plan.ImageBasedLighting = new(UnityTestEnvironment.SkyTexture, PreserveSceneAmbient: false);
            plan.Main.AmbientProbe = UnityTestEnvironment.CreateProbe();
        }
    }

    public static void Apply(IEnumerable<SceneObject> objects, SceneRenderFeatures features)
    {
        foreach (var obj in objects)
            if (obj.Visible && obj.Properties.TryGetValue("castsMainShadow", out var value) &&
                string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
                features.NonShadowCasters.Add(obj.Id);
    }
}
