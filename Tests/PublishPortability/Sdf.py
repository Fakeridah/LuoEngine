"""Verify the published managed SDF renderer using the GPU capture fixture."""

import argparse
import json
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

from Movement import ROOT, sha


def main():
    parser = argparse.ArgumentParser()
    for name in ("stage", "package", "capture_native", "evidence"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    stage, package, native, out = (p.resolve() for p in (args.stage, args.package, args.capture_native, args.evidence))
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    steps = []

    def run(name, command):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        manifest, source_manifest = package / "package-manifest.json", stage.with_name(stage.name + ".sources.json")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package manifests do not match")
        source_data = json.loads(source_manifest.read_text(encoding="utf-8-sig"))["files"]
        for name in ("Engine/Managed/Luo.Rendering/SdfFont.cs", "Engine/Managed/Luo.Rendering/TextRasterizer.cs"):
            if sha(ROOT / name).lower() != source_data[name] or sha(stage / name).lower() != source_data[name]:
                raise ValueError("SDF source differs from the published snapshot: " + name)
        libraries = ("Luo.Engine", "Luo.Rendering")
        files = {f["path"]: f["sha256"] for f in data["files"]}
        for name in libraries:
            if sha(package / (name + ".dll")) != files[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        inputs = [manifest, source_manifest, native, ROOT / "Tests/Rendering/Capture/Program.cs",
                  ROOT / "Tests/Rendering/Tools/VerifySdfFont.py", ROOT / "Tests/Rendering/Tools/ExportTmpFont.py",
                  ROOT / "Tests/Rendering/Fixtures/LuoApprovedSans.luofont"]
        hashes = {str(p): sha(p) for p in inputs}
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable", "AllowUnsafeBlocks": "true",
                           "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(ROOT / "Tests/Rendering/Capture/Program.cs"))
        for name in libraries:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "SdfReleaseProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        for name in libraries:
            if sha(out / "bin" / (name + ".dll")) != files[name + ".dll"]:
                raise ValueError("Probe library changed: " + name)
        run("gpu", [sys.executable, "-B", ROOT / "Tests/Rendering/Tools/VerifySdfFont.py",
                    "--app", out / "bin/SdfReleaseProbe.dll", "--native", native,
                    "--shaders", package / "Shaders", "--reference", ROOT / "Tests/Rendering/Captures/UnityMidlineBaseline-2026-12-20-r02",
                    "--output", out / "comparison"])
        run("source-after", verify)
        if any(sha(Path(p)) != digest for p, digest in hashes.items()):
            raise ValueError("Test inputs changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps,
              "limitations": ["Regular static font samples only", "Capture native library is a test build"]}
    if status == "passed":
        result["inputs"] = hashes
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
