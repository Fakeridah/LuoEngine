"""Measure local changes in archived baseline and environment LOD captures."""

import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, write_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def analyze(baseline, candidate, reference, width, height):
    if not all(len(image) == width * height * 3 for image in (baseline, candidate, reference)):
        raise ValueError("Unexpected image size")
    tile_width = (width + 63) // 64
    tiles = [[0, 0, 0] for _ in range(tile_width * ((height + 63) // 64))]
    improved = worsened = same = baseline_error = candidate_error = 0
    above_before = above_after = 0
    mask = bytearray(len(baseline))
    for pixel in range(width * height):
        i = pixel * 3
        b = [abs(baseline[i+c] - reference[i+c]) for c in range(3)]
        a = [abs(candidate[i+c] - reference[i+c]) for c in range(3)]
        old, new = sum(b), sum(a)
        delta = old - new
        baseline_error += old
        candidate_error += new
        above_before += max(b) > 8
        above_after += max(a) > 8
        improved += delta > 0
        worsened += delta < 0
        same += delta == 0
        x, y = pixel % width, pixel // width
        tile = tiles[(y // 64) * tile_width + x // 64]
        tile[0] += delta
        tile[1] += delta > 0
        tile[2] += delta < 0
        strength = min(255, abs(delta) * 4)
        mask[i:i+3] = bytes((strength if delta < 0 else 0, strength if delta > 0 else 0, 0))
    rows = [{"x": n % tile_width * 64, "y": n // tile_width * 64,
             "errorReduction": v[0], "improvedPixels": v[1], "worsenedPixels": v[2]}
            for n, v in enumerate(tiles)]
    scale = width * height * 3 * 255
    return {"baselineMae": baseline_error / scale, "candidateMae": candidate_error / scale,
            "improvedPixels": improved, "worsenedPixels": worsened, "unchangedPixels": same,
            "pixelsOver8Before": above_before, "pixelsOver8After": above_after,
            "improvingTiles": sum(r["errorReduction"] > 0 for r in rows),
            "worseningTiles": sum(r["errorReduction"] < 0 for r in rows),
            "unchangedTiles": sum(r["errorReduction"] == 0 for r in rows),
            "worstTiles": sorted(rows, key=lambda r: r["errorReduction"])[:5],
            "tiles": rows}, mask


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    registration = json.loads(args.registration.read_text(encoding="utf-8-sig"))
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {"completed": False, "registrationSha256": sha(args.registration), "toolSha256": sha(Path(__file__)), "views": {}}
    try:
        for name, pair in registration["pairs"].items():
            width, height = pair["width"], pair["height"]
            images = {}
            for key in ("baseline", "candidate", "reference"):
                path = ROOT / pair[key]
                if sha(path) != pair["sha256"][key]:
                    raise ValueError("Archived input changed: " + str(path))
                if pair["format"] == "rgba" and key != "reference":
                    raw = path.read_bytes()
                    if len(raw) != width * height * 4:
                        raise ValueError("Invalid RGBA size")
                    images[key] = bytes(raw[i+c] for i in range(0, len(raw), 4) for c in range(3))
                else:
                    images[key] = read_rgb(path, width, height)
            values, mask = analyze(images["baseline"], images["candidate"], images["reference"], width, height)
            write_rgb(out / (name + "-change.png"), width, height, mask)
            report["views"][name] = values
        report["completed"] = True
    except Exception as error:
        report["error"] = repr(error)
    (out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("completed", "error")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())
