using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>MagnetGun</c> — Gilbert force on bodies in range; LMB repulse / RMB attract.</summary>
public sealed class MagnetWeapon : WeaponController
{
    private const float Permeability = 0.05f;
    private const float GunForce = 20f;
    private const float MaxForce = 1000f;
    private const float Range = 6f;
    private readonly List<uint> magnets = [];

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        if (player.SolidWorld is null) return;
        CollectMagnets(context, player);
        if (Primary && !input.SecondaryFireHeld)
            Apply(context, player, repulse: true, dt);
        else if (input.SecondaryFireHeld && !input.PrimaryFireHeld)
            Apply(context, player, repulse: false, dt);
    }

    private void CollectMagnets(GameContext context, SourcePlayer player)
    {
        magnets.Clear();
        Vector3 center = player.EyePosition + Vector3.Transform(Vector3.UnitZ, player.ViewRotation) * 0.5f;
        foreach (var hit in context.Physics.OverlapBox(center, new(Range, Range, Range), Quaternion.Identity,
                     PlayerPortalPlacement.PlacementMask))
        {
            if (hit.Body != 0 && !magnets.Contains(hit.Body))
                magnets.Add(hit.Body);
        }
    }

    private void Apply(GameContext context, SourcePlayer player, bool repulse, float dt)
    {
        Vector3 muzzle = player.EyePosition + Vector3.Transform(Vector3.UnitZ, player.ViewRotation) * 0.4f;
        Vector3 playerKick = Vector3.Zero;
        foreach (uint body in magnets)
        {
            var pose = context.Physics.GetPose(body);
            var f = Gilbert(muzzle, pose.Position);
            if (f.LengthSquared() < 1e-12f) continue;
            float magnetForce = GunForce;
            var impulse = f * magnetForce * (repulse ? -1f : 1f);
            if (impulse.Length() > MaxForce)
                impulse = Vector3.Normalize(impulse) * MaxForce;
            var velocity = context.Physics.GetVelocity(body);
            context.Physics.SetVelocity(body, velocity + impulse * dt);
            playerKick -= f * magnetForce * dt;
        }
        if (playerKick.LengthSquared() > 0 && playerKick.Length() < 2000f * dt)
            player.SetVelocity(player.Velocity + playerKick / 20f);
    }

    private static Vector3 Gilbert(Vector3 muzzle, Vector3 magnet)
    {
        var r = muzzle - magnet;
        float dist = r.Length();
        if (dist < 1e-3f) return Vector3.Zero;
        float scalar = Permeability * GunForce / (4f * MathF.PI * dist);
        return scalar * Vector3.Normalize(r);
    }
}