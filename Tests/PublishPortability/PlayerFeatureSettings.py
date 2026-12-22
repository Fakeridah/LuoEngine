"""Run player configuration probes against the published game libraries."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
LIBRARIES = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("stage", type=Path)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--probe", choices=("player-features", "scene-profile"), default="player-features")
    args = parser.parse_args()
    package, stage, out = (p.resolve() for p in (args.package, args.stage, args.evidence))
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    steps = []
    sources = ([ROOT / "Tests/PlayerFeatureSettings/Program.cs", stage / "Tests/Gameplay/BoxTestWorld.cs"]
               if args.probe == "player-features" else [ROOT / "Tests/SceneProfileFields/Program.cs", stage / "Tests/Gameplay/BoxTestWorld.cs"])
    inputs = [package / "package-manifest.json", stage.with_name(stage.name + ".sources.json"), *sources]

    def run(name, command):
        command = [str(item) for item in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        before = {str(p): sha(p) for p in inputs}
        manifest = json.loads(inputs[0].read_text(encoding="utf-8-sig"))
        if sha(inputs[1]) != manifest["sourceSnapshotManifestSha256"]:
            raise ValueError("Package and source snapshot differ")
        verify = [shutil.which("pwsh") or "pwsh", "-NoProfile", "-NonInteractive", "-File",
                  ROOT / "Publish.ps1", "-VerifyOnly", "-OutputDirectory", package]
        run("package-before", verify)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for path in inputs[2:]:
            ET.SubElement(items, "Compile", Include=str(path))
        for name in LIBRARIES:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "PlayerFeatureProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        for name in LIBRARIES:
            if sha(out / "bin" / (name + ".dll")) != sha(package / (name + ".dll")):
                raise ValueError("Probe library differs from package: " + name)
        run("test", [out / "bin/PlayerFeatureProbe.exe"])
        run("package-after", verify)
        if before != {str(p): sha(p) for p in inputs}:
            raise ValueError("Probe inputs changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        error = repr(exc)
    result = {"status": status, "probe": args.probe, "error": error, "steps": steps,
              "limits": ["Automated configuration test", "Unity runtime event order not compared"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
