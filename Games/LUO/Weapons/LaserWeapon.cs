using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>LaserWeapon</c> — recursive beam trace, portal/reflector segments (no paint stub).</summary>
public sealed class LaserWeapon : WeaponController
{
    private const uint RayMask = uint.MaxValue & ~(1u << 2);
    private const float MaxDistanceUu = 100f;
    private readonly List<LaserBeamSegment> segments = [];
    private readonly List<(Vector3 Point, Vector3 Normal)> impacts = [];

    public PlayerPortalPlacement? PortalPlacement { get; init; }

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        if (!Primary || player.SolidWorld is null) return;

        Vector3 origin = player.EyePosition;
        Vector3 forward = AimDirection(player);
        PortalPassage? passage = PortalPlacement?.BuildPassage();
        LaserBeamTrace.Trace(player.SolidWorld, origin, forward, passage, segments, impacts);
        EmitBeam(context, player.ViewRotation);
    }

    private Vector3 AimDirection(SourcePlayer player)
    {
        Vector3 forward = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, player.ViewRotation));
        Vector3 origin = player.EyePosition;
        if (player.SolidWorld?.Raycast(origin, forward * (MaxDistanceUu * SourcePlayer.UnitPerHu), RayMask, ignore: 0)
            is { } hit)
            return Vector3.Normalize(hit.Point - origin);
        return forward;
    }

    private void EmitBeam(GameContext context, Quaternion viewRotation)
    {
        var output = context.Rendering.Main;
        foreach (var seg in segments)
        {
            var mid = (seg.Start + seg.End) * .5f;
            var dir = seg.End - seg.Start;
            float len = dir.Length();
            if (len < 1e-4f) continue;
            var normal = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
            if (normal.LengthSquared() < 1e-6f) normal = Vector3.UnitX;
            var decal = PaintTool.Project(mid, normal, viewRotation, "yellow", 2f);
            output.Decals.Add(decal);
        }
        foreach (var (point, normal) in impacts)
            output.Decals.Add(PaintTool.Project(point, normal, viewRotation, "red", PaintSize.Small));
    }
}