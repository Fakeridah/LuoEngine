"""Verify recorded combined-build evidence and optionally its source inputs or staged tree."""
from pathlib import Path
import argparse
import hashlib
import json
import re
import Prepare

HERE = Path(__file__).resolve().parent
ROOT = Prepare.ROOT
EVIDENCE = HERE / "Evidence-2026-12-20-r06"

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def require(condition, message):
    if not condition:
        raise ValueError(message)

def inputs():
    return {p.relative_to(ROOT).as_posix(): sha(p) for p in Prepare.source_files()}

def tree(stage):
    ignored = Prepare.IGNORED | {"Out"}
    return {p.relative_to(stage).as_posix(): sha(p) for p in stage.rglob("*")
            if p.is_file() and not ignored.intersection(p.relative_to(stage).parts)}

def tree_digest(files):
    h = hashlib.sha256()
    for name, value in sorted(files.items()):
        h.update(name.encode("utf-8") + bytes([0]) + bytes.fromhex(value))
    return h.hexdigest()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", type=Path, default=EVIDENCE)
    parser.add_argument("--check-inputs", action="store_true")
    parser.add_argument("--stage", type=Path)
    args = parser.parse_args()
    evidence = args.evidence.resolve()
    manifest = read(evidence / "manifest.json")
    for name, expected in manifest["files"].items():
        require(sha(evidence / name) == expected, "Evidence changed: " + name)
    recorded_inputs = read(evidence / "inputs.json")
    require(tree_digest(recorded_inputs) == manifest["inputTreeSha256"], "Input manifest changed")
    historical = Prepare.PATCHES[:15] + ["Tests/Rendering/CombinedParity/ProposedPausedInputDispatch.patch"]
    order = manifest["patchOrder"]
    require(order == Prepare.PATCHES[:len(order)] or order == historical, "Patch order changed")
    for item in manifest["captures"]:
        require(sha(ROOT / item["reference"]) == item["sha256"], "Reference changed: " + item["reference"])
    captures = manifest["captures"]
    require(len(captures) == 14, "Capture count changed")
    host = read(evidence / "host-diagnostics.json")
    portal = read(evidence / "portal-diagnostics.json")
    checks = read(evidence / "checks.json")
    require(host["requirementsSatisfied"] and len(host["images"]) == 6, "Host strict checks failed")
    require(portal["allMatched"] and len(portal["results"]) == 6, "Portal strict checks failed")
    require(all(r["matched"] and r["maxDifference"] <= 1 for r in portal["results"]), "Portal mismatch")
    for item in captures:
        if item["mode"] == "host":
            require(host["images"][item["name"]] == item["sha256"], "Host image mismatch")
        elif item["mode"] == "portal":
            require(portal["images"][item["name"]] == item["sha256"], "Portal image mismatch")
    require(not any(checks.values()), "Visual checks failed")
    log = (evidence / "root-build.log").read_text(encoding="utf-8-sig", errors="replace")
    counts = re.findall(r"(?m)^(\d+) passed, 0 failed\s*$", log)
    require(counts and int(counts[-1]) == manifest["gameTestsPassed"]
            and "100% tests passed" in log and "Managed rendering checks passed." in log,
            "Root build results missing")
    if "audioClock" in manifest:
        audio = manifest["audioClock"]
        log = (evidence / "audio-clock.log").read_text(encoding="utf-8-sig", errors="replace")
        match = re.search(r"MEDIA CLOCK channels=(\d+) rate=(\d+) lengthFrames=(\d+) "
                          r"playedFrames=(\d+) phaseFrames=(\d+) elapsedSeconds=([\d.]+) sourceSeconds=([\d.]+)", log)
        require(match is not None and "PASS media clock crosses loop boundary" in log
                and "PASS media source frames track elapsed time" in log, "Audio clock test missing")
        channels, rate, length, played, phase = map(int, match.groups()[:5])
        elapsed, source = map(float, match.groups()[5:])
        require(channels == audio["channels"] and rate == audio["sampleRate"] and length == audio["lengthFrames"]
                and played == audio["playedFrames"] and phase == audio["phaseFrames"]
                and rate > 0 and length > 0 and played >= length and phase == played % length
                and abs(source - played / rate) < 0.00001 and abs(source - elapsed) < 1,
                "Audio clock evidence changed")
        require(recorded_inputs.get(audio["mediaPath"]) == audio["mediaSha256"], "Audio media input changed")
    if "mediaHost" in manifest:
        host_log = (evidence / "media-host.log").read_text(encoding="utf-8-sig", errors="replace")
        summary = re.search(r"MEDIA HOST frames=(\d+) beforeLoopGood=(\d+) afterLoopGood=(\d+) "
                            r"lateFrames=(\d+) maxLagSeconds=([\d.]+) elapsedSeconds=([\d.]+)", host_log)
        frame = re.search(r"GPU FRAME phase=([\d.]+) video=([\d.]+) sha256=([A-F0-9]{64})", host_log)
        require(summary is not None and frame is not None, "Media host evidence missing")
        frames, before, after, late = map(int, summary.groups()[:4])
        lag, elapsed = map(float, summary.groups()[4:])
        phase, video = map(float, frame.groups()[:2])
        host = manifest["mediaHost"]
        require(frames == host["frames"] and before == host["beforeLoopGood"] and after == host["afterLoopGood"]
                and late == host["lateFrames"] and lag == host["maxLagSeconds"] and elapsed == host["elapsedSeconds"]
                and before >= 3 and after >= 3 and -.05 <= phase - video <= .75
                and frame.group(3) == host["gpuFrameSha256"], "Media host results changed")
    if args.check_inputs:
        current = inputs()
        # The verifier may be updated after staging. Check its recorded final version separately.
        verifier = "Tests/Rendering/CombinedParity/VerifyEvidence.py"
        if current.get(verifier) == manifest.get("verificationToolSha256"):
            current[verifier] = recorded_inputs[verifier]
        changed = [name for name in sorted(current.keys() | recorded_inputs.keys())
                   if current.get(name) != recorded_inputs.get(name)]
        require(not changed, "Source inputs changed: " + ", ".join(changed[:20]))
    if args.stage:
        files = tree(args.stage.resolve())
        require(len(files) == manifest["stageFileCount"], "Stage file count changed")
        require(tree_digest(files) == manifest["stageTreeSha256"], "Stage source tree changed")
    print("Combined evidence verified.")

if __name__ == "__main__":
    main()
