"""Check launcher recovery after a renderer startup failure in a copied package."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
FIXTURE = ROOT / "Tests/LauncherPrivate"


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def verify_package(package):
    manifest = package / "package-manifest.json"
    data = json.loads(manifest.read_text(encoding="utf-8-sig"))
    for item in data["files"]:
        path = (package / item["path"]).resolve()
        if package not in path.parents or not path.is_file() or sha(path) != item["sha256"].upper():
            raise ValueError("Package file failed verification: " + item["path"])
    return sha(manifest), data


def main():
    parser = argparse.ArgumentParser()
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == stage or stage in out.parents or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the snapshot and package")
    out.mkdir(parents=True)
    sources = {str(p): sha(p) for p in (HERE / "Run.py", FIXTURE / "Program.cs",
                                       FIXTURE / "Luo.LauncherPrivate.csproj")}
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
        manifest_hash, data = verify_package(package)
        snapshot = stage.with_name(stage.name + ".sources.json")
        if sha(snapshot) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package do not match")
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py",
                  "verify", stage]
        run("source-before", verify)
        copy = out / "package-fixture"
        shutil.copytree(package, copy)
        verify_package(copy)
        shader = copy / "Shaders/Lit.hlsl"
        shader.write_bytes(b"invalid shader fixture\n")
        binary = out / "bin"
        run("build", ["dotnet", "build", FIXTURE / "Luo.LauncherPrivate.csproj", "-c", "Release",
                      "--nologo", "--artifacts-path", out / "artifacts", "-o", binary])
        run("launcher", [binary / "Luo.LauncherPrivate.exe", copy / "LuoPlayer.exe",
                         copy / "Games/LUO/LUO.luoproject", out / "window-result.json",
                         "--initialization-failure", package / "Shaders/Lit.hlsl"])
        if verify_package(copy)[0] != manifest_hash or verify_package(package)[0] != manifest_hash:
            raise ValueError("Package changed")
        run("source-after", verify)
        if any(sha(Path(p)) != digest for p, digest in sources.items()):
            raise ValueError("Test source changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "testSources": sources,
              "limitations": ["Private desktop and an intentionally invalid shader in a copied package"]}
    if status == "passed":
        result["packageManifestSha256"] = manifest_hash
        result["sourceManifestSha256"] = sha(snapshot)
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
