"""Run the first-level crouch and low-ceiling probes against a sealed publication."""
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
LIBRARIES = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publication", type=Path)
    parser.add_argument("package", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    publication, package, output = (p.resolve() for p in (args.publication, args.package, args.output))
    report = json.loads(publication.read_text(encoding="utf-8-sig"))
    stage = Path(report["sourceStage"]).resolve()
    if output.exists() or output == stage or stage in output.parents or output == package or package in output.parents:
        raise ValueError("Output must be a new directory outside the snapshot and package")
    output.mkdir(parents=True)
    steps, error = [], None

    def run(name, command):
        command = [str(part) for part in command]
        env = os.environ.copy()
        env.pop("LUO_NATIVE_DIR", None)
        with (output / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    def verify():
        manifest = package / "package-manifest.json"
        source = stage.with_name(stage.name + ".sources.json")
        if (report["status"] != "passed" or sha(manifest) != report["packageManifestSha256"].upper()
                or sha(source) != report["sourceManifestSha256"].upper()):
            raise ValueError("Publication manifests do not match")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if data["sourceSnapshotManifestSha256"].upper() != report["sourceManifestSha256"].upper():
            raise ValueError("Package source mismatch")
        for entry in data["files"]:
            path = (package / entry["path"]).resolve()
            if package not in path.parents or not path.is_file() or path.stat().st_size != entry["bytes"] or sha(path) != entry["sha256"].upper():
                raise ValueError("Package file mismatch: " + entry["path"])
        return {"package": sha(manifest), "source": sha(source), "probe": sha(HERE / "Program.cs"),
                "runner": sha(HERE / "Run.py")}

    before = None
    try:
        before = verify()
        run("source-before", [sys.executable, "-B", ROOT / "Tools/VerifyPublishSources.py", stage])
        source_dir = output / "source"
        source_dir.mkdir()
        shutil.copy2(HERE / "Program.cs", source_dir / "Program.cs")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for name in LIBRARIES:
            reference = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(reference, "HintPath").text = str(package / (name + ".dll"))
        csproj = source_dir / "Probe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                      "--artifacts-path", output / "artifacts", "-o", output / "bin"])
        shutil.copy2(package / "LuoNative.dll", output / "bin/LuoNative.dll")
        run("probe", [output / "bin/Probe.exe", package / "Games/LUO/LUO.luoproject"])
        run("source-after", [sys.executable, "-B", ROOT / "Tools/VerifyPublishSources.py", stage])
        if verify() != before:
            raise ValueError("Inputs changed during verification")
    except (OSError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as exc:
        error = repr(exc)
    result = {"status": "failed" if error else "passed", "error": error, "inputs": before, "steps": steps,
              "scope": "First-level crouch, low ceilings and both gravity directions. Synthetic input."}
    (output / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "error": error}))
    return 1 if error else 0


if __name__ == "__main__":
    sys.exit(main())
