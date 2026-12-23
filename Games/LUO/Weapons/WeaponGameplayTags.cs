using Luo.Engine;

namespace LUO.Game.Weapons;

internal static class WeaponGameplayTags
{
    public static bool IsReflector(SceneObject? obj) =>
        obj != null && Matches(obj, "reflector");

    public static bool IsLaserReceiver(SceneObject? obj) =>
        obj != null && Matches(obj, "laserReceiver", "laserReciver");

    // Unity LaserWeapon.cs:181: hit.transform.CompareTag("Enemy") -> LaserManager.isEmit = false.
    public static bool IsEnemy(SceneObject? obj) =>
        obj != null && (string.Equals(obj.Tag, "Enemy", StringComparison.OrdinalIgnoreCase) ||
            Matches(obj, "enemy"));

    public static bool IsMagnet(SceneObject? obj) =>
        obj != null && (Matches(obj, "magnet") || obj.Properties.ContainsKey("magnetForce"));

    public static float MagnetForce(SceneObject? obj)
    {
        if (obj is null) return 1f;
        if (float.TryParse(obj.Properties.GetValueOrDefault("magnetForce"),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float f) && f > 0)
            return f;
        return 1f;
    }

    public static float MagnetPermeability(SceneObject? obj)
    {
        if (obj is null) return 0.05f;
        if (float.TryParse(obj.Properties.GetValueOrDefault("permeability"),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float f) && f > 0)
            return f;
        return 0.05f;
    }

    private static bool Matches(SceneObject obj, params string[] roles)
    {
        string role = obj.Properties.GetValueOrDefault("role") ?? "";
        if (roles.Any(r => role.Equals(r, StringComparison.OrdinalIgnoreCase))) return true;
        string tag = obj.Properties.GetValueOrDefault("tag") ?? "";
        return roles.Any(r => tag.Equals(r, StringComparison.OrdinalIgnoreCase));
    }

    public static SceneObject? FindObject(IReadOnlyList<SceneObject> objects, uint entityId)
    {
        foreach (var o in objects)
            if (o.Id == entityId) return o;
        return null;
    }
}