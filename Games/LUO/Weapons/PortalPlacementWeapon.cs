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

    public PortalPlacementWeapon(PlayerPortalPlacement placement, Action onPlaced, Action<string>? onNotify = null)
    {
        this.placement = placement;
        this.onPlaced = onPlaced;
        this.onNotify = onNotify;
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    // Unity PortalPlacement.Update — fire + raycast on the render frame, not fixed step.
    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (player.SolidWorld is not { } world) return;
        if (input.PrimaryFirePressed)
            TryFire(context, player, world, portalIndex: 0);
        else if (input.SecondaryFirePressed)
            TryFire(context, player, world, portalIndex: 1);
    }

    private void TryFire(GameContext context, SourcePlayer player, SourceBrushWorld world, int portalIndex)
    {
        if (!placement.PairActive || !placement.GunActive || !placement.CanPlace(portalIndex) || !LockShoot)
            return;

        // Unity PortalPlacement.FirePortalFromInput:132-133 — VFX starts tiny on the click
        // itself, before the raycast, and grows from 0.01 -> 1.25 in Portal.Update.
        placement.ResetVfxScale(portalIndex);

        Quaternion aimRotation = player.CameraRotation;
        Vector3 origin = player.RenderEyePosition;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, aimRotation);
        if (forward.LengthSquared() < 1e-12f) return;
        forward = Vector3.Normalize(forward);

        float maxDist = MaxDistanceUu;
        uint queryMask = PlayerPortalPlacement.QueryMask;
        var hit = PortalPlacementProbe.Raycast(world, origin, forward * maxDist, queryMask);
        if (hit is null)
            return;

        // Unity PortalPlacement.cs:175-182: secondary layer check against portal.PlacementMask (256 = layer 8).
        uint hitLayer = world.GetEntityLayer(hit.Value.Entity);
        if ((PlayerPortalPlacement.PlacementMask & (1u << (int)hitLayer)) == 0)
            return;

        if (!placement.TryPlace(world, portalIndex, hit.Value, aimRotation, context.Level.Objects, out _))
            return;

        placement.SetPortalPlaced(portalIndex, true);
        onPlaced();
        onNotify?.Invoke(portalIndex == 0 ? "placed blue portal" : "placed orange portal");
    }
}