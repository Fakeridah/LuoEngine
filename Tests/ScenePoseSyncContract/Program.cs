using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 1) throw new ArgumentException("Provide a new fixture directory.");
string root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);
void Write<T>(string name, T data) => File.WriteAllText(Path.Combine(root, name), JsonSerializer.Serialize(data, LuoJson.Options));
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
    Console.WriteLine("PASS " + message);
}
bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .0005f;
bool SameRotation(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b)) > .99999f;
Vector3 ColliderCenter(SceneObject obj) => obj.Position + Vector3.Transform(obj.Collider!.Center * obj.Scale, obj.Rotation);
SceneObject Body(uint id, MotionKind motion, Vector3 position, Vector3 scale, Quaternion rotation) => new()
{
    Id = id, Position = position, Scale = scale, Rotation = rotation,
    Collider = new ColliderSpec { Kind = ShapeKind.Box, Motion = motion, Center = new(.3f, -.2f, .4f), HalfExtents = new(.2f, .3f, .4f) }
};

var dynamicBody = Body(1, MotionKind.Dynamic, new(1, 3, 2), new(-2, 1.5f, .5f),
    Quaternion.CreateFromYawPitchRoll(.7f, .2f, -.3f));
var kinematicBody = Body(2, MotionKind.Kinematic, new(20, 4, 3), new(1, 2, 3),
    Quaternion.CreateFromYawPitchRoll(-.4f, .3f, .1f));
var staticBody = Body(3, MotionKind.Static, new(40, 5, 4), new(2, 1, 1), Quaternion.Identity);
Write("test.luoproject", new ProjectData { ProjectId = "pose-test", ModuleType = typeof(PoseModule).AssemblyQualifiedName!,
    EntryLevel = "one", Levels = new() { ["one"] = "one.json" } });
Write("one.json", new LevelData { Id = "one", Objects = [dynamicBody, kinematicBody, staticBody] });
using var session = new GameSession(ProjectFile.Open(Path.Combine(root, "test.luoproject")), saves: new EmptyStore(), log: _ => { });
var ctx = session.Context;
var objects = ctx.Level.Objects.ToDictionary(o => o.Id);
var world = ctx.Physics;
foreach (var (id, obj) in objects)
{
    var pose = world.GetPose(ctx.Bodies[id]);
    Check(Near(ColliderCenter(obj), pose.Position) && SameRotation(obj.Rotation, pose.Rotation), $"initial collider transform {id}");
}
world.SetGravity(Vector3.Zero);
world.SetVelocity(ctx.Bodies[1], new(1, 2, -.5f));
var targetCenter = new Vector3(22, 7, -3);
var targetRotation = Quaternion.CreateFromYawPitchRoll(.9f, -.2f, .5f);
world.SetPose(ctx.Bodies[2], targetCenter, targetRotation);
Vector3 originalDynamic = objects[1].Position, originalStatic = objects[3].Position;
for (int tick = 1; tick <= 4; tick++)
{
    session.FixedUpdate(new InputState(), 1f / 128);
    foreach (uint id in new uint[] { 1, 2 })
    {
        var pose = world.GetPose(ctx.Bodies[id]);
        var obj = objects[id];
        Check(Near(ColliderCenter(obj), pose.Position) && SameRotation(obj.Rotation, pose.Rotation), $"tick {tick} scene and collider agree for {id}");
    }
}
Check(Near(objects[1].Position, originalDynamic + new Vector3(1, 2, -.5f) * (4f / 128)), "dynamic motion reaches scene origin");
Check(Near(ColliderCenter(objects[2]), targetCenter) && SameRotation(objects[2].Rotation, targetRotation), "kinematic pose reaches scene");
Check(Near(objects[3].Position, originalStatic), "static scene origin is unchanged");
Console.WriteLine($"Completed {checks} checks.");

public sealed class PoseModule : IGameModule
{
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
public sealed class EmptyStore : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
