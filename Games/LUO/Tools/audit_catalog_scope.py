"""Compare the saved Unity catalog, exported catalog and playable project levels."""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
from export_unity import catalog

ENGINE_ROOT = Path(__file__).resolve().parents[3]
REPORT = ENGINE_ROOT / "Tests/Gameplay/Evidence/CatalogScope/manifest.json"
DEMONSTRATION_LEVELS = {"luo.portal-lab": "Levels/PortalLab.json"}
SOURCE_LEVELS = {"luo.first-level": "Levels/FirstLevel.json"}


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def unique_index(entries: list[dict], label: str) -> dict[str, dict]:
    result = {}
    for entry in entries:
        ident = entry["id"]
        if not ident or ident in result:
            raise ValueError(f"{label} contains an empty or duplicate ID")
        result[ident] = entry
    return result


def validate_catalog(source: list[dict], runtime: list[dict], project: dict, read_level) -> dict:
    original = unique_index(source, "source")
    exported = unique_index(runtime, "export")
    if original.keys() != exported.keys():
        raise ValueError("Source and exported catalog IDs differ")
    levels = project["levels"]
    entry_level = project["entryLevel"]
    if entry_level not in levels:
        raise ValueError("Project entry level is unregistered")
    demonstrations = {ident: path for ident, path in levels.items() if ident in DEMONSTRATION_LEVELS}
    for ident, path in demonstrations.items():
        if ident in original or path != DEMONSTRATION_LEVELS[ident]:
            raise ValueError(f"Invalid engine demonstration registration: {ident}")
    source_levels = {ident: path for ident, path in levels.items() if ident in SOURCE_LEVELS}
    for ident, path in source_levels.items():
        if ident in original or path != SOURCE_LEVELS[ident]:
            raise ValueError(f"Invalid recovered source registration: {ident}")
    playable = set(levels) - {entry_level} - set(demonstrations) - set(source_levels)
    for ident, item in original.items():
        parent_kind = {"category": None, "chapter": "category", "level": "chapter"}.get(item["kind"], "invalid")
        if parent_kind == "invalid":
            raise ValueError("Unknown catalog kind")
        parent = original.get(item["parentId"])
        if (parent_kind is None and item["parentId"]) or (
            parent_kind is not None and (parent is None or parent["kind"] != parent_kind)
        ):
            raise ValueError(f"Invalid parent for {ident}")
        expected = dict(item, playable=ident in playable)
        if exported[ident] != expected:
            fields = sorted(k for k in expected.keys() | exported[ident].keys()
                            if expected.get(k) != exported[ident].get(k))
            raise ValueError(f"Export differs for {ident}: {', '.join(fields)}")
    for ident in playable:
        item = original.get(ident)
        if not item or item["kind"] != "level" or item["status"] != 0 or not item["scenePath"].strip():
            raise ValueError(f"Registered level lacks a published source scene: {ident}")
    for ident, relative in levels.items():
        if read_level(relative)["id"] != ident:
            raise ValueError(f"Level file ID does not match registration: {ident}")
    level_entries = [e for e in source if e["kind"] == "level"]
    without_scene = [e for e in level_entries if not e["scenePath"].strip()]
    numeric = [int(e["number"]) for e in without_scene if e["number"].isdigit()]
    return {
        "sourceEntries": len(source),
        "sourceKinds": dict(sorted(Counter(e["kind"] for e in source).items())),
        "levelsWithScenePath": len(level_entries) - len(without_scene),
        "levelsWithoutScenePath": len(without_scene),
        "withoutSceneNumericNumbers": len(numeric),
        "withoutSceneDistinctNumericNumbers": len(set(numeric)),
        "withoutSceneNumericRange": [min(numeric), max(numeric)] if numeric else None,
        "withoutSceneNonNumericNumbers": len(without_scene) - len(numeric),
        "registeredPlayableLevels": len(playable),
        "registeredDemonstrationLevels": dict(sorted(demonstrations.items())),
        "registeredRecoveredLevels": dict(sorted(source_levels.items())),
        "exportMatchesSourceExceptRegisteredPlayableFlags": True,
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    unity = args.unity_root.resolve()
    game = ENGINE_ROOT / "Games/LUO"
    source_path = unity / "Assets/Ridah/GameFramework/Resources/LuoGameCatalog.asset"
    catalog_path = game / "Content/catalog.json"
    project_path = game / "LUO.luoproject"
    project = json.loads(project_path.read_text(encoding="utf-8-sig"))
    if any(project["levels"].get(ident) != path for ident, path in (DEMONSTRATION_LEVELS | SOURCE_LEVELS).items()):
        raise ValueError("The LUO project is missing a registered demonstration or recovered scene")

    def level_path(relative: str) -> Path:
        path = (game / relative).resolve()
        if not path.is_relative_to(game.resolve()):
            raise ValueError("Level path leaves the game directory")
        return path

    def read_level(relative: str) -> dict:
        return json.loads(level_path(relative).read_text(encoding="utf-8-sig"))

    source = catalog(source_path)
    for item in source:
        if item["scenePath"].strip():
            path = (unity / item["scenePath"]).resolve()
            if not path.is_relative_to(unity) or not path.is_file():
                raise ValueError(f"Missing source scene for {item['id']}")
    result = validate_catalog(source, json.loads(catalog_path.read_text(encoding="utf-8-sig")), project, read_level)
    result.update({
        "formatVersion": 1,
        "scope": "saved catalog and registered level files; dynamic loads require separate verification",
        "sourceCatalogSha256": sha(source_path),
        "exportedCatalogSha256": sha(catalog_path),
        "projectSha256": sha(project_path),
        "catalogParserSha256": sha(Path(__file__).with_name("export_unity.py")),
        "auditScriptSha256": sha(Path(__file__)),
        "registeredLevelSha256": {ident: sha(level_path(relative))
                                  for ident, relative in sorted(project["levels"].items())},
    })
    output = json.dumps(result, ensure_ascii=False, indent=2) + "\n"
    if args.check:
        if not REPORT.is_file() or REPORT.read_text(encoding="utf-8-sig") != output:
            raise SystemExit("Catalog scope report differs; review and regenerate it.")
    else:
        REPORT.parent.mkdir(parents=True, exist_ok=True)
        REPORT.write_text(output, encoding="utf-8", newline="\n")
    print(f"Catalog scope: {result['sourceEntries']} entries, "
          f"{result['levelsWithoutScenePath']} levels without scene paths, "
          f"{result['registeredPlayableLevels']} registered playable levels; "
          + ("verified" if args.check else "reported"))


if __name__ == "__main__":
    main()
