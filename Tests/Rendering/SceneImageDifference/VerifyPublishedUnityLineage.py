"""Verify that r50 fixed captures inherit the recorded r49 Unity comparison."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
RELEASE = ROOT / "Out/ReleaseR50Rendering-20261221-01"
PACKAGE = ROOT / "Out/release/LuoEngine-preview-20261221-r50"
STAGE = ROOT / "Out/PublishSource-2d20f14e4ecc45fb982ee43d4775cefe-stage"
COMPARISON = ROOT / "Out/UnityFixedR49-rendering-20261221-01/comparison/comparison.json"


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    pins = load(args.registration)["inputs"]
    for name, expected in pins.items():
        require(sha(ROOT / name) == expected.upper(), "Changed input: " + name)
    release = load(RELEASE / "run.json")
    require(release["success"], "Release audit failed")
    require(release["sourceManifestSha256"].upper() == sha(Path(str(STAGE) + ".sources.json")), "Source mismatch")
    require(release["packageManifestSha256"].upper() == sha(PACKAGE / "package-manifest.json"), "Package mismatch")
    package = load(PACKAGE / "package-manifest.json")
    require(package["sourceSnapshotManifestSha256"].upper() == release["sourceManifestSha256"].upper(), "Package source mismatch")
    for entry in package["files"]:
        path = (PACKAGE / entry["path"].replace("\\", "/")).resolve()
        path.relative_to(PACKAGE)
        require(sha(path) == entry["sha256"].upper(), "Changed package file: " + str(path))
    verified = subprocess.run(
        [sys.executable, "-B", str(ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py"), "verify", str(STAGE)],
        cwd=ROOT, capture_output=True, text=True)
    require(verified.returncode == 0, "Source verification failed: " + verified.stdout + verified.stderr)
    sealed = load(RELEASE / "manifest.json")["files"]
    for path in (RELEASE / "fixed/run.json", RELEASE / "fixed/images/capture.json"):
        require(sha(path) == sealed[path.relative_to(ROOT).as_posix()].upper(), "Changed sealed evidence: " + str(path))
    rows = load(COMPARISON)["results"]
    require(len(rows) == 6 and {(r["scene"], r["view"]) for r in rows} ==
            {("Test_" + s, v) for s in "ABC" for v in ("spawn", "detail")}, "Unexpected views")
    results = []
    for row in rows:
        path = RELEASE / "fixed/images" / (row["scene"] + "-" + row["view"] + ".png")
        actual = sha(path)
        require(actual == sealed[path.relative_to(ROOT).as_posix()].upper(), "Changed sealed image: " + str(path))
        require(actual == row["candidateSha256"].upper(), "Image differs from Unity comparison: " + str(path))
        results.append({"scene": row["scene"], "view": row["view"], "candidateSha256": actual,
                        "referenceSha256": row["referenceSha256"], "meanAbsSrgb": row["meanAbsSrgb"],
                        "pixelsOverThreshold": row["pixelsOverThreshold"]})
    report = {"success": True, "scope": "Identical r50 and r49 fixed PNGs; metrics inherited from the pinned r49 Unity comparison",
              "visualAcceptance": "not assessed", "sourceManifestSha256": release["sourceManifestSha256"],
              "packageManifestSha256": release["packageManifestSha256"], "comparisonSha256": sha(COMPARISON),
              "verifiedPackageFiles": len(package["files"]), "results": results}
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write("\n")


if __name__ == "__main__":
    main()
