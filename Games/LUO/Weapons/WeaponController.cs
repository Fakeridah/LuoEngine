using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Port of Unity <c>Ridah.Weapon.WeaponController</c> (fixed-step weapon tick).</summary>
public abstract class WeaponController
{
    /// <summary>When false, fire actions are ignored (Unity <c>lockShoot</c> gate).</summary>
    public bool LockShoot { get; set; } = true;

    public virtual void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt) { }
}