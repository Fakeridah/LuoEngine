using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

namespace WindowInputProbe;

internal static partial class Program
{
    private static object RunSceneLoadRecoveryScenario(nint desktop, string desktopName, string sourceProject,
        string shaders, string capture, string root)
    {
        const string levelId = "luo.first-level";
        var source = ProjectFile.Open(sourceProject);
        var level = source.ReadLevel(levelId);
        var entry = GameCatalog.Find(levelId) ?? throw new InvalidOperationException("First level is absent from the catalog.");
        string output = Path.Combine(root, "scene-recovery");
        string fixture = Path.Combine(output, "fixture");
        Directory.CreateDirectory(fixture);
        foreach (string file in Directory.EnumerateFiles(source.Root, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(fixture, Path.GetRelativePath(source.Root, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        string relative = source.Data.Levels[levelId];
        string original = Path.Combine(source.Root, relative);
        string broken = Path.Combine(fixture, relative);
        byte[] valid = File.ReadAllBytes(broken);
        string sourceHash = Convert.ToHexString(SHA256.HashData(valid));
        File.WriteAllText(broken, "{", Encoding.UTF8);

        string project = Path.Combine(fixture, Path.GetFileName(sourceProject));
        string exe = Environment.ProcessPath!;
        var startup = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>(), desktop = desktopName };
        string command = string.Join(" ", new[] { exe, "--child", project, shaders, capture, output, "luo.main-menu" }.Select(Quote));
        if (!CreateProcessW(exe, new StringBuilder(command), 0, 0, false, 0x08000000, 0,
            Path.GetDirectoryName(exe)!, ref startup, out var info))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not open the recovery window.");
        using var process = System.Diagnostics.Process.GetProcessById((int)info.processId);
        _ = process.Handle;
        CloseHandle(info.thread); CloseHandle(info.process);
        nint window = 0;
        try
        {
            Wait(process, output, () => (window = FindWindow(desktop, info.processId)) != 0, "recovery window");
            _ = WaitState(process, output, s => s.Screen == "Main" && s.HomeFocus == 1, "main menu");

            State OpenFirstLevel()
            {
                Tap(window, Space);
                _ = WaitState(process, output, s => s.Screen == "CatalogBrowser", "chapter browser");
                nint viewport = Viewport(window);
                if (viewport == 0) throw new InvalidOperationException("Recovery viewport not found.");
                ClickDesign(viewport, 700, 265);
                Thread.Sleep(150);
                foreach (char c in entry.NameZh) Post(window, 0x102, c, 1);
                _ = WaitState(process, output, s => s.Screen == "CatalogBrowser" && s.Selected == levelId, "first-level entry");
                Tap(window, Tab);
                _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == 0, "catalog footer");
                for (int i = 1; i <= 4; i++)
                {
                    Tap(window, Down);
                    int index = i;
                    _ = WaitState(process, output, s => s.BrowserRegion == "Footer" && s.BrowserIndex == index, "catalog action " + i);
                }
                Tap(window, Enter);
                return WaitState(process, output, s => s.Screen == "Error" && s.Level == "luo.main-menu" &&
                    (s.SecondaryPreview.Contains("加载失败") || s.SecondaryPreview.Contains("Unable to load level")), "load error and reason");
            }

            State firstError = OpenFirstLevel();
            Tap(window, Escape);
            State returned = WaitState(process, output, s => s.Screen == "Main" && s.Level == "luo.main-menu", "return from load error");
            State secondError = OpenFirstLevel();
            File.WriteAllBytes(broken, valid);
            Tap(window, Tab);
            _ = WaitState(process, output, s => s.Screen == "Error" && s.SecondaryRegion == "Footer" && s.SecondaryIndex == 0, "error footer");
            Tap(window, Down);
            _ = WaitState(process, output, s => s.Screen == "Error" && s.SecondaryRegion == "Footer" && s.SecondaryIndex == 1, "retry action");
            Tap(window, Enter);
            State recovered = WaitState(process, output, s => s.Screen == "Play" && s.Level == levelId && s.Captured && s.Grounded, "recovered first level");
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(original))) != sourceHash || level.Id != recovered.Level)
                throw new InvalidOperationException("The source level changed or the wrong level loaded.");
            Post(window, Close, 0, 0);
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("The recovery window did not close cleanly.");
            return new { levelId, sourceHash, firstError, returned, secondError, recovered };
        }
        finally
        {
            if (File.Exists(broken)) File.WriteAllBytes(broken, valid);
            if (!process.HasExited)
            {
                if (window != 0) PostMessageW(window, Close, 0, 0);
                if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
            }
        }
    }
}
