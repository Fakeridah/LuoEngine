"""Measure a private-window settings capture against the archived Unity image."""

import argparse
import hashlib
import json
from pathlib import Path
import sys

from Movement import ROOT, sha

sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, write_rgb


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("capture", "reference", "state", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--baseline", type=Path)
    args = parser.parse_args()
    capture, reference, state, output = (getattr(args, n).resolve() for n in ("capture", "reference", "state", "output"))
    if output.exists():
        raise ValueError("Output must be new")
    recorded = json.loads(state.read_text(encoding="utf-8-sig"))
    settings = recorded["settings"]
    if (settings["Screen"] != "Settings" or settings["SettingsTab"] != "Graphics" or
        settings["SecondaryRegion"] != "Rows" or settings["SecondaryIndex"] != 0 or
        settings["SavedAntialiasing"] != 0 or settings["DraftAntialiasing"] != 0):
        raise ValueError("Unexpected capture state")
    width, height = 1280, 720
    ref = read_rgb(reference, width, height)
    image = read_rgb(capture, width, height)
    regions = {"full": (0, 0, width, height), "header": (0, 0, width, 150), "list": (45, 155, 560, 430),
               "preview": (650, 155, 580, 460), "footer": (0, 630, width, 90)}

    def measure(candidate, rect):
        left, top, w, h = rect
        total = high = peak = 0
        for y in range(top, top + h):
            start = (y * width + left) * 3
            for i in range(start, start + w * 3, 3):
                differences = [abs(ref[i + c] - candidate[i + c]) for c in range(3)]
                total += sum(differences)
                high += max(differences) > 8
                peak = max(peak, max(differences))
        return {"meanAbsSrgb": total / (w * h * 3 * 255), "pixelsOver8": high, "maxChannelDifference": peak}

    metrics = {name: {"capture": measure(image, rect)} for name, rect in regions.items()}
    inputs = {"capture": sha(capture), "reference": sha(reference), "state": sha(state)}
    if args.baseline:
        baseline = args.baseline.resolve()
        old = read_rgb(baseline, width, height)
        inputs["baseline"] = sha(baseline)
        for name, rect in regions.items():
            metrics[name]["baseline"] = measure(old, rect)
    output.mkdir(parents=True)
    diff = bytes(min(255, abs(a - b) * 4) for a, b in zip(ref, image))
    write_rgb(output / "difference-x4.png", width, height, diff)
    report = {"inputs": inputs, "metrics": metrics, "scope": "Private window with graphics tab and AA off",
              "limitations": ["Unity reference input and window state are not exhaustively matched", "Physical input not tested"]}
    (output / "comparison.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(metrics["full"], indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
