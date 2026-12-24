using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Port of Unity <c>Ridah.Weapon.WeaponController</c> — input gate + fixed-step weapon tick.</summary>
public abstract class WeaponController
{
    /// <summary>Unity misnamed gate: fire only when <c>true</c>.</summary>
    public bool LockShoot { get; set; }

    protected bool Primary { get; private set; }
    protected bool Secondary { get; private set; }
    protected bool Alternate { get; private set; }
    protected float TimeToFire { get; private set; }

    public virtual void SampleInput(InputState input, bool consoleInputBlocked)
    {
        if (consoleInputBlocked)
        {
            Primary = Secondary = Alternate = false;
            return;
        }
        bool primaryHeld = input.PrimaryFireHeld;
        bool secondaryHeld = input.SecondaryFireHeld;
        bool alternateHeld = input.AlternateFireHeld;
        bool gated = LockShoot;
        Primary = primaryHeld && gated;
        Secondary = !primaryHeld && secondaryHeld && gated;
        Alternate = !primaryHeld && !secondaryHeld && alternateHeld && gated;
    }

    public void TickCooldown(float fixedDeltaTime) =>
        TimeToFire = MathF.Max(0, TimeToFire - fixedDeltaTime);

    protected void ArmCooldown(float seconds) => TimeToFire = seconds;

    public abstract void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt);

    /// <summary>Display-frame weapon tick (Unity Update). Portal gun placement uses this path.</summary>
    public virtual void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }
}