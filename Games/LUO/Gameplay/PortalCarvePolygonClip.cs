using System.Numerics;

namespace LUO.Game.Gameplay;

/// <summary>Unity <c>Portal.cs:3570-3606</c> axis-aligned polygon clip for mesh/box carve pockets.</summary>
internal static class PortalCarvePolygonClip
{
    internal static List<Vector3> ClipToHalfPlane(
        List<Vector3> polygon, int coordinate, float value, bool keepGreater)
    {
        var output = new List<Vector3>();
        if (polygon.Count < 3) return output;
        const float epsilon = 1e-6f;
        for (int i = 0; i < polygon.Count; i++)
        {
            Vector3 current = polygon[i];
            Vector3 next = polygon[(i + 1) % polygon.Count];
            float currentDistance = keepGreater ? current[coordinate] - value : value - current[coordinate];
            float nextDistance = keepGreater ? next[coordinate] - value : value - next[coordinate];
            bool currentInside = currentDistance >= -epsilon;
            bool nextInside = nextDistance >= -epsilon;
            if (currentInside) output.Add(current);
            if (currentInside != nextInside)
            {
                float denominator = currentDistance - nextDistance;
                float t = MathF.Abs(denominator) > epsilon ? currentDistance / denominator : 0f;
                output.Add(Vector3.Lerp(current, next, t));
            }
        }
        return output;
    }
}