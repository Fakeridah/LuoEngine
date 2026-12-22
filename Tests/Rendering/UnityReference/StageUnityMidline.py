"""Stage isolated Unity and native menu alignment captures in a new evidence directory."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--unity-source", type=Path, required=True)
    for name in ("reference", "default", "typographic", "selected", "shifted", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise FileExistsError(args.output)
    manifest = json.loads((args.reference / "reference.json").read_text(encoding="utf-8-sig"))
    names = [r["name"] for r in manifest["records"]]
    if len(names) != 36 or len(set(names)) != 36 or any(
            not re.fullmatch(r"(regular|bold)-(midleft|midright|topleft)-(320x100|480x150)-(mixed|cjk|latin)", n)
            for n in names):
        raise ValueError("Unexpected reference matrix")
    folders = {"Reference": args.reference, "Default": args.default,
               "Typographic": args.typographic, "Selected": args.selected, "Shifted": args.shifted}
    sources = (
        "Engine/Managed/Luo.Rendering/Renderer.cs",
        "Engine/Managed/Luo.Rendering/TextRasterizer.cs",
        "Tests/Rendering/Capture/Program.cs",
        "Tests/Rendering/Managed/Program.cs",
        "Tests/Rendering/UnityReference/Editor/LuoTextCapture.cs",
        "Tests/Rendering/UnityReference/Editor/LuoMidlineCapture.cs",
        "Tests/Rendering/UnityReference/CompareUnityMidline.py",
        "Tests/Rendering/UnityReference/StageUnityMidline.py",
    )
    unity_sources = (
        "Assets/Ridah/GameFramework/UI/Menu/Editor/LuoApprovedMenuBuilder.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuView.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuItem.cs",
    )
    for folder in folders.values():
        for name in names:
            if not (folder / (name + ".png")).is_file():
                raise FileNotFoundError(folder / (name + ".png"))
    for name in sources:
        if not (args.root / name).is_file():
            raise FileNotFoundError(args.root / name)
    for name in unity_sources:
        if not (args.unity_source / name).is_file():
            raise FileNotFoundError(args.unity_source / name)
    font_provenance = args.root / "Tests/Rendering/Captures/UnityTextBaseline-2026-12-20/provenance.json"
    fonts = json.loads(font_provenance.read_text(encoding="utf-8-sig"))["fonts"]
    args.output.mkdir(parents=True)
    for label, folder in folders.items():
        dest = args.output / label
        dest.mkdir()
        for name in names:
            shutil.copyfile(folder / (name + ".png"), dest / (name + ".png"))
    shutil.copyfile(args.reference / "reference.json", args.output / "Reference/reference.json")
    hashes, unity_hashes = {}, {}
    for nameset, source_root, destination, result in (
            (sources, args.root, "SourceSnapshots", hashes),
            (unity_sources, args.unity_source, "UnitySourceSnapshots", unity_hashes)):
        for name in nameset:
            source = source_root / name
            dest = args.output / destination / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, dest)
            result[name] = sha(dest)
    provenance = {"fonts": fonts, "sourceSnapshots": hashes, "unitySources": unity_hashes,
                  "referenceMethod": "Isolated Unity edit-mode URP camera request with original TMP font assets.",
                  "selectedLayout": "Midline for MidlineLeft and MidlineRight, Typographic for TopLeft.",
                  "shiftedOffsetEm": 0.056}
    (args.output / "provenance.json").write_text(
        json.dumps(provenance, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("Menu alignment evidence staged.")


if __name__ == "__main__":
    main()
