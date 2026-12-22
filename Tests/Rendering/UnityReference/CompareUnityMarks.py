"""Compare the generated menu marks with the original Unity graphic meshes."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

MARKS = ("Brand", "Left", "Right", "Return", "KeyFrame", "Dot", "Check")
CASES = MARKS + ("Brand-145x49", "Brand-83x28", "Check-20x16", "Left-20x16")
SOURCE = "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuMark.cs"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compare(args):
    manifest_path = args.fixtures / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    if manifest["source"] != SOURCE:
        raise ValueError("Unexpected mark source")
    if args.unity_source and sha(args.unity_source / SOURCE) != manifest["sourceSha256"]:
        raise ValueError("Original mark source differs")
    for mark in manifest["marks"]:
        if sha(args.fixtures / mark["name"]) != mark["sha256"]:
            raise ValueError(f"Generated mark differs: {mark['name']}")
    results = []
    for name in CASES:
        folder = args.reference / name
        path = folder / "reference.json"
        item = json.loads(path.read_text(encoding="utf-8-sig"))
        if item["sourceSha256"] != manifest["sourceSha256"]:
            raise ValueError(f"{name}: source hash mismatch")
        w, h = item["width"], item["height"]
        ref_path, candidate_path = folder / "image.png", args.candidate / (name + ".png")
        ref, candidate = read_rgb(ref_path, w, h), read_rgb(candidate_path, w, h)
        reference_mask = {i for i, v in enumerate(ref[::3]) if v >= 128}
        candidate_mask = {i for i, v in enumerate(candidate[::3]) if v >= 188}
        if not reference_mask or not candidate_mask:
            raise ValueError(f"{name}: empty shape")
        iou = len(reference_mask & candidate_mask) / len(reference_mask | candidate_mask)
        if iou < .95:
            raise ValueError(f"{name}: mark shape differs, IoU {iou}")
        mae = sum(abs(a-b) for a,b in zip(ref,candidate)) / len(ref) / 255
        results.append({"name": name, "width": w, "height": h, "manifestSha256": sha(path),
                        "referenceSha256": sha(ref_path), "candidateSha256": sha(candidate_path),
                        "maskIou": round(iou, 6), "meanAbsoluteError": round(mae, 8)})
    return {"method": "Reference mask at sRGB 128, candidate at sRGB 188 for half linear alpha. "
                      "Generated sprites have antialiased edges; Unity geometry is rasterized directly.",
            "fixtureManifestSha256": sha(manifest_path), "sourceSha256": manifest["sourceSha256"],
            "records": results}


def main():
    parser = argparse.ArgumentParser()
    for name in ("reference", "candidate", "fixtures"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--unity-source", type=Path)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--check", type=Path)
    args = parser.parse_args()
    result = compare(args)
    if args.check:
        if result != json.loads(args.check.read_text(encoding="utf-8-sig")):
            raise ValueError("Recorded menu mark comparison differs")
        print("Menu mark shapes and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8") as file:
            json.dump(result, file, ensure_ascii=False, indent=2)
            file.write(chr(10))
        print("Menu mark comparison written.")


if __name__ == "__main__":
    main()
