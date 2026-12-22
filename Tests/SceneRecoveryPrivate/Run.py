"""Run only scene recovery on a private desktop against a frozen release."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", type=Path)
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--cmake", default=shutil.which("cmake"))
    parser.add_argument("--scenario", choices=("scene-recovery-only", "menu-input-only", "language-only", "first-only", "first-input-only", "settings-visual-only", "settings-pointer-only", "focus-window-only", "focus-process-only"), default="scene-recovery-only")
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or not args.cmake:
        raise ValueError("A new evidence directory and CMake are required")
    out.mkdir(parents=True)
    steps = []

    def run(name, command):
        command = [str(part) for part in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT,
                                  timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        manifest = package / "package-manifest.json"
        source_manifest = stage.with_name(stage.name + ".sources.json")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source snapshot does not match package")
        before = {"package": sha(manifest), "source": sha(source_manifest)}
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        entries = {f["path"]: f["sha256"] for f in data["files"]}
        libraries = ["Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game"]
        for name in libraries + ["LuoNative"]:
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)

        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        properties = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0-windows",
                           "AssemblyName": "Luo.WindowInputProbe",
                           "UseWindowsForms": "true", "EnableWindowsTargeting": "true",
                           "PlatformTarget": "x64", "ImplicitUsings": "enable", "Nullable": "enable",
                           "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(properties, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        adapted = out / "probe-source"
        adapted.mkdir()
        adaptations = {}
        for file in sorted((stage / "Tests/WindowInputProbe").glob("*.cs")):
            selected = file
            if (file.name in ("Child.cs", "PlayerLog.cs") or
                (file.name == "Program.cs" and args.scenario in ("language-only", "first-input-only", "settings-visual-only", "settings-pointer-only", "focus-window-only", "focus-process-only")) or
                (file.name == "FirstLevelScenario.cs" and args.scenario == "first-input-only")):
                source = file.read_text(encoding="utf-8-sig")
                if file.name == "Child.cs":
                    old = 'var session = Field<GameSession>(form, "session");'
                    new = ('if (form.StartupFailed) throw new InvalidOperationException("Player startup failed. See player.log.");\n'
                           '                    if (typeof(PlayerForm).GetField("session", Private)?.GetValue(form) is not GameSession session) return;')
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                    if args.scenario in ("focus-window-only", "focus-process-only"):
                        old = 'using var timer = new System.Windows.Forms.Timer { Interval = 80 };'
                        new = ('System.Windows.Forms.Form? focusWindow = null;\n            ' + old)
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                        old = 'if (form.StartupFailed) throw new InvalidOperationException("Player startup failed. See player.log.");'
                        new = ('string openFocus = Path.Combine(output, "focus-open.flag"); '
                               'string closeFocus = Path.Combine(output, "focus-close.flag");\n                    '
                               'if (File.Exists(openFocus)) { File.Delete(openFocus); '
                               'focusWindow = new System.Windows.Forms.Form { Text = "Luo private focus probe", ShowInTaskbar = false }; '
                               'focusWindow.Show(form); focusWindow.Activate(); }\n                    '
                               'if (File.Exists(closeFocus)) { File.Delete(closeFocus); focusWindow?.Close(); '
                               'focusWindow?.Dispose(); focusWindow = null; form.Activate(); }\n                    ' + old)
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                    if args.scenario == "settings-visual-only":
                        old = 'var saves = new SaveStore(project.Data.ProjectId, Path.Combine(Path.GetDirectoryName(output)!, "probe-saves"));'
                        new = (old + '\n            saves.Write("luo.settings.v1", new GameSettings { '
                               'AntialiasingMode = SceneAntialiasingMode.Off, MsaaSamples = 2, '
                               'MasterVolume = 0, UiVolume = 0, EffectsVolume = 0, MusicVolume = 0 });')
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                    old = 'Environment.SetEnvironmentVariable("LUO_SHADER_PATH", shaderPath);'
                    new = ('Environment.SetEnvironmentVariable("LUO_PROBE_LOG", Path.Combine(output, "player.log"));\n'
                           '            ' + old)
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                    if args.scenario == "language-only":
                        old = 'string SettingsTab = "", string SecondaryPreview = "");'
                        new = ('string SettingsTab = "", string SecondaryPreview = "", bool SavedEnglish = false, '
                               'bool? DraftEnglish = null, string Title = "", string FirstRow = "");')
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                        old = 'Field<SettingsMenuTab>(game, "settingsTab").ToString(), secondary?.Preview.Body ?? "");'
                        new = ('Field<SettingsMenuTab>(game, "settingsTab").ToString(), secondary?.Preview.Body ?? "", '
                               'game.Settings.AtlasEnglish, draft?.AtlasEnglish, secondary?.Title ?? "", '
                               'secondary?.Rows.FirstOrDefault()?.Item.Label ?? "");')
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                    if args.scenario == "settings-pointer-only":
                        old = 'var viewport = Field<Control>(form, "viewport");'
                        new = (old + '\n                    string moveRequest = Path.Combine(output, "pointer-move.request"); '
                               'if (File.Exists(moveRequest)) { int packed = int.Parse(File.ReadAllText(moveRequest)); '
                               'var move = new MouseEventArgs(MouseButtons.Left, 0, packed & 0xffff, (packed >> 16) & 0xffff, 0); '
                               'typeof(Control).GetMethod("OnMouseMove", Private)!.Invoke(viewport, [move]); File.Delete(moveRequest); } '
                               'if (handled.Add("pointer-events")) { '
                               'void Record(string kind, MouseEventArgs e) => File.AppendAllText(Path.Combine(output, "pointer-events.log"), '
                               '$"{kind} {e.Button} {e.X},{e.Y} capture={viewport.Capture}\\n"); '
                               'viewport.MouseMove += (_, e) => Record("move", e); '
                               'viewport.MouseDown += (_, e) => Record("down", e); '
                               'viewport.MouseUp += (_, e) => Record("up", e); }')
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                    if args.scenario == "first-input-only":
                        old = 'string SettingsTab = "", string SecondaryPreview = "");'
                        new = 'string SettingsTab = "", string SecondaryPreview = "", bool Crouched = false, float DuckAmount = 0);'
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                        old = 'Field<SettingsMenuTab>(game, "settingsTab").ToString(), secondary?.Preview.Body ?? "");'
                        new = ('Field<SettingsMenuTab>(game, "settingsTab").ToString(), secondary?.Preview.Body ?? "", '
                               'player?.Crouched ?? false, player?.DuckAmount ?? 0);')
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                elif file.name == "FirstLevelScenario.cs":
                    old = 'var movedFrame = CheckFirstLevelFrame(Path.Combine(output, "moved.png"));'
                    new = old + '\n            var controls = CheckFirstLevelControls(process, window, viewport, output);'
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                    old = 'restarted, spawnFrame, movedFrame, restartFrame };'
                    new = 'restarted, spawnFrame, movedFrame, restartFrame, controls };'
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                elif file.name == "PlayerLog.cs":
                    old = 'internal static void Log(string message) => Console.WriteLine(message);'
                    new = ('internal static void Log(string message) { Console.WriteLine(message); '
                           'string? path = Environment.GetEnvironmentVariable("LUO_PROBE_LOG"); '
                           'if (path != null) File.AppendAllText(path, message + Environment.NewLine); }')
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                elif args.scenario in ("settings-visual-only", "settings-pointer-only", "focus-window-only", "focus-process-only"):
                    old = 'if (args[4] == "scene-recovery-only")'
                    method = {"settings-visual-only": "RunSettingsVisual", "settings-pointer-only": "RunSettingsPointer",
                              "focus-window-only": "RunFocusWindow", "focus-process-only": "RunFocusProcess"}[args.scenario]
                    new = (f'if (args[4] == "{args.scenario}")\n'
                           '            {\n'
                           f'                var result = {method}(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);\n'
                           '                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));\n'
                           '                Console.WriteLine("PASS private settings capture");\n'
                           '                return 0;\n'
                           '            }\n            ' + old)
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                    if args.scenario == "focus-process-only":
                        old = 'if (args.Length == 6 && args[0] == "--child")'
                        new = ('if (args.Length == 4 && args[0] == "--focus-helper") return RunFocusHelper(args[1], args[2], args[3]);\n        ' + old)
                        assert source.count(old) == 1
                        source = source.replace(old, new)
                elif args.scenario == "first-input-only":
                    old = 'if (args[4] == "first-only")'
                    new = 'if (args[4] == "first-only" || args[4] == "first-input-only")'
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                else:
                    old = 'if (args[4] == "scene-recovery-only")'
                    new = ('if (args[4] == "language-only")\n'
                           '            {\n'
                           '                var result = RunLanguageWindow(desktop, name, Path.Combine(Path.GetDirectoryName(project)!, "LUO.luoproject"), shaders, capture, output);\n'
                           '                File.WriteAllText(Path.Combine(output, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));\n'
                           '                Console.WriteLine("PASS language preview, cancel, apply and restart");\n'
                           '                return 0;\n'
                           '            }\n            ' + old)
                    assert source.count(old) == 1
                    source = source.replace(old, new)
                selected = adapted / file.name
                selected.write_text(source, encoding="utf-8")
                adaptations[file.name] = {"original": sha(file), "probe": sha(selected)}
            ET.SubElement(items, "Compile", Include=str(selected))
        if args.scenario == "language-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("LanguageWindow.cs").resolve()))
        if args.scenario == "first-input-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("FirstLevelControls.cs").resolve()))
        if args.scenario == "settings-visual-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("SettingsVisual.cs").resolve()))
        if args.scenario == "settings-pointer-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("SettingsPointer.cs").resolve()))
        if args.scenario == "focus-window-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("FocusWindow.cs").resolve()))
        if args.scenario == "focus-process-only":
            ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("FocusProcess.cs").resolve()))
        (out / "probe-adaptations.json").write_text(json.dumps(adaptations, indent=2), encoding="utf-8")
        for name in ("PlayerForm.cs", "HostDisplayControl.cs", "DesktopClipboard.cs", "RendererBridge.cs"):
            ET.SubElement(items, "Compile", Include=str(stage / "Apps/Player" / name))
        for name in libraries:
            reference = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(reference, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "SceneRecoveryProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("probe-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                            "--artifacts-path", out / "artifacts", "-o", out / "bin"])
        shutil.copy2(package / "LuoNative.dll", out / "bin/LuoNative.dll")
        build = out / "native-build"
        run("native-configure", [args.cmake, "-S", stage / "Tests/Rendering", "-B", build,
                                 "-G", "Visual Studio 17 2022", "-A", "x64"])
        run("native-build", [args.cmake, "--build", build, "--config", "Release", "--target", "LuoCaptureNative", "--parallel", "8"])
        run(args.scenario, [out / "bin/Luo.WindowInputProbe.exe", package / "Games/LUO/LUO.luoproject",
                               package / "Shaders/Lit.hlsl", build / "Release/LuoCaptureNative.dll",
                               out / "captures", args.scenario])
        run("source-after", verify)
        if before != {"package": sha(manifest), "source": sha(source_manifest)}:
            raise ValueError("Manifest changed during check")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "scenario": args.scenario, "error": error, "steps": steps,
              "limitations": ["Private desktop with synthetic messages", "Physical input and Unity were not tested"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error, "steps": [(s["name"], s["exitCode"]) for s in steps]}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
