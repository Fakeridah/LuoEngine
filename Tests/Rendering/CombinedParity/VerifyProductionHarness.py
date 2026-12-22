"""Verify the recorded end-to-end test of the production acceptance runner."""
from pathlib import Path
import argparse
import hashlib
import json
import re

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
DEFAULT = HERE / "ProductionHarnessEvidence-2026-12-20-r01"

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def digest(files):
    h = hashlib.sha256()
    for name, value in sorted(files.items()):
        h.update(name.encode("utf-8") + bytes([0]) + bytes.fromhex(value))
    return h.hexdigest()

def require(value, message):
    if not value:
        raise ValueError(message)

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", type=Path, default=DEFAULT)
    parser.add_argument("--check-tools", action="store_true")
    args = parser.parse_args()
    evidence = args.evidence.resolve()
    manifest = read(evidence / "manifest.json")
    for name, value in manifest["files"].items():
        require(sha(evidence / name) == value, "Evidence changed: " + name)
    source = read(evidence / "production-sources.json")
    require(digest(source["files"]) == manifest["fixtureStageTreeSha256"], "Fixture tree changed")
    reference = ROOT / manifest["referenceManifest"]
    require(sha(reference) == manifest["referenceManifestSha256"], "Reference manifest changed")
    require(read(reference)["stageTreeSha256"] == manifest["fixtureStageTreeSha256"], "Fixture differs from reference")
    build = (evidence / "root-build.log").read_text(encoding="utf-8-sig", errors="replace")
    require("243 passed, 0 failed" in build and "100% tests passed" in build
            and "Managed rendering checks passed." in build, "Build checks missing")
    require(not any(read(evidence / "visual-checks.json").values()), "Visual checks failed")
    require(read(evidence / "proposal-comparison.json")["counts"] == {"matches": 51}, "Fixture proposal comparison failed")
    media = (evidence / "media-host.log").read_text(encoding="utf-8-sig")
    result = re.search(r"MEDIA HOST frames=(\d+) beforeLoopGood=(\d+) afterLoopGood=(\d+) lateFrames=(\d+)", media)
    require(result is not None and int(result.group(2)) >= 3 and int(result.group(3)) >= 3, "Media host failed")
    require("GPU FRAME" in media, "GPU readback missing")
    if args.check_tools:
        import PrepareProduction
        require(PrepareProduction.tools() == source["tools"], "Acceptance tools changed")
    print("Production harness evidence verified.")

if __name__ == "__main__":
    main()
