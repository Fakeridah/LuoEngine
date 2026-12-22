"""Verify the original TMP menu alignment against native text layouts."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics

from CompareUnityText import mask, metrics, read_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def compare(evidence, root, unity_source):
    provenance = load(evidence / "provenance.json")
    for name, digest in provenance["sourceSnapshots"].items():
        if sha(evidence / "SourceSnapshots" / name) != digest:
            raise ValueError(f"Source snapshot mismatch: {name}")
    for name, digest in provenance["unitySources"].items():
        if sha(evidence / "UnitySourceSnapshots" / name) != digest:
            raise ValueError(f"Unity snapshot mismatch: {name}")
        if unity_source and sha(unity_source / name) != digest:
            raise ValueError(f"Unity source mismatch: {name}")
    for style, font in provenance["fonts"].items():
        if sha(root / font["packagedFontPath"]) != font["sourceFontSha256"]:
            raise ValueError(f"{style}: packaged font mismatch")
        if unity_source:
            if sha(unity_source / font["assetPath"]) != font["assetSha256"]:
                raise ValueError(f"{style}: Unity font asset mismatch")
            if sha(unity_source / font["sourceFontPath"]) != font["sourceFontSha256"]:
                raise ValueError(f"{style}: Unity source font mismatch")
    manifest_path = evidence / "Reference" / "reference.json"
    manifest = load(manifest_path)
    expected = {f"{style}-{align}-{width}x{height}-{sample}"
                for style in ("regular", "bold")
                for align in ("midleft", "midright", "topleft")
                for width, height in ((320, 100), (480, 150))
                for sample in ("mixed", "cjk", "latin")}
    records, seen = [], set()
    folders = ("Reference", "Default", "Typographic", "Selected", "Shifted")
    for item in manifest["records"]:
        name = item["name"]
        if name not in expected or name in seen:
            raise ValueError(f"Invalid or duplicate sample: {name}")
        seen.add(name)
        style, align, _, _ = name.split("-")
        font = provenance["fonts"][style]
        if item["fontPath"] != font["assetPath"] or item["fontSha256"] != font["assetSha256"]:
            raise ValueError(f"{name}: reference font asset mismatch")
        if not item["glyphFonts"] or set(item["glyphFonts"]) != {item["fontName"]}:
            raise ValueError(f"{name}: unexpected glyph font")
        width, height = item["width"], item["height"]
        paths = [evidence / folder / (name + ".png") for folder in folders]
        masks = [mask(read_rgb(path, width, height), width) for path in paths]
        measurements = [metrics(masks[0], candidate) for candidate in masks[1:]]
        default, typographic, selected, shifted = measurements
        if selected["iou"] <= default["iou"]:
            raise ValueError(f"{name}: selected layout did not improve")
        if align != "topleft" and selected["iou"] <= typographic["iou"]:
            raise ValueError(f"{name}: midline did not improve")
        if align == "topleft" and masks[2] != masks[3]:
            raise ValueError(f"{name}: top-left should use typographic layout")
        records.append({"name": name, "text": item["text"], "fontSize": item["fontSize"],
                        "imageSha256": dict(zip(folders, map(sha, paths))),
                        "default": default, "typographic": typographic,
                        "selected": selected, "shifted": shifted})
    if seen != expected:
        raise ValueError("Incomplete sample matrix")
    groups = {}
    for align in ("midleft", "midright", "topleft"):
        rows = [r for r in records if r["name"].split("-")[1] == align]
        groups[align] = {"count": len(rows)}
        for mode in ("default", "typographic", "selected", "shifted"):
            groups[align][mode + "MeanIou"] = round(statistics.mean(r[mode]["iou"] for r in rows), 6)
    return {"method": "White-on-black sRGB PNG red-channel mask at 128; selected uses midline for middle-aligned text and typographic for top-left. Shifted adds 0.056 em downward.",
            "referenceManifestSha256": sha(manifest_path),
            "provenanceSha256": sha(evidence / "provenance.json"),
            "groups": groups, "records": records}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", type=Path, required=True)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[3])
    parser.add_argument("--unity-source", type=Path)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--check", type=Path)
    group.add_argument("--output", type=Path)
    args = parser.parse_args()
    result = compare(args.evidence, args.root, args.unity_source)
    if args.check:
        if result != load(args.check):
            raise ValueError("Recorded comparison differs")
        print("Menu alignment comparison and source hashes verified.")
    else:
        with args.output.open("x", encoding="utf-8", newline="\n") as file:
            json.dump(result, file, ensure_ascii=False, indent=2)
            file.write("\n")
        print("Menu alignment comparison written.")


if __name__ == "__main__":
    main()
