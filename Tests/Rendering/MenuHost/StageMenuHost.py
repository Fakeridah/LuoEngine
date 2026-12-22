"""Stage a new menu-host evidence directory without overwriting existing captures."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

from CompareMenuHost import VARIANTS


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser()
    for name in ("root", "unity-source", "capture-project", "reference", "host", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise FileExistsError(args.output)
    host = load(args.host / "host.json")
    reference = load(args.reference / "reference.json")
    if sha(args.reference / "reference.json") != host["referenceSha256"]:
        raise ValueError("Reference manifest changed")
    extra = ("Tests/Rendering/MenuHost/Luo.Rendering.MenuHost.csproj",
             "Tests/Rendering/UnityReference/Editor/LuoHomeMenuCapture.cs",
             "Tests/Rendering/UnityReference/PrepareSandbox.ps1",
             "Tests/Rendering/MenuHost/CompareMenuHost.py", "Tests/Rendering/MenuHost/StageMenuHost.py")
    sources = dict(host["sourceHashes"])
    for name, digest in sources.items():
        if sha(args.root / name) != digest:
            raise ValueError(f"Source changed since capture: {name}")
    for name in extra:
        sources[name] = sha(args.root / name)
    for name, digest in host["assetHashes"].items():
        if sha(args.root / name) != digest:
            raise ValueError(f"Asset changed since capture: {name}")
    unity_names = (reference["prefabPath"],
        "Assets/Ridah/GameFramework/UI/Menu/Editor/LuoApprovedMenuBuilder.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuView.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuItem.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuMark.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoStageGlyph.cs",
        "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuArtworkBleed.cs")
    unity_hashes = {}
    for name in unity_names:
        digest = sha(args.unity_source / name)
        if sha(args.capture_project / name) != digest:
            raise ValueError(f"Unity source differs from capture project: {name}")
        unity_hashes[name] = digest
    if unity_hashes[reference["prefabPath"]] != reference["prefabSha256"]:
        raise ValueError("Prefab changed since capture")
    names = [c["name"] for c in reference["cases"]]
    for variant in VARIANTS:
        for name in names:
            relative = variant + "/" + name + ".png"
            if sha(args.host / relative) != host["imageHashes"].get(relative):
                raise ValueError(f"Host image mismatch: {relative}")
    args.output.mkdir(parents=True)
    (args.output / "Reference").mkdir()
    shutil.copyfile(args.reference / "reference.json", args.output / "Reference/reference.json")
    shutil.copyfile(args.host / "host.json", args.output / "host.json")
    ref_hashes = {}
    for name in names:
        source = args.reference / (name + ".png")
        shutil.copyfile(source, args.output / "Reference" / source.name)
        ref_hashes[name] = sha(source)
    for variant in VARIANTS:
        dest = args.output / variant
        dest.mkdir()
        for name in names:
            shutil.copyfile(args.host / variant / (name + ".png"), dest / (name + ".png"))
    for source_root, folder, nameset in ((args.root, "SourceSnapshots", sources),
                                        (args.unity_source, "UnitySourceSnapshots", unity_names)):
        for name in nameset:
            dest = args.output / folder / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source_root / name, dest)
    provenance = {"sourceSnapshots": sources, "unitySources": unity_hashes, "referenceImages": ref_hashes,
                  "notes": "Unity edit-mode prefab capture and hidden-window native GPU readback. Game specs are read directly without the production bridge."}
    (args.output / "provenance.json").write_text(
        json.dumps(provenance, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("Menu host evidence staged.")


if __name__ == "__main__":
    main()
