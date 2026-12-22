"""Verify saved Unity layer/tag settings and exported test-scene objects."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import zlib

from export_unity import SCENES, field, parts, read, read_layer_tags, sha, string

GAME = Path(__file__).resolve().parents[1]
REPORT = GAME.parents[1] / "Tests/Gameplay/Evidence/LayerTagScope/manifest.json"
PROJECTS = ("LUO.luoproject", "PortalLab.luoproject", "Test1.luoproject")


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify_objects(source: str, scene_name: str, objects: list[dict], settings: dict) -> dict:
    originals = {}
    for file_id, (kind, block) in parts(source).items():
        if kind != 1:
            continue
        entity = zlib.crc32(f"{scene_name}:{file_id}".encode()) or 1
        if entity in originals:
            raise ValueError("Source entity ID collision")
        originals[entity] = (int(field(block, "m_Layer", "0")),
                             string(field(block, "m_TagString", "Untagged")))
    if len({obj["id"] for obj in objects}) != len(objects):
        raise ValueError("Duplicate exported entity ID")
    for obj in objects:
        layer, tag = originals.get(obj["id"], (-1, ""))
        if not 0 <= layer < 32 or tag not in settings["tags"]:
            raise ValueError(f"Invalid source layer or tag for entity {obj['id']}")
        if (obj.get("layer"), obj.get("tag")) != (layer, tag):
            raise ValueError(f"Layer or tag differs for entity {obj['id']}")
        if obj.get("collider") is not None and obj["collider"]["layer"] != layer:
            raise ValueError(f"Collider layer differs for entity {obj['id']}")
    return {"sourceGameObjects": len(originals), "exportedObjects": len(objects),
            "exportedLayers": sorted({obj["layer"] for obj in objects}),
            "exportedTagCount": len({obj["tag"] for obj in objects})}


def build_report(root: Path) -> dict:
    settings = read_layer_tags(root)
    projects = {}
    for name in PROJECTS:
        path = GAME / name
        if load_json(path).get("layerTags") != settings:
            raise ValueError(f"Project settings differ: {name}")
        projects[name] = sha(path)
    scenes = {}
    for name in SCENES:
        source = root / f"Assets/Ridah/GameFramework/Scenes/{name}.unity"
        target = GAME / f"Levels/{name}.json"
        scenes[name] = {**verify_objects(read(source), name, load_json(target)["objects"], settings),
                        "sourceSha256": sha(source), "exportSha256": sha(target)}
    masks = settings["collisionMasks"]
    return {"formatVersion": 1,
            "scope": "Saved project settings and exported root scene objects; runtime instances and prefab hierarchies are not covered.",
            "tagManagerSha256": sha(root / "ProjectSettings/TagManager.asset"),
            "dynamicsManagerSha256": sha(root / "ProjectSettings/DynamicsManager.asset"),
            "layerSlots": len(settings["layers"]), "tagsIncludingBuiltins": len(settings["tags"]),
            "collisionMaskRows": len(masks), "enabledOrderedLayerPairs": sum(x.bit_count() for x in masks),
            "projectSha256": projects, "scenes": scenes}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    report = json.dumps(build_report(args.unity_root.resolve()), ensure_ascii=False, indent=2) + "\n"
    if args.check:
        if not REPORT.is_file() or REPORT.read_text(encoding="utf-8-sig") != report:
            raise SystemExit("Layer/tag report differs; review and regenerate it.")
    else:
        REPORT.parent.mkdir(parents=True, exist_ok=True)
        REPORT.write_text(report, encoding="utf-8", newline="\n")
    print("Layer/tag settings and exported scene objects " + ("verified" if args.check else "reported"))


if __name__ == "__main__":
    main()
