"""Exercise the packaged launcher on a private desktop without switching desktops."""

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
FIXTURE = Path(__file__).resolve().parent


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def verify(package):
    manifest = package / "package-manifest.json"
    data = json.loads(manifest.read_text(encoding="utf-8-sig"))
    expected = {item["path"].replace("\\", "/").casefold() for item in data["files"]}
    actual = {path.relative_to(package).as_posix().casefold() for path in package.rglob("*") if path.is_file()}
    unexpected = actual - expected - {"package-manifest.json"}
    if unexpected:
        raise ValueError("Unexpected package files: " + ", ".join(sorted(unexpected)))
    for item in data["files"]:
        path = (package / item["path"]).resolve()
        if package not in path.parents or not path.is_file() or path.stat().st_size != item["bytes"] or sha(path) != item["sha256"]:
            raise ValueError("Package file failed verification: " + item["path"])
    return {"manifest": sha(manifest), "files": len(data["files"])}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--clean-runtime", action="store_true",
                        help="Launch with a restricted environment and inspect both processes' runtime modules.")
    args = parser.parse_args()
    package, out = args.package.resolve(), args.evidence.resolve()
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be a new directory outside the package")
    out.mkdir(parents=True)
    steps = []

    def run(name, command):
        command = [str(part) for part in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        before = verify(package)
        sources = {name: sha(FIXTURE / name) for name in ("Program.cs", "Luo.LauncherPrivate.csproj", "Run.py")}
        run("build", ["dotnet", "build", FIXTURE / "Luo.LauncherPrivate.csproj", "-c", "Release", "--nologo",
                      "--artifacts-path", out / "artifacts", "-o", out / "bin"])
        command = [out / "bin/Luo.LauncherPrivate.exe", package / "LuoPlayer.exe",
                   package / "Games/LUO/LUO.luoproject", out / "window-result.json"]
        if args.clean_runtime:
            command.append("--clean-runtime")
        run("launcher", command)
        after = verify(package)
        if before != after or any(sha(FIXTURE / name) != value for name, value in sources.items()):
            raise ValueError("Package or test source changed during verification")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "cleanRuntime": args.clean_runtime,
              "limitations": ["Private desktop and synthetic window messages", "Physical input was not tested"]}
    if status == "passed":
        result.update({"package": before, "testSources": sources})
    (out / "result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}, ensure_ascii=True))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
