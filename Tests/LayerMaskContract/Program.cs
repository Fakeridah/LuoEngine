using System.Numerics;
using Luo.Physics;
using Luo.Engine;
using Luo.Runtime;

static void Check(bool value, string name)
{
    if (!value) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

var layers = new LayerTagSettings();
layers.Layers[31] = "Last";
Check(layers.GetMask() == 0, "empty mask");
Check(layers.GetMask("Missing", "", "default") == 0, "unknown names are ignored");
Check(layers.GetMask("Default", "Water", "Default", "Missing", "Last") == (1u | (1u << 4) | (1u << 31)),
    "known names, duplicates and highest bit");
Check(layers.GetMask(null!, "Water") == 1u << 4, "null name is ignored");
try { layers.GetMask(null!); throw new InvalidOperationException("null array accepted"); }
catch (ArgumentNullException) { Console.WriteLine("PASS null array rejected"); }

var project = ProjectFile.Open(args[0]);
var configured = project.Data.LayerTags;
Check(configured.GetMask("Default", "Water", "Player", "Missing") == (1u | (1u << 4) | (1u << 9)),
    "LUO project layer mask");
Check(configured.CompareTag(new SceneObject { Tag = "Player" }, "Player"), "LUO player tag");

if (args.Length > 1 && args[1] == "--native")
{
    using var world = new NativePhysicsWorld();
    world.SetLayerCollisionMatrix(configured.CollisionMasks);
    uint water = world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, Layer = (uint)configured.NameToLayer("Water") },
        new Vector3(0, 0, 2), Quaternion.Identity, Vector3.One, 101);
    uint player = world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, Layer = (uint)configured.NameToLayer("Player") },
        new Vector3(0, 0, 5), Quaternion.Identity, Vector3.One, 102);
    var origin = Vector3.Zero;
    var delta = new Vector3(0, 0, 8);
    Check(world.Raycast(origin, delta, configured.GetMask("Water", "Missing"))?.Body == water,
        "named water mask filters native ray");
    Check(world.Raycast(origin, delta, configured.GetMask("Player"))?.Body == player,
        "named player mask filters native ray");
    Check(world.Raycast(origin, delta, configured.GetMask("Missing")) == null,
        "unknown layer mask hits no bodies");
}
