"""Compare sealed fixed views with archived Unity captures and record export rebasing."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "release", "reference", "history", "unity-root", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    for name in ("source-sha", "package-sha", "release-sha", "reference-sha", "history-sha"):
        parser.add_argument("--" + name, required=True)
    args = parser.parse_args()
    stage, package, release, reference, history, unity, out = (
        getattr(args, name).resolve() for name in
        ("stage", "package", "release", "reference", "history", "unity_root", "output"))
    out.mkdir(parents=True, exist_ok=False)
    report = {"success": False, "visualAcceptance": "not assessed", "steps": []}
    compare = ROOT / "Tests/Rendering/Capture/CompareCaptures.py"
    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "arguments": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    def check():
        pins = ((Path(str(stage) + ".sources.json"), args.source_sha),
                (package / "package-manifest.json", args.package_sha),
                (release / "manifest.json", args.release_sha),
                (reference / "reference.json", args.reference_sha),
                (history, args.history_sha))
        for path, expected in pins:
            if sha(path) != expected.upper():
                raise ValueError("Manifest changed: " + str(path))
        package_data = load(package / "package-manifest.json")
        if package_data["sourceSnapshotManifestSha256"].upper() != args.source_sha.upper():
            raise ValueError("Package source mismatch")
        for entry in package_data["files"]:
            path = (package / entry["path"].replace("\\", "/")).resolve()
            path.relative_to(package)
            if sha(path) != entry["sha256"].upper():
                raise ValueError("Package file changed: " + str(path))
        sealed = load(release / "manifest.json")["files"]
        paths = [release / "run.json", release / "fixed/run.json", release / "fixed/images/capture.json",
                 release / "fixed/reference/reference.json"]
        paths += [release / "fixed/images" / f"Test_{scene}-{view}.png"
                  for scene in "ABC" for view in ("spawn", "detail")]
        for path in paths:
            if sha(path) != sealed[path.relative_to(ROOT).as_posix()].upper():
                raise ValueError("Release evidence changed: " + str(path))
        release_run = load(release / "run.json")
        if (not release_run["success"] or release_run["sourceManifestSha256"].upper() != args.source_sha.upper()
                or release_run["packageManifestSha256"].upper() != args.package_sha.upper()):
            raise ValueError("Release source mismatch")
        return {str(p): sha(p) for p in (compare, Path(__file__), *(p for p, _ in pins))}

    try:
        initial = check()
        run("source-before", verify)
        original = load(reference / "reference.json")
        history_data = load(history)
        if any(original[key] != history_data[key] for key in ("captureMethod", "renderSettings", "colorSpace")):
            raise ValueError("Historical reference settings differ")
        historical = {(r["scene"], r["view"]): r for r in history_data["results"]}
        export = load(stage / "Games/LUO/Content/export-report.json")
        scene_hashes = {Path(r["source"]).stem: r["sha256"] for r in export["scenes"]}
        candidate = load(release / "fixed/images/capture.json")
        candidate_scenes = {s["scene"]: s for s in candidate["scenes"]}
        derived = json.loads(json.dumps(original))
        rebase = []
        ref_out = out / "reference"
        ref_out.mkdir()
        for scene in derived["scenes"]:
            name = scene["scene"]
            old_level = reference.parent / "SourceLevels" / (name + ".json")
            new_level = stage / "Games/LUO/Levels" / (name + ".json")
            if sha(old_level).lower() != scene["sourceSha256"] or scene_hashes[name] != scene["unitySceneSha256"]:
                raise ValueError("Original scene or export mismatch: " + name)
            new_hash = sha(new_level).lower()
            if new_hash != candidate_scenes[name]["sourceSha256"]:
                raise ValueError("Candidate level mismatch: " + name)
            rebase.append({"scene": name, "originalExportSha256": scene["sourceSha256"],
                           "currentExportSha256": new_hash, "unitySceneSha256": scene["unitySceneSha256"]})
            scene["sourceSha256"] = new_hash
            for view in ("spawn", "detail"):
                filename = name + "-" + view + ".png"
                image = reference / filename
                if sha(image).lower() != historical[(name, view)]["referenceSha256"]:
                    raise ValueError("Unity reference image changed: " + filename)
                shutil.copy2(image, ref_out / filename)
        (ref_out / "reference.json").write_text(json.dumps(derived, indent=2) + "\n", encoding="utf-8")
        report["exportRebase"] = rebase
        report["referenceMetadataSha256"] = sha(reference / "reference.json")
        report["derivedMetadataSha256"] = sha(ref_out / "reference.json")
        report["inputHashes"] = initial
        run("unity-compare", [sys.executable, "-B", compare, "--candidate", release / "fixed/images",
                              "--reference", ref_out, "--export-report", stage / "Games/LUO/Content/export-report.json",
                              "--levels", stage / "Games/LUO/Levels", "--unity-root", unity,
                              "--out", out / "comparison", "--variant", "default"])
        report["views"] = load(out / "comparison/comparison.json")["results"]
        report["success"] = True
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            if check() != initial:
                raise ValueError("Input changed during comparison")
        except Exception as error:
            report["success"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("success", "error", "finalVerificationError")}))
    return 0 if report["success"] else 1


if __name__ == "__main__":
    sys.exit(main())
