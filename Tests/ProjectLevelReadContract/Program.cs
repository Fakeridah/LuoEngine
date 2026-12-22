using System.Text.Json;
using Luo.Runtime;

if (args.Length != 1) throw new ArgumentException("Provide the project path.");
var project = ProjectFile.Open(args[0]);
var rows = new List<object>();
var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var (id, relative) in project.Data.Levels.OrderBy(p => p.Key, StringComparer.Ordinal))
{
    var full = Path.GetFullPath(Path.Combine(project.Root, relative));
    if (!paths.Add(full)) throw new InvalidDataException("Duplicate level path: " + relative);
    var level = project.ReadLevel(id);
    if (level.Id != id) throw new InvalidDataException("Level ID mismatch: " + id);
    rows.Add(new { id, relative, objects = level.Objects.Count });
}
if (rows.Count == 0 || !project.Data.Levels.ContainsKey(project.Data.EntryLevel))
    throw new InvalidDataException("Missing entry level.");
Console.WriteLine(JsonSerializer.Serialize(new { status = "passed", levels = rows.Count, rows }));
