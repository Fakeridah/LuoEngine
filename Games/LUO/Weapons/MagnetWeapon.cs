using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>MagnetGun</c> — trigger volume collects <c>Magnet</c> bodies; Gilbert force in FixedUpdate.</summary>
public sealed class MagnetWeapon : WeaponController
{
    private const float DefaultGunForce = 20f;
    private const float MaxForce = 1000f;
    private const float Range = 6f;
    private readonly HashSet<uint> trackedBodies = [];
    private readonly Dictionary<uint, MagnetSample> magnets = [];
    private readonly record struct MagnetSample(uint Body, float Force, float Permeability);

    public ParticleSystem? Particles { get; set; }
    private bool? particleEmission;

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        if (player.SolidWorld is null) { SetParticleEmission(false, null); return; }
        UpdateTrackedMagnets(context, player);
        bool repulse = Primary && !input.SecondaryFireHeld;
        bool attract = input.SecondaryFireHeld && !input.PrimaryFireHeld;
        if (repulse)
        {
            SetParticleEmission(true, Muzzle(player));
            ApplyForces(context, player, attract: false, dt);
        }
        else if (attract)
        {
            SetParticleEmission(true, Muzzle(player));
            ApplyForces(context, player, attract: true, dt);
        }
        else SetParticleEmission(false, null);
    }

    internal void SetParticleEmission(bool active, Vector3? muzzle)
    {
        if (Particles is null) return;
        if (active && muzzle is { } position)
            Particles.Pose = Matrix4x4.CreateTranslation(position);
        if (particleEmission == active) return;
        Particles.SetParameter("EmissionRate", active ? 20f : 0f);
        particleEmission = active;
    }

    private void UpdateTrackedMagnets(GameContext context, SourcePlayer player)
    {
        var seen = new HashSet<uint>();
        Vector3 center = player.EyePosition + Vector3.Transform(Vector3.UnitZ, player.ViewRotation) * 0.5f;
        foreach (var hit in context.Physics.OverlapBox(center, new(Range, Range, Range), Quaternion.Identity,
                     PlayerPortalPlacement.PlacementMask))
        {
            if (hit.Body == 0) continue;
            var obj = WeaponGameplayTags.FindObject(context.Level.Objects, hit.Entity);
            if (!WeaponGameplayTags.IsMagnet(obj) && obj?.Collider?.Motion is not MotionKind.Dynamic) continue;
            seen.Add(hit.Body);
            float force = WeaponGameplayTags.MagnetForce(obj) * DefaultGunForce;
            float permeability = WeaponGameplayTags.MagnetPermeability(obj);
            magnets[hit.Body] = new(hit.Body, force, permeability);
        }
        trackedBodies.RemoveWhere(b => !seen.Contains(b));
        foreach (uint body in seen) trackedBodies.Add(body);
        foreach (uint body in magnets.Keys.Where(b => !seen.Contains(b)).ToList()) magnets.Remove(body);
    }

    private static Vector3 Muzzle(SourcePlayer player) =>
        player.EyePosition + Vector3.Transform(Vector3.UnitZ, player.ViewRotation) * 0.4f;

    private void ApplyForces(GameContext context, SourcePlayer player, bool attract, float dt)
    {
        Vector3 muzzle = Muzzle(player);
        Vector3 playerKick = Vector3.Zero;
        foreach (uint body in trackedBodies)
        {
            if (!magnets.TryGetValue(body, out var sample)) continue;
            var pose = context.Physics.GetPose(body);
            var f = Gilbert(muzzle, pose.Position, sample.Permeability, sample.Force);
            if (f.LengthSquared() < 1e-12f) continue;
            var impulse = f * (attract ? 1f : -1f);
            if (impulse.Length() > MaxForce) impulse = Vector3.Normalize(impulse) * MaxForce;
            var velocity = context.Physics.GetVelocity(body);
            context.Physics.SetVelocity(body, velocity + impulse * dt);
            playerKick -= f * dt;
        }
        if (playerKick.LengthSquared() > 0 && playerKick.Length() < 2000f * dt)
            player.SetVelocity(player.Velocity + playerKick / 20f);
    }

    private static Vector3 Gilbert(Vector3 muzzle, Vector3 magnet, float permeability, float magnetForce)
    {
        var r = muzzle - magnet;
        float dist = r.Length();
        if (dist < 1e-3f) return Vector3.Zero;
        float scalar = permeability * magnetForce / (4f * MathF.PI * dist);
        return scalar * Vector3.Normalize(r);
    }
}
