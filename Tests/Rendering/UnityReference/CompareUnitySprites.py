"""Compare Unity UI color and texture captures with screen sprite tints."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compare(args):
    manifest_path = args.reference / "reference.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    provenance = json.loads(args.provenance.read_text(encoding="utf-8-sig"))
    if args.unity_source:
        source = args.unity_source / provenance["paletteSource"]["path"]
        if sha(source) != provenance["paletteSource"]["sha256"]:
            raise ValueError("Unity palette source hash mismatch")
    width, height = manifest["width"], manifest["height"]
    modes = {"direct": args.direct, "srgb": args.srgb, "srgb8": args.srgb8}
    records, seen = [], set()
    for case in manifest["cases"]:
        name = case["name"]
        if not re.fullmatch(r"[a-z0-9-]+", name) or name in seen:
            raise ValueError(f"Invalid or duplicate case name {name}")
        seen.add(name)
        if name in provenance["palette"]:
            expected = provenance["palette"][name]
            actual = case["layers"][0]["color"]
            if any(abs(actual[k] - v) > .00001 for k, v in zip(("r", "g", "b", "a"), expected)):
                raise ValueError(f"{name}: palette differs from source")
        reference_path = args.reference / (name + ".png")
        reference = read_rgb(reference_path, width, height)
        results = {}
        for mode, folder in modes.items():
            path = folder / (name + ".png")
            image = read_rgb(path, width, height)
            errors = [abs(a - b) for a, b in zip(reference, image)]
            center = (height // 2 * width + width // 2) * 3
            results[mode] = {"sha256": sha(path), "meanAbsoluteError": round(sum(errors) / len(errors) / 255, 8),
                             "maximumChannelError": max(errors), "centerRgb": list(image[center:center+3])}
        if results["srgb8"]["maximumChannelError"] > 2:
            raise ValueError(f"{name}: converted tint differs by more than two codes")
        if results["srgb8"]["meanAbsoluteError"] >= results["direct"]["meanAbsoluteError"]:
            raise ValueError(f"{name}: conversion did not improve")
        records.append({"name": name, "referenceSha256": sha(reference_path), "modes": results})
    if len(records) != 5:
        raise ValueError("Expected the five UI color cases")
    return {"method": "sRGB RGB mean absolute error on PNG code values. Alpha is evaluated through composited RGB.",
            "referenceManifestSha256": sha(manifest_path), "textureSha256": sha(args.reference / "texture.png"),
            "provenanceSha256": sha(args.provenance), "width": width, "height": height, "records": records}


def main():
    parser = argparse.ArgumentParser()
    for name in ("reference", "direct", "srgb", "srgb8", "provenance"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--unity-source", type=Path)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--check", type=Path)
    args = parser.parse_args()
    report = compare(args)
    if args.check:
        if report != json.loads(args.check.read_text(encoding="utf-8-sig")):
            raise ValueError("Recorded sprite comparison differs")
        print("UI sprite comparison and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8") as file:
            json.dump(report, file, ensure_ascii=False, indent=2)
            file.write(chr(10))
        print("UI sprite comparison written.")


if __name__ == "__main__":
    main()
