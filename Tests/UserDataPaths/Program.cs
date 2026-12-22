using Luo.Runtime;

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

if (args.Length == 3 && (args[0] is "write-default" or "read-default"))
{
    string expectedPath = Path.GetFullPath(args[1]);
    string? actual = UserDataPaths.LocalApplicationData();
    Check(actual != null && string.Equals(Path.GetFullPath(actual), expectedPath, StringComparison.OrdinalIgnoreCase),
        "default data path stays inside isolated profile");
    var defaultStore = new SaveStore(args[2]);
    if (args[0] == "write-default") defaultStore.Write("restart-key", "persisted value");
    else Check(defaultStore.Read<string>("restart-key") == "persisted value", "default save survives process restart");
    return;
}

string root = Path.GetFullPath(args[0]);
if (Directory.Exists(root)) throw new IOException("Test root must be new.");
string known = Path.Combine(root, "known"), local = Path.Combine(root, "local"), profile = Path.Combine(root, "profile");
Check(UserDataPaths.ResolveLocalApplicationData(known, local, profile) == known, "known folder preferred");
Check(UserDataPaths.ResolveLocalApplicationData("", local, profile) == local, "local environment fallback");
string expected = OperatingSystem.IsWindows() ? Path.Combine(profile, "AppData", "Local") : Path.Combine(profile, ".local", "share");
Check(UserDataPaths.ResolveLocalApplicationData("relative", "relative", profile) == expected, "profile fallback");
Check(UserDataPaths.ResolveLocalApplicationData(null, "relative", null) == null, "relative paths rejected");
Check(UserDataPaths.ResolveLocalApplicationData(null, null, " ") == null, "missing paths rejected");
var store = new SaveStore("test-project", root);
store.Write("test-key", "saved value");
Check(store.Read<string>("test-key") == "saved value", "explicit save root");
Check(Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).Count() == 1, "save stays inside root");
