using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>PortalPlacement</c>: view-ray cast + reciprocal dynamic portal pair.</summary>
public sealed class PortalPlacementWeapon : WeaponController
{
    private const float MaxDistanceUu = 250f;
    private const uint PlacementMask = uint.MaxValue & ~(1u << 2);

    private readonly PlayerPortalPlacement placement;
    private readonly Action onPlaced;

    public PortalPlacementWeapon(PlayerPortalPlacement placement, Action onPlaced)
    {
        this.placement = placement;
        this.onPlaced = onPlaced;
    }

    public override void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (!LockShoot || player.SolidWorld is not { } world) return;
        if (input.PrimaryFirePressed)
            TryFire(context, player, world, portalIndex: 0);
        else if (input.SecondaryFirePressed)
            TryFire(context, player, world, portalIndex: 1);
    }

    private void TryFire(GameContext context, SourcePlayer player, SourceBrushWorld world, int portalIndex)
    {
        Vector3 origin = player.EyePosition;
        Vector3 forward = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, player.ViewRotation));
        if (forward.LengthSquared() < 1e-12f) return;

        float maxDist = MaxDistanceUu * SourcePlayer.UnitPerHu;
        var displacement = forward * maxDist;
        var hit = world.Raycast(origin, displacement, PlacementMask, ignore: 0);
        if (hit is null)
        {
            context.Log($"[PortalPlace] click {portalIndex} missed: nothing within {MaxDistanceUu} UU along view ray");
            return;
        }

        if (!placement.TryPlace(portalIndex, hit.Value, player.ViewRotation, out var error))
        {
            context.Log($"[PortalPlace] click {portalIndex} ignored: {error}");
            return;
        }

        context.Log($"[PortalPlace] placed {portalIndex} on entity {hit.Value.Entity}");
        onPlaced();
    }
}