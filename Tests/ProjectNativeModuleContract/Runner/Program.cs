using System.Diagnostics;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

if (args.Length != 3) throw new ArgumentException("Provide managed DLL, native DLL and a new project directory.");
string root = Path.GetFullPath(args[2]);
if (Directory.Exists(root)) throw new IOException("Project directory must be new.");
Directory.CreateDirectory(root);
File.Copy(args[0], Path.Combine(root, "Fixture.Native.dll"));
File.Copy(args[1], Path.Combine(root, "LuoNative.dll"));
var project = new ProjectData { ProjectId = "native", ModuleType = "Fixture.Native.Module, Fixture.Native",
    EntryLevel = "one", Levels = new() { ["one"] = "one.json" } };
string path = Path.Combine(root, "test.luoproject");
File.WriteAllText(path, JsonSerializer.Serialize(project, LuoJson.Options));
Type module = ProjectFile.Open(path).LoadModule();
if (!typeof(IGameModule).IsAssignableFrom(module)) throw new InvalidOperationException("Contract identity mismatch.");
object instance = Activator.CreateInstance(module)!;
if (module.GetMethod("CheckNative")!.Invoke(instance, null) is not true)
    throw new InvalidOperationException("Native world creation failed.");
using var process = Process.GetCurrentProcess();
string expected = Path.Combine(root, "LuoNative.dll");
if (!process.Modules.Cast<ProcessModule>().Any(m => string.Equals(m.FileName, expected, StringComparison.OrdinalIgnoreCase)))
    throw new InvalidOperationException("Native library was not loaded from the project directory.");
Console.WriteLine("PASS project-local C# module uses the host contract");
Console.WriteLine("PASS C++ physics world created and destroyed");
Console.WriteLine("PASS native library loaded from the project directory");
