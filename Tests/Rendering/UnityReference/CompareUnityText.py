"""Compare captured TMP text with the GDI+ text path for the approved Noto fonts."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def font_metrics(path):
    data = path.read_bytes()
    if len(data) < 12 or data[:4] not in (b"OTTO", b"\x00\x01\x00\x00"):
        raise ValueError(f"{path}: expected a single OpenType font")
    count = struct.unpack_from(">H", data, 4)[0]
    if 12 + 16 * count > len(data):
        raise ValueError(f"{path}: truncated table directory")
    tables = {}
    for i in range(count):
        tag, _, offset, length = struct.unpack_from(">4sIII", data, 12 + 16 * i)
        if offset + length > len(data):
            raise ValueError(f"{path}: invalid table {tag!r}")
        tables[tag] = (offset, length)
    def offset(tag, size):
        start, length = tables[tag]
        if length < size:
            raise ValueError(f"{path}: short table {tag!r}")
        return start
    units = struct.unpack_from(">H", data, offset(b"head", 20) + 18)[0]
    ascent, descent = struct.unpack_from(">hh", data, offset(b"hhea", 8) + 4)
    typo_ascent, typo_descent = struct.unpack_from(">hh", data, offset(b"OS/2", 72) + 68)
    if units == 0:
        raise ValueError(f"{path}: invalid units per em")
    return {"sha256": hashlib.sha256(data).hexdigest(), "unitsPerEm": units,
            "hheaAscent": ascent, "hheaDescent": descent,
            "typoAscent": typo_ascent, "typoDescent": typo_descent,
            "offsetEm": (ascent + descent - typo_ascent - typo_descent) / (2 * units)}


def mask(rgb, width):
    return {(i % width, i // width) for i, v in enumerate(rgb[::3]) if v >= 128}


def bbox(points):
    if not points:
        raise ValueError("Empty text mask")
    xs, ys = zip(*points)
    return [min(xs), min(ys), max(xs) + 1, max(ys) + 1]


def metrics(reference, candidate):
    union = reference | candidate
    if not reference or not candidate:
        raise ValueError("Empty text mask")
    def center(points):
        return [round(sum(p[i] + .5 for p in points) / len(points), 4) for i in range(2)]
    return {"iou": round(len(reference & candidate) / len(union), 6),
            "referenceBounds": bbox(reference), "candidateBounds": bbox(candidate),
            "referenceCenter": center(reference), "candidateCenter": center(candidate)}


def compare(args):
    manifest_path = args.reference / "reference.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    fonts = {"regular": font_metrics(args.regular_font), "bold": font_metrics(args.bold_font)}
    provenance = json.loads(args.provenance.read_text(encoding="utf-8-sig"))
    for style, font in fonts.items():
        if font["sha256"] != provenance["fonts"][style]["sourceFontSha256"]:
            raise ValueError(f"{style}: source font hash mismatch")
    records, seen = [], set()
    for item in manifest["records"]:
        name = item["name"]
        if not re.fullmatch(r"(regular|bold)-[0-9]+x[0-9]+-(mixed|cjk|latin)", name) or name in seen:
            raise ValueError(f"Invalid or duplicate name {name}")
        seen.add(name)
        style = name.split("-")[0]
        if not item["glyphFonts"] or set(item["glyphFonts"]) != {item["fontName"]}:
            raise ValueError(f"{name}: fallback or missing glyphs")
        origin = provenance["fonts"][style]
        if item["fontPath"] != origin["assetPath"] or item["fontSha256"] != origin["assetSha256"]:
            raise ValueError(f"{name}: reference font asset provenance mismatch")
        width, height = item["width"], item["height"]
        paths = [folder / (name + ".png") for folder in (args.reference, args.baseline, args.adjusted)]
        masks = [mask(read_rgb(path, width, height), width) for path in paths]
        baseline, adjusted = metrics(masks[0], masks[1]), metrics(masks[0], masks[2])
        if adjusted["iou"] <= baseline["iou"]:
            raise ValueError(f"{name}: adjusted mask did not improve")
        records.append({"name": name, "text": item["text"], "width": width, "height": height,
                        "fontSize": item["fontSize"], "fontAssetSha256": item["fontSha256"],
                        "imagesSha256": [sha(p) for p in paths],
                        "baseline": baseline, "adjusted": adjusted})
    if len(records) != 12:
        raise ValueError("Expected the 12 approved text samples")
    return {"method": "Red-channel mask at 128/255, pixel bounds exclusive, sRGB PNGs.",
            "offsetMethod": "Positive Y is down. Offset is (hhea ascent + descent - OS/2 typo ascent - descent) / (2 * unitsPerEm).",
            "referenceManifestSha256": sha(manifest_path), "provenanceSha256": sha(args.provenance),
            "fonts": fonts, "records": records}


def main():
    parser = argparse.ArgumentParser()
    for name in ("reference", "baseline", "adjusted", "regular-font", "bold-font", "provenance"):
        parser.add_argument("--" + name, type=Path, required=True)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--check", type=Path)
    args = parser.parse_args()
    result = compare(args)
    if args.check:
        if result != json.loads(args.check.read_text(encoding="utf-8-sig")):
            raise ValueError("Recorded comparison differs")
        print("Text comparison and image hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8", newline="\n") as file:
            json.dump(result, file, ensure_ascii=False, indent=2)
            file.write("\n")
        print("Text comparison written.")


if __name__ == "__main__":
    main()
