using System.Diagnostics;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 4) throw new ArgumentException("Provide module, dependencies, native library and a new project directory.");
string root = Path.GetFullPath(args[3]);
if (Directory.Exists(root)) throw new IOException("Project directory must be new.");
Directory.CreateDirectory(root);
File.Copy(args[0], Path.Combine(root, "Fixture.Custom.dll"));
File.Copy(args[1], Path.Combine(root, "Fixture.Custom.deps.json"));
File.Copy(args[2], Path.Combine(root, "FixtureMathNative.dll"));
var project = new ProjectData { ProjectId = "custom-native", ModuleType = "Fixture.Custom.Module, Fixture.Custom",
    EntryLevel = "one", Levels = new() { ["one"] = "one.json" } };
string path = Path.Combine(root, "test.luoproject");
File.WriteAllText(path, JsonSerializer.Serialize(project, LuoJson.Options));
Type module = ProjectFile.Open(path).LoadModule();
if (!typeof(IGameModule).IsAssignableFrom(module)) throw new InvalidOperationException("Contract identity mismatch.");
object instance = Activator.CreateInstance(module)!;
if ((int?)module.GetMethod("Add")!.Invoke(instance, [19, 23]) != 42)
    throw new InvalidOperationException("Native result mismatch.");
using var process = Process.GetCurrentProcess();
string expected = Path.Combine(root, "FixtureMathNative.dll");
if (!process.Modules.Cast<ProcessModule>().Any(m => string.Equals(m.FileName, expected, StringComparison.OrdinalIgnoreCase)))
    throw new InvalidOperationException("Native library was not loaded from the project directory.");
Console.WriteLine("PASS project-local C# module shares the host contract");
Console.WriteLine("PASS project-local C++ library returned the expected result");
Console.WriteLine("PASS native library loaded from the project directory");
