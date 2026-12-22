"""Check the menu's static SDF character table and optional release contents."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import zipfile

ROOT = Path(__file__).resolve().parents[3]
MENU = "Games/LUO/Gameplay/MenuArtwork.cs"
COVERAGE = "Games/LUO/Gameplay/MenuFontCoverage.cs"
FONT = "Games/LUO/Content/UI/LuoApprovedSans.luofont"
LICENSE = "Games/LUO/Content/UI/LuoApprovedSans-LICENSE.txt"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(value, message):
    if not value:
        raise ValueError(message)


def coverage(source):
    text = source.read_text(encoding="utf-8-sig")
    block = text.split("private const string Characters =", 1)[1].split("private static readonly", 1)[0]
    literals = re.findall(r'"(?:\\.|[^"\\])*"', block)
    require(literals, "No character literals found")
    return {ord(c) for literal in literals for c in json.loads(literal)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--source-manifest", type=Path)
    parser.add_argument("--package", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    root = args.root.resolve()
    manifest = load(args.source_manifest)["files"] if args.source_manifest else None

    def source(name):
        path = root / name
        require(path.is_file(), "Missing source: " + name)
        if manifest is not None:
            require(sha(path) == manifest.get(name, "").upper(), "Source manifest mismatch: " + name)
        return path

    menu = source(MENU)
    selected = "LuoApprovedSans.luofont" in menu.read_text(encoding="utf-8-sig")
    package = args.package.resolve() if args.package else None
    package_entries = None
    if package:
        require(args.source_manifest is not None, "Package check requires a source manifest")
        package_manifest = load(package / "package-manifest.json")
        require(package_manifest["sourceSnapshotManifestSha256"].upper() == sha(args.source_manifest),
                "Package and source manifest do not match")
        package_entries = {row["path"]: row["sha256"].upper() for row in package_manifest["files"]}

    report = {"scope": "Static font coverage and package files; no layout or runtime verification.",
              "selected": selected, "menuSourceSha256": sha(menu), "scriptSha256": sha(Path(__file__))}
    if selected:
        menu_text = menu.read_text(encoding="utf-8-sig")
        require("MenuFontCoverage.Contains" in menu_text, "Font selection does not use coverage")
        table, font, license = (source(p) for p in (COVERAGE, FONT, LICENSE))
        with zipfile.ZipFile(font) as archive:
            characters = set(map(int, json.loads(archive.read("manifest.json"))["characters"]))
        declared = coverage(table)
        require(declared == characters, "Declared characters differ from the SDF font")
        report.update(characterCount=len(characters), coverageSha256=sha(table),
                      fontSha256=sha(font), licenseSha256=sha(license))
        if package:
            for name, original in ((FONT, font), (LICENSE, license)):
                require(name in package_entries and (package / name).is_file(), "Missing package file: " + name)
                require(sha(package / name) == package_entries[name] == sha(original), "Package mismatch: " + name)
            report["packageFilesVerified"] = True
    else:
        report["note"] = "This source snapshot has not selected the SDF font."
    with args.output.open("x", encoding="utf-8") as output:
        json.dump(report, output, indent=2)
        output.write("\n")
    print("Menu font coverage checked." if selected else "SDF font is not selected in this snapshot.")


if __name__ == "__main__":
    main()
