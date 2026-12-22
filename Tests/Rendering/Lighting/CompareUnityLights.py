"""Compare exported directional light colors against Unity URP VisibleLight.finalColor."""
import argparse
import hashlib
import json
import math
from pathlib import Path

AXES = "rgb"
XYZ = "xyz"


def components(obj, axes):
    values = [float(obj[k]) for k in axes]
    if not all(math.isfinite(v) and v >= 0 for v in values):
        raise ValueError("Invalid light color")
    return values


def inspect(scene, level, tolerance):
    lights = [l for l in scene["lights"] if l["type"] == "Directional"]
    if len(lights) != 1 or lights[0]["useColorTemperature"]:
        raise ValueError(scene["scene"] + ": expected one directional light without color temperature")
    light = lights[0]
    raw = components(light["color"], AXES)
    linear = components(light["colorLinear"], AXES)
    final = components(light["finalColor"], AXES)
    exported = components(level["lightColor"], XYZ)
    intensity = float(level["lightIntensity"])
    if not math.isfinite(intensity) or intensity < 0:
        raise ValueError("Invalid exported light intensity")
    submitted = [v * intensity for v in exported]
    error = max(abs(a-b) for a, b in zip(submitted, final))
    intensity_matches = abs(intensity - float(light["intensity"])) <= tolerance
    return {"scene": scene["scene"], "unityColor": raw, "unityLinearColor": linear,
            "unityIntensity": light["intensity"], "unityFinalColor": final,
            "exportColor": exported, "exportIntensity": intensity, "exportFinalColor": submitted,
            "maxAbsFinalError": error, "intensityMatches": intensity_matches,
            "matches": error <= tolerance and intensity_matches}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", required=True, type=Path, help="LuoLightingCapture output")
    parser.add_argument("--levels", required=True, type=Path)
    parser.add_argument("--check", action="store_true", help="Fail if exported light colors differ")
    parser.add_argument("--output", type=Path, help="Write a new JSON report")
    args = parser.parse_args()
    raw = args.unity.read_bytes()
    unity = json.loads(raw.decode("utf-8-sig"))
    if unity["colorSpace"] != "Linear":
        raise ValueError("A linear-color-space Unity capture is required")
    if [s["scene"] for s in unity["scenes"]] != ["Test_A", "Test_B", "Test_C"]:
        raise ValueError("Unexpected scene set")
    tolerance = 0.000005
    results = []
    for scene in unity["scenes"]:
        file = args.levels / (scene["scene"] + ".json")
        level_bytes = file.read_bytes()
        result = inspect(scene, json.loads(level_bytes.decode("utf-8-sig")), tolerance)
        result["levelSha256"] = hashlib.sha256(level_bytes).hexdigest()
        result["unitySceneSha256"] = scene["sceneSha256"]
        results.append(result)
        print(scene["scene"], "max final RGB error", round(result["maxAbsFinalError"], 9),
              "matched" if result["matches"] else "differs")
    report = {"unityCaptureSha256": hashlib.sha256(raw).hexdigest(), "tolerance": tolerance, "results": results}
    if args.output:
        with args.output.open("x", encoding="utf-8", newline="\n") as f:
            json.dump(report, f, indent=2)
            f.write("\n")
    return 1 if args.check and not all(r["matches"] for r in results) else 0


if __name__ == "__main__":
    raise SystemExit(main())
