"""Verify and archive the captured Unity tangent comparison."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
TEST = ROOT / "Tests/Rendering/FirstLevelTangentAudit"
SANDBOX = ROOT / "Out/FirstLevelTangentUnitySandbox-20261221-01"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    output = args.output.resolve()
    output.relative_to(ROOT / "Out")
    observation = json.loads((SANDBOX / "run-observation.json").read_text(encoding="utf-8"))
    for path, key in ((SANDBOX / "tangent-capture.json", "captureSha256"),
                      (SANDBOX / "editor.log", "editorLogSha256"),
                      (SANDBOX / "Assets/Editor/TangentCapture.cs", "probeSha256")):
        if sha(path) != observation[key]:
            raise ValueError("Capture provenance changed: " + str(path))
    if observation["observedExitCode"] != 0 or sha(TEST / "Editor/TangentCapture.cs") != observation["probeSha256"]:
        raise ValueError("Capture probe or exit status changed")
    if "LUO tangent capture completed." not in (SANDBOX / "editor.log").read_text(encoding="utf-8-sig"):
        raise ValueError("Capture completion missing")
    output.mkdir(parents=True, exist_ok=False)
    commands = [
        ["-m", "unittest", "discover", "-s", str(TEST), "-p", "Test*.py", "-v"],
        [str(TEST / "CapturedAudit.py"), "--unity-root", str(args.unity_root), "--output", str(output / "first.json")],
        [str(TEST / "CapturedAudit.py"), "--unity-root", str(args.unity_root), "--output", str(output / "repeat.json")],
    ]
    runs = []
    for i, command in enumerate(commands):
        process = subprocess.run([sys.executable, "-B", *command], cwd=ROOT,
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (output / ("run-%d.log" % i)).write_bytes(process.stdout)
        runs.append({"arguments": command, "exitCode": process.returncode})
        if process.returncode:
            raise RuntimeError("Captured audit failed, see " + str(output))
    if (output / "first.json").read_bytes() != (output / "repeat.json").read_bytes():
        raise ValueError("Repeated comparison differs")
    for name in ("tangent-capture.json", "editor.log", "run-observation.json"):
        shutil.copyfile(SANDBOX / name, output / name)
    (output / "run.json").write_text(json.dumps(runs, indent=2) + "\n", encoding="utf-8")
    files = [*sorted(output.iterdir()), *sorted(TEST.glob("*.py")), TEST / "RunCapture.ps1",
             TEST / "Editor/TangentCapture.cs", TEST / "Captured.md"]
    manifest = {"files": {p.relative_to(ROOT).as_posix(): sha(p) for p in files}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print("Captured evidence sealed", sha(output / "manifest.json"))


if __name__ == "__main__":
    main()
