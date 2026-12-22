"""Verify archived production scene comparisons against their Unity references."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
import CompareCaptures as cc

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def require(condition, message):
    if not condition:
        raise ValueError(message)

def native_inputs(files):
    return [k for k in files if k.startswith(("Engine/Native/", "Engine/Shaders/",
            "Engine/Managed/Luo.Physics/", "ThirdParty/JoltPhysics-5.7.0/"))
            or k in ("CMakeLists.txt", "Tests/Rendering/CMakeLists.txt", "Tests/Rendering/CaptureNative.cpp")]

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--recompute", action="store_true", help="Recalculate every pixel metric and difference image")
    args = parser.parse_args()
    evidence = args.evidence.resolve()
    manifest = read(evidence / "manifest.json")
    actual = {p.relative_to(evidence).as_posix() for p in evidence.rglob("*")
              if p.is_file() and p != evidence / "manifest.json"}
    require(actual == set(manifest["files"]), "Evidence file list changed")
    for name, digest in manifest["files"].items():
        require(sha(evidence / name) == digest, "Evidence file changed " + name)
    reference = (ROOT / manifest["referenceDirectory"]).resolve()
    require(reference.is_relative_to(ROOT), "Reference outside repository")
    for name, digest in manifest["referenceFiles"].items():
        require(sha(reference / name) == digest, "Reference file changed " + name)
    source = read(evidence / "source-manifest.json")["files"]
    baseline = read(evidence / "native-baseline-snapshot.json")["files"]
    native = native_inputs(source)
    require(len(native) == manifest["nativeMatchingInputCount"], "Native input count changed")
    require(all(baseline.get(k) == source[k] for k in native), "Native baseline inputs differ")
    capture = evidence / "capture"
    info = read(capture / "host-diagnostics.json")
    require(info["requirementsSatisfied"], "Scene configuration incomplete")
    for key, path in (("bridgeSourceSha256", "Apps/Player/RendererBridge.cs"),
                      ("contractSourceSha256", "Engine/Managed/Luo.Engine/RenderContracts.cs"),
                      ("rendererSourceSha256", "Engine/Native/src/renderer.cpp")):
        require(info[key] == source[path], "Source fingerprint mismatch " + path)
    prefix = "Games/LUO/"
    keys = [k for k in source if k.startswith(prefix) and k.endswith(".cs")
            and not {"bin", "obj"}.intersection(k.split("/"))]
    digest = hashlib.sha256()
    for k in sorted(keys, key=lambda k: k[len(prefix):].replace("/", chr(92))):
        digest.update(k[len(prefix):].encode("utf-8") + bytes([0]))
        digest.update(bytes.fromhex(source[k]))
    require(digest.hexdigest() == info["gameSourceTreeSha256"], "Game source fingerprint mismatch")
    require(info["captureNativeSha256"] == manifest["captureNativeSha256"], "Capture binary fingerprint mismatch")
    require(info["physicsNativeSha256"] == manifest["physicsNativeSha256"], "Physics binary fingerprint mismatch")
    candidate = read(capture / "capture.json")
    ref = read(reference / "reference.json")
    scenes = cc.validate(candidate, ref, read(evidence / "export-report.json"))
    for scene, data in scenes.items():
        require(sha(evidence / "levels" / (scene + ".json")) == data["sourceSha256"], "Level fingerprint mismatch " + scene)
        for view in ("spawn", "detail"):
            name = scene + "-" + view + ".png"
            require(sha(capture / name) == info["images"][name], "Capture fingerprint mismatch " + name)
    report = read(evidence / "comparison/comparison.json")
    require(report["candidateManifestSha256"] == sha(capture / "capture.json"), "Candidate manifest mismatch")
    require(report["referenceManifestSha256"] == sha(reference / "reference.json"), "Reference manifest mismatch")
    require(report["exportReportSha256"] == sha(evidence / "export-report.json"), "Export report mismatch")
    require(report["variant"] == "default", "Expected default production rendering")
    require(report["failMae"] == .006 and report["failFractionOver"] == .0075, "Unexpected regression limits")
    expected = {(scene, view) for scene in scenes for view in ("spawn", "detail")}
    results = report["results"]
    require(len(results) == len(expected) and {(r["scene"], r["view"]) for r in results} == expected,
            "Comparison view list mismatch")
    width, height = candidate["width"], candidate["height"]
    for r in results:
        name = r["scene"] + "-" + r["view"]
        cp, rp = capture / (name + ".png"), reference / (name + ".png")
        require(sha(cp) == r["candidateSha256"] and sha(rp) == r["referenceSha256"], "Image hash mismatch " + name)
        require(r["meanAbsSrgb"] <= .006 and r["fractionOverThreshold"] <= .0075, "Regression limit exceeded " + name)
        if args.recompute:
            metrics, heat = cc.compare(cc.read_rgb(cp, width, height), cc.read_rgb(rp, width, height), report["threshold"])
            for key, value in metrics.items():
                require(math.isclose(value, r[key], rel_tol=1e-12, abs_tol=1e-12), "Metric mismatch " + name + " " + key)
            require(cc.read_rgb(evidence / "comparison" / r["diff"], width, height) == heat, "Difference image mismatch " + name)
    print("Verified", len(results), "production views and", len(native), "matching native inputs.")
    return 0

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit("Evidence verification failed " + str(error))
