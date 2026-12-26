using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>LaserWeapon</c> — recursive beam (portal/reflector/receiver) with LineRenderer + sparks VFX.</summary>
public sealed class LaserWeapon : WeaponController
{
    private const uint RayMask = uint.MaxValue & ~(1u << 2);
    private const float AimDistanceUu = 250f;
    private readonly List<LaserBeamSegment> segments = [];
    private readonly List<(Vector3 Point, Vector3 Normal)> impacts = [];

    public Func<IReadOnlyList<PortalPassage>>? GetPassages { get; init; }
    public ParticleSystem? Particles { get; set; }
    private readonly Vector3[] recentImpactPositions = new Vector3[64];
    private readonly float[] recentImpactLifetime = new float[64];
    private int recentImpactCount;

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        for (int i = recentImpactCount - 1; i >= 0; i--)
        {
            recentImpactLifetime[i] -= Math.Max(0, dt);
            if (recentImpactLifetime[i] > 0) continue;
            int last = --recentImpactCount;
            recentImpactPositions[i] = recentImpactPositions[last];
            recentImpactLifetime[i] = recentImpactLifetime[last];
        }
        if (!Primary || player.SolidWorld is null) { ClearParticleInputs(); return; }

        Vector3 origin = player.EyePosition;
        Vector3 forward = AimDirection(player);
        var passages = GetPassages?.Invoke() ?? Array.Empty<PortalPassage>();
        LaserBeamTrace.Trace(player.SolidWorld, context.Level.Objects, origin, forward, passages, segments, impacts);
        Particles?.ClearInputs();
        foreach (var segment in segments) Particles?.AddLineSegment(segment.Start, segment.End);
        foreach (var (point, _) in impacts)
        {
            bool recent = false;
            for (int i = 0; i < recentImpactCount; i++)
                if ((recentImpactPositions[i] - point).LengthSquared() < 0.01f) { recent = true; break; }
            if (recent) continue;
            Particles?.AddImpact(point);
            int slot = recentImpactCount < recentImpactPositions.Length ? recentImpactCount++ : 0;
            recentImpactPositions[slot] = point;
            recentImpactLifetime[slot] = 0.5f;
        }
    }

    internal void ClearParticleInputs() => Particles?.ClearInputs();

    private Vector3 AimDirection(SourcePlayer player)
    {
        Vector3 forward = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, player.ViewRotation));
        Vector3 origin = player.EyePosition;
        if (player.SolidWorld is { } aimWorld &&
            aimWorld.Raycast(origin, forward * AimDistanceUu, RayMask, ignore: 0)
            is { } hit)
        {
            var aim = hit.Point - origin;
            if (aim.LengthSquared() > 1e-8f && Vector3.Dot(aim, forward) > 0) return Vector3.Normalize(aim);
        }
        return forward;
    }
}
