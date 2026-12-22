using System.Runtime.Loader;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 3) throw new ArgumentException("Provide host DLL, project DLL and a new fixture directory.");
string root = Path.GetFullPath(args[2]);
if (Directory.Exists(root)) throw new IOException("Fixture directory must be new.");
Directory.CreateDirectory(root);
var host = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
if ((string?)host.GetType("Fixture.Shadow.Module")!.GetProperty("Identity")!.GetValue(null) != "host")
    throw new InvalidOperationException("Host fixture is invalid.");
var project = new ProjectData { ProjectId = "shadow", ModuleType = "Fixture.Shadow.Module, Fixture.Shadow",
    EntryLevel = "one", Levels = new() { ["one"] = "one.json" } };
string path = Path.Combine(root, "test.luoproject");
File.WriteAllText(path, JsonSerializer.Serialize(project, LuoJson.Options));
string Identity(Type type) => (string)type.GetProperty("Identity")!.GetValue(null)!;
var fallback = ProjectFile.Open(path).LoadModule();
if (Identity(fallback) != "host") throw new InvalidOperationException("Host fallback failed.");
Console.WriteLine("PASS host fallback without a project module");
File.Copy(args[1], Path.Combine(root, "Fixture.Shadow.dll"));
var local = ProjectFile.Open(path).LoadModule();
Console.WriteLine("Resolved project module identity " + Identity(local));
if (Identity(local) != "project" || !typeof(IGameModule).IsAssignableFrom(local))
    throw new InvalidOperationException("Project-local module did not take precedence with the shared contract.");
Console.WriteLine("PASS project-local module takes precedence and shares the host contract");
