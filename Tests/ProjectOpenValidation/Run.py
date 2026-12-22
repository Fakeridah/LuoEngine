"""Build level validation against a sealed source snapshot."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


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
    steps = []
    sources = {name: sha(HERE / name) for name in ("Program.cs", "ProjectOpenValidation.csproj", "Run.py")}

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
        snapshot = stage.with_name(stage.name + ".sources.json")
        package_data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(snapshot) != package_data["sourceSnapshotManifestSha256"]:
            raise ValueError("Package and source snapshot do not match")
        before = (sha(snapshot), sha(manifest))
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        source = out / "source"
        source.mkdir()
        shutil.copy2(HERE / "Program.cs", source / "Program.cs")
        tree = ET.parse(HERE / "ProjectOpenValidation.csproj")
        tree.find(".//ProjectReference").set("Include", str(stage / "Engine/Managed/Luo.Runtime/Luo.Runtime.csproj"))
        project = source / "ProjectOpenValidation.csproj"
        tree.write(project, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", project, "-c", "Release", "--nologo",
                      "--artifacts-path", out / "artifacts", "-o", out / "bin"])
        run("checks", [out / "bin/ProjectOpenValidation.exe", out / "fixture",
                       package / "Games/LUO/LUO.luoproject"])
        run("source-after", verify)
        if before != (sha(snapshot), sha(manifest)) or any(sha(HERE / n) != h for n, h in sources.items()):
            raise ValueError("Sources or manifests changed during verification")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "testSources": sources}
    if status == "passed":
        result.update({"sourceManifestSha256": before[0], "packageManifestSha256": before[1],
                       "checksLogSha256": sha(out / "checks.log")})
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
