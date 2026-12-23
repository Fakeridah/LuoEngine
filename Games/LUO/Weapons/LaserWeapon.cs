using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Stub for Unity <c>Ridah.Weapon.LaserWeapon</c> (T-M12).</summary>
public sealed class LaserWeapon : WeaponController
{
    public override void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (!LockShoot || !input.PrimaryFirePressed) return;
        context.Log("[LaserWeapon] primary fire (not implemented)");
    }
}