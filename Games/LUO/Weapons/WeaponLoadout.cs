using Luo.Engine;
using LUO.Game.Movement;
using LUO.Game.Weapons.Ring;

namespace LUO.Game.Weapons;

public enum WeaponKind { PortalGun, MagnetGun, LaserGun }

public sealed class WeaponLoadout
{
    private readonly WeaponController[] weapons;
    private int active;
    private int lastActive = -1;

    public RingMenu Ring { get; }
    public PlayerPortalPlacement PortalPlacement { get; }
    public WeaponKind ActiveKind => (WeaponKind)active;

    private WeaponLoadout(WeaponController[] weapons, PlayerPortalPlacement placement)
    {
        this.weapons = weapons;
        PortalPlacement = placement;
        Ring = WeaponRingCatalog.CreateRoot(Select);
    }

    public bool RingMenuOpen => Ring.IsOpen;

    public static WeaponLoadout? CreateForLevel(string levelId, Action refreshPortals, Action<string>? notify = null)
    {
        if (levelId is not (LuoGameModule.FirstLevel or LuoGameModule.PortalLabLevel))
            return null;
        var placement = new PlayerPortalPlacement();
        var list = new WeaponController[]
        {
            new PortalPlacementWeapon(placement, refreshPortals, notify),
            new MagnetWeapon(),
            new LaserWeapon { PortalPlacement = placement },
        };
        return new WeaponLoadout(list, placement);
    }

    public void Prepare() => SyncLockShoot();

    public void CycleNext()
    {
        if (weapons.Length == 0) return;
        active = (active + 1) % weapons.Length;
    }

    public void Select(int index)
    {
        if (index < 0 || index >= weapons.Length) return;
        active = index;
    }

    public void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        context.WeaponRingMenuOpen = Ring.IsOpen;
        bool inputBlocked = WeaponInput.IsConsoleBlocked(context);
        PortalPlacement.UpdatePlacementGates(player);

        if (PressedKey(input, "D1", "Digit1")) { Select(0); Ring.Close(); }
        if (PressedKey(input, "D2", "Digit2")) { Select(1); Ring.Close(); }
        if (PressedKey(input, "D3", "Digit3")) { Select(2); Ring.Close(); }
        if (input.Pressed.Contains("MouseWheelUp")) CycleNext();

        if (Ring.IsOpen)
        {
            if (PressedKey(input, "Tab") || PressedKey(input, "Escape"))
                Ring.Close();
            else if (input.PrimaryFirePressed)
                Ring.TryActivatePrimary();
            foreach (var weapon in weapons)
                weapon.SampleInput(input, consoleInputBlocked: true);
            SyncLockShoot();
            context.WeaponRingMenuOpen = Ring.IsOpen;
            return;
        }

        if (PressedKey(input, "Tab"))
        {
            Ring.Open();
            context.WeaponRingMenuOpen = true;
            SyncLockShoot();
            return;
        }

        foreach (var weapon in weapons)
            weapon.SampleInput(input, inputBlocked);
        if (weapons.Length == 0) return;
        if (active != lastActive)
        {
            lastActive = active;
            context.Log($"[Weapon] {ActiveKind}");
        }
        SyncLockShoot();
        weapons[active].TickCooldown(dt);
        weapons[active].FixedUpdateWeapon(context, player, input, dt);
        context.WeaponRingMenuOpen = Ring.IsOpen;
    }

    public void PresentRing(GameContext context)
    {
        Ring.Present(context);
        if (context.Presentation is { } host && Ring.IsOpen)
        {
            host.PointerClick = p =>
            {
                Ring.TryActivatePrimary(p);
                context.WeaponRingMenuOpen = Ring.IsOpen;
            };
        }
        Ring.Draw(context);
    }

    private void SyncLockShoot()
    {
        bool block = Ring.IsOpen;
        for (int i = 0; i < weapons.Length; i++)
            weapons[i].LockShoot = !block && i == active;
    }

    private static bool PressedKey(InputState input, params string[] names)
    {
        foreach (var name in names)
            if (input.Pressed.Contains(name)) return true;
        return false;
    }
}