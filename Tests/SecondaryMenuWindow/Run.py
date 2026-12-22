"""Exercise the published menu wheel path on a private Windows desktop."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
LIBS = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == stage or stage in out.parents or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the snapshot and package")
    out.mkdir(parents=True)
    sources = {name: sha(HERE / name) for name in ("Program.cs", "Run.py")}
    steps = []

    def run(name, command, env=None):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, env=env, stdout=log,
                                  stderr=subprocess.STDOUT, timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        manifest = package / "package-manifest.json"
        snapshot = stage.with_name(stage.name + ".sources.json")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(snapshot) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package do not match")
        before = (sha(snapshot), sha(manifest))
        entries = {f["path"]: f["sha256"].upper() for f in data["files"]}
        for name in (*LIBS, "LuoNative"):
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py",
                  "verify", stage]
        run("source-before", verify)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0-windows",
                           "UseWindowsForms": "true", "EnableWindowsTargeting": "true",
                           "PlatformTarget": "x64", "ImplicitUsings": "enable",
                           "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        files = [HERE / "Program.cs", stage / "Tests/WindowInputProbe/PlayerLog.cs"]
        files += [stage / "Apps/Player" / n for n in
                  ("PlayerForm.cs", "HostDisplayControl.cs", "DesktopClipboard.cs", "RendererBridge.cs")]
        for file in files:
            ET.SubElement(items, "Compile", Include=str(file))
        for name in LIBS:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "SecondaryMenuWindow.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        binary = out / "bin"
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                      "--artifacts-path", out / "artifacts", "-o", binary])
        shutil.copy2(package / "LuoNative.dll", binary / "LuoNative.dll")
        env = os.environ.copy()
        env["LUO_SHADER_PATH"] = str(package / "Shaders/Lit.hlsl")
        run("window", [binary / "SecondaryMenuWindow.exe", package / "Games/LUO/LUO.luoproject",
                       out / "window"], env)
        run("source-after", verify)
        if before != (sha(snapshot), sha(manifest)) or any(sha(HERE / n) != h for n, h in sources.items()):
            raise ValueError("Source or manifest changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "testSources": sources,
              "limitations": ["Private desktop and synthetic wheel messages", "Physical mouse not tested"]}
    if status == "passed":
        result.update({"sourceManifestSha256": before[0], "packageManifestSha256": before[1]})
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
