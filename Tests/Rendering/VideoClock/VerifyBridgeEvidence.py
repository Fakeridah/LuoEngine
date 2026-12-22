"""Verify the isolated nonblocking video bridge evidence."""
import hashlib
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
EVIDENCE = HERE / "BridgeEvidence-2026-12-20-r01"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    data = json.loads((EVIDENCE / "manifest.json").read_text(encoding="utf-8-sig"))
    for name, expected in data["sourceSha256"].items():
        require(sha(ROOT / name) == expected, "Source changed: " + name)
    for name, expected in data["logSha256"].items():
        require(sha(EVIDENCE / name) == expected, "Log changed: " + name)
    checks = json.loads((EVIDENCE / "checks.json").read_text(encoding="utf-8-sig"))
    require(set(checks) == {"bridge", "probe", "captures", "player"} and not any(checks.values()),
            "A staged check failed")
    bridge = (EVIDENCE / "bridge-run.log").read_text(encoding="utf-8-sig")
    probe = (EVIDENCE / "probe-run.log").read_text(encoding="utf-8-sig")
    require("Nonblocking bridge matched the synchronous frame" in bridge and
            "Video and surface bridge parity passed." in bridge, "Bridge check missing")
    require("Test1 bridge producer checks passed" in probe, "Probe check missing")
    for capture in data["captures"]:
        require(sha(ROOT / capture["reference"]) == capture["sha256"], "Reference capture changed")
    print("Nonblocking video bridge evidence verified.")


if __name__ == "__main__":
    main()
