"""Stage TMP and native text width measurements with source snapshots."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser()
    for name in ("root", "reference", "candidate", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise FileExistsError(args.output)
    candidate = load(args.candidate)
    if sha(args.reference) != candidate["referenceSha256"]:
        raise ValueError("Reference changed")
    sources = dict(candidate["sourceHashes"])
    for name, digest in sources.items():
        if sha(args.root / name) != digest:
            raise ValueError(f"Source changed since measurement: {name}")
    extra = ("Tests/Rendering/TextMeasure/Luo.Rendering.TextMeasure.csproj",
             "Tests/Rendering/UnityReference/Editor/LuoMenuMeasureCapture.cs",
             "Tests/Rendering/TextMeasure/CompareUnityMeasure.py",
             "Tests/Rendering/TextMeasure/StageUnityMeasure.py")
    for name in extra:
        sources[name] = sha(args.root / name)
    font_file = args.root / "Tests/Rendering/Captures/UnityTextBaseline-2026-12-20/provenance.json"
    fonts = load(font_file)["fonts"]
    args.output.mkdir(parents=True)
    shutil.copyfile(args.reference, args.output / "reference.json")
    shutil.copyfile(args.candidate, args.output / "candidate.json")
    for name in sources:
        dest = args.output / "SourceSnapshots" / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(args.root / name, dest)
    (args.output / "provenance.json").write_text(
        json.dumps({"fonts": fonts, "sourceSnapshots": sources}, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8")
    print("Text width evidence staged.")


if __name__ == "__main__":
    main()
