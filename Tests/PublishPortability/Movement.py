"""Run movement regressions against the actual published managed and native libraries."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
FLAGS = ("--wrapped-prestrafe-yaw", "--vanilla-stamina", "--movement-core", "--water-wish-commands",
         "--post-move-depenetration", "--movement-mesh-contacts", "--movement-mesh-native",
         "--movement-mesh-shell", "--pre-move-stuck-recovery")
SUITE = "movement"
COPY_GAME_DATA = False
LIBRARIES = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")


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
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    steps = []

    def run(name, command):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        manifest = package / "package-manifest.json"
        source_manifest = stage.with_name(stage.name + ".sources.json")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package manifests do not match")
        before = {"source": sha(source_manifest), "package": sha(manifest)}
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        files = {f["path"]: f["sha256"].upper() for f in data["files"]}
        for name in LIBRARIES + ("LuoNative",):
            if sha(package / (name + ".dll")) != files[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for file in sorted((stage / "Tests/Gameplay").glob("*.cs")):
            ET.SubElement(items, "Compile", Include=str(file))
        for name in LIBRARIES:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "MovementProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        shutil.copy2(package / "LuoNative.dll", out / "bin/LuoNative.dll")
        for name in LIBRARIES + ("LuoNative",):
            if sha(out / "bin" / (name + ".dll")) != files[name + ".dll"]:
                raise ValueError("Probe library changed: " + name)
        if COPY_GAME_DATA:
            game = package / "Games/LUO"
            shutil.copytree(game / "Levels", out / "bin/Levels")
            shutil.copytree(game / "Content/UI", out / "bin/Content/UI")
            shutil.copy2(game / "Content/menu-audit.json", out / "bin/Content/menu-audit.json")
            for file in game.glob("*.luoproject"):
                shutil.copy2(file, out / "bin" / file.name)
        for flag in FLAGS:
            run(flag[2:], [out / "bin/MovementProbe.exe", flag])
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)}:
            raise ValueError("Manifest changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "suite": SUITE, "error": error, "steps": steps,
              "limitations": ["Automated test host", "No physical input or Unity runtime comparison"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
