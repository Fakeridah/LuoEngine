"""Verify secondary-menu wheel handling against a published game module."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
LIBS = ("LUO.Game.dll", "Luo.Engine.dll", "Luo.Physics.dll",
        "Luo.Rendering.dll", "Luo.Runtime.dll", "Luo.Audio.dll", "LuoNative.dll")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == stage or stage in out.parents or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the snapshot and package")
    out.mkdir(parents=True)
    sources = {name: sha(HERE / name) for name in ("Probe.cs", "LibraryProbe.cs", "Run.py")}
    steps = []

    def run(name, command, env=None):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, env=env, stdout=log,
                                  stderr=subprocess.STDOUT, timeout=180).returncode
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
        if any(sha(package / name) != entries[name] for name in LIBS):
            raise ValueError("Package library changed")
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py",
                  "verify", stage]
        run("source-before", verify)
        for name in ("Probe", "LibraryProbe"):
            project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
            props = ET.SubElement(project, "PropertyGroup")
            for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0",
                               "ImplicitUsings": "enable", "Nullable": "enable",
                               "PlatformTarget": "x64", "EnableDefaultCompileItems": "false"}.items():
                ET.SubElement(props, key).text = value
            items = ET.SubElement(project, "ItemGroup")
            for lib in LIBS[:-1]:
                ref = ET.SubElement(items, "Reference", Include=lib[:-4])
                ET.SubElement(ref, "HintPath").text = str(package / lib)
            ET.SubElement(items, "Compile", Include=str(HERE / (name + ".cs")))
            csproj = out / (name + ".csproj")
            ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
            binary = out / (name + "-bin")
            run(name + "-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                                  "--artifacts-path", out / (name + "-artifacts"), "-o", binary])
            env = os.environ.copy()
            env["PATH"] = str(package) + os.pathsep + env["PATH"]
            run(name + "-check", ["dotnet", binary / (name + ".dll"), package, "candidate"], env)
        run("source-after", verify)
        if before != (sha(snapshot), sha(manifest)) or any(sha(HERE / n) != h for n, h in sources.items()):
            raise ValueError("Source or manifest changed")
        if any(sha(package / name) != entries[name] for name in LIBS):
            raise ValueError("Package library changed during verification")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "testSources": sources}
    if status == "passed":
        result.update({"sourceManifestSha256": before[0], "packageManifestSha256": before[1]})
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
