"""Check menu font selection and shipped font files against the published game."""

import argparse
import json
from pathlib import Path
import runpy
import subprocess
import sys
import xml.etree.ElementTree as ET

from Movement import LIBRARIES, ROOT, sha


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
        entries = {f["path"]: f["sha256"] for f in data["files"]}
        for name in LIBRARIES:
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        assets = ("LuoApprovedSans.luofont", "LuoApprovedSans-LICENSE.txt")
        for name in assets:
            relative = "Games/LUO/Content/UI/" + name
            if sha(package / relative) != entries[relative] or sha(stage / relative) != entries[relative]:
                raise ValueError("Shipped asset changed: " + name)
        probe = stage / "Tests/Gameplay/test_menu_sdf_coverage.py"
        (out / "Program.cs").write_text(runpy.run_path(str(probe))["PROGRAM"], encoding="utf-8")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for name in LIBRARIES:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "MenuSdfProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        for name in LIBRARIES:
            if sha(out / "bin" / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Probe library changed: " + name)
        run("coverage", [out / "bin/MenuSdfProbe.exe", package / "Games/LUO/Content/UI" / assets[0]])
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)}:
            raise ValueError("Manifest changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps,
              "limitations": ["Font selection and packaged assets only", "Visual and physical input checks are separate"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
