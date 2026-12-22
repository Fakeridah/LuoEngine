"""Compare the two Test1 edit-mode camera requests and verify their evidence hashes."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
import CompareCaptures as compare

FILES = ("Test1.png", "Test1-no-post.png", "audit.json", "references.json")


def calculate(folder):
    hashes = {name: hashlib.sha256((folder / name).read_bytes()).hexdigest() for name in FILES}
    a = compare.read_rgb(folder / "Test1.png", 960, 540)
    b = compare.read_rgb(folder / "Test1-no-post.png", 960, 540)
    metrics, _ = compare.compare(a, b, 13)
    metrics["thresholdPerChannel8bit"] = 13
    metrics["note"] = "Two sequential editor camera requests. Time-dependent shaders may also change between requests."
    metrics["sha256"] = hashes
    return metrics


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence", required=True, type=Path)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--verify", action="store_true")
    group.add_argument("--output", type=Path, help="Write metrics to a new file")
    args = parser.parse_args()
    metrics = calculate(args.evidence)
    if args.verify:
        recorded = json.loads((args.evidence / "metrics.json").read_text(encoding="utf-8"))
        if recorded != metrics:
            raise ValueError("Test1 metrics or evidence hashes differ")
    if args.output:
        with args.output.open("x", encoding="utf-8", newline="\n") as out:
            json.dump(metrics, out, indent=2)
            out.write("\n")
    print("Test1 sRGB MAE", metrics["meanAbsSrgb"], "pixels over threshold", metrics["pixelsOverThreshold"])


if __name__ == "__main__":
    main()
