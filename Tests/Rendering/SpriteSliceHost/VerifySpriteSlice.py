"""Verify the recorded slice evidence and optionally its current source inputs."""
import argparse
import hashlib
import json
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
EVIDENCE = HERE / "Evidence-2026-12-20-r07"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    manifest = load(EVIDENCE / "manifest.json")
    errors = []
    for name, expected in manifest["files"].items():
        p = EVIDENCE / name
        if not p.is_file() or digest(p) != expected:
            errors.append("Evidence mismatch: " + name)
    run = load(EVIDENCE / "run.json")
    if run["result"] != "passed" or digest(EVIDENCE / "sources.json") != run["sourceManifestSha256"]:
        errors.append("Run record mismatch")
    sources = load(EVIDENCE / "sources.json")
    metadata = load(HERE / "UnityBackground.json")
    if metadata["imageSha256"] != sources.get("Games/LUO/Content/UI/UnityBackground.png"):
        errors.append("Background source hash mismatch")
    probe = load(EVIDENCE / "unity-probe.json")
    for key in ("guid", "localId", "border", "outerUv", "innerUv", "pixelsPerUnit"):
        if probe[key] != metadata["sprite"][key]:
            errors.append("Unity metadata mismatch: " + key)
    for w, h in ((800, 600), (960, 540), (900, 900)):
        for kind in ("slice", "background"):
            p = EVIDENCE / "images" / f"{kind}-{w}x{h}.png"
            data = p.read_bytes()[:24]
            if data[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", data[16:24]) != (w, h):
                errors.append("Invalid image: " + p.name)
    if args.check_current:
        for name, expected in sources.items():
            p = ROOT / name
            if not p.is_file() or digest(p) != expected:
                errors.append("Current source mismatch: " + name)
    if errors:
        print("\n".join(errors))
        return 1
    print(f"Sprite evidence verified, {len(sources)} source inputs.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
