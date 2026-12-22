using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 1) throw new ArgumentException("Provide a new fixture directory.");
string root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);

static void Check(bool value, string name)
{
    if (!value) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

static void Throws<T>(Action action, string name) where T : Exception
{
    try { action(); }
    catch (T) { Console.WriteLine("PASS " + name); return; }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + name);
}

void Write<T>(string name, T value) =>
    File.WriteAllText(Path.Combine(root, name), JsonSerializer.Serialize(value, LuoJson.Options));

ProjectData Project() => new()
{
    ProjectId = "contract-test", ModuleType = "test", EntryLevel = "one",
    Levels = new() { ["one"] = "level.json" }
};

void Open(ProjectData data)
{
    Write("test.luoproject", data);
    _ = ProjectFile.Open(Path.Combine(root, "test.luoproject"));
}

ProjectFile OpenLevel(ProjectData data)
{
    Write("test.luoproject", data);
    return ProjectFile.Open(Path.Combine(root, "test.luoproject"));
}

Write("level.json", new LevelData { Id = "one", Objects = [new SceneObject { Id = 1 }] });
var file = OpenLevel(Project());
Check(file.ReadLevel("one").Objects.Single().Layer == 0, "default object layer is resolved");
Throws<KeyNotFoundException>(() => file.ReadLevel("missing"), "unknown level is rejected");
Throws<FileNotFoundException>(() => ProjectFile.Open(Path.Combine(root, "missing.luoproject")), "missing project is reported");
File.WriteAllText(Path.Combine(root, "broken.luoproject"), "{");
Throws<JsonException>(() => ProjectFile.Open(Path.Combine(root, "broken.luoproject")), "malformed project is reported");

var invalid = Project(); invalid.FormatVersion = 2;
Throws<InvalidDataException>(() => Open(invalid), "unsupported project version");
invalid = Project(); invalid.TickRate = 0;
Throws<InvalidDataException>(() => Open(invalid), "invalid tick rate");
invalid = Project(); invalid.EntryLevel = "absent";
Throws<InvalidDataException>(() => Open(invalid), "missing entry level");
invalid = Project(); invalid.Levels["one"] = "../outside.json";
var traversal = OpenLevel(invalid);
Throws<InvalidDataException>(() => traversal.ReadLevel("one"), "parent traversal is rejected");
invalid = Project(); invalid.Levels["one"] = Path.Combine(root, "level.json");
var rooted = OpenLevel(invalid);
Throws<InvalidDataException>(() => rooted.ReadLevel("one"), "absolute level path is rejected");

file = OpenLevel(Project());
Write("level.json", new LevelData { Id = "wrong" });
Throws<InvalidDataException>(() => file.ReadLevel("one"), "level ID mismatch");
Write("level.json", new LevelData { Id = "one", Objects = [new SceneObject { Id = 1 }, new SceneObject { Id = 1 }] });
Throws<InvalidDataException>(() => file.ReadLevel("one"), "duplicate object ID");
Write("level.json", new LevelData { Id = "one", Objects = [new SceneObject { Id = 1, Layer = 32 }] });
Throws<InvalidDataException>(() => file.ReadLevel("one"), "invalid object layer");
Write("level.json", new LevelData { Id = "one", Objects = [new SceneObject { Id = 1, Tag = "unknown" }] });
Throws<InvalidDataException>(() => file.ReadLevel("one"), "unknown tag");

string saveRoot = Path.Combine(root, "saves");
var saves = new SaveStore("project-a", saveRoot);
saves.Write("../progress", 10);
saves.Write("../progress", 20);
Check(new SaveStore("project-a", saveRoot).Read<int>("../progress") == 20, "overwrite persists across instances");
Check(new SaveStore("project-b", saveRoot).Read<string>("../progress") is null, "project namespaces are isolated");
Check(saves.Read<string>("progress") is null, "distinct keys are isolated");
Throws<InvalidOperationException>(() => saves.Write("../progress", new FailingValue()), "serialization failure is reported");
Check(saves.Read<int>("../progress") == 20, "failed write preserves previous value");
Check(!Directory.EnumerateFiles(saveRoot, "*.tmp", SearchOption.AllDirectories).Any(), "temporary save files are cleaned");

public sealed class FailingValue
{
    public string Value => throw new InvalidOperationException("Simulated serialization failure.");
}
