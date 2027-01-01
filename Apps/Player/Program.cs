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
        int portalOverlapIndex = Array.IndexOf(args, "--portal-overlap");
        string? portalOverlapCase = portalOverlapIndex >= 0 && portalOverlapIndex + 1 < args.Length
            ? args[portalOverlapIndex + 1] : null;
        float? portalTimeSeconds = null;
        int portalTimeIndex = Array.IndexOf(args, "--portal-time-seconds");
        if (portalTimeIndex >= 0)
        {
            if (portalTimeIndex + 1 >= args.Length ||
                !float.TryParse(args[portalTimeIndex + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float parsedPortalTime) ||
                !float.IsFinite(parsedPortalTime) || parsedPortalTime < 0f)
                throw new ArgumentException("--portal-time-seconds requires a finite non-negative number");
            portalTimeSeconds = parsedPortalTime;
        }
        int? captureWidth = null, captureHeight = null;
        int captureSizeIndex = Array.IndexOf(args, "--capture-size");
        if (captureSizeIndex >= 0)
        {
            if (captureSizeIndex + 1 >= args.Length)
                throw new ArgumentException("--capture-size requires WIDTHxHEIGHT");
            string[] dimensions = args[captureSizeIndex + 1].Split('x', 'X');
            if (dimensions.Length != 2 ||
                !int.TryParse(dimensions[0], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int parsedWidth) ||
                !int.TryParse(dimensions[1], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int parsedHeight) ||
                parsedWidth is < 1 or > 4096 || parsedHeight is < 1 or > 4096)
                throw new ArgumentException("--capture-size requires dimensions from 1x1 through 4096x4096");
            captureWidth = parsedWidth;
            captureHeight = parsedHeight;
        }
        int? portalMappedSlot = null;
        int? portalMappedDepth = null;
        int portalWalkStartIndex = Array.IndexOf(args, "--portal-walk-start-frame");
        int? portalWalkStartFrame = portalWalkStartIndex >= 0 && portalWalkStartIndex + 1 < args.Length &&
            int.TryParse(args[portalWalkStartIndex + 1], out int parsedWalkStartFrame) ? parsedWalkStartFrame : null;
        int? portalWalkCaptureStartFrame = null, portalWalkCaptureEndFrame = null;
        int portalWalkCaptureRangeIndex = Array.IndexOf(args, "--portal-walk-capture-frames");
        bool launcherRequested = args.Contains("--launcher");
        bool fromLauncher = args.Contains("--from-launcher");
        try
        {
            if (portalWalkCaptureRangeIndex >= 0)
            {
                if (portalWalkCaptureRangeIndex + 1 >= args.Length)
                    throw new ArgumentException("--portal-walk-capture-frames requires start:end");
                string[] range = args[portalWalkCaptureRangeIndex + 1].Split(':', StringSplitOptions.TrimEntries);
                if (range.Length != 2 || !int.TryParse(range[0], out int startFrame) ||
                    !int.TryParse(range[1], out int endFrame) || startFrame < 0 || endFrame < startFrame || endFrame > 255)
                    throw new ArgumentException("--portal-walk-capture-frames requires a range from 0:0 through 255:255");
                portalWalkCaptureStartFrame = startFrame;
                portalWalkCaptureEndFrame = endFrame;
            }
            string? project = null, level = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--project") project = ++i < args.Length ? args[i] : throw new ArgumentException("--project requires a path");
                else if (args[i] == "--level") level = ++i < args.Length ? args[i] : throw new ArgumentException("--level requires an ID");
                else if (args[i] == "--capture") { if (++i >= args.Length) throw new ArgumentException("--capture requires a path"); }
                else if (args[i] == "--portal-overlap") { if (++i >= args.Length) throw new ArgumentException("--portal-overlap requires a case"); }
                else if (args[i] == "--portal-time-seconds") { if (++i >= args.Length) throw new ArgumentException("--portal-time-seconds requires a number"); }
                else if (args[i] == "--capture-size") { if (++i >= args.Length) throw new ArgumentException("--capture-size requires WIDTHxHEIGHT"); }
                else if (args[i] == "--portal-mapped-slot")
                {
                    if (++i >= args.Length || !int.TryParse(args[i], out int mappedSlot) || mappedSlot is < 0 or > 1)
                        throw new ArgumentException("--portal-mapped-slot requires 0 or 1");
                    portalMappedSlot = mappedSlot;
                }
                else if (args[i] == "--portal-mapped-depth")
                {
                    if (++i >= args.Length || !int.TryParse(args[i], out int mappedDepth) || mappedDepth < 0)
                        throw new ArgumentException("--portal-mapped-depth requires a non-negative depth");
                    portalMappedDepth = mappedDepth;
                }
                else if (args[i] == "--portal-walk-start-frame") { if (++i >= args.Length) throw new ArgumentException("--portal-walk-start-frame requires a frame number"); }
                else if (args[i] == "--portal-walk-capture-frames") { if (++i >= args.Length) throw new ArgumentException("--portal-walk-capture-frames requires start:end"); }
                else if (args[i] == "--verify" || args[i] == "--render-check" ||
                         args[i] == "--from-launcher" || args[i] == "--launcher" ||
                         args[i] == "--no-ring" || args[i] == "--shoot-portals" ||
                         args[i] == "--shoot-laser" ||
                         args[i] == "--portal-near-cap" ||
                         args[i] == "--walk-portal" || args[i] == "--portal-overlap-no-fringe-sort" ||
                         args[i] == "--portal-overlap-force-latest-fringe-visible" ||
                         args[i] == "--portal-overlap-hide-fringes" ||
                         args[i] == "--portal-overlap-render-mapped-camera" ||
                         args[i] == "--portal-overlap-render-target" ||
                         args[i] == "--portal-unity-pose" ||
                         args[i] == "--portal-face-to-face-pose") { }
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
            if (capturePath != null)
            {
                if (project == null) throw new ArgumentException("--capture requires --project");
                RenderCheck.Capture(ProjectFile.Open(project), level, new MemorySaves(), capturePath,
                    weaponRing: !args.Contains("--no-ring"),
                    shootPortals: args.Contains("--shoot-portals"),
                    walkPortal: args.Contains("--walk-portal"),
                    portalOverlapCase: portalOverlapCase,
                    portalOverlapNoFringeSort: args.Contains("--portal-overlap-no-fringe-sort"),
                    portalOverlapForceLatestFringeVisible: args.Contains("--portal-overlap-force-latest-fringe-visible"),
                    portalOverlapHideFringes: args.Contains("--portal-overlap-hide-fringes"),
                    portalOverlapRenderMappedCamera: args.Contains("--portal-overlap-render-mapped-camera"),
                    portalOverlapRenderTarget: args.Contains("--portal-overlap-render-target"),
                    portalWalkStartFrame: portalWalkStartFrame,
                    portalWalkCaptureStartFrame: portalWalkCaptureStartFrame,
                    portalWalkCaptureEndFrame: portalWalkCaptureEndFrame,
                    shootLaser: args.Contains("--shoot-laser"),
                    portalNearCap: args.Contains("--portal-near-cap"),
                    portalUnityPose: args.Contains("--portal-unity-pose"),
                    portalFaceToFacePose: args.Contains("--portal-face-to-face-pose"),
                    portalMappedSlot: portalMappedSlot,
                    portalMappedDepth: portalMappedDepth,
                    portalTimeSeconds: portalTimeSeconds,
                    captureWidth: captureWidth,
                    captureHeight: captureHeight);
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
            try { player = new PlayerWindow(ProjectFile.Open(project), level); }
            catch (Exception ex) when (!fromLauncher)
            {
                Log(ex.ToString());
                Win32.ShowError(IntPtr.Zero, ex.Message);
                string? picked = Launcher.PickProject(project);
                if (picked == null) return 1;
                project = picked;
                player = new PlayerWindow(ProjectFile.Open(project), level);
            }
            bool startupFailed;
            using (player)
            {
                player.Run();
                startupFailed = player.StartupFailed;
            }
            if (startupFailed && !fromLauncher)
            {
                string? picked = Launcher.PickProject(project);
                if (picked != null)
                {
                    using var retry = new PlayerWindow(ProjectFile.Open(picked), level);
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
