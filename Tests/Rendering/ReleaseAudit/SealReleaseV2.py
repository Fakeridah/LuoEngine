"""Seal an F5 release audit and compare it with a verified previous release."""
import argparse
import hashlib
import json
from pathlib import Path

import VerifyEvidence

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write_new(path, data):
    with path.open("x", encoding="utf-8") as out:
        json.dump(data, out, indent=2)
        out.write("\n")


def is_seal_artifact(relative):
    return relative.name in ("manifest.json", "seal-notes.json") or relative.name.startswith(("evidence-vs-", "verification-vs-"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("candidate", "baseline", "stage", "package"):
        parser.add_argument("--"+name, type=Path, required=True)
    for name in ("source-sha", "package-sha", "baseline-sha", "comparison-name"):
        parser.add_argument("--"+name, required=True)
    args = parser.parse_args()
    candidate, baseline, stage, package = (p.resolve() for p in
        (args.candidate, args.baseline, args.stage, args.package))
    candidate.relative_to(ROOT/"Out")
    baseline.relative_to(ROOT/"Out")
    if Path(args.comparison_name).name != args.comparison_name or not args.comparison_name.endswith(".json"):
        raise ValueError("Expected a comparison filename")
    source = Path(str(stage)+".sources.json")
    package_manifest = package/"package-manifest.json"
    if (sha(source) != args.source_sha.upper() or sha(package_manifest) != args.package_sha.upper()
        or sha(baseline/"manifest.json") != args.baseline_sha.upper()):
        raise ValueError("Release or baseline manifest changed")
    info = load(package_manifest)
    if info["sourceSnapshotManifestSha256"].upper() != args.source_sha.upper():
        raise ValueError("Package source mismatch")
    for entry in info["files"]:
        path = (package/entry["path"].replace("\\", "/")).resolve()
        path.relative_to(package)
        if sha(path) != entry["sha256"].upper():
            raise ValueError("Package file changed: " + str(path))
    run = load(candidate/"run.json")
    if (not run["success"] or run["sourceManifestSha256"].upper() != args.source_sha.upper()
        or run["packageManifestSha256"].upper() != args.package_sha.upper()):
        raise ValueError("Release audit does not match the package")
    if any((candidate/name).exists() for name in ("manifest.json", "seal-notes.json", args.comparison_name)):
        raise ValueError("Candidate already has seal output")
    old_files = load(baseline/"manifest.json")["files"]
    files = []
    for key in old_files:
        path = (ROOT/key).resolve()
        try:
            relative = path.relative_to(baseline)
        except ValueError:
            files.append(path)
            continue
        if is_seal_artifact(relative):
            continue
        files.append(candidate/relative)
    notes = candidate/"seal-notes.json"
    write_new(notes, {"sourceManifestSha256": args.source_sha.upper(),
                      "packageManifestSha256": args.package_sha.upper(),
                      "verifiedPackageFiles": len(info["files"]),
                      "baselineManifestSha256": args.baseline_sha.upper(),
                      "note": "Fixed views use same-source offscreen readback. Other groups use the published native library."})
    files.extend((notes, Path(__file__).resolve(), ROOT/"Tests/Rendering/ReleaseAudit/VerifyEvidence.py"))
    files = sorted(set(files))
    manifest = candidate/"manifest.json"
    def contents():
        return {"files": {p.relative_to(ROOT).as_posix(): sha(p) for p in files}}
    write_new(manifest, contents())
    comparison = VerifyEvidence.compare(ROOT, candidate, baseline, True)
    destination = candidate/args.comparison_name
    write_new(destination, comparison)
    files.append(destination)
    # The first manifest was created by this run to validate the capture set.
    manifest.write_text(json.dumps(contents(), indent=2)+"\n", encoding="utf-8")
    print("Capture differences", comparison["differences"], "manifest", sha(manifest))
    return 0 if comparison["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
