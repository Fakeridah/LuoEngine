"""Compare first-jump flags against the saved Unity method using release libraries."""

import argparse
import json
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from Movement import LIBRARIES, ROOT, sha


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--unity-root", type=Path, required=True)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    steps, inputs = [], {}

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
        reference = args.unity_root.resolve() / "Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs"
        probe = stage / "Tests/Gameplay/compare_initial_ground.py"
        boxes = stage / "Tests/Gameplay/BoxTestWorld.cs"
        paths = [manifest, source_manifest, reference, probe, boxes]
        inputs = {str(p): sha(p) for p in paths}
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if inputs[str(source_manifest)] != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package manifests do not match")
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        entries = {f["path"]: f["sha256"].upper() for f in data["files"]}
        for name in LIBRARIES + ("LuoNative",):
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        source = runpy.run_path(str(probe))
        method = source["block"](reference.read_text(encoding="utf-8-sig"), "private bool IsHitPerfJump()")
        (out / "Program.cs").write_text(source["PROGRAM"].replace("// SOURCE_METHOD", method), encoding="utf-8")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable",
                           "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for path in (out / "Program.cs", boxes):
            ET.SubElement(items, "Compile", Include=str(path))
        for name in LIBRARIES:
            item = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(item, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "InitialGroundProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        shutil.copy2(package / "LuoNative.dll", out / "bin/LuoNative.dll")
        for name in LIBRARIES + ("LuoNative",):
            if sha(out / "bin" / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Probe library changed: " + name)
        run("initial-ground", [out / "bin/InitialGroundProbe.exe", "--native"])
        run("source-after", verify)
        if inputs != {str(p): sha(p) for p in paths}:
            raise ValueError("Probe inputs changed during verification")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "inputs": inputs, "steps": steps,
              "limitations": ["Synthetic ground transitions", "Unity runtime timing was not tested"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
