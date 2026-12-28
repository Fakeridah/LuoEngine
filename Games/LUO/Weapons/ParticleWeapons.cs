using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity ParticleWeapon: primary and secondary continuously emit their glow effects.</summary>
public sealed class ParticleWeapon : WeaponController
{
    private readonly ParticleSystem primary;
    private readonly ParticleSystem secondary;

    public ParticleWeapon(ParticleSystem primary, ParticleSystem secondary)
    {
        this.primary = primary;
        this.secondary = secondary;
        primary.Pause();
        secondary.Pause();
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        var pose = ParticleMuzzle(player);
        primary.Pose = pose;
        secondary.Pose = pose;
        Set(primary, input.PrimaryFireHeld && LockShoot);
        Set(secondary, input.SecondaryFireHeld && !input.PrimaryFireHeld && LockShoot);
    }

    internal void Clear() { primary.Pause(); secondary.Pause(); }

    private static void Set(ParticleSystem system, bool emitting)
    {
        if (emitting && system.State == ParticleSystemPlaybackState.Paused) system.Resume();
        else if (!emitting && system.State == ParticleSystemPlaybackState.Playing) system.Pause();
    }

    private static Matrix4x4 ParticleMuzzle(SourcePlayer player) =>
        Matrix4x4.CreateTranslation(player.EyePosition +
            Vector3.Transform(new Vector3(0, 0, 0.62f), player.ViewRotation));
}

/// <summary>Unity ParticleBullet: primary fire emits Sparks while held.</summary>
public sealed class ParticleBulletWeapon : WeaponController
{
    private readonly ParticleSystem sparks;

    public ParticleBulletWeapon(ParticleSystem sparks)
    {
        this.sparks = sparks;
        sparks.Pause();
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        sparks.Pose = Matrix4x4.CreateTranslation(player.EyePosition +
            Vector3.Transform(new Vector3(0, 0, 0.62f), player.ViewRotation));
        if (input.PrimaryFireHeld && LockShoot && sparks.State == ParticleSystemPlaybackState.Paused)
            sparks.Resume();
        else if ((!input.PrimaryFireHeld || !LockShoot) && sparks.State == ParticleSystemPlaybackState.Playing)
            sparks.Pause();
    }

    internal void Clear()
    {
        if (sparks.State == ParticleSystemPlaybackState.Playing) sparks.Pause();
    }
}
