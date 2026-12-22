"""Run only the first-level menu and movement scenario in a private desktop."""
import argparse
import hashlib
import json
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "capture", "capture-manifest", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    a = parser.parse_args()
    stage, package, capture, capture_manifest, out = (p.resolve() for p in
        (a.stage, a.package, a.capture, a.capture_manifest, a.output))
    if out.exists() or not out.is_relative_to((ROOT / "Out").resolve()) or any(
            out == p or out.is_relative_to(p) for p in (stage, package)):
        raise ValueError("Output must be a new path under Out, outside the inputs.")
    out.mkdir(parents=True)
    steps, status, error = [], "failed", None

    def run(name, command):
        cmd = [str(x) for x in command]
        log = out / (name + ".log")
        with log.open("wb") as stream:
            code = subprocess.run(cmd, cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT).returncode
        steps.append({"name": name, "command": cmd, "exitCode": code, "logSha256": sha(log)})
        if code:
            raise RuntimeError(name + " failed")

    manifest = package / "package-manifest.json"
    source_manifest = stage.with_name(stage.name + ".sources.json")
    verify = [sys.executable, "-B", ROOT / "Tools/VerifyPublishSources.py", stage]

    def check_package():
        data = load(manifest)
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"].upper():
            raise ValueError("Source and package manifests differ.")
        for entry in data["files"]:
            file = (package / entry["path"]).resolve()
            if not file.is_relative_to(package) or file.stat().st_size != entry["bytes"] or sha(file) != entry["sha256"].upper():
                raise ValueError("Package file differs: " + entry["path"])
        return data

    try:
        initial = (sha(manifest), sha(source_manifest), sha(capture), sha(capture_manifest))
        if initial[2] != load(capture_manifest)["captureNativeSha256"].upper():
            raise ValueError("Capture library differs from its manifest.")
        check_package()
        run("source-before", verify)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0-windows",
                           "AssemblyName": "Luo.WindowInputProbe", "UseWindowsForms": "true",
                           "EnableWindowsTargeting": "true", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable",
                           "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        files = sorted((stage / "Tests/WindowInputProbe").glob("*.cs"))
        files += [stage / "Apps/Player" / n for n in
                  ("PlayerForm.cs", "HostDisplayControl.cs", "DesktopClipboard.cs", "RendererBridge.cs")]
        for file in files:
            ET.SubElement(items, "Compile", Include=str(file))
        for name in ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game"):
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "FirstLevelProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        binary = out / "bin"
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                      "--artifacts-path", out / "artifacts", "-o", binary])
        shutil.copy2(package / "LuoNative.dll", binary / "LuoNative.dll")
        run("first-only", [binary / "Luo.WindowInputProbe.exe", package / "Games/LUO/LUO.luoproject",
                           package / "Shaders/Lit.hlsl", capture, out / "captures", "first-only"])
        run("source-after", verify)
        check_package()
        if initial != (sha(manifest), sha(source_manifest), sha(capture), sha(capture_manifest)):
            raise ValueError("Input manifests changed.")
        status = "passed"
    except (OSError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as ex:
        error = repr(ex)
    result = {"status": status, "error": error, "steps": steps,
              "limits": ["Private desktop and synthetic messages", "Only first-level menu, movement, pause and restart",
                         "No physical input or Unity runtime comparison"]}
    (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
