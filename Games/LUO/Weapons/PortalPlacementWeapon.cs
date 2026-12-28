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

    public PortalPlacementWeapon(PlayerPortalPlacement placement, Action onPlaced, Action<string>? onNotify = null)
    {
        this.placement = placement;
        this.onPlaced = onPlaced;
        _ = onNotify; // Unity only logs placement failures; a successful portal has no HUD toast.
    }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt) { }

    // Unity PortalPlacement.Update — fire + raycast on the render frame, not fixed step.
    public override void UpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        if (input.PrimaryFirePressed)
            TryFire(context, player, portalIndex: 0);
        else if (input.SecondaryFirePressed)
            TryFire(context, player, portalIndex: 1);
    }

    private void TryFire(GameContext context, SourcePlayer player, int portalIndex)
    {
        if (!placement.PairActive || !placement.GunActive || !placement.CanPlace(portalIndex) || !LockShoot)
            return;

        // Unity PortalPlacement.FirePortalFromInput:132-133 — VFX starts tiny on the click
        // itself, before the raycast, and grows from 0.01 -> 1.25 in Portal.Update.
        placement.ResetVfxScale(portalIndex);

        // Unity resets the VFX before attempting its raycast. A missing desktop
        // collision world is the same failed-shot result and still animates it.
        if (player.SolidWorld is not { } world) return;

        Quaternion aimRotation = player.CameraRotation;
        // Unity PortalPlacement.FirePortal reads mainCamera.transform.position.
        // The portal eye offset is render-only and is not written to that transform.
        Vector3 origin = player.EyePosition;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, aimRotation);
        if (forward.LengthSquared() < 1e-12f) return;
        forward = Vector3.Normalize(forward);

        float maxDist = MaxDistanceUu;
        uint queryMask = PlayerPortalPlacement.QueryMask;
        var hit = PortalPlacementProbe.Raycast(world, context.Physics, origin, forward * maxDist, queryMask);
        if (!hit.HasValue)
            return;
        PhysicsHit hitInfo = hit.GetValueOrDefault();

        // Unity PortalPlacement.cs:175-182: secondary layer check against portal.PlacementMask (256 = layer 8).
        var hitObject = context.Level.Objects.FirstOrDefault(o => o.Id == hitInfo.Entity);
        uint hitLayer = hitObject?.Layer is { } sceneLayer
            ? (uint)sceneLayer
            : world.GetEntityLayer(hitInfo.Entity);
        if ((PlayerPortalPlacement.PlacementMask & (1u << (int)hitLayer)) == 0)
            return;

        if (!placement.TryPlace(world, portalIndex, hitInfo, aimRotation, context.Level.Objects, out _))
            return;

        placement.SetPortalPlaced(portalIndex, true);
        onPlaced();
    }
}
