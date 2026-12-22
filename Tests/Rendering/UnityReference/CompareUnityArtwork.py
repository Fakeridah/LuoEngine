"""Verify actual menu artwork sampling before and after the screen mip-level fix."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

CASES = ("art-960x540", "art-800x600", "icon-76x74", "icon-48x48")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def scores(reference, candidate):
    errors = sorted(abs(a - b) for a, b in zip(reference, candidate))
    return {"meanAbsoluteError": round(sum(errors) / len(errors) / 255, 9),
            "p95ChannelError": errors[int(len(errors) * .95)],
            "maximumChannelError": errors[-1],
            "fractionChannelsAboveTwo": round(sum(e > 2 for e in errors) / len(errors), 9)}


def compare(args):
    provenance = json.loads(args.provenance.read_text(encoding="utf-8-sig"))
    for texture, origin in provenance["textures"].items():
        if not re.fullmatch(r"[A-Za-z0-9]+[.]png", texture):
            raise ValueError("Invalid texture name")
        if sha(args.textures / texture) != origin["sourceSha256"]:
            raise ValueError(f"{texture}: packaged texture differs")
        if args.unity_source:
            source = args.unity_source / origin["sourcePath"]
            if sha(source) != origin["sourceSha256"] or sha(Path(str(source) + ".meta")) != origin["metaSha256"]:
                raise ValueError(f"{texture}: original source or importer differs")
    records = []
    for name in CASES:
        folder = args.reference / name
        manifest_path = folder / "reference.json"
        item = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
        texture = item["cases"][0]["layers"][0]["texture"]
        if not re.fullmatch(r"[A-Za-z0-9]+[.]png", texture):
            raise ValueError("Invalid texture name")
        origin = provenance["textures"][texture]
        if item["sourcePath"] != origin["sourcePath"] or item["sourceSha256"] != origin["sourceSha256"]:
            raise ValueError(f"{name}: Unity asset provenance differs")
        if sha(args.textures / texture) != origin["sourceSha256"]:
            raise ValueError(f"{name}: packaged texture differs")
        if args.unity_source:
            source = args.unity_source / origin["sourcePath"]
            if sha(source) != origin["sourceSha256"] or sha(Path(str(source) + ".meta")) != origin["metaSha256"]:
                raise ValueError(f"{name}: original source or importer differs")
        if item["mipmapCount"] != 1 or item["filterMode"] != "Bilinear" or item["wrapMode"] != "Clamp":
            raise ValueError(f"{name}: unexpected Unity texture import")
        w, h = item["width"], item["height"]
        paths = [folder / "image.png", args.before / name / "image.png", args.after / name / "image.png"]
        images = [read_rgb(path, w, h) for path in paths]
        before, after = scores(images[0], images[1]), scores(images[0], images[2])
        if after["meanAbsoluteError"] > before["meanAbsoluteError"] or after["meanAbsoluteError"] > .001:
            raise ValueError(f"{name}: base-level sampling regressed")
        records.append({"name": name, "width": w, "height": h, "texture": texture,
                        "manifestSha256": sha(manifest_path), "imagesSha256": [sha(path) for path in paths],
                        "before": before, "after": after})
    return {"method": "sRGB RGB code-value errors. Unity RawImage is stretched over the canvas for sampling tests.",
            "provenanceSha256": sha(args.provenance), "records": records}


def main():
    parser = argparse.ArgumentParser()
    for name in ("reference", "before", "after", "textures", "provenance"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--unity-source", type=Path)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--check", type=Path)
    args = parser.parse_args()
    report = compare(args)
    if args.check:
        if report != json.loads(args.check.read_text(encoding="utf-8-sig")):
            raise ValueError("Recorded artwork comparison differs")
        print("Artwork sampling and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8") as file:
            json.dump(report, file, ensure_ascii=False, indent=2)
            file.write(chr(10))
        print("Artwork comparison written.")


if __name__ == "__main__":
    main()
