using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity ParticleWeapon: primary and secondary continuously emit their glow effects.</summary>
public sealed class ParticleWeapon : WeaponController
{
    private const float FireRate = 250f;
    private readonly ParticleSystem primary;
    private readonly ParticleSystem secondary;

    public ParticleWeapon(ParticleSystem primary, ParticleSystem secondary)
    {
        this.primary = primary;
        this.secondary = secondary;
        primary.SetEmitterRate("WhiteGlow", 0);
        secondary.SetEmitterRate("BlackGlow", 0);
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        var pose = ParticleMuzzle(player);
        primary.Pose = pose;
        secondary.Pose = pose;
        primary.SetEmitterRate("WhiteGlow", input.PrimaryFireHeld && LockShoot ? FireRate : 0);
        secondary.SetEmitterRate("BlackGlow", input.SecondaryFireHeld && !input.PrimaryFireHeld && LockShoot ? FireRate : 0);
    }

    internal void Clear()
    {
        primary.SetEmitterRate("WhiteGlow", 0);
        secondary.SetEmitterRate("BlackGlow", 0);
    }

    private static Matrix4x4 ParticleMuzzle(SourcePlayer player) =>
        Matrix4x4.CreateTranslation(player.EyePosition +
            Vector3.Transform(new Vector3(0, 0, 0.62f), player.ViewRotation));
}

/// <summary>Unity ParticleBullet: primary fire emits Sparks while held.</summary>
public sealed class ParticleBulletWeapon : WeaponController
{
    private const float FireRate = 10f;
    private readonly ParticleSystem sparks;

    public ParticleBulletWeapon(ParticleSystem sparks)
    {
        this.sparks = sparks;
        sparks.SetEmitterRate("Sparks", 0);
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        sparks.Pose = Matrix4x4.CreateTranslation(player.EyePosition +
            Vector3.Transform(new Vector3(0, 0, 0.62f), player.ViewRotation));
        sparks.SetEmitterRate("Sparks", input.PrimaryFireHeld && LockShoot ? FireRate : 0);
    }

    internal void Clear()
    {
        sparks.SetEmitterRate("Sparks", 0);
    }
}
