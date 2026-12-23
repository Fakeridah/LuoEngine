using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game.Weapons;

internal static class LaserBeamDraw
{
    private const float StampSpacing = 0.08f;

    public static void Emit(SceneRenderFeatures output, IReadOnlyList<LaserBeamSegment> segments,
        IReadOnlyList<(Vector3 Point, Vector3 Normal)> impacts, Quaternion viewRotation)
    {
        WeaponBeamVfx.EmitLaser(output, segments);
        foreach (var seg in segments)
        {
            Vector3 delta = seg.End - seg.Start;
            float len = delta.Length();
            if (len < 1e-4f) continue;
            Vector3 dir = delta / len;
            for (float d = 0; d <= len; d += StampSpacing * 2.5f)
            {
                var point = seg.Start + dir * d;
                var normal = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
                if (normal.LengthSquared() < 1e-6f) normal = Vector3.UnitX;
                output.Decals.Add(PaintTool.Project(point, normal, viewRotation, "yellow", 1.5f));
            }
        }
        foreach (var (point, normal) in impacts)
            output.Decals.Add(PaintTool.Project(point, normal, viewRotation, "red", PaintSize.Small));
    }
}