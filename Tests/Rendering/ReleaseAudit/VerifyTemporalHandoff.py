"""Verify published temporal probe provenance and independently measure captured RGB."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb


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
    registration = load(args.registration)
    for name, digest in registration["inputs"].items():
        path = (ROOT / name).resolve()
        path.relative_to(ROOT)
        require(sha(path) == digest.upper(), "Changed input: " + name)
    stage, package = ((ROOT / registration[k]).resolve() for k in ("stage", "package"))
    stage.relative_to(ROOT / "Out")
    package.relative_to(ROOT / "Out/release")
    source_sha = sha(Path(str(stage) + ".sources.json"))
    package_sha = sha(package / "package-manifest.json")
    manifest = load(package / "package-manifest.json")
    require(manifest["sourceSnapshotManifestSha256"].upper() == source_sha, "Package source mismatch")
    for entry in manifest["files"]:
        path = (package / entry["path"].replace("\\", "/")).resolve()
        path.relative_to(package)
        require(sha(path) == entry["sha256"].upper(), "Changed package file: " + str(path))
    verification = subprocess.run([sys.executable, "-B", str(ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py"),
                                   "verify", str(stage)], cwd=ROOT, capture_output=True, text=True)
    require(verification.returncode == 0, "Frozen source verification failed: " + verification.stdout + verification.stderr)
    native_sha = sha(package / "LuoNative.dll")
    captures = [(ROOT / "Out" / name / "capture").resolve() for name in registration["captures"]]
    require(len(captures) == 4 and len(set(captures)) == 4, "Expected four distinct probes")
    for capture in captures:
        run = load(capture.parent / "run.json")
        require(run["success"] and run["sourceSha"].upper() == source_sha and run["packageSha"].upper() == package_sha
                and all(step["exitCode"] == 0 for step in run["steps"]), "Probe run mismatch: " + str(capture))
    game, world, resize, cut = (load(path / "results.json") for path in captures)
    for result in (game, world, cut):
        require(result["nativeSha256"].upper() == native_sha, "Native renderer mismatch")
    cache, measured = {}, []

    def rgb(path, width, height):
        key = (sha(path), width, height)
        if key not in cache:
            cache[key] = read_rgb(path, width, height)
        return cache[key]

    def compare(a, b, width, height, expected, peak="maxChannelDifference", over="pixelsOver8"):
        x, y = rgb(a, width, height), rgb(b, width, height)
        require(len(x) == len(y) == width * height * 3, "Invalid RGB size")
        total = maximum = count = 0
        for i in range(0, len(x), 3):
            r, g, blue = abs(x[i]-y[i]), abs(x[i+1]-y[i+1]), abs(x[i+2]-y[i+2])
            d = max(r, g, blue)
            total += r + g + blue
            maximum = max(maximum, d)
            count += d > 8
        mean = total / (width * height * 3 * 255)
        require(maximum == expected[peak] and count == expected[over] and
                math.isclose(mean, expected["meanAbsSrgb"], rel_tol=0, abs_tol=1e-12),
                "Captured RGB differs from reported metrics: " + str(a))
        measured.append({"a": a.relative_to(ROOT).as_posix(), "b": b.relative_to(ROOT).as_posix(),
                         "meanAbsSrgb": mean, "maxChannelDifference": maximum, "pixelsOver8": count})

    require(game["movementMeters"] > .05 and game["restoredRevision"] > game["savedRevision"] and
            game["failedRestorePreservedRevision"] and game["continuousMovementPreservedRevision"], "Gameplay history checks failed")
    compare(captures[0] / "restored.png", captures[0] / "fresh.png", 640, 360, game["restoredVsFresh"])
    require(game["restoredVsFresh"]["maxChannelDifference"] <= 1, "Restore mismatch")
    require(world["returnedRevision"] == world["initialRevision"] + 1 and world["followingTickPreservedRevision"]
            and world["cameraReturnDistance"] > .05 and world["positiveControl"]["over8"] > 0
            and not world["dithering"], "Out-of-world history checks failed")
    compare(captures[1] / "returned.png", captures[1] / "fresh.png", 640, 360, world["returnedVsFresh"], "peak", "over8")
    require(world["returnedVsFresh"]["peak"] <= 1, "Return mismatch")
    require(resize["success"] and {r["name"] for r in resize["results"]} ==
            {"resize", "scale-up", "scale-down", "no-op"}, "Resize cases missing")
    for row in resize["results"]:
        require(row["matches"] and row["historyRetained"] and [f["frame"] for f in row["frames"]] == [0, 1, 2]
                and all(f["difference"]["maxChannelDifference"] == 0 for f in row["frames"]), "Resize history mismatch")
        width, height, _ = row["to"]
        compare(captures[2] / (row["name"] + "-actual.png"), captures[2] / (row["name"] + "-reference.png"),
                width, height, row["frames"][0]["difference"])
        if row["name"] == "no-op":
            require(row["noOpVsFresh"]["pixelsOver8"] > 0, "No-op positive control missing")
    require([r["frame"] for r in cut["frames"]] == [15, 16, 23, 31], "Camera-cut frames missing")
    for row in cut["frames"]:
        frame = row["frame"]
        compare(captures[3] / f"continuous-{frame}.png", captures[3] / f"reset-{frame}.png", 640, 360, row["continuousVsReset"])
        if frame != 15:
            compare(captures[3] / f"reset-{frame}.png", captures[3] / f"fresh-{frame}.png", 640, 360, row["resetVsFresh"])
            require(row["resetVsFresh"]["maxChannelDifference"] <= 1, "Reset camera mismatch")
    require(cut["frames"][1]["continuousVsReset"]["pixelsOver8"] > 0, "Camera-cut positive control missing")
    report = {"success": True, "registrationSha256": sha(args.registration), "verifierSha256": sha(Path(__file__)),
              "sourceSha": source_sha, "packageSha": package_sha, "nativeSha": native_sha,
              "verifiedPackageFiles": len(manifest["files"]), "measuredImages": measured,
              "limits": ["Hidden windows and controlled input or poses", "Explicit camera reset tested",
                         "No Unity runtime comparison or visible-window latency measurement"]}
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write("\n")
    print("Verified", len(measured), "image pairs and", len(manifest["files"]), "package files")


if __name__ == "__main__":
    main()
