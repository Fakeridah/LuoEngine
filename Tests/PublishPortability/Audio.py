"""Run the muted audio contract against a frozen, optionally relocated release."""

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
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or package == out or package in out.parents:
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
        source_manifest = stage.with_name(stage.name + ".sources.json")
        manifest = package / "package-manifest.json"
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package manifests do not match")
        before = {"source": sha(source_manifest), "package": sha(manifest)}
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        entries = {f["path"]: f["sha256"].upper() for f in data["files"]}
        libraries = ["Luo.Engine", "Luo.Audio", "LuoNative"]
        for name in libraries:
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        source = stage / "Tests/Audio/Program.cs"
        source_data = json.loads(source_manifest.read_text(encoding="utf-8-sig"))
        if sha(source) != source_data["files"]["Tests/Audio/Program.cs"].upper():
            raise ValueError("Audio test source changed")
        shutil.copy2(source, out / "Program.cs")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for name in libraries[:2]:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "AudioProbe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        shutil.copy2(package / "LuoNative.dll", out / "bin/LuoNative.dll")
        for name in libraries:
            if sha(out / "bin" / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Probe library changed: " + name)
        run("audio", [out / "bin/AudioProbe.exe"])
        if "SKIP audio output device unavailable" in (out / "audio.log").read_text(encoding="utf-8-sig"):
            raise RuntimeError("Audio output device unavailable")
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)}:
            raise ValueError("Manifest changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps,
              "limitations": ["Muted device playback", "Subjective listening not tested"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
