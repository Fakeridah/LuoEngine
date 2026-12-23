using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

public sealed class WeaponLoadout
{
    private readonly WeaponController[] weapons;
    private int active;

    public PlayerPortalPlacement PortalPlacement { get; }

    private WeaponLoadout(WeaponController[] weapons, PlayerPortalPlacement placement)
    {
        this.weapons = weapons;
        PortalPlacement = placement;
    }

    public static WeaponLoadout? CreateForLevel(string levelId, Action refreshPortals)
    {
        if (levelId is not (LuoGameModule.FirstLevel or LuoGameModule.PortalLabLevel))
            return null;
        var placement = new PlayerPortalPlacement();
        var list = new WeaponController[]
        {
            new PortalPlacementWeapon(placement, refreshPortals),
            new MagnetWeapon(),
            new LaserWeapon(),
        };
        return new WeaponLoadout(list, placement);
    }

    public void CycleNext()
    {
        if (weapons.Length == 0) return;
        active = (active + 1) % weapons.Length;
    }

    public void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (input.Pressed.Contains("Digit1")) active = 0;
        if (input.Pressed.Contains("Digit2")) active = 1;
        if (input.Pressed.Contains("Digit3")) active = 2;
        if (input.Pressed.Contains("MouseWheelUp")) CycleNext();
        if (weapons.Length == 0) return;
        weapons[active].FixedUpdate(context, player, input, dt);
    }
}