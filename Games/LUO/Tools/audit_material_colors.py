"""Compare exported test-scene colors with saved Unity material and light diagnostics.

The diagnostics are editor observations. They do not establish runtime lighting.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path

from export_unity import srgb_to_linear

ROOT = Path(__file__).resolve().parents[1]
ENGINE = ROOT.parents[1]
SCENES = ("Test_A", "Test_B", "Test_C")
TOLERANCE = 0.00002


def read(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def error(a: float, b: float) -> float:
    if not math.isfinite(a) or not math.isfinite(b):
        raise ValueError("Non-finite color")
    return abs(a - b)


def audit(diagnostics: Path) -> dict:
    export = read(ROOT / "Content/export-report.json")
    source_hashes = {Path(s["source"]).stem: s["sha256"] for s in export["scenes"]}
    environment = read(ROOT / "Content/UnityEnvironmentEquivalence.json")
    if not environment["verifiedIdenticalFacesAndProbe"]:
        raise ValueError("Scene environments have not been verified")
    for s in environment["scenes"]:
        if source_hashes.get(s["scene"]) != s["unitySceneSha256"]:
            raise ValueError(f"Environment source changed: {s['scene']}")
    sky = read(ROOT / "Content/UnityProcedural.json")
    probe = read(ROOT / "Content/UnityAmbientProbe.json")
    sky_hash = sha(ROOT / "Content/UnityProcedural.hdr")
    if sky["outputSha256"] != sky_hash:
        raise ValueError("Sky texture hash differs from its capture metadata")
    if probe["unitySceneSha256"] != source_hashes["Test_A"]:
        raise ValueError("Ambient probe source changed")
    if probe["basis"] != ["x", "y", "z", "1", "xy", "yz", "zz", "zx", "xx-yy"] or len(probe["coefficients"]) != 9:
        raise ValueError("Unsupported ambient probe")
    scenes = environment["scenes"]
    if len(scenes) != 3 or len({s["scene"] for s in scenes}) != 3:
        raise ValueError("Expected three verified environments")
    if any(s["faceHashes"] != scenes[0]["faceHashes"] or s["ambientProbeRgb"] != scenes[0]["ambientProbeRgb"] for s in scenes):
        raise ValueError("Scene environment data differs")
    results = []
    for name in SCENES:
        level_path = ROOT / "Levels" / f"{name}.json"
        diagnostic_path = diagnostics / f"{name}.json"
        level, diagnostic = read(level_path), read(diagnostic_path)
        if diagnostic["scene"] != name:
            raise ValueError(f"Wrong diagnostic scene: {name}")
        objects = [o for o in level["objects"] if o["visible"]]
        materials = diagnostic["materials"]
        by_name = {m["objectName"]: m for m in materials}
        if len(by_name) != len(materials) or len({o["name"] for o in objects}) != len(objects):
            raise ValueError(f"Duplicate object names: {name}")
        if set(by_name) != {o["name"] for o in objects}:
            raise ValueError(f"Visible objects differ: {name}")
        max_rgb = max_alpha = 0.0
        for obj in objects:
            material, reference = obj["material"], by_name[obj["name"]]
            if not reference["hasBaseColor"]:
                raise ValueError(f"Missing base color: {name}/{obj['name']}")
            actual, expected = material["baseColor"], reference["baseColorLinear"]
            max_rgb = max(max_rgb, *(error(actual[a], expected[b]) for a, b in zip("xyz", "rgb")))
            max_alpha = max(max_alpha, error(actual["w"], expected["a"]))
            if any(not math.isfinite(v) or v != 0 for v in material["emission"].values()):
                raise ValueError(f"Nonzero emission needs a separate color-space review: {name}/{obj['name']}")
        lights = diagnostic["lights"]
        if len(lights) != 1 or lights[0]["type"] != "Directional":
            raise ValueError(f"Expected one directional light: {name}")
        light = lights[0]
        max_light = max(*(error(level["lightColor"][a], srgb_to_linear(light["color"][b])) for a, b in zip("xyz", "rgb")),
                        error(level["lightIntensity"], light["intensity"]))
        if max(max_rgb, max_alpha, max_light) > TOLERANCE:
            raise ValueError(f"Color mismatch: {name}: {max_rgb}, {max_alpha}, {max_light}")
        results.append({"scene": name, "unitySceneSha256": source_hashes[name],
                        "levelSha256": sha(level_path), "diagnosticSha256": sha(diagnostic_path),
                        "visibleObjects": len(objects), "maxLinearRgbError": max_rgb,
                        "maxAlphaError": max_alpha, "maxLinearLightColorOrIntensityError": max_light,
                        "emission": "all zero"})
    return {"formatVersion": 1, "tolerance": TOLERANCE,
            "materialEncoding": "sRGB RGB decoded once to linear; alpha unchanged",
            "lightEncoding": "sRGB RGB decoded once to linear; intensity unchanged",
            "skySha256": sky_hash, "ambientProbeSha256": sha(ROOT / "Content/UnityAmbientProbe.json"),
            "scope": "saved test scenes and editor diagnostics; nonzero emission and HDR not verified",
            "scenes": results}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--diagnostics", type=Path, default=ENGINE / "Tests/Rendering/Captures/Unity-2026-12-20/Diagnostics")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    data = json.dumps(audit(args.diagnostics), indent=2, ensure_ascii=False, allow_nan=False) + "\n"
    output = ROOT / "Content/material-color-audit.json"
    if args.check:
        if not output.exists() or output.read_text(encoding="utf-8") != data:
            raise SystemExit("Material audit differs")
    else:
        output.write_text(data, encoding="utf-8", newline="\n")
    print(f"Material audit {'verified' if args.check else 'written'}: {output}")


if __name__ == "__main__":
    main()
