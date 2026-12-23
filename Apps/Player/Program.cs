using System.Text.Json;
using Luo.Engine;
using Luo.ProcMesh;
using Luo.ProcMesh.Compat;
using Luo.Runtime;

namespace LuoPlayer;

internal static class Program
{
    private sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string, string> values = new();
        public T? Read<T>(string key) => values.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, LuoJson.Options) : default;
        public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
    }
    private static readonly object logLock = new();
    internal static void Log(string message)
    {
        string line = DateTimeOffset.Now.ToString("O") + " " + message;
        Console.WriteLine(line);
        lock (logLock)
        {
            try
            {
                string? local = UserDataPaths.LocalApplicationData();
                if (local == null) return;
                string dir = Path.Combine(local, "LuoEngine", "Logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "player-" + DateTime.Now.ToString("yyyyMMdd") + ".log"), line + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    [STAThread]
    public static int Main(string[] args)
    {
        bool verify = args.Contains("--verify");
        bool renderCheck = args.Contains("--render-check");
        int captureIndex = Array.IndexOf(args, "--capture");
        string? capturePath = captureIndex >= 0 && captureIndex + 1 < args.Length ? args[captureIndex + 1] : null;
        bool launcherRequested = args.Contains("--launcher");
        bool fromLauncher = args.Contains("--from-launcher");
        try
        {
            string? project = null, level = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--project") project = ++i < args.Length ? args[i] : throw new ArgumentException("--project requires a path");
                else if (args[i] == "--level") level = ++i < args.Length ? args[i] : throw new ArgumentException("--level requires an ID");
                else if (args[i] == "--capture") { if (++i >= args.Length) throw new ArgumentException("--capture requires a path"); }
                else if (args[i] == "--verify" || args[i] == "--render-check" ||
                         args[i] == "--from-launcher" || args[i] == "--launcher" ||
                         args[i] == "--no-ring" || args[i] == "--shoot-portals" ||
                         args[i] == "--walk-portal") { }
                else if (args[i] == "--dump-proc") { if (++i >= args.Length) throw new ArgumentException("--dump-proc requires level id"); }
                else if (args[i].EndsWith(".luoproject", StringComparison.OrdinalIgnoreCase)) project = args[i];
                else throw new ArgumentException("Unknown argument: " + args[i]);
            }
            int dumpProcIndex = Array.IndexOf(args, "--dump-proc");
            if (dumpProcIndex >= 0)
            {
                if (project == null) throw new ArgumentException("--dump-proc requires --project");
                string levelId = dumpProcIndex + 1 < args.Length && !args[dumpProcIndex + 1].StartsWith('-')
                    ? args[dumpProcIndex + 1]
                    : throw new ArgumentException("--dump-proc requires level id");
                DumpProc(ProjectFile.Open(project), levelId);
                return 0;
            }
            if (renderCheck)
            {
                if (project == null) throw new ArgumentException("--render-check requires --project");
                ApplicationConfiguration.Initialize();
                RenderCheck.Run(ProjectFile.Open(project), level, new MemorySaves());
                return 0;
            }
            if (capturePath != null)
            {
                if (project == null) throw new ArgumentException("--capture requires --project");
                ApplicationConfiguration.Initialize();
                RenderCheck.Capture(ProjectFile.Open(project), level, new MemorySaves(), capturePath,
                    weaponRing: !args.Contains("--no-ring"),
                    shootPortals: args.Contains("--shoot-portals"),
                    walkPortal: args.Contains("--walk-portal"));
                return 0;
            }
            if (verify)
            {
                if (project == null) throw new ArgumentException("--verify requires --project");
                var file = ProjectFile.Open(project);
                var saves = new MemorySaves();
                foreach (string id in file.Data.Levels.Keys)
                {
                    using var session = new GameSession(file, id, saves, Console.WriteLine);
                    for (int i = 0; i < 4; i++)
                    {
                        session.FixedUpdate(new InputState(), 1f / file.Data.TickRate);
                        session.Update(1f / file.Data.TickRate);
                    }
                    Console.WriteLine("Verified " + id + " (" + session.Context.Level.Objects.Count + " objects)");
                }
                return 0;
            }
            // Double-clicking the packaged exe opens the bundled LUO game directly;
            // pass --launcher or --project for the project picker / another project.
            if (project == null && !launcherRequested)
            {
                string bundled = Path.Combine(AppContext.BaseDirectory, "Games", "LUO", "LUO.luoproject");
                if (File.Exists(bundled)) project = bundled;
            }
            ApplicationConfiguration.Initialize();
            if (project == null) Application.Run(new LauncherForm());
            else
            {
                PlayerForm player;
                try { player = new PlayerForm(ProjectFile.Open(project), level); }
                catch (Exception ex) when (!fromLauncher)
                {
                    Log(ex.ToString());
                    MessageBox.Show(ex.Message, "LuoEngine", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Application.Run(new LauncherForm(project));
                    return 1;
                }
                bool startupFailed;
                using (player)
                {
                    Application.Run(player);
                    startupFailed = player.StartupFailed;
                }
                if (startupFailed)
                {
                    if (!fromLauncher) Application.Run(new LauncherForm(project));
                    return 1;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            if (!verify && !renderCheck) MessageBox.Show(ex.Message, "LuoEngine", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void DumpProc(ProjectFile project, string levelId)
    {
        var level = project.ReadLevel(levelId);
        foreach (var obj in level.Objects)
        {
            if (!LegacyPrimitiveMap.TryCreateRequest(obj.Mesh, obj.Proc, obj.Name, out var request)) continue;
            var result = ProcMesh.Generate(request);
            Console.WriteLine(string.Join('\t', obj.Name, obj.Mesh, result.TriangleCount, result.Collision.Kind, result.CacheKey));
        }
    }
}
