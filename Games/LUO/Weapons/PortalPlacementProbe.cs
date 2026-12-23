using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Portal.BeginPlacementProbe</c> — probe authored uncarved walls when aiming at a surface.</summary>
internal static class PortalPlacementProbe
{
    public static PhysicsHit? Raycast(SourceBrushWorld world, Vector3 origin, Vector3 displacement, uint mask) =>
        world.RaycastUncarved(origin, displacement, mask);
}
