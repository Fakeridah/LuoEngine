namespace LUO.Game.Weapons.Ring;

/// <summary>LUO weapon ring data (Unity <c>Ring</c> + <c>RingElement.events</c>).</summary>
public static class WeaponRingCatalog
{
    public static RingMenu CreateRoot(Action<int> selectWeapon) =>
        new(new Ring
        {
            Elements =
            [
                new RingElement { Name = "PortalGun", Icon = RingSprite.Blue, Events = () => selectWeapon(0) },
                new RingElement { Name = "MagnetGun", Icon = RingSprite.Red, Events = () => selectWeapon(1) },
                new RingElement { Name = "LaserGun", Icon = RingSprite.Yellow, Events = () => selectWeapon(2) },
            ]
        });
}