"""Compare original menu artwork bleed with the native screen sprite layout."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

SIZES = ("960x540", "800x600", "1200x540")
ART = "Assets/Ridah/GameFramework/UI/Menu/Art/Approved/ApprovedMenuArtwork.png"
COMPONENT = "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuArtworkBleed.cs"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compare(args):
    art_sha = sha(args.artwork)
    if args.unity_source:
        if sha(args.unity_source / ART) != art_sha:
            raise ValueError("Unity artwork differs from the packaged image")
        component_sha = sha(args.unity_source / COMPONENT)
    else:
        component_sha = None
    records = []
    for size in SIZES:
        folder = args.reference / size
        manifest_path = folder / "reference.json"
        item = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
        w, h = item["width"], item["height"]
        if f"{w}x{h}" != size or (item["designWidth"], item["designHeight"]) != (1672, 941):
            raise ValueError(f"{size}: invalid stage dimensions")
        if item["artworkSha256"] != art_sha or (component_sha and item["componentSha256"] != component_sha):
            raise ValueError(f"{size}: source hash mismatch")
        ref_path, candidate_path = folder / "image.png", args.candidate / (size + ".png")
        reference, candidate = read_rgb(ref_path, w, h), read_rgb(candidate_path, w, h)
        errors = sorted(abs(a - b) for a, b in zip(reference, candidate))
        mae = sum(errors) / len(errors) / 255
        if mae > .001:
            raise ValueError(f"{size}: artwork bleed differs by {mae}")
        records.append({"size": size, "manifestSha256": sha(manifest_path),
                        "referenceSha256": sha(ref_path), "candidateSha256": sha(candidate_path),
                        "componentSha256": item["componentSha256"], "meanAbsoluteError": round(mae, 9),
                        "p95ChannelError": errors[int(len(errors) * .95)], "maximumChannelError": errors[-1]})
    return {"method": "sRGB RGB code-value errors against the original Unity menu bleed component.",
            "artworkSha256": art_sha, "records": records}


def main():
    parser = argparse.ArgumentParser()
    for name in ("reference", "candidate", "artwork"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--unity-source", type=Path)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--check", type=Path)
    args = parser.parse_args()
    result = compare(args)
    if args.check:
        if result != json.loads(args.check.read_text(encoding="utf-8-sig")):
            raise ValueError("Recorded bleed comparison differs")
        print("Artwork bleed comparison and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8") as file:
            json.dump(result, file, ensure_ascii=False, indent=2)
            file.write(chr(10))
        print("Artwork bleed comparison written.")


if __name__ == "__main__":
    main()
