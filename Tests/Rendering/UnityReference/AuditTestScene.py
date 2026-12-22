"""Audit Test1 build entry and direct asset references in a read-only Unity project."""
import argparse
import hashlib
import json
from pathlib import Path
import re

DIRECTORY = "Assets/Ridah/RidahRendering/PostProcessing/Test"
SCENE = DIRECTORY + "/Test1.unity"
ASSETS = (
    "Test1.unity", "Distort.mat", "glitch.mat", "Distort.shader", "Glitch.shader",
    "cp1.mp4", "New Material 1.mat", "New Material 2.mat",
    "New Universal Render Pipeline Asset.asset",
    "New Universal Render Pipeline Asset_Renderer.asset", "ScreenDisturbRendererFeature.cs",
)
TEXT_EXTENSIONS = {
    ".unity", ".prefab", ".asset", ".mat", ".cs", ".shader", ".json",
    ".controller", ".overridecontroller", ".playable", ".anim", ".asmdef",
}
GUID = re.compile(rb"(?m)^guid:\s*([0-9a-f]{32})\s*$")
ENTRY = re.compile(r"(?m)^  - enabled: (\d+)\s*\r?\n\s*path: ([^\r\n]+)\s*\r?\n\s*guid: ([0-9a-f]{32})")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-root", required=True, type=Path)
    parser.add_argument("--audit", required=True, type=Path, help="Unity editor audit.json")
    parser.add_argument("--output", required=True, type=Path, help="New JSON output file")
    args = parser.parse_args()
    root = args.unity_root.resolve()
    scene_bytes = (root / SCENE).read_bytes()
    audit = json.loads(args.audit.read_text(encoding="utf-8-sig"))
    if audit["scenePath"] != SCENE or audit["sceneSha256"] != sha(scene_bytes):
        raise ValueError("Editor audit and source scene do not match")

    assets = {}
    for name in ASSETS:
        meta = (root / DIRECTORY / (name + ".meta")).read_bytes()
        match = GUID.search(meta)
        if match is None:
            raise ValueError("Missing GUID in " + name)
        assets[name] = match.group(1).decode("ascii")
    if len(set(assets.values())) != len(assets):
        raise ValueError("Duplicate source GUID")
    pattern = re.compile(b"|".join(g.encode("ascii") for g in assets.values()))
    names = {value: key for key, value in assets.items()}
    references = {name: [] for name in ASSETS}
    literal_references = []
    skipped_binary = []
    literals = (b'"Test1"', b'"Unlit/Distort"', b'"Unlit/Glitch"')
    for directory in ("Assets", "ProjectSettings"):
        for path in sorted((root / directory).rglob("*")):
            if not path.is_file() or path.suffix.lower() not in TEXT_EXTENSIONS:
                continue
            relative = path.relative_to(root).as_posix()
            data = path.read_bytes()
            if b"\0" in data:
                skipped_binary.append(relative)
                continue
            matches = {m.group().decode("ascii") for m in pattern.finditer(data)}
            for guid in matches:
                references[names[guid]].append(relative)
            if path.suffix.lower() == ".cs":
                found = [s.decode("ascii") for s in literals if s in data]
                if found:
                    literal_references.append({"path": relative, "literals": found})
    settings = (root / "ProjectSettings/EditorBuildSettings.asset").read_text(encoding="utf-8-sig")
    entries = [{"enabled": int(e), "path": p.strip(), "guid": g}
               for e, p, g in ENTRY.findall(settings) if p.strip() == SCENE]
    if len(entries) != 1 or entries[0]["guid"] != assets["Test1.unity"]:
        raise ValueError("Test1 build settings entry is missing or has a different GUID")
    volume_guids = sorted(set(x.decode("ascii") for x in re.findall(
        rb"sharedProfile:\s*\{[^}\r\n]*guid:\s*([0-9a-f]{32})", scene_bytes)))
    result = {
        "scene": SCENE, "sceneSha256": sha(scene_bytes), "editorAuditSha256": sha(args.audit.read_bytes()),
        "buildEntry": entries[0], "assetGuids": assets, "directReferences": references,
        "scriptLiteralReferences": literal_references, "serializedVolumeProfileGuids": volume_guids,
        "skippedBinaryTextAssets": skipped_binary,
        "scope": "Direct GUIDs in text assets and ProjectSettings, plus selected C# literals. Dynamic loading is not resolved.",
    }
    with args.output.open("x", encoding="utf-8", newline="\n") as output:
        json.dump(result, output, ensure_ascii=False, indent=2)
        output.write("\n")
    print(f"Test1 build entry enabled={entries[0]['enabled']}; {len(assets)} asset GUIDs audited; "
          f"{len(skipped_binary)} binary files skipped.")


if __name__ == "__main__":
    main()
