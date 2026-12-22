"""Run and seal the offline tangent audit in a new evidence directory."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
TEST = Path("Tests/Rendering/FirstLevelTangentAudit")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    output = args.output.resolve()
    output.relative_to(ROOT / "Out")
    output.mkdir(parents=True, exist_ok=False)
    commands = [
        ["-m", "unittest", "discover", "-s", str(TEST), "-p", "Test*.py", "-v"],
        [str(TEST / "Audit.py"), "--output", str(output / "first.json")],
        [str(TEST / "Audit.py"), "--output", str(output / "repeat.json")],
    ]
    runs = []
    for i, command in enumerate(commands):
        process = subprocess.run([sys.executable, "-B", *command], cwd=ROOT,
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (output / ("run-%d.log" % i)).write_bytes(process.stdout)
        runs.append({"arguments": command, "exitCode": process.returncode})
        if process.returncode:
            raise RuntimeError("Audit command failed, see " + str(output))
    if (output / "first.json").read_bytes() != (output / "repeat.json").read_bytes():
        raise ValueError("Repeated analysis differs")
    (output / "run.json").write_text(json.dumps(runs, indent=2) + "\n", encoding="utf-8")
    files = [*sorted(output.iterdir()), *(ROOT / TEST).glob("*.py"), ROOT / TEST / "README.md"]
    manifest = {"files": {p.relative_to(ROOT).as_posix(): sha(p) for p in files}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print("Evidence sealed", output, sha(output / "manifest.json"))


if __name__ == "__main__":
    main()
