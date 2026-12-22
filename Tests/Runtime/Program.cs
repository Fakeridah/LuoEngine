using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

static void Expect(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
var entry = new PortalFrame(Vector3.Zero, Quaternion.Identity, new(1, 2));
var exit = new PortalFrame(new(10, 2, 3), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), new(1, 2));
var link = new PortalLink(entry, exit);
var point = new Vector3(.3f, .5f, 2);
Expect(Vector3.Distance(link.Reverse().MapPoint(link.MapPoint(point)), point) < .0001f, "portal point round trip");
var direction = new Vector3(1, 2, 3);
Expect(Vector3.Distance(link.Reverse().MapDirection(link.MapDirection(direction)), direction) < .0001f, "portal direction round trip");
var orientation = Quaternion.CreateFromYawPitchRoll(.4f, .2f, -.1f);
Expect(MathF.Abs(Quaternion.Dot(link.Reverse().MapRotation(link.MapRotation(orientation)), orientation)) > .9999f, "portal rotation round trip");
Expect(link.TryCross(new(.2f, .3f, 1), new(.2f, .3f, -1), out var crossing) && MathF.Abs(crossing.Fraction - .5f) < .0001f, "portal front crossing");
Expect(!link.TryCross(new(2, 0, 1), new(2, 0, -1), out _), "portal boundary");
Expect(!link.TryCross(new(0, 0, -1), new(0, 0, 1), out _), "portal crossing direction");
string root = Path.Combine(AppContext.BaseDirectory, "fixture-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
void Write<T>(string name, T value) => File.WriteAllText(Path.Combine(root, name), JsonSerializer.Serialize(value, LuoJson.Options));
var project = new ProjectData
{
    ProjectId = "runtime-test", Name = "Runtime test", ModuleType = typeof(SmokeModule).AssemblyQualifiedName!,
    EntryLevel = "one", Levels = new() { ["one"] = "one.json", ["two"] = "two.json" }
};
project.LayerTags.Layers[6] = "Gameplay";
project.LayerTags.Tags.Add("PlayerTest");
Write("test.luoproject", project);
Write("one.json", new LevelData { Id = "one", Objects = new() {
    new SceneObject { Id = 10, Name = "layered player", Layer = 6, Tag = "PlayerTest", Mesh = "cube", Scale = new(2), Position = new(0, 0, 5), Material = new LitMaterial { BaseTexture = "probe" }, Collider = new ColliderSpec { Kind = ShapeKind.Box } },
    new SceneObject { Id = 11, Mesh = "cube", Position = new(2, 0, 7) }
}});
Write("two.json", new LevelData { Id = "two" });
var file = ProjectFile.Open(Path.Combine(root, "test.luoproject"));
var saves = new SaveStore(project.ProjectId, Path.Combine(root, "saves"));
saves.Write("progress/../one", 42);
Expect(new SaveStore(project.ProjectId, Path.Combine(root, "saves")).Read<int>("progress/../one") == 42, "save persists with isolated keys");
using (var session = new GameSession(file, saves: saves))
{
    Expect(session.Context.Level.Id == "one" && session.Context.Bodies.ContainsKey(10), "scene and body loaded");
    Expect(session.Context.Physics.Raycast(Vector3.Zero, new(0, 0, 10))?.Entity == 10, "scene collider queries");
    Expect(session.Context.LayerTags.NameToLayer("Gameplay") == 6 &&
        session.Context.LayerTags.GetMask("Gameplay") == (1u << 6), "project layer names and LayerMask lookup");
    var playerObject = session.Context.Level.Objects.Single(sceneObject => sceneObject.Id == 10);
    Expect(session.Context.LayerTags.CompareTag(playerObject, "PlayerTest") &&
        session.Context.Physics.Raycast(Vector3.Zero, new(0, 0, 10), mask: 1u << 6)?.Entity == 10,
        "scene tag and object layer reach runtime queries");
    session.FixedUpdate(new InputState(), 1f / 128);
    session.Update(1f / 60);
    Expect(SmokeModule.Steps == 1 && SmokeModule.Updates == 1, "fixed and frame callbacks");
    session.Command("pause");
    session.FixedUpdate(new InputState(), 1f / 128);
    Expect(SmokeModule.Steps == 1, "paused simulation");
    session.Command("next");
    Expect(session.ApplyPendingLevel() && session.Context.Level.Id == "two", "deferred level transition");
    Expect(SmokeModule.Shutdowns == 1, "old level shutdown");
    var previous = session.Context;
    previous.RequestLevel("missing");
    Expect(!session.ApplyPendingLevel() && ReferenceEquals(previous, session.Context), "failed transition retains the active level");
    Expect(session.TakeLoadError()?.Contains("missing") == true && session.TakeLoadError() == null,
        "unhandled transition error is reported once");
    session.Command("exit");
    Expect(session.ExitRequested, "exit requested");
}
Expect(SmokeModule.Shutdowns == 2, "final level shutdown");
project.ModuleType = typeof(RecoveryModule).AssemblyQualifiedName!;
Write("recovery.luoproject", project);
using (var session = new GameSession(ProjectFile.Open(Path.Combine(root, "recovery.luoproject")), saves: saves))
{
    var previous = session.Context;
    previous.RequestLevel("missing");
    Expect(!session.ApplyPendingLevel() && ReferenceEquals(previous, session.Context) &&
        RecoveryModule.LastLevel == "missing" && session.TakeLoadError() == null,
        "game handles a failed transition without replacing the active level");
    previous.RequestLevel("two");
    Expect(!session.ApplyPendingLevel() && ReferenceEquals(previous, session.Context) &&
        RecoveryModule.LastLevel == "two" && RecoveryModule.FailedShutdowns == 1 && session.TakeLoadError() == null,
        "failed initialization releases the new level and preserves the active level");
    RecoveryModule.ThrowOnRecovery = true;
    previous.RequestLevel("missing-again");
    Expect(!session.ApplyPendingLevel() && session.TakeLoadError()?.Contains("missing-again") == true,
        "recovery exception falls back to the host error");
    RecoveryModule.ThrowOnRecovery = false;
    RecoveryModule.QueueRecovery = true;
    previous.RequestLevel("recover");
    Expect(!session.ApplyPendingLevel() && session.ApplyPendingLevel() && session.Context.Level.Id == "one",
        "recovery can schedule a subsequent level transition");
}
Console.WriteLine("Runtime tests completed.");

public sealed class RecoveryModule : IGameModule
{
    public static string? LastLevel;
    public static bool ThrowOnRecovery;
    public static bool QueueRecovery;
    public static int FailedShutdowns;
    public void Initialize(GameContext context)
    {
        if (context.Level.Id == "two") throw new InvalidOperationException("Level initialization failed");
    }
    public bool LevelLoadFailed(GameContext context, string levelId, string error)
    {
        if (ThrowOnRecovery) throw new InvalidOperationException("Recovery failed");
        LastLevel = levelId;
        if (QueueRecovery) context.RequestLevel("one");
        return true;
    }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { if (context.Level.Id == "two") FailedShutdowns++; }
}

public sealed class SmokeModule : IGameModule
{
    public static int Steps, Updates, Shutdowns;
    public void Initialize(GameContext context)
    {
        context.Rendering.Targets.Add(new("probe", 128, 128));
        var view = new SceneRenderView { Target = "probe", Camera = new CameraState(), ClipPlane = new(0, 1, 0, 10) };
        view.Features.HiddenObjects.Add(10);
        context.Rendering.Views.Add(view);
        context.Rendering.PostProcess = new ScenePostProcess(BloomIntensity: .1f, Vignette: .1f, ToneMapping: true);
    }
    public void FixedUpdate(GameContext context, InputState input, float dt) => Steps++;
    public void Update(GameContext context, float dt) => Updates++;
    public void Command(GameContext context, string command)
    {
        if (command == "pause") context.Paused = !context.Paused;
        if (command == "next") context.RequestLevel("two");
        if (command == "exit") context.RequestExit();
    }
    public void Shutdown(GameContext context) => Shutdowns++;
}
