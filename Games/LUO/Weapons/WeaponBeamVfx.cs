using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Screen-space beam / muzzle bursts (Unity LineRenderer + Magnet VFX stand-in).</summary>
internal static class WeaponBeamVfx
{
    private const float LaserSparkSpacing = 0.1f;

    public static void EmitLaser(SceneRenderFeatures output, IReadOnlyList<LaserBeamSegment> segments)
    {
        var particles = new List<SceneParticle>();
        var color = new Vector4(1f, 0.88f, 0.32f, 0.92f);
        foreach (var seg in segments)
        {
            Vector3 delta = seg.End - seg.Start;
            float len = delta.Length();
            if (len < 1e-4f) continue;
            Vector3 dir = delta / len;
            for (float d = 0; d <= len; d += LaserSparkSpacing)
                particles.Add(new(seg.Start + dir * d, new(0.07f, 0.07f), color));
        }
        if (particles.Count > 0)
            output.ParticleBatches.Add(new SceneParticleBatch(particles, Blend: SceneParticleBlend.Additive));
    }

    public static void EmitMagnetMuzzle(SceneRenderFeatures output, Vector3 muzzle, bool attract)
    {
        var color = attract
            ? new Vector4(0.35f, 0.65f, 1f, 0.85f)
            : new Vector4(1f, 0.42f, 0.18f, 0.85f);
        var particles = new List<SceneParticle>(20);
        for (int i = 0; i < 20; i++)
        {
            float a = i * (MathF.PI * 2f / 20f);
            var ring = new Vector3(MathF.Cos(a) * 0.12f, MathF.Sin(a) * 0.12f, 0);
            particles.Add(new(muzzle + ring, new(0.055f, 0.055f), color));
        }
        output.ParticleBatches.Add(new SceneParticleBatch(particles, Blend: SceneParticleBlend.Additive));
    }
}