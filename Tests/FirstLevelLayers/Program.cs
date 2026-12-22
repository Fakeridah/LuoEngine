using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;
using LUO.Game.Movement;

var project = ProjectFile.Open(args[0]);
var level = project.ReadLevel("luo.first-level");
var layers = project.Data.LayerTags;
int playerLayer = int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
if ((uint)playerLayer >= LayerTagSettings.LayerCount) throw new Exception("Invalid player layer");
int rays = 0, hulls = 0;
foreach (var obj in level.Objects)
{
    var col = obj.Collider ?? throw new Exception("Missing collider " + obj.Id);
    int layer = obj.Layer ?? throw new Exception("Missing layer " + obj.Id);
    if (col.Layer != layer || !layers.HasTag(obj.Tag)) throw new Exception("Invalid layer or tag");
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(layers.CollisionMasks);
    world.AddBody(col, obj.Position, obj.Rotation, obj.Scale, obj.Id);
    var center = obj.Position + Vector3.Transform(col.Center * obj.Scale, obj.Rotation);
    var normal = Vector3.Transform(Vector3.UnitY, obj.Rotation);
    float extent = col.Kind == ShapeKind.Box ? MathF.Abs(obj.Scale.Y) * col.HalfExtents.Y : 0;
    var origin = center + normal * (extent + 1);
    var delta = -normal * (2 * extent + 2);
    bool enabled = layers.GetCollision(playerLayer, layer) && layer != 2;
    uint mask = layers.CollisionMasks[playerLayer] & ~(1u << 2);
    var hit = world.Raycast(origin, delta, mask);
    if ((hit?.Entity == obj.Id) != enabled) throw new Exception("Player mask ray differs " + obj.Name);
    if (world.Raycast(origin, delta, ~(1u << layer)) != null) throw new Exception("Excluded ray hit " + obj.Name);
    rays += 2;
    if (col.Kind == ShapeKind.Box)
    {
        var player = new SourcePlayer(world, center, Quaternion.Identity, layerTags: layers, playerLayer: playerLayer);
        var feet = center - Vector3.UnitY * (SourcePlayer.StandingHeight * .5f);
        if (player.IsClear(feet, 1) == enabled) throw new Exception("Player hull differs " + obj.Name);
        bool original = layers.GetCollision(playerLayer, layer);
        layers.SetCollision(playerLayer, layer, false);
        world.SetLayerCollisionMatrix(layers.CollisionMasks);
        if (!player.IsClear(feet, 1)) throw new Exception("Disabled layer blocked player " + obj.Name);
        layers.SetCollision(playerLayer, layer, original);
        hulls += 2;
    }
    Console.WriteLine($"{obj.Name} layer={layer} tag={obj.Tag} playerCollision={enabled} kind={col.Kind}");
}
Console.WriteLine($"PASS {level.Objects.Count} objects, {rays} rays, {hulls} player hull checks");
