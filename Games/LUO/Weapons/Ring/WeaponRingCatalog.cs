namespace LUO.Game.Weapons.Ring;

/// <summary>Ring after Portal / Pointer / Magnet pickups. Empty slots keep Unity's default white square (Icon Image sprite = null).</summary>
public static class WeaponRingCatalog
{
    public static RingMenu CreateRoot(Action<int> selectWeapon)
    {
        // Matches Unity Player.prefab + ChoiceMenu (clockwise from 12 o'clock):
        // 0 PickUp (T_1_cursor_al) · 1 Pointer (PointerIcon) · 2 PortalGun (TaichiIcon)
        // 3 LaserGun (symbols/4 brick) · 4 MagnetGun (symbols/green) · 5-6 particle weapons
        var elements = new RingElement[]
        {
            new() { Name = "PickUp", Icon = RingSprite.PickUpCursor, Trigger = true },
            new() { Name = "Pointer", Icon = RingSprite.Pointer, Trigger = true },
            new() { Name = "PortalGun", Icon = RingSprite.PortalTaichi, Events = () => selectWeapon(0) },
            new() { Name = "LaserGun", Icon = RingSprite.Four, Events = () => selectWeapon(2) },
            new() { Name = "MagnetGun", Icon = RingSprite.Green, Events = () => selectWeapon(1) },
            new() { Name = "ParticleWeapon", Icon = RingSprite.Blue, Events = () => selectWeapon(3) },
            new() { Name = "ParticleBullet", Icon = RingSprite.Red, Events = () => selectWeapon(4) },
        };
        return new RingMenu(new Ring { Elements = [.. elements] });
    }
}
