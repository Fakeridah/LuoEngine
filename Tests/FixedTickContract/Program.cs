using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

try
{
    string root = Directory.CreateTempSubdirectory("LuoFixedTickFixture-").FullName;
    void Check(bool value, string description)
    {
        if (!value) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }
    void Expect<T>(Action action, string description, Func<T, bool>? predicate = null) where T : Exception
    {
        try { action(); }
        catch (T e) { Check(predicate == null || predicate(e), description); return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + description);
    }
    ProjectFile Project(string name, Type module, int rate)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        var project = new ProjectData { ProjectId = name, Name = name, ModuleType = module.AssemblyQualifiedName!,
            TickRate = rate, EntryLevel = "one", Levels = new() { ["one"] = "one.json", ["two"] = "two.json" } };
        File.WriteAllText(Path.Combine(dir, "test.luoproject"), JsonSerializer.Serialize(project, LuoJson.Options));
        foreach (string id in new[] { "one", "two" })
            File.WriteAllText(Path.Combine(dir, id + ".json"), JsonSerializer.Serialize(new LevelData { Id = id }, LuoJson.Options));
        return ProjectFile.Open(Path.Combine(dir, "test.luoproject"));
    }
    var wrong = Project("wrong", typeof(FixedModule), 64);
    Expect<InvalidDataException>(() => { using var session = new GameSession(wrong, saves: new NullStore(), log: _ => { }); },
        "mismatched project rate is rejected", e => e.Message.Contains("128") && e.Message.Contains("64"));
    Check(FixedModule.Initialized == 0, "rejected module is not initialized");
    FixedModule.Rate = 0;
    var valid = Project("valid", typeof(FixedModule), 128);
    Expect<InvalidDataException>(() => { using var session = new GameSession(valid, saves: new NullStore(), log: _ => { }); },
        "invalid module rate is rejected");
    FixedModule.Rate = 128;
    using (var session = new GameSession(valid, saves: new NullStore(), log: _ => { }))
    {
        Check(FixedModule.Initialized == 1, "matching rate initializes");
        session.FixedUpdate(new InputState(), 1f / 128);
        Check(FixedModule.Steps == 1, "matching timestep advances");
        foreach (float dt in new[] { 1f / 64, 0f, float.NaN, float.PositiveInfinity })
            Expect<ArgumentOutOfRangeException>(() => session.FixedUpdate(new InputState(), dt), "invalid timestep rejected");
        Check(FixedModule.Steps == 1, "invalid timesteps do not invoke module");
        var original = session.Context;
        FixedModule.Rate = 64;
        original.RequestLevel("two");
        Check(!session.ApplyPendingLevel() && ReferenceEquals(session.Context, original), "failed transition retains original level");
        session.FixedUpdate(new InputState(), 1f / 128);
        Check(FixedModule.Steps == 2, "retained level keeps its original rate");
        FixedModule.Rate = 128;
    }
    var free = Project("free", typeof(FreeModule), 64);
    using (var session = new GameSession(free, saves: new NullStore(), log: _ => { }))
    {
        session.FixedUpdate(new InputState(), 1f / 64);
        Check(FreeModule.Steps == 1, "unrestricted module accepts project rate");
    }
    Console.WriteLine("Fixed tick contract completed. Fixture: " + root);

}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    Environment.ExitCode = 1;
}

public sealed class FixedModule : IGameModule
{
    public static int Rate = 128, Initialized, Steps;
    public int? RequiredTickRate => Rate;
    public void Initialize(GameContext context) => Initialized++;
    public void FixedUpdate(GameContext context, InputState input, float dt) => Steps++;
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
public sealed class FreeModule : IGameModule
{
    public static int Steps;
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) => Steps++;
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
public sealed class NullStore : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
