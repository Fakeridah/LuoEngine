"""Verify strict fixed-scene and portal evidence from the isolated nine-patch stage."""
import hashlib
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
EVIDENCE = HERE / "HostEvidence-2026-12-20-r01"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    manifest = json.loads((EVIDENCE / "manifest.json").read_text(encoding="utf-8-sig"))
    for name, digest in manifest["files"].items():
        require(sha(EVIDENCE / name) == digest, "Evidence changed: " + name)
    for name, digest in manifest["sourceSha256"].items():
        require(sha(ROOT / name) == digest, "Source changed: " + name)
    for item in manifest["captures"]:
        require(sha(ROOT / item["reference"]) == item["sha256"], "Reference image changed")
    host = json.loads((EVIDENCE / "host-diagnostics.json").read_text(encoding="utf-8-sig"))
    portal = json.loads((EVIDENCE / "portal-diagnostics.json").read_text(encoding="utf-8-sig"))
    require(host["requirementsSatisfied"] and portal["allMatched"], "A strict check failed")
    require(len(host["images"]) == 6 and len(portal["results"]) == 6, "Missing scene results")
    require(all(r["matched"] and r["maxDifference"] <= 1 for r in portal["results"]),
            "Portal view did not match")
    checks = json.loads((EVIDENCE / "checks.json").read_text(encoding="utf-8-sig"))
    require(not any(checks.values()), "A source verification failed")
    print("Strict host and portal evidence verified.")


if __name__ == "__main__":
    main()
