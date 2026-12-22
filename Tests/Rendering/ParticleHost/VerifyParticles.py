"""Verify the recorded particle GPU evidence. Use --check-current to compare source hashes."""
from pathlib import Path
import argparse
import hashlib
import json

ROOT = Path(__file__).resolve().parents[3]
EVIDENCE = Path(__file__).resolve().parent / "Evidence-2026-12-20-r01"

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    evidence = json.loads((EVIDENCE / "evidence.json").read_text(encoding="utf-8"))
    for name, digest in evidence["files"].items():
        if sha(EVIDENCE / name) != digest:
            raise ValueError("Evidence changed: " + name)
    manifest = json.loads((EVIDENCE / "manifest.json").read_text(encoding="utf-8-sig"))
    for name, digest in manifest["artifacts"].items():
        if sha(EVIDENCE / name) != digest:
            raise ValueError("Image changed: " + name)
    report = json.loads((EVIDENCE / "images/report.json").read_text(encoding="utf-8-sig"))
    if report["failures"] or len(report["tests"]) != 10 or not all(t["passed"] for t in report["tests"]):
        raise ValueError("Particle test report did not pass")
    if args.check_current:
        for name, digest in manifest["inputs"].items():
            if sha(ROOT / name) != digest:
                raise ValueError("Source changed: " + name)
    print("Particle evidence verified.")

if __name__ == "__main__":
    main()
