using Luo.Engine;

namespace LUO.Game.Gameplay;

// Scene-authored renderer flags apply to static objects in every view.
// Dynamic portal surfaces and paint marks retain their independently assigned flags.
public static class SceneLighting
{
    public static void Apply(LevelData level, SceneRenderPlan plan)
    {
        Apply(level.Objects, plan.Main);
        UnityTestEnvironment.Apply(level, plan);
    }

    public static void Apply(IEnumerable<SceneObject> objects, SceneRenderFeatures features)
    {
        foreach (var obj in objects)
            if (obj.Visible && obj.Properties.TryGetValue("castsMainShadow", out var value) &&
                string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
                features.NonShadowCasters.Add(obj.Id);
    }
}
