using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Stub for Unity <c>MagnetGun</c> (T-M12); logs until magnet sim is ported.</summary>
public sealed class MagnetWeapon : WeaponController
{
    public override void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (!LockShoot || !input.PrimaryFirePressed) return;
        context.Log("[MagnetGun] primary fire (not implemented)");
    }
}