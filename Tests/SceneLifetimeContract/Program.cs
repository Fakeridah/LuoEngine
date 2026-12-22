using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 1) throw new ArgumentException("Provide a new fixture directory.");
string root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);
void Write<T>(string file, T value) => File.WriteAllText(Path.Combine(root, file), JsonSerializer.Serialize(value, LuoJson.Options));
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
void Disposed(Action action, string message)
{
    try { action(); }
    catch (ObjectDisposedException) { Console.WriteLine("PASS " + message); return; }
    throw new InvalidOperationException("Expected disposal: " + message);
}

Write("test.luoproject", new ProjectData { ProjectId = "lifetime", Name = "Lifetime",
    ModuleType = typeof(LifetimeModule).AssemblyQualifiedName!, EntryLevel = "one",
    Levels = new() { ["one"] = "one.json", ["two"] = "two.json" } });
foreach (string id in new[] { "one", "two" })
    Write(id + ".json", new LevelData { Id = id, Objects = [new SceneObject { Id = 1, Position = new(0, 0, 5),
        Collider = new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(.5f) } }] });

var session = new GameSession(ProjectFile.Open(Path.Combine(root, "test.luoproject")), saves: new MemoryStore(), log: _ => { });
try
{
    Check(LifetimeModule.Events.SequenceEqual(new[] { "init one" }), "initial module is initialized once");
    for (int cycle = 0; cycle < 12; cycle++)
    {
        var old = session.Context;
        string next = old.Level.Id == "one" ? "two" : "one";
        old.RequestLevel(next);
        Check(session.ApplyPendingLevel() && session.Context.Level.Id == next, $"transition {cycle} succeeds");
        Check(LifetimeModule.Events.TakeLast(2).SequenceEqual(new[] { "init " + next, "shutdown " + old.Level.Id }),
            $"transition {cycle} initializes before releasing the previous module");
        Disposed(() => old.Physics.Step(1f / 128), $"transition {cycle} releases old physics");
        Disposed(() => old.Audio.Load("unused.wav"), $"transition {cycle} releases old audio wrapper");
        old.RequestLevel("one"); old.RequestExit();
        Check(!session.ApplyPendingLevel() && !session.ExitRequested && session.Context.Level.Id == next,
            $"transition {cycle} ignores stale callbacks");
        Check(session.Context.Physics.Raycast(Vector3.Zero, new(0, 0, 10))?.Entity == 1,
            $"transition {cycle} retains active physics");
    }
    var final = session.Context;
    session.Dispose(); session.Dispose();
    Disposed(() => final.Physics.Step(1f / 128), "final physics is released");
    Disposed(() => final.Audio.Load("unused.wav"), "final audio wrapper is released");
    Check(LifetimeModule.Events.Count(e => e.StartsWith("init ")) == 13 &&
        LifetimeModule.Events.Count(e => e.StartsWith("shutdown ")) == 13, "all modules are shut down once");
    Console.WriteLine("Scene lifetime contract completed.");
}
finally { session.Dispose(); }

public sealed class LifetimeModule : IGameModule
{
    public static readonly List<string> Events = [];
    public void Initialize(GameContext context) => Events.Add("init " + context.Level.Id);
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context)
    {
        if (context.Physics.Raycast(Vector3.Zero, new(0, 0, 10))?.Entity != 1)
            throw new InvalidOperationException("Physics must remain available during shutdown.");
        Events.Add("shutdown " + context.Level.Id);
    }
}

public sealed class MemoryStore : ISaveStore
{
    private readonly Dictionary<string, string> data = [];
    public T? Read<T>(string key) => data.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, LuoJson.Options) : default;
    public void Write<T>(string key, T value) => data[key] = JsonSerializer.Serialize(value, LuoJson.Options);
}
