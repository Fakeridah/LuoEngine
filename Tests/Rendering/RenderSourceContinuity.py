"""Compare sealed r55 and r64 rendering source snapshots without running the GPU."""
import argparse
import hashlib
import json
from pathlib import Path

PREFIXES = (
    "Engine/Native/", "Engine/Managed/", "Engine/Shaders/",
    "Engine/Assets/Skies/", "Engine/ThirdParty/SMAA/", "Apps/Player/",
)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    root = args.root.resolve()
    old_stage = root / "Out/PublishSource-01b2442de0bc4cd6a2403c8cf8a7a6ab-stage"
    new_stage = root / "Out/PublishSource-da85283e44974545a0407fa38cec86c1-stage"
    old_manifest = old_stage.with_name(old_stage.name + ".sources.json")
    new_manifest = new_stage.with_name(new_stage.name + ".sources.json")
    seal = root / "Out/ReleaseR55Rendering-20261221-01/manifest.json"
    run = root / "Out/ReleaseR55Rendering-20261221-01/run.json"
    release = root / "Out/PreviewR64Publish-20261221-01/result.json"
    if digest(seal) != "9A3D186225CBC71BBD25226119C31562D9D5F13A57742919DB3BE25B4069C697":
        raise ValueError("r55 seal changed")
    if load(seal)["files"][run.relative_to(root).as_posix()] != digest(run):
        raise ValueError("r55 run is not covered by its seal")
    if not load(run)["success"] or digest(old_manifest) != load(run)["sourceManifestSha256"]:
        raise ValueError("r55 source manifest mismatch")
    if load(release)["status"] != "passed" or digest(new_manifest) != load(release)["sourceManifestSha256"]:
        raise ValueError("r64 source manifest mismatch")
    old, new = load(old_manifest)["files"], load(new_manifest)["files"]
    result = {}
    for prefix in PREFIXES:
        names = sorted(name for name in old.keys() | new.keys() if name.startswith(prefix))
        for name in names:
            for stage, manifest in ((old_stage, old), (new_stage, new)):
                if name in manifest and digest(stage / name) != manifest[name].upper():
                    raise ValueError("Snapshot file mismatch: " + name)
        changes = {name: {"r55": old.get(name), "r64": new.get(name)}
                   for name in names if old.get(name) != new.get(name)}
        result[prefix] = {"files": len(names), "matching": len(names) - len(changes),
                          "changed": changes}
    report = {
        "task": "R-F5-SOURCE-CONTINUITY-R64-20261221-01",
        "status": "passed",
        "inputs": {p.relative_to(root).as_posix(): digest(p) for p in
                   (seal, run, release, old_manifest, new_manifest, Path(__file__).resolve())},
        "categories": result,
        "limits": [
            "Only listed snapshot inputs were compared. Game and scene inputs are excluded.",
            "Source continuity does not establish r64 fixed-view GPU output.",
            "The r64 first-level static capture is separately recorded."
        ],
    }
    with args.output.open("x", encoding="utf-8", newline="\n") as output:
        json.dump(report, output, indent=2, ensure_ascii=False)
        output.write("\n")
    print("Source continuity report written:", args.output)
    for prefix, row in result.items():
        print(prefix, row["matching"], "/", row["files"], "matching")


if __name__ == "__main__":
    main()
