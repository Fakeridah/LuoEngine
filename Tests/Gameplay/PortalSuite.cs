using System.Numerics;
using Luo.Engine;

namespace Luo.Gameplay.Tests;

internal static class PortalFixture
{
    internal static LevelData Level(bool blocked = false)
    {
        static SceneObject Box(uint id, Vector3 pos, Vector3 half) => new()
        {
            Id = id, Position = pos, Visible = false,
            Collider = new() { Kind = ShapeKind.Box, HalfExtents = half }
        };
        static SceneObject Portal(uint id, float x, uint target, uint surface) => new()
        {
            Id = id, Role = "portal", Visible = false, Position = new(x, 1, 1),
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI),
            Properties = new()
            {
                ["targetId"] = target.ToString(), ["surfaceId"] = surface.ToString(),
                ["halfWidth"] = ".7", ["halfHeight"] = "1.2"
            }
        };
        var level = new LevelData { Id = "test.coordinate.start", Objects =
        [
            Box(1, new(5, -.2f, 0), new(12, .2f, 8)),
            Box(2, new(0, 2, 1.1f), new(3, 2, .1f)),
            Box(3, new(10, 2, 1.1f), new(3, 2, .1f)),
            Portal(11, 0, 12, 2), Portal(12, 10, 11, 3)
        ]};
        if (blocked) level.Objects.Add(Box(4, new(10, 1, .75f), new(.4f, 1, .1f)));
        return level;
    }

    internal static void Populate(IPhysicsWorld world, LevelData level)
    {
        foreach (var obj in level.Objects)
            if (obj.Collider is { } col)
                world.AddBody(col, obj.Position, obj.Rotation, obj.Scale, obj.Id);
    }
}
