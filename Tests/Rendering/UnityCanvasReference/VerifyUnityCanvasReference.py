"""Verify the archived static Unity/native canvas comparison."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
EVIDENCE=HERE/"Evidence-2026-12-20-r01"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--check-current",action="store_true")
    parser.add_argument("--recompute",action="store_true")
    args=parser.parse_args()
    manifest=read(EVIDENCE/"manifest.json")
    for name,expected in manifest["files"].items():
        p=EVIDENCE/name
        if not p.is_file() or sha(p)!=expected:
            raise ValueError("Evidence mismatch: "+name)
    comparison=read(EVIDENCE/"comparison/comparison.json")
    if not comparison["passed"] or len(comparison["results"])!=6:
        raise ValueError("Incomplete comparison.")
    for item in comparison["results"]:
        if not item["slicedPassed"] or not item["unslicedDetected"]:
            raise ValueError("Failed comparison.")
    if args.check_current:
        subprocess.run([sys.executable,"-B",str(HERE/"SourceManifest.py"),"--check",
                        str(EVIDENCE/"sources.json")],check=True)
    if args.recompute:
        with tempfile.TemporaryDirectory() as tmp:
            subprocess.run([sys.executable,"-B",str(HERE/"CompareUnityCanvas.py"),
                "--unity",str(EVIDENCE/"unity"),"--native",str(EVIDENCE/"native"),"--output",tmp],check=True)
            if read(Path(tmp)/"comparison.json")!=comparison:
                raise ValueError("Recomputed metrics differ.")
    print("Unity canvas comparison evidence verified.")
    return 0


if __name__=="__main__":
    raise SystemExit(main())
