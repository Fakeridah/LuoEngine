namespace LUO.Game.Weapons.Ring;

/// <summary>LUO weapon ring — 8 slots like Unity <c>SegmentCount</c>, weapons filled at pickup indices 0..2.</summary>
public static class WeaponRingCatalog
{
    private static RingElement Slot() => new() { Name = "", Trigger = false };

    public static RingMenu CreateRoot(Action<int> selectWeapon)
    {
        var elements = new RingElement[8];
        elements[0] = new RingElement { Name = "PortalGun", Icon = RingSprite.Blue, Events = () => selectWeapon(0) };
        elements[1] = new RingElement { Name = "MagnetGun", Icon = RingSprite.Red, Events = () => selectWeapon(1) };
        elements[2] = new RingElement { Name = "LaserGun", Icon = RingSprite.Yellow, Events = () => selectWeapon(2) };
        for (int i = 3; i < 8; i++)
            elements[i] = Slot();
        return new RingMenu(new Ring { Elements = [.. elements] });
    }
}