using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object CheckFirstLevelFrame(string path)
    {
        using var image = new System.Drawing.Bitmap(path);
        int min = 255, max = 0, count = 0;
        for (int y = 0; y < image.Height; y += Math.Max(1, image.Height / 45))
            for (int x = 0; x < image.Width; x += Math.Max(1, image.Width / 80))
            {
                var pixel = image.GetPixel(x, y);
                int brightness = (pixel.R + pixel.G + pixel.B) / 3;
                min = Math.Min(min, brightness); max = Math.Max(max, brightness); count++;
            }
        if (count < 100 || max - min < 20)
            throw new InvalidOperationException("First-level frame lacks visible detail: " + path);
        return new { width = image.Width, height = image.Height, samples = count, min, max };
    }

    private static object RunFirstLevelScenario(nint desktop, string desktopName, string projectPath,
        string shaders, string capture, string root)
    {
        var project = ProjectFile.Open(projectPath);
        var expectedSceneRoot = new Vector3(-4.23061f, 0, .48611f);
        var level = project.Data.Levels.Keys.Select(project.ReadLevel)
            .Single(l => Vector3.Distance(l.SpawnPosition, expectedSceneRoot) < .0001f);
        var spawnDefinition = FirstLevelPlayerSpawn.Default;
        var expectedMovement = level.SpawnPosition + Vector3.Transform(
            spawnDefinition.MovementLocalPosition * spawnDefinition.SceneRootScale,
            Quaternion.Normalize(level.SpawnRotation));
        if (Vector3.Distance(spawnDefinition.SceneRootPosition, expectedSceneRoot) > .0001f ||
            Vector3.Distance(expectedMovement, spawnDefinition.MovementPosition) > .0001f ||
            Vector3.Distance(expectedMovement, new Vector3(-22.27761f, .786f, 7.17311f)) > .0001f)
            throw new InvalidOperationException("First-level scene and movement roots do not match the saved hierarchy.");
        var entry = GameCatalog.Find(level.Id) ?? throw new InvalidOperationException("First level is absent from the catalog.");
        if (!int.TryParse(entry.Number, out int number) || number != 1 ||
            !(entry.NameZh.Contains("第一关") || entry.NameZh.Contains("关卡 1")))
            throw new InvalidOperationException("First level is not labeled as level 1.");

        string output = Path.Combine(root, "first-level");
        Directory.CreateDirectory(output);
        string exe = Environment.ProcessPath!;
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", projectPath, shaders, capture, output, "luo.main-menu" }.Select(Quote));
        if (!CreateProcessW(exe, new System.Text.StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not open the first-level window.");
        using var process = System.Diagnostics.Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "first-level window");
            _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 1, "main menu");
            Tap(window, Space);
            _ = WaitState(process, output, s => s.Screen == "CatalogBrowser", "chapter browser");
            nint viewport = Viewport(window);
            if (viewport == 0) throw new InvalidOperationException("First-level viewport not found.");
            bool renderCatalog = entry.Id.StartsWith("render.level.", StringComparison.Ordinal) || entry.Id == LuoGameModule.PortalLabLevel || entry.Id == "luo.first-level";
            if (!renderCatalog)
            {
                Tap(window, Tab);
                _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 0, "catalog footer");
                Tap(window, Down);
                _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 1, "catalog source");
                Tap(window, Enter);
                Thread.Sleep(150);
            }
            ClickDesign(viewport, 700, 265);
            Thread.Sleep(150);
            foreach (char c in entry.NameZh) Post(window, 0x102, c, 1);
            var catalog = WaitState(process, output,
                s => s.Screen == "CatalogBrowser" && s.Selected == level.Id, "first-level catalog entry");
            Capture(process, output, "catalog");
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 0, "first-level footer");
            // Start is the last footer action. The filtered single-entry page has five actions.
            for (int i = 1; i <= 4; i++)
            {
                Tap(window, Down);
                int index = i;
                _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == index, "first-level action " + i);
            }
            Tap(window, Enter);
            var spawn = WaitState(process, output,
                s => s.Level == level.Id && s.Screen == "Play" && s.Captured && s.Grounded && s.MovementMode == "KzTimer",
                "first-level spawn and movement mode");
            if (!spawn.FirstProfileMatches)
                throw new InvalidOperationException("First-level HUD defaults did not load from its player profile.");
            void CheckProjection(State state)
            {
                if (Math.Abs(state.CameraFov - 73.73979f) > .00001f ||
                    Math.Abs(state.CameraNear - .01f) > .000001f || state.CameraFar != 1000f)
                    throw new InvalidOperationException($"Unexpected first-level projection: {state.CameraFov} degrees, {state.CameraNear} m, {state.CameraFar} m.");
            }
            void CheckInitialView(State state)
            {
                // The saved first-level player faces +X at a 90-degree yaw.
                var rotation = new Quaternion(state.QX, state.QY, state.QZ, state.QW);
                var forward = Vector3.Transform(Vector3.UnitZ, rotation);
                var up = Vector3.Transform(Vector3.UnitY, rotation);
                if (Vector3.Distance(forward, Vector3.UnitX) > .0001f ||
                    Vector3.Distance(up, Vector3.UnitY) > .0001f)
                    throw new InvalidOperationException($"Unexpected first-level view: forward {forward}, up {up}.");
            }
            void CheckMovementRoot(State state)
            {
                // Ground recovery can adjust height after the authored transform is applied.
                if (Math.Abs(state.X - expectedMovement.X) > .05f ||
                    Math.Abs(state.Z - expectedMovement.Z) > .05f ||
                    Math.Abs(state.Y - expectedMovement.Y) > .5f)
                    throw new InvalidOperationException("First-level movement root is incorrect.");
            }
            CheckProjection(spawn);
            CheckInitialView(spawn);
            CheckMovementRoot(spawn);
            Capture(process, output, "spawn");
            var spawnFrame = CheckFirstLevelFrame(Path.Combine(output, "spawn.png"));
            Key(window, W, true);
            State moved;
            try { moved = WaitState(process, output, s => s.X > spawn.X + .5f, "first-level forward movement"); }
            finally { Key(window, W, false); }
            if (Math.Abs(moved.Z - spawn.Z) > .05f)
                throw new InvalidOperationException("First-level forward movement drifted sideways.");
            var stopped = WaitState(process, output, s => Math.Abs(s.VX) < .05f && Math.Abs(s.VZ) < .05f, "first-level stop");
            Capture(process, output, "moved");
            var movedFrame = CheckFirstLevelFrame(Path.Combine(output, "moved.png"));
            Tap(window, Escape);
            var pause = WaitState(process, output, s => s.Screen == "Pause" && !s.Captured, "first-level pause");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.Screen == "Pause" && s.SecondaryRegion == "Rows" && s.SecondaryIndex == 1, "restart");
            Tap(window, Enter);
            _ = WaitState(process, output, s => s.Screen == "Confirm", "restart confirmation");
            Tap(window, Tab); Tap(window, Space);
            var restarted = WaitState(process, output, s => s.Screen == "Play" && s.Level == level.Id &&
                s.Generation > pause.Generation && s.Captured && s.MovementMode == "KzTimer", "first-level restart");
            if (!restarted.FirstProfileMatches)
                throw new InvalidOperationException("First-level HUD defaults were lost after restart.");
            CheckProjection(restarted);
            CheckInitialView(restarted);
            CheckMovementRoot(restarted);
            Capture(process, output, "restart");
            var restartFrame = CheckFirstLevelFrame(Path.Combine(output, "restart.png"));
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The first-level window did not close cleanly.");
            return new { level = level.Id, catalog, spawn, moved, stopped, restarted, spawnFrame, movedFrame, restartFrame };
        }
        finally
        {
            if (!process.HasExited)
            {
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
            }
        }
    }
}
