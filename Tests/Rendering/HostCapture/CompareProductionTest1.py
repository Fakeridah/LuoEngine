"""Compare the production Test1 static view with the Unity no-post reference."""
import argparse
import ast
import hashlib
import json
import math
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
import CompareCaptures as cc

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def validate_scene(scene, level, audit):
    if scene["sourceSha256"] != audit["sceneSha256"]:
        raise ValueError("Unity scene fingerprint differs")
    camera = scene["camera"]
    if not audit["orthographic"] or (audit["width"], audit["height"]) != (960, 540):
        raise ValueError("Unexpected Unity projection")
    for key in ("orthographicSize", "near", "far"):
        if not math.isclose(camera[key], audit[key], rel_tol=1e-6, abs_tol=1e-6):
            raise ValueError("Camera projection differs " + key)
    for field, audit_key, axes in (("position", "cameraPosition", "xyz"),
                                  ("rotation", "cameraRotation", "xyzw")):
        actual = tuple(camera[field][a] for a in axes)
        expected = ast.literal_eval(audit[audit_key])
        if len(actual) != len(expected) or any(not math.isclose(a, b, abs_tol=1e-5)
                                              for a, b in zip(actual, expected)):
            raise ValueError("Camera pose differs " + field)
    expected_light = tuple(scene["light"]["colorLinear"][a] for a in "rgb")
    light = level["lightColor"]
    return all(a in light and math.isclose(light[a], v, abs_tol=1e-7)
               for a, v in zip("xyz", expected_light))

def crop(rgb, width, rect):
    x0, y0, x1, y1 = rect
    return b"".join(rgb[(y * width + x0) * 3:(y * width + x1) * 3] for y in range(y0, y1))

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ("capture", "scene", "level", "reference", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    args = p.parse_args()
    if args.output.exists():
        raise ValueError("Output directory must be new")
    scene, level, audit = read(args.scene), read(args.level), read(args.reference / "audit.json")
    light_matches = validate_scene(scene, level, audit)
    reference = args.reference / "Test1-no-post.png"
    ref_metrics = read(args.reference / "metrics.json")
    if sha(reference) != ref_metrics["sha256"]["Test1-no-post.png"] or sha(args.reference / "audit.json") != ref_metrics["sha256"]["audit.json"]:
        raise ValueError("Unity reference fingerprint differs")
    a, b = cc.read_rgb(args.capture, 960, 540), cc.read_rgb(reference, 960, 540)
    whole, heat = cc.compare(a, b, 13)
    rect = (175, 8, 223, 50)
    light, _ = cc.compare(crop(a, 960, rect), crop(b, 960, rect), 13)
    passed = light_matches and whole["meanAbsSrgb"] <= .003 and light["meanAbsSrgb"] <= .012
    args.output.mkdir(parents=True)
    cc.write_rgb(args.output / "diff.png", 960, 540, heat)
    report = {"captureSha256": sha(args.capture), "sceneSha256": sha(args.scene),
              "levelSha256": sha(args.level), "referenceSha256": sha(reference),
              "auditSha256": sha(args.reference / "audit.json"), "unitySceneSha256": audit["sceneSha256"],
              "thresholdPerChannel8bit": 13, "lightRegion": list(rect), "lightVectorMatches": light_matches,
              "limits": {"wholeMae": .003, "lightMae": .012}, "whole": whole, "light": light,
              "passed": passed, "limitations": "Unity no-post edit-mode and production static capture use unaligned shader time."}
    (args.output / "comparison.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("Test1 whole MAE", whole["meanAbsSrgb"], "light MAE", light["meanAbsSrgb"], "light vector", light_matches)
    return 0 if passed else 1

if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit("Test1 comparison failed " + str(error))
