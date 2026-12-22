using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 2) throw new ArgumentException("Provide a new fixture directory and the LUO project path.");
string root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);
string path = Path.Combine(root, "test.luoproject");
int checks = 0;

void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine("PASS " + name);
}

void Reject<T>(Action action, string name, string? message = null) where T : Exception
{
    try { action(); }
    catch (T error)
    {
        Check(message is null || error.Message.Contains(message, StringComparison.Ordinal), name);
        return;
    }
    throw new InvalidOperationException("Expected " + typeof(T).Name + ": " + name);
}

ProjectData Create() => new()
{
    ProjectId = "open-test", ModuleType = "Unused.Module, Unused", EntryLevel = "start",
    Levels = new() { ["start"] = "Levels/start.json", ["other"] = "Levels/other.json" }
};

ProjectFile Open(ProjectData data)
{
    File.WriteAllText(path, JsonSerializer.Serialize(data, LuoJson.Options));
    return ProjectFile.Open(path);
}

var valid = Open(Create());
Check(valid.Data.EntryLevel == "start" && valid.Root == root, "valid metadata opens without loading a module or level");
Reject<FileNotFoundException>(() => ProjectFile.Open(Path.Combine(root, "missing.luoproject")), "missing file");
File.WriteAllText(path, "{");
Reject<JsonException>(() => ProjectFile.Open(path), "malformed JSON");
File.WriteAllText(path, "null");
Reject<InvalidDataException>(() => ProjectFile.Open(path), "null JSON");

var data = Create(); data.FormatVersion = 2;
Reject<InvalidDataException>(() => Open(data), "unsupported version", "Unsupported project format");
data = Create(); data.ProjectId = " ";
Reject<InvalidDataException>(() => Open(data), "blank project ID", "Project ID");
data = Create(); data.ModuleType = null!;
Reject<InvalidDataException>(() => Open(data), "null module type", "module type");
data = Create(); data.TickRate = 0;
Reject<InvalidDataException>(() => Open(data), "zero tick rate", "Invalid tick rate");
data = Create(); data.TickRate = 1001;
Reject<InvalidDataException>(() => Open(data), "excessive tick rate", "Invalid tick rate");
data = Create(); data.LayerTags = null!;
Reject<InvalidDataException>(() => Open(data), "null layer settings", "layer and tag settings");
data = Create(); data.LayerTags.CollisionMasks = [];
Reject<InvalidDataException>(() => Open(data), "invalid collision matrix", "collision matrix");
data = Create(); data.Levels = null!;
Reject<InvalidDataException>(() => Open(data), "null level map", "Entry level");
data = Create(); data.EntryLevel = null!;
Reject<InvalidDataException>(() => Open(data), "null entry ID", "Entry level");
data = Create(); data.EntryLevel = " "; data.Levels[" "] = "level.json";
Reject<InvalidDataException>(() => Open(data), "blank entry ID", "Entry level");
data = Create(); data.EntryLevel = "absent";
Reject<InvalidDataException>(() => Open(data), "missing entry ID", "Entry level");
data = Create(); data.Levels["other"] = null!;
Reject<InvalidDataException>(() => Open(data), "null level path", "Level IDs and paths");
data = Create(); data.Levels["start"] = " ";
Reject<InvalidDataException>(() => Open(data), "blank entry path", "Level IDs and paths");
data = Create(); data.Levels[" "] = "other.json";
Reject<InvalidDataException>(() => Open(data), "blank level ID", "Level IDs and paths");

// Level loading is deferred until requested. Use only files in the test fixture.
var project = Open(Create());
string levelPath = Path.Combine(root, "Levels", "start.json");
Directory.CreateDirectory(Path.GetDirectoryName(levelPath)!);
void WriteLevel(LevelData level) => File.WriteAllText(levelPath, JsonSerializer.Serialize(level, LuoJson.Options));
LevelData CreateLevel() => new()
{
    Id = "start",
    Objects = [new SceneObject { Id = 1, Collider = new ColliderSpec { Kind = ShapeKind.Box, Layer = 2 } },
        new SceneObject { Id = 2, Layer = 4, Tag = "Player", Collider = new ColliderSpec { Layer = 1 } },
        new SceneObject { Id = 3 }]
};
Reject<KeyNotFoundException>(() => project.ReadLevel("missing"), "unknown level ID");
Reject<FileNotFoundException>(() => project.ReadLevel("start"), "missing level file");
WriteLevel(CreateLevel());
var loaded = project.ReadLevel("start");
Check(loaded.Objects[0].Layer == 2 && loaded.Objects[0].Collider!.Layer == 2,
    "legacy object inherits collider layer");
Check(loaded.Objects[1].Layer == 4 && loaded.Objects[1].Collider!.Layer == 4,
    "explicit object layer is applied to collider");
Check(loaded.Objects[2].Layer == 0, "object without a layer or collider uses default layer");

var level = CreateLevel(); level.Id = "other"; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "mismatched level ID", "Level ID mismatch");
level = CreateLevel(); level.Objects = null!; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "null object list", "null object list");
level = CreateLevel(); level.Objects.Add(null!); WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "null object", "null object list or object");
level = CreateLevel(); level.Objects[1].Id = 1; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "duplicate object IDs", "Duplicate");
level = CreateLevel(); level.Objects[0].Layer = -1; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "negative object layer", "invalid layer");
level = CreateLevel(); level.Objects[0].Layer = 32; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "out-of-range object layer", "invalid layer");
level = CreateLevel(); level.Objects[0].Collider!.Layer = 32; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "out-of-range collider layer", "invalid collider layer");
level = CreateLevel(); level.Objects[0].Tag = "Unknown"; WriteLevel(level);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "unknown object tag", "unknown tag");
File.WriteAllText(levelPath, "{");
Reject<JsonException>(() => project.ReadLevel("start"), "malformed level JSON");
File.WriteAllText(levelPath, "null");
Reject<InvalidDataException>(() => project.ReadLevel("start"), "null level JSON");

data = Create(); data.Levels["start"] = "../outside.json"; project = Open(data);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "level path outside project", "leaves project");
data = Create(); data.Levels["start"] = Path.Combine(root, "outside.json"); project = Open(data);
Reject<InvalidDataException>(() => project.ReadLevel("start"), "absolute level path", "must be relative");

var luo = ProjectFile.Open(args[1]);
Check(luo.Data.Levels.Count > 0 && luo.Data.Levels.ContainsKey(luo.Data.EntryLevel), "published source project metadata opens");
Console.WriteLine($"Completed {checks} checks.");
