using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>LZM.ConsoleInputBlocked</c> equivalent for weapons.</summary>
internal static class WeaponInput
{
    public static bool IsConsoleBlocked(GameContext context) =>
        context.Paused || context.Overlay.Visible || context.WeaponRingMenuOpen;
}