"""Verify first-level session, pause, and collision against a published release."""

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from Movement import LIBRARIES, ROOT, sha

BASELINE = ROOT / "Out/FirstLevelRuntimeR39-20261221-01"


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
        manifest, source_manifest = package / "package-manifest.json", stage.with_name(stage.name + ".sources.json")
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
        baseline = json.loads((BASELINE / "registration.json").read_text(encoding="utf-8-sig"))
        for label, registration in baseline["probes"].items():
            source = BASELINE / label / "source/Program.cs"
            if sha(source) != registration["sha256"]:
                raise ValueError("Baseline probe changed: " + label)
            folder = out / label / "source"
            folder.mkdir(parents=True)
            shutil.copy2(source, folder / "Program.cs")
            project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
            props = ET.SubElement(project, "PropertyGroup")
            for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                               "ImplicitUsings": "enable", "Nullable": "enable"}.items():
                ET.SubElement(props, key).text = value
            items = ET.SubElement(project, "ItemGroup")
            for name in LIBRARIES:
                ref = ET.SubElement(items, "Reference", Include=name)
                ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
            csproj = folder / "Probe.csproj"
            ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
            bin_dir = folder.parent / "bin"
            run(label + "-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", bin_dir])
            shutil.copy2(package / "LuoNative.dll", bin_dir / "LuoNative.dll")
            for name in LIBRARIES + ("LuoNative",):
                if sha(bin_dir / (name + ".dll")) != files[name + ".dll"]:
                    raise ValueError("Probe library changed: " + name)
            command = [bin_dir / "Probe.exe"]
            if label != "Dynamic":
                command.append(package / "Games/LUO/LUO.luoproject")
            run(label + "-test", command)
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)}:
            raise ValueError("Manifest changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps,
              "limitations": ["Simulated input and physics", "No physical input or Unity runtime comparison"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
