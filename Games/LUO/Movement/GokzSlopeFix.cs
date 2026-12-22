using System.Numerics;

namespace LUO.Game.Movement;

// GOKZ SlopeFix applies only when a newly landed walkable slope increases horizontal speed.
public static class GokzSlopeFix
{
    public static Vector3 Apply(Vector3 velocity, Vector3 normal, Vector3 up)
    {
        float slope = Vector3.Dot(normal, up);
        if (slope < .7f || slope >= .999999f) return velocity;
        Vector3 horizontal = velocity - up * Vector3.Dot(velocity, up);
        Vector3 horizontalNormal = normal - up * slope;
        Vector3 clipped = horizontal - horizontalNormal * Vector3.Dot(velocity, normal);
        float correction = Vector3.Dot(clipped, normal);
        if (correction < 0) clipped -= horizontalNormal * correction;
        clipped -= up * Vector3.Dot(clipped, up);
        return clipped.LengthSquared() > horizontal.LengthSquared() ? clipped : velocity;
    }
}
