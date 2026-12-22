"""Verify native text widths against isolated Unity TMP measurements."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import statistics

MENU_LABELS = {"继续游戏","章节选择","渲染图鉴","游戏记录","游戏设置","关于游戏","退出游戏",
               "Continue","Chapter Select","Render Atlas","Records","Game Settings","About","Quit"}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def compare(e, root, unity_source, current):
    ref, candidate, provenance = (load(e / n) for n in ("reference.json", "candidate.json", "provenance.json"))
    if sha(e / "reference.json") != candidate["referenceSha256"]:
        raise ValueError("Reference hash mismatch")
    for name, digest in provenance["sourceSnapshots"].items():
        if sha(e / "SourceSnapshots" / name) != digest:
            raise ValueError(f"Source snapshot mismatch: {name}")
        if current and sha(root / name) != digest:
            raise ValueError(f"Current source changed: {name}")
    for name, digest in candidate["sourceHashes"].items():
        if provenance["sourceSnapshots"].get(name) != digest:
            raise ValueError(f"Candidate source mismatch: {name}")
    for style, font in provenance["fonts"].items():
        if ref[style + "AssetSha256"] != font["assetSha256"] or candidate["fontHashes"][style] != font["sourceFontSha256"]:
            raise ValueError(f"{style}: font provenance mismatch")
        if sha(root / font["packagedFontPath"]) != font["sourceFontSha256"]:
            raise ValueError(f"{style}: packaged font mismatch")
        if unity_source:
            for path, digest in ((font["assetPath"],font["assetSha256"]),
                                 (font["sourceFontPath"],font["sourceFontSha256"])):
                if sha(unity_source / path) != digest:
                    raise ValueError(f"Unity font source mismatch: {path}")
    if len(ref["records"]) != 136 or len(candidate["records"]) != 136:
        raise ValueError("Incomplete width matrix")
    rows, seen = [], set()
    for a, b in zip(ref["records"], candidate["records"]):
        if a["style"] != b["Style"] or a["text"] != b["Text"] or abs(a["size"] - b["Size"]) > .0001:
            raise ValueError("Width sample mismatch")
        key = (a["style"], a["text"], a["size"])
        if key in seen or a["width"] <= 0 or not math.isfinite(b["MeasuredWidth"]) or b["MeasuredWidth"] <= 0:
            raise ValueError("Invalid width sample")
        seen.add(key)
        delta = b["MeasuredWidth"] - a["width"]
        rows.append({"style": a["style"], "text": a["text"], "size": a["size"],
                     "unityWidth": a["width"], "nativeWidth": b["MeasuredWidth"],
                     "delta": round(delta, 6)})
    def summary(items):
        return {"count": len(items), "meanAbsoluteError": round(statistics.mean(abs(x["delta"]) for x in items), 6),
                "maxAbsoluteError": round(max(abs(x["delta"]) for x in items), 6)}
    groups = {}
    for style in ("regular", "bold"):
        for size in (20, 32, 41.4065895, 67):
            subset = [x for x in rows if x["style"] == style and abs(x["size"] - size) < .0001]
            groups[f"{style}-{size:g}"] = {"all": summary(subset),
                                           "menu": summary([x for x in subset if x["text"] in MENU_LABELS])}
    return {"method": "Widths in design pixels, original TMP GetPreferredValues versus GDI+ typographic MeasureString.",
            "referenceSha256": sha(e / "reference.json"), "candidateSha256": sha(e / "candidate.json"),
            "provenanceSha256": sha(e / "provenance.json"), "all": summary(rows),
            "menu": summary([x for x in rows if x["text"] in MENU_LABELS]),
            "groups": groups, "records": rows}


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
        print("Text width comparison and provenance verified.")
    else:
        with args.output.open("x", encoding="utf-8", newline="\n") as f:
            json.dump(result, f, ensure_ascii=False, indent=2)
            f.write("\n")
        print("Text width comparison written.")


if __name__ == "__main__":
    main()
