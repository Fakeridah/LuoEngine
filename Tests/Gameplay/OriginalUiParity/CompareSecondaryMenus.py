"""Measure matching original-prefab and production secondary menu captures."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Rendering" / "Capture"))
from CompareCaptures import read_rgb

WIDTH, HEIGHT = 1280, 720
REGIONS = {
    "full": (0, 0, 1280, 720),
    "header": (0, 0, 1280, 150),
    "list": (45, 155, 560, 430),
    "preview": (650, 155, 580, 460),
    "footer": (0, 630, 1280, 90),
}

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def measure(a, b, region):
    x, y, w, h = region
    total = 0
    different = 0
    for row in range(y, y+h):
        start = (row*WIDTH+x)*3
        end = start+w*3
        for i in range(start, end, 3):
            delta = sum(abs(a[i+c]-b[i+c]) for c in range(3))
            total += delta
            different += delta != 0
    return {"rect": list(region), "meanAbsSrgb": total/(w*h*3*255),
            "differentPixelFraction": different/(w*h)}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    root = args.evidence
    provenance = json.loads((root / "provenance.json").read_text(encoding="utf-8-sig"))
    if sha(root / "reference-input.json") != provenance["inputSha256"].lower():
        raise SystemExit("Reference input does not match Unity provenance")
    result = {"width": WIDTH, "height": HEIGHT, "colorMetric": "mean absolute sRGB channel difference, normalized to 0..1",
              "scope": "Fixed-frame prefab rendering with production-derived data; no runtime or interaction parity claim.",
              "provenance": provenance, "cases": {}}
    for name in ("chapters", "settings"):
        unity, engine = root / "Unity" / (name+".png"), root / "Engine" / (name+".png")
        a, b = read_rgb(unity, WIDTH, HEIGHT), read_rgb(engine, WIDTH, HEIGHT)
        result["cases"][name] = {"unitySha256": sha(unity), "engineSha256": sha(engine),
                                  "regions": {key: measure(a, b, rect) for key, rect in REGIONS.items()}}
    (root / "comparison.json").write_text(json.dumps(result, indent=2)+"\n", encoding="utf-8")
    for name, case in result["cases"].items():
        print(name, "full meanAbsSrgb", round(case["regions"]["full"]["meanAbsSrgb"], 6))

if __name__ == "__main__":
    main()

