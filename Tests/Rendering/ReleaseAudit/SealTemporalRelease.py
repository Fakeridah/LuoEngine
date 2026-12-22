"""Seal a temporal release audit and compare its captured PNGs."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_new(path, data):
    with path.open("x", encoding="utf-8") as out:
        json.dump(data, out, indent=2)
        out.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("candidate", "baseline", "stage", "package"):
        parser.add_argument("--"+name, type=Path, required=True)
    for name in ("source-sha", "package-sha", "baseline-sha"):
        parser.add_argument("--"+name, required=True)
    a = parser.parse_args()
    candidate, baseline, stage, package = (p.resolve() for p in (a.candidate, a.baseline, a.stage, a.package))
    candidate.relative_to(ROOT/"Out")
    baseline.relative_to(ROOT/"Out")
    if (sha(Path(str(stage)+".sources.json")) != a.source_sha.upper()
        or sha(package/"package-manifest.json") != a.package_sha.upper()
        or sha(baseline/"manifest.json") != a.baseline_sha.upper()):
        raise ValueError("Release provenance changed")
    run = load(candidate/"run.json")
    if (not run["success"] or run["sourceSha"] != a.source_sha.upper()
        or run["packageSha"] != a.package_sha.upper() or any(s["exitCode"] for s in run["steps"])):
        raise ValueError("Temporal audit did not pass")
    info = load(package/"package-manifest.json")
    if info["sourceSnapshotManifestSha256"].upper() != a.source_sha.upper():
        raise ValueError("Package source changed")
    for item in info["files"]:
        p = (package/item["path"]).resolve()
        p.relative_to(package)
        if sha(p) != item["sha256"].upper():
            raise ValueError("Package file changed: " + str(p))
    if any((candidate/n).exists() for n in ("manifest.json", "seal-notes.json", "comparison-vs-baseline.json")):
        raise ValueError("Candidate already sealed")
    files = []
    for key, digest in load(baseline/"manifest.json")["files"].items():
        path = (ROOT/key).resolve()
        if sha(path) != digest.upper():
            raise ValueError("Baseline evidence changed: " + key)
        if path.is_relative_to(baseline):
            files.append(candidate/path.relative_to(baseline))
        elif path.is_relative_to(ROOT/"Tests/Rendering"):
            files.append(path)
    images = {}
    for path in sorted((candidate/"capture").glob("*.png")):
        old = baseline/"capture"/path.name
        images[path.name] = {"baselineSha256": sha(old), "candidateSha256": sha(path),
                             "identical": sha(old) == sha(path)}
    if not images:
        raise ValueError("No captured images")
    comparison = candidate/"comparison-vs-baseline.json"
    write_new(comparison, {"images": images, "identical": all(i["identical"] for i in images.values())})
    notes = candidate/"seal-notes.json"
    write_new(notes, {"sourceManifestSha256": a.source_sha.upper(), "packageManifestSha256": a.package_sha.upper(),
                      "baselineManifestSha256": a.baseline_sha.upper(), "verifiedPackageFiles": len(info["files"])})
    files.extend((comparison, notes, Path(__file__).resolve()))
    manifest = {"files": {p.relative_to(ROOT).as_posix(): sha(p) for p in sorted(set(files))}}
    write_new(candidate/"manifest.json", manifest)
    print("Sealed", len(manifest["files"]), "files. Manifest", sha(candidate/"manifest.json"))
    return 0 if all(i["identical"] for i in images.values()) else 1


if __name__ == "__main__":
    raise SystemExit(main())
