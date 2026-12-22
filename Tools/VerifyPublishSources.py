"""Verify the source snapshot and the current inputs used by the release package."""

from pathlib import Path
import argparse
import json
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tests/Rendering/CombinedParity"))
import PrepareProduction as production

DIRECTORIES = (
    "Engine/Native", "Engine/Managed", "Engine/ThirdParty/SMAA", "Engine/Shaders",
    "Engine/Assets/Skies", "Apps/Player", "Games/LUO", "ThirdParty/JoltPhysics-5.7.0",
)
FILES = ("CMakeLists.txt", "Build.ps1")


def in_scope(name):
    return name in FILES or any(name.startswith(directory + "/") for directory in DIRECTORIES)


def current_inputs():
    paths = {ROOT / name for name in FILES}
    for directory in DIRECTORIES:
        base = ROOT / directory
        if not base.is_dir():
            raise ValueError("Missing publish input directory: " + directory)
        paths.update(p for p in base.rglob("*") if p.is_file()
                     and not production.Prepare.IGNORED.intersection(p.relative_to(base).parts))
    return {p.relative_to(ROOT).as_posix(): production.sha(p) for p in sorted(paths)}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", type=Path)
    stage = parser.parse_args().stage.resolve()
    production.verify(stage, check_current=False)
    manifest = json.loads(production.manifest_path(stage).read_text(encoding="utf-8-sig"))
    expected = {name: digest for name, digest in manifest["files"].items() if in_scope(name)}
    production.require_equal(current_inputs(), expected, "Current publish inputs")
    print("Publish inputs verified:", len(expected))


if __name__ == "__main__":
    main()
