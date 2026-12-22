"""Verify published Deferred readbacks and sky tests against their source snapshot."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("results", "stage", "package", "baseline-graphics", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--manifest-sha", required=True)
    args = parser.parse_args()
    result, stage, package, baseline = (p.resolve() for p in
                                        (args.results, args.stage, args.package, args.baseline_graphics))
    manifest_path = package / "package-manifest.json"
    source_path = Path(str(stage) + ".sources.json")
    require(sha(manifest_path) == args.manifest_sha.upper(), "Package manifest mismatch")
    manifest, source = load(manifest_path), load(source_path)
    require(sha(source_path) == manifest["sourceSnapshotManifestSha256"].upper(), "Source manifest mismatch")
    entries = {e["path"]: e for e in manifest["files"]}
    selected = [n for n in entries if n.startswith("Shaders/")] + [
        "LuoNative.dll", "Luo.Rendering.dll", "Luo.Engine.dll"]
    for name in selected:
        require(sha(package / name) == entries[name]["sha256"].upper(), "Package file changed: " + name)
    sources = ("Engine/Native/src/renderer.cpp", "Engine/Shaders/Temporal.hlsl",
               "Tests/Rendering/RenderingTests.cpp")
    for name in sources:
        require(sha(stage / name) == source["files"][name].upper(), "Frozen source changed: " + name)
    require(sha(stage / "Engine/Shaders/Temporal.hlsl") == sha(package / "Shaders/Temporal.hlsl"),
            "Packaged temporal shader differs from source")
    require(sha(stage / "Out/native/Release/LuoNative.dll") == sha(package / "LuoNative.dll")
            == sha(result / "deferred-build/Release/LuoNative.dll"), "Native library mismatch")

    previous = load(baseline / "run.json")
    require(previous["passed"], "Baseline graphics run failed")
    references = previous["readbacks"]["deferred"]
    raw = result / "rgba"
    names = {p.name for p in raw.glob("*.rgba")}
    require(len(names) == 19 and names == set(references), "Deferred readback set mismatch")
    for name in sorted(names):
        ref = baseline / "deferred/rgba" / name
        require(sha(ref) == references[name]["sha256"].upper() == sha(raw / name), "Readback mismatch: " + name)

    comparison = load(result / "png/comparison.json")
    evidence = ROOT / "Tests/Rendering/DeferredHost/Evidence-2026-12-20-r02"
    evidence_manifest = evidence / "manifest.json"
    require(sha(evidence_manifest) == comparison["referenceManifestSha256"].upper(), "Reference manifest changed")
    reference_entries = load(evidence_manifest)["files"]
    reference_names = {Path(name).stem for name in reference_entries
                       if name.startswith("reference/") and name.endswith(".png")}
    require(set(comparison["results"]) == reference_names and len(reference_names) == 13,
            "Archived comparison set mismatch")
    for name, row in comparison["results"].items():
        if "skipped" in row:
            require(name == "msaa", "Unexpected skipped case")
            continue
        ref = evidence / "reference" / (name + ".png")
        rgba = raw / (name + ".rgba")
        require(sha(ref) == reference_entries["reference/" + name + ".png"].upper()
                == row["referenceSha256"].upper(), "Reference changed: " + name)
        require(sha(rgba) == row["rawSha256"].upper(), "Compared readback changed: " + name)
        ref_rgb = read_rgb(ref, 480, 360)
        pixels = rgba.read_bytes()
        require(len(pixels) == 480 * 360 * 4, "Invalid readback size: " + name)
        delta = [abs(pixels[4*i+c] - ref_rgb[3*i+c]) for i in range(480*360) for c in range(3)]
        peak = max(delta)
        over = sum(max(delta[i:i+3]) > 8 for i in range(0, len(delta), 3))
        mean = sum(delta) / len(delta)
        require(row["passed"] and peak == row["max"] and over == row["pixelsOver8"]
                and abs(mean-row["mae"]) < 1e-10 and mean <= .05 and peak <= 4 and over == 0,
                "Archived comparison failed: " + name)

    repro = load(result / "TemporalSkyReleaseAudit-result/result.json")
    settings = load(result / "TemporalSkySettingsAudit-result/result.json")
    for test, keys in ((repro, ("nativeSha256", "shaderSha256", "renderingSha256", "engineSha256")),
                       (settings, ("native", "temporal", "rendering", "engine"))):
        require(test["passed"] and test["syntheticOnly"], "Sky test failed")
        for key, name in zip(keys, ("LuoNative.dll", "Shaders/Temporal.hlsl", "Luo.Rendering.dll", "Luo.Engine.dll")):
            require(test["inputs"][key].upper() == sha(package / name), "Sky test input mismatch: " + key)
    sky_dir = result / "TemporalSkyReleaseAudit-result"
    for mode in ("taa", "upscale"):
        a = read_rgb(sky_dir / (mode + "-reference.png"), 320, 240)
        b = read_rgb(sky_dir / (mode + "-translated.png"), 320, 240)
        differences = [abs(x-y) for x, y in zip(a, b)]
        mean, peak = sum(differences) / len(differences), max(differences)
        require(repro[mode]["passed"] and abs(mean-repro[mode]["meanByteDifference"]) < 1e-10
                and peak == repro[mode]["maxChannelDifference"] and mean < .05 and peak <= 2,
                "Sky reprojection mismatch: " + mode)
        require(settings[mode]["passed"] and settings[mode]["noOp"]["passed"]
                and settings[mode]["change"]["passed"], "Sky setting mismatch: " + mode)

    report = {"passed": True, "scope": "Published synthetic Deferred and sky tests",
              "sourceManifestSha256": sha(source_path), "packageManifestSha256": sha(manifest_path),
              "verifierSha256": sha(Path(__file__)), "deferredReadbackCount": len(names),
              "results": {n: sha(result / n) for n in (
                  "png/comparison.json", "TemporalSkyReleaseAudit-result/result.json",
                  "TemporalSkySettingsAudit-result/result.json")},
              "baselineRunSha256": sha(baseline / "run.json")}
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write(chr(10))
    print("Published Deferred and sky evidence verified.")


if __name__ == "__main__":
    main()
