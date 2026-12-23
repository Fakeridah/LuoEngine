using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>PortalPlacement</c> — probe-friendly ray, placement gates, crosshair state.</summary>
public sealed class PortalPlacementWeapon : WeaponController
{
    private const float MaxDistanceUu = 250f;

    private readonly PlayerPortalPlacement placement;
    private readonly Action onPlaced;
    private readonly Action<string>? onNotify;
    private bool primaryLatch;
    private bool secondaryLatch;

    public PortalPlacementWeapon(PlayerPortalPlacement placement, Action onPlaced, Action<string>? onNotify = null)
    {
        this.placement = placement;
        this.onPlaced = onPlaced;
        this.onNotify = onNotify;
    }

    public override void SampleInput(InputState input, bool consoleInputBlocked)
    {
        base.SampleInput(input, consoleInputBlocked);
        if (consoleInputBlocked) { primaryLatch = secondaryLatch = false; return; }
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        if (!LockShoot || player.SolidWorld is not { } world) return;
        bool firePrimary = input.PrimaryFirePressed && !primaryLatch;
        bool fireSecondary = input.SecondaryFirePressed && !secondaryLatch;
        primaryLatch = input.PrimaryFireHeld;
        secondaryLatch = input.SecondaryFireHeld;
        if (firePrimary)
            TryFire(context, player, world, portalIndex: 0);
        else if (fireSecondary)
            TryFire(context, player, world, portalIndex: 1);
    }

    private void TryFire(GameContext context, SourcePlayer player, SourceBrushWorld world, int portalIndex)
    {
        if (!placement.PairActive)
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: portal pair is inactive");
            return;
        }
        if (!placement.GunActive)
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: portal gun is inactive");
            return;
        }
        if (!placement.CanPlace(portalIndex))
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: player is inside this portal's trigger");
            return;
        }
        if (!LockShoot)
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: weapon cooldown");
            return;
        }

        Vector3 origin = player.EyePosition;
        Vector3 forward = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, player.ViewRotation));
        if (forward.LengthSquared() < 1e-12f) return;

        float maxDist = MaxDistanceUu * SourcePlayer.UnitPerHu;
        uint mask = PlayerPortalPlacement.PlacementMask;
        PortalPlacementProbe.Begin(world);
        PhysicsHit? hit;
        try
        {
            hit = world.Raycast(origin, forward * maxDist, mask, ignore: 0);
        }
        finally
        {
            PortalPlacementProbe.End(world);
        }
        if (hit is null)
        {
            context.Log($"[PortalPlace] click {portalIndex} missed: nothing within {MaxDistanceUu} UU along the view ray");
            return;
        }

        if (!placement.TryPlace(world, portalIndex, hit.Value, player.ViewRotation, out var error))
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: {error}");
            return;
        }

        placement.SetPortalPlaced(portalIndex, true);
        context.Log($"[PortalPlace] placed {portalIndex} on entity {hit.Value.Entity}");
        onPlaced();
        onNotify?.Invoke(portalIndex == 0 ? "placed blue portal" : "placed orange portal");
    }
}

/// <summary>Unity <c>Portal.BeginPlacementProbe</c> — ray hits authored wall, not carved hole (best-effort).</summary>
internal static class PortalPlacementProbe
{
    [ThreadStatic] private static bool active;

    public static void Begin(SourceBrushWorld world) => active = true;
    public static void End(SourceBrushWorld world) => active = false;
    public static bool Active => active;
}