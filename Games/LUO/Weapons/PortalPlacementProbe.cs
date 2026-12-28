using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Portal.BeginPlacementProbe</c> — probe authored uncarved walls when aiming at a surface.</summary>
internal static class PortalPlacementProbe
{
    public static PhysicsHit? Raycast(SourceBrushWorld world, IPhysicsWorld physics,
        Vector3 origin, Vector3 displacement, uint mask)
    {
        // Unity Physics.Raycast sees ordinary collider bodies too. The brush
        // query remains necessary because Source brush carving must not hide
        // the authored host surface from portal placement.
        PhysicsHit? brushHit = world.RaycastUncarved(origin, displacement, mask);
        PhysicsHit? bodyHit = physics.Raycast(origin, displacement, mask, sensors: false);
        if (brushHit is null) return bodyHit;
        if (bodyHit is null) return brushHit;
        return bodyHit.Value.Fraction < brushHit.Value.Fraction ? bodyHit : brushHit;
    }
}
