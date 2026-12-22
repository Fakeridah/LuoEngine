"""Verify the recorded production menu GPU evidence."""
from pathlib import Path
import argparse
import hashlib
import json

ROOT = Path(__file__).resolve().parents[3]
EVIDENCE = Path(__file__).resolve().parent / "Evidence-2026-12-20-r02"

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    manifest = json.loads((EVIDENCE / "manifest.json").read_text(encoding="utf-8"))
    for name, digest in manifest["artifacts"].items():
        if sha(EVIDENCE / name) != digest:
            raise ValueError("Evidence changed: " + name)
    report = json.loads((EVIDENCE / "images/report.json").read_text(encoding="utf-8"))
    if manifest["exitCode"] != 0 or report["failures"] or len(report["results"]) != 5:
        raise ValueError("Production menu checks did not pass")
    if args.check_current:
        for name, digest in manifest["sourceInputs"].items():
            if sha(ROOT / name) != digest:
                raise ValueError("Source changed: " + name)
    print("Production menu evidence verified.")

if __name__ == "__main__":
    main()
