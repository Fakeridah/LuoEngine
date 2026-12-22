"""Pin a publication and local Source snapshot for Run.py."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("publication", "package", "reference_root", "cmake", "output"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    publication = json.loads(args.publication.read_text(encoding="utf-8-sig"))
    stage = Path(publication["sourceStage"]).resolve()
    package, reference = args.package.resolve(), args.reference_root.resolve()
    manifest = stage.with_name(stage.name + ".sources.json")
    if (publication["status"] != "passed" or sha(manifest) != publication["sourceManifestSha256"].upper()
            or sha(package / "package-manifest.json") != publication["packageManifestSha256"].upper()):
        raise ValueError("Publication does not match source and package")
    paths = {"reference": reference / "game/shared/gamemovement.cpp", "constants": reference / "public/coordsize.h",
             "managed": stage / "Games/LUO/Movement/SourcePlayer.cs", "sourceManifest": manifest,
             "packageManifest": package / "package-manifest.json", "clipRunner": ROOT / "Tests/SourceClipParity/Run.py"}
    paths.update({"test/" + name: HERE / name for name in ("CMakeLists.txt", "reference.cpp", "Program.cs", "Run.py")})
    for name in ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game"):
        paths["library/" + name] = package / (name + ".dll")
    registration = {"stage": str(stage), "package": str(package), "referenceRoot": str(reference),
                    "cmake": str(args.cmake.resolve()), "hashes": {name: sha(path) for name, path in paths.items()}}
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(registration, stream, indent=2)
        stream.write("\n")


if __name__ == "__main__":
    main()
