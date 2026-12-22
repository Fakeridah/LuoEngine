"""Verify the archived Test1 lighting regression and its reference comparison."""
import argparse
import hashlib
import json
import math
from pathlib import Path

import CompareProductionTest1 as compare

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent

def require(condition, message):
    if not condition:
        raise ValueError(message)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--recompute", action="store_true")
    args = parser.parse_args()
    root = args.evidence.resolve()
    manifest = compare.read(root / "manifest.json")
    actual = {p.relative_to(root).as_posix() for p in root.rglob("*")
              if p.is_file() and p != root / "manifest.json"}
    require(actual == set(manifest["files"]), "Evidence file list differs")
    for name, digest in manifest["files"].items():
        require(compare.sha(root / name) == digest, "Evidence file changed " + name)
    source_path = (HERE / manifest["sourceEvidence"]).resolve()
    require(source_path.is_relative_to(HERE), "Source evidence outside host capture")
    require(compare.sha(source_path) == manifest["sourceEvidenceSha256"], "Source manifest differs")
    source = compare.read(source_path)["files"]
    reference = (ROOT / manifest["referenceDirectory"]).resolve()
    require(reference.is_relative_to(ROOT), "Reference outside repository")
    for name, digest in manifest["referenceFiles"].items():
        require(compare.sha(reference / name) == digest, "Reference changed " + name)
    audit = compare.read(reference / "audit.json")
    expected = {"scene.json": "Games/LUO/Diagnostics/Test1/scene.json",
                "level.json": "Games/LUO/Diagnostics/Test1/level.json",
                "export_test1.py": "Games/LUO/Tools/export_test1.py",
                "test_export_test1.py": "Tests/Gameplay/test_export_test1.py"}
    reports = {}
    for version in ("before", "after"):
        directory = root / version
        if version == "before":
            for name, path in expected.items():
                require(compare.sha(directory / name) == source[path], "Source mismatch " + name)
        scene, level = compare.read(directory / "scene.json"), compare.read(directory / "level.json")
        matches = compare.validate_scene(scene, level, audit)
        report = compare.read(directory / "comparison/comparison.json")
        reports[version] = report
        require(report["lightVectorMatches"] == matches, "Light vector result differs")
        require(report["captureSha256"] == compare.sha(directory / "capture.png"), "Capture mismatch")
        require(report["sceneSha256"] == compare.sha(directory / "scene.json"), "Scene mismatch")
        require(report["levelSha256"] == compare.sha(directory / "level.json"), "Level mismatch")
        require(report["referenceSha256"] == compare.sha(reference / "Test1-no-post.png"), "Reference mismatch")
        if args.recompute:
            a = compare.cc.read_rgb(directory / "capture.png", 960, 540)
            b = compare.cc.read_rgb(reference / "Test1-no-post.png", 960, 540)
            whole, heat = compare.cc.compare(a, b, 13)
            light, _ = compare.cc.compare(compare.crop(a, 960, (175, 8, 223, 50)),
                                           compare.crop(b, 960, (175, 8, 223, 50)), 13)
            for group, values in (("whole", whole), ("light", light)):
                for key, value in values.items():
                    require(math.isclose(value, report[group][key], rel_tol=1e-12, abs_tol=1e-12),
                            "Metric differs " + version + " " + group + " " + key)
            require(compare.cc.read_rgb(directory / "comparison/diff.png", 960, 540) == heat, "Diff differs")
    require(not reports["before"]["passed"] and reports["after"]["passed"], "Expected failure and success missing")
    require(reports["after"]["light"]["meanAbsSrgb"] < reports["before"]["light"]["meanAbsSrgb"],
            "Light region did not improve")
    print("Verified Test1 lighting failure and correction.")
    return 0

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit("Test1 evidence verification failed " + str(error))
