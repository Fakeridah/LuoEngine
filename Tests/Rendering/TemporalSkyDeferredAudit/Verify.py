"""Verify the no-sky Deferred fix and its sky regression evidence."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]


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
    for name in ("candidate", "stage", "package", "baseline-graphics", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    candidate, stage, package, baseline = (
        p.resolve() for p in (args.candidate, args.stage, args.package, args.baseline_graphics))
    source_manifest = Path(str(stage) + ".sources.json")
    source = load(source_manifest)
    package_manifest = package / "package-manifest.json"
    package_data = load(package_manifest)
    require(sha(source_manifest) == package_data["sourceSnapshotManifestSha256"].upper(),
            "Package source mismatch")
    package_files = {item["path"]: item for item in package_data["files"]}
    for name in ("LuoNative.dll", "Luo.Rendering.dll", "Luo.Engine.dll", "Shaders/Temporal.hlsl"):
        require(sha(package / name) == package_files[name]["sha256"].upper(), "Package file mismatch: " + name)
    changed = ("Engine/Native/src/renderer.cpp", "Engine/Shaders/Temporal.hlsl")
    for name in changed:
        require(sha(stage / name) == source["files"][name].upper(), "Frozen source mismatch: " + name)
        require(sha(ROOT / name) != source["files"][name].upper(), "Candidate is unchanged: " + name)
    require(sha(package / "Shaders/Temporal.hlsl") == sha(stage / changed[1]), "Frozen shader mismatch")
    changes = []
    for name, digest in source["files"].items():
        if not (name.startswith(("Engine/Native/", "Engine/Shaders/", "Engine/ThirdParty/SMAA/",
                                 "ThirdParty/JoltPhysics-5.7.0/")) or name == "CMakeLists.txt"):
            continue
        require(sha(stage / name) == digest.upper(), "Frozen source mismatch: " + name)
        if sha(ROOT / name) != digest.upper():
            changes.append(name)
    require(set(changes) == set(changed), "Unexpected candidate source changes")
    recorded = load(candidate / "audit.json")
    require(recorded["r44SourceManifestSha256"].upper() == sha(source_manifest), "Recorded source mismatch")
    for name in changed:
        require(recorded["sourceChanges"][name].upper() == sha(ROOT / name), "Recorded change mismatch: " + name)

    previous = load(baseline / "run.json")
    require(previous["passed"], "Baseline graphics run failed")
    reference = previous["readbacks"]["deferred"]
    raw = candidate / "rgba"
    names = sorted(p.name for p in raw.glob("*.rgba"))
    require(len(names) == 19 and set(names) == set(reference), "Deferred readback set mismatch")
    rows = {}
    for name in names:
        old = baseline / "deferred/rgba" / name
        require(sha(old) == reference[name]["sha256"].upper(), "Baseline changed: " + name)
        require(sha(raw / name) == sha(old), "Deferred readback differs: " + name)
        rows[name] = sha(raw / name)

    native = candidate / "production/Release/LuoNative.dll"
    require(sha(native) == sha(candidate / "bin/LuoNative.dll"), "Test native library mismatch")
    require(sha(native) == recorded["candidateNativeSha256"].upper(), "Recorded native library mismatch")
    require(sha(candidate / "native-tests.log") == recorded["nativeLogSha256"].upper(), "Native log changed")
    shader_sha = sha(ROOT / changed[1])
    reprojection = load(candidate / "TemporalSkyReleaseAudit/result.json")
    settings = load(candidate / "TemporalSkySettingsAudit/result.json")
    require(reprojection["passed"] and settings["passed"], "Sky test failed")
    for result, fields in ((reprojection, ("nativeSha256", "shaderSha256", "renderingSha256", "engineSha256")),
                           (settings, ("native", "temporal", "rendering", "engine"))):
        expected = (sha(native), shader_sha, sha(package / "Luo.Rendering.dll"), sha(package / "Luo.Engine.dll"))
        for field, digest in zip(fields, expected):
            require(result["inputs"][field].upper() == digest, "Sky test input mismatch: " + field)
    for mode in ("taa", "upscale"):
        require(reprojection[mode]["passed"] and settings[mode]["noOp"]["passed"]
                and settings[mode]["change"]["passed"], "Sky mode failed: " + mode)
    comparison = load(candidate / "png/comparison.json")
    require(all(row.get("passed", False) or "skipped" in row
                for row in comparison["results"].values()), "Archived comparison failed")
    report = {"passed": True, "scope": "Candidate synthetic Deferred and sky verification",
              "frozenSourceManifestSha256": sha(source_manifest), "packageManifestSha256": sha(package_manifest),
               "candidateSources": {name: sha(ROOT / name) for name in changed}, "candidateNativeSha256": sha(native),
              "verifierSha256": sha(Path(__file__)),
              "baselineRunSha256": sha(baseline / "run.json"), "deferredReadbacks": rows,
              "reprojection": {mode: reprojection[mode] for mode in ("taa", "upscale")},
              "settings": {mode: settings[mode] for mode in ("taa", "upscale")}}
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write(chr(10))
    print("Deferred and sky evidence verified.")


if __name__ == "__main__":
    main()
