using System.Text.Json;
using Luo.Engine;
using Luo.ProcMesh;
using Luo.ProcMesh.Compat;
using Luo.Runtime;

namespace LuoPlayer;

internal static class Program
{
    internal sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string, string> values = new();
        public T? Read<T>(string key) => values.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<T>(json, LuoJson.Options) : default;
        public void Write<T>(string key, T value) => values[key] = JsonSerializer.Serialize(value, LuoJson.Options);
    }

    // NativeAOT compiles every game module into the executable; no runtime
    // assembly loading or separate LUO.Game.dll is needed.
    private static void RegisterModules()
    {
        ModuleLoader.Register("LUO.Game.LuoGameModule, LUO.Game", static () => new LUO.Game.LuoGameModule());
        ModuleLoader.Register("LUO.Game.Test1DiagnosticModule, LUO.Game", static () => new LUO.Game.Test1DiagnosticModule());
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
                // Portable log location: a Logs folder next to the executable.
                // Never writes into the user profile (C:) — a portable install
                // must stay writable-free outside its own directory.
                if (Environment.ProcessPath is not { } exePath) return;
                string? dir = Path.GetDirectoryName(exePath);
                if (dir is null) return;
                dir = Path.Combine(dir, "Logs");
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
        // Stamp every session with the running binary's build time, so a log
        // can never be confused with an older executable's session.
        string buildStamp = "unknown";
        try
        {
            if (Environment.ProcessPath is { } exePath)
                buildStamp = File.GetLastWriteTime(exePath).ToString("yyyy-MM-dd HH:mm:ss");
        }
        catch { /* diagnostics only */ }
        Log($"LuoPlayer build {buildStamp} (pid {Environment.ProcessId})");

        // Bind source-generated JSON metadata before anything reads a project file.
        LuoJson.Options.TypeInfoResolver = LuoJsonContext.Default;
        RegisterModules();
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
                         args[i] == "--walk-portal" || args[i] == "--portal-repro" ||
                         args[i] == "--wall" || args[i] == "--record" || args[i] == "--replay") { }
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
                RenderCheck.Run(ProjectFile.Open(project), level, new MemorySaves());
                return 0;
            }
            if (args.Contains("--portal-repro"))
            {
                string? replayFile = null;
                for (int i = 0; i < args.Length; i++)
                    if (args[i] == "--replay" && i + 1 < args.Length)
                        replayFile = args[++i];
                return PortalRepro.Run(ProjectFile.Open(project), level,
                    wallScenario: args.Contains("--wall"), replayFile: replayFile);
            }
            if (capturePath != null)
            {
                if (project == null) throw new ArgumentException("--capture requires --project");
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
            if (project == null)
            {
                project = Launcher.PickProject(Launcher.DefaultProject());
                if (project == null) return 0;
            }
            PlayerWindow player;
            TextWriter? inputLog = null;
            if (args.Contains("--record") && project != null)
            {
                // Input capture for offline replay: one JSON line per fixed
                // tick (inputs + camera eye), written next to the executable.
                string dir = Path.Combine(AppContext.BaseDirectory, "Logs");
                Directory.CreateDirectory(dir);
                inputLog = new StreamWriter(Path.Combine(dir,
                    "inputs-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".jsonl")) { AutoFlush = true };
                Log("input recording started");
            }
            try { player = new PlayerWindow(ProjectFile.Open(project), level, inputLog: inputLog); }
            catch (Exception ex) when (!fromLauncher)
            {
                Log(ex.ToString());
                Win32.ShowError(IntPtr.Zero, ex.Message);
                string? picked = Launcher.PickProject(project);
                if (picked == null) return 1;
                project = picked;
                player = new PlayerWindow(ProjectFile.Open(project), level, inputLog: inputLog);
            }
            bool startupFailed;
            using (player)
            {
                player.Run();
                startupFailed = player.StartupFailed;
            }
            inputLog?.Dispose();
            if (startupFailed && !fromLauncher)
            {
                string? picked = Launcher.PickProject(project);
                if (picked != null)
                {
                    using var retry = new PlayerWindow(ProjectFile.Open(picked), level, inputLog: inputLog);
                    retry.Run();
                    return retry.StartupFailed ? 1 : 0;
                }
            }
            return startupFailed ? 1 : 0;
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            if (!verify && !renderCheck) Win32.ShowError(IntPtr.Zero, ex.Message);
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
