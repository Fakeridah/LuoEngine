using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;

static void Expect(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

static ColliderSpec Box(uint layer, MotionKind motion, Vector3 half) =>
    new() { Kind = ShapeKind.Box, Layer = layer, Motion = motion, HalfExtents = half };

static void Steps(IPhysicsWorld world, int count)
{
    for (int i = 0; i < count; i++) world.Step(1f / 128);
}

using (var world = new NativePhysicsWorld())
{
    var layers = new LayerTagSettings();
    world.SetLayerCollisionMatrix(layers.CollisionMasks);
    world.AddBody(Box(0, MotionKind.Static, new(5, .5f, 5)), Vector3.Zero, Quaternion.Identity, Vector3.One, 1);
    uint body = world.AddBody(Box(7, MotionKind.Dynamic, new(.5f)), new(0, 3, 0), Quaternion.Identity, Vector3.One, 2);
    uint control = world.AddBody(Box(8, MotionKind.Dynamic, new(.5f)), new(3, 3, 0), Quaternion.Identity, Vector3.One, 3);
    world.SetGravity(new(0, -9.81f, 0));
    Steps(world, 384);
    float resting = world.GetPose(body).Position.Y;
    Expect(MathF.Abs(resting - 1) < .1f, "dynamic body settles on floor");
    layers.SetCollision(0, 7, false);
    world.SetLayerCollisionMatrix(layers.CollisionMasks);
    Steps(world, 128);
    float disabled = world.GetPose(body).Position.Y;
    Console.WriteLine($"restingY={resting:R} disabledY={disabled:R} controlY={world.GetPose(control).Position.Y:R}");
    Expect(disabled < -1, "disabled collision wakes resting body");
    Expect(MathF.Abs(world.GetPose(control).Position.Y - 1) < .1f, "unaffected layer remains supported");
    uint falling = world.AddBody(Box(7, MotionKind.Dynamic, new(.5f)), new(-3, 3, 0), Quaternion.Identity, Vector3.One, 4);
    Steps(world, 20);
    layers.SetCollision(0, 7, true);
    world.SetLayerCollisionMatrix(layers.CollisionMasks);
    Steps(world, 256);
    float enabled = world.GetPose(falling).Position.Y;
    Console.WriteLine($"reenabledY={enabled:R}");
    Expect(MathF.Abs(enabled - 1) < .1f, "re-enabled collision catches moving body");
}

if (args.Length != 1) throw new ArgumentException("Pass a writable fixture directory.");
string root = Path.GetFullPath(args[0]);
Directory.CreateDirectory(root);
void Write<T>(string name, T value) => File.WriteAllText(Path.Combine(root, name), JsonSerializer.Serialize(value, LuoJson.Options));
var project = new ProjectData
{
    ProjectId = "layer-matrix-live-contract", Name = "Layer matrix live contract",
    ModuleType = typeof(MatrixModule).AssemblyQualifiedName!,
    EntryLevel = "one", Levels = new() { ["one"] = "one.json", ["two"] = "two.json" }
};
Write("test.luoproject", project);
var level = new LevelData { Id = "one", Objects = new() {
    new SceneObject { Id = 1, Name = "floor", Collider = Box(0, MotionKind.Static, new(5, .5f, 5)) },
    new SceneObject { Id = 2, Name = "body", Position = new(0, 3, 0), Collider = Box(7, MotionKind.Dynamic, new(.5f)) }
}};
Write("one.json", level);
level.Id = "two";
Write("two.json", level);
var file = ProjectFile.Open(Path.Combine(root, "test.luoproject"));
using var session = new GameSession(file, saves: new SaveStore(project.ProjectId, Path.Combine(root, "saves")));
void SessionSteps(int count)
{
    for (int i = 0; i < count; i++) session.FixedUpdate(new InputState(), 1f / 128);
}
float Height() => session.Context.Physics.GetPose(session.Context.Bodies[2]).Position.Y;
SessionSteps(384);
Expect(MathF.Abs(Height() - 1) < .1f, "session body settles");
MatrixModule.NextCollision = false;
SessionSteps(128);
Console.WriteLine($"sessionDisabledY={Height():R}");
Expect(Height() < -1, "module change applies before native step");
session.Context.RequestLevel("two");
Expect(session.ApplyPendingLevel(), "level transition succeeds");
SessionSteps(384);
Expect(Height() < -1, "new world uses current disabled matrix");
MatrixModule.NextCollision = true;
uint fresh = session.Context.Physics.AddBody(Box(7, MotionKind.Dynamic, new(.5f)), new(0, 3, 0), Quaternion.Identity, Vector3.One, 3);
SessionSteps(256);
float restored = session.Context.Physics.GetPose(fresh).Position.Y;
Console.WriteLine($"sessionRestoredY={restored:R}");
Expect(MathF.Abs(restored - 1) < .1f, "new world accepts re-enabled matrix");
Console.WriteLine("Layer matrix live contract passed.");

public sealed class MatrixModule : IGameModule
{
    public static bool? NextCollision;
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt)
    {
        if (NextCollision is bool enabled)
        {
            context.LayerTags.SetCollision(0, 7, enabled);
            NextCollision = null;
        }
    }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
