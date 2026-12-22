"""Compare complete approved home-menu captures with the game layout and diagnostic layouts."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

VARIANTS = ("Current", "SourceAligned", "CaptionTypographic", "CaptionTypographic056",
            "CaptionMidline", "CaptionTypographicMinus04", "CaptionTypographicMinus08",
            "CaptionTypographicPlus04")
REGIONS = {"full": None, "brand": (65, 56, 210, 100), "navigation": (65, 185, 420, 475),
           "stageIcons": (460, 790, 1120, 75), "stageCaptions": (460, 865, 1120, 40),
           "artwork": (460, 150, 1100, 600)}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def bounds(region, w, h):
    if region is None:
        return 0, 0, w, h
    scale = min(w / 1672, h / 941)
    ox, oy = (w - 1672 * scale) / 2, (h - 941 * scale) / 2
    x, y, rw, rh = region
    return (max(0, math.floor(ox + x * scale)), max(0, math.floor(oy + y * scale)),
            min(w, math.ceil(ox + (x + rw) * scale)), min(h, math.ceil(oy + (y + rh) * scale)))


def mae(reference, image, region, width, height):
    x0, y0, x1, y1 = bounds(region, width, height)
    total, count = 0, 0
    for y in range(y0, y1):
        start, end = (y * width + x0) * 3, (y * width + x1) * 3
        total += sum(abs(a - b) for a, b in zip(reference[start:end], image[start:end]))
        count += end - start
    return round(total / (count * 255), 8)


def compare(evidence, root, unity_source, current):
    host = load(evidence / "host.json")
    provenance = load(evidence / "provenance.json")
    if sha(evidence / "Reference/reference.json") != host["referenceSha256"]:
        raise ValueError("Reference manifest hash mismatch")
    for name, digest in provenance["sourceSnapshots"].items():
        if sha(evidence / "SourceSnapshots" / name) != digest:
            raise ValueError(f"Source snapshot mismatch: {name}")
    for name, digest in host["sourceHashes"].items():
        if provenance["sourceSnapshots"].get(name) != digest:
            raise ValueError(f"Host source snapshot mismatch: {name}")
    for name, digest in provenance["unitySources"].items():
        if sha(evidence / "UnitySourceSnapshots" / name) != digest:
            raise ValueError(f"Unity snapshot mismatch: {name}")
        if unity_source and sha(unity_source / name) != digest:
            raise ValueError(f"Unity source mismatch: {name}")
    manifest = load(evidence / "Reference/reference.json")
    if provenance["unitySources"].get(manifest["prefabPath"]) != manifest["prefabSha256"]:
        raise ValueError("Prefab provenance mismatch")
    if current:
        for name, digest in {**host["sourceHashes"], **host["assetHashes"]}.items():
            if sha(root / name) != digest:
                raise ValueError(f"Current source or asset differs: {name}")
    results = []
    expected = {f"{lang}-{w}x{h}" for lang in ("zh", "en") for w, h in ((960, 540), (800, 600), (1200, 540))}
    if {c["name"] for c in manifest["cases"]} != expected or len(manifest["cases"]) != 6:
        raise ValueError("Unexpected reference cases")
    for case in manifest["cases"]:
        name, w, h = case["name"], case["width"], case["height"]
        ref_path = evidence / "Reference" / (name + ".png")
        if sha(ref_path) != provenance["referenceImages"][name]:
            raise ValueError(f"Reference image mismatch: {name}")
        reference = read_rgb(ref_path, w, h)
        rows = {}
        for variant in VARIANTS:
            relative = variant + "/" + name + ".png"
            path = evidence / relative
            if sha(path) != host["imageHashes"].get(relative):
                raise ValueError(f"Host image mismatch: {relative}")
            image = read_rgb(path, w, h)
            rows[variant] = {label: mae(reference, image, region, w, h) for label, region in REGIONS.items()}
        if "measurements" not in host and rows["SourceAligned"]["navigation"] >= rows["Current"]["navigation"]:
            raise ValueError(f"Navigation diagnostic did not improve: {name}")
        results.append({"name": name, "width": w, "height": h, "metrics": rows})
    result = {"method": "Mean absolute sRGB channel error divided by 255. Regions use the fitted 1672 x 941 design canvas. SourceAligned uses measured Unity navigation geometry; Caption variants change title layout and offset.",
            "hostManifestSha256": sha(evidence / "host.json"),
            "provenanceSha256": sha(evidence / "provenance.json"),
            "regions": {k: list(v) if v is not None else None for k, v in REGIONS.items()}, "cases": results}
    if "measurements" in host:
        result["measurements"] = host["measurements"]
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", type=Path, required=True)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[3])
    parser.add_argument("--unity-source", type=Path)
    parser.add_argument("--check-current", action="store_true")
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--check", type=Path)
    group.add_argument("--output", type=Path)
    args = parser.parse_args()
    result = compare(args.evidence, args.root, args.unity_source, args.check_current)
    if args.check:
        if result != load(args.check):
            raise ValueError("Recorded comparison differs")
        print("Menu host comparison and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8", newline="\n") as f:
            json.dump(result, f, ensure_ascii=False, indent=2)
            f.write("\n")
        print("Menu host comparison written.")


if __name__ == "__main__":
    main()
