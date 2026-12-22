using System.Runtime.Loader;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 2) throw new ArgumentException("Provide the module output directory and a new fixture directory.");
string source = Path.GetFullPath(args[0]);
string root = Path.GetFullPath(args[1]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

static void Reject(Action action, string message)
{
    try { action(); }
    catch (InvalidDataException) { Console.WriteLine("PASS " + message); return; }
    throw new InvalidOperationException("Expected InvalidDataException: " + message);
}

ProjectFile MakeProject(string name, string module)
{
    string directory = Path.Combine(root, name);
    Directory.CreateDirectory(directory);
    foreach (string file in new[] { "Fixture.Module.dll", "Fixture.Module.deps.json", "Fixture.Dependency.dll", "Luo.Engine.dll" })
        File.Copy(Path.Combine(source, file), Path.Combine(directory, file));
    var data = new ProjectData
    {
        ProjectId = name, Name = name, ModuleType = module,
        EntryLevel = "one", Levels = new() { ["one"] = "one.json" }
    };
    string path = Path.Combine(directory, "test.luoproject");
    File.WriteAllText(path, JsonSerializer.Serialize(data, LuoJson.Options));
    return ProjectFile.Open(path);
}

const string moduleName = "Fixture.Module.GameModule, Fixture.Module";
var first = MakeProject("项目 一", moduleName);
var second = MakeProject("项目 二", moduleName);
Type a = first.LoadModule(), b = second.LoadModule();
Check(a == first.LoadModule(), "project caches its module type");
Check(typeof(IGameModule).IsAssignableFrom(a) && typeof(IGameModule).IsAssignableFrom(b), "both modules use the host contract");
Check(a != b, "separate project directories have distinct module types");
var contextA = AssemblyLoadContext.GetLoadContext(a.Assembly);
var contextB = AssemblyLoadContext.GetLoadContext(b.Assembly);
Check(contextA != null && contextB != null && contextA != contextB && contextA != AssemblyLoadContext.Default,
    "modules load in separate non-default contexts");
foreach (Type type in new[] { a, b })
{
    object instance = Activator.CreateInstance(type)!;
    string? value = (string?)type.GetMethod("ReadDependency")!.Invoke(instance, null);
    Check(value == "dependency from project directory", "module resolves its local dependency");
}
Reject(() => MakeProject("missing", "Fixture.Missing, NoSuchModule").LoadModule(), "missing assembly is rejected");
Reject(() => MakeProject("type", "Fixture.Module.Missing, Fixture.Module").LoadModule(), "missing type is rejected");
Reject(() => MakeProject("contract", "System.String, System.Private.CoreLib").LoadModule(), "non-module type is rejected");
Reject(() => MakeProject("constructor", "Fixture.Module.NoDefaultConstructor, Fixture.Module").LoadModule(), "missing default constructor is rejected");
Reject(() => MakeProject("qualified", "Unqualified").LoadModule(), "unqualified type is rejected");
Console.WriteLine("Module loading contract completed.");
