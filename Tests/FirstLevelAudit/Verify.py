"""Verify the first level against a pinned, independently read Unity scene.

No Unity installation or original project is needed for verification.
--check-source optionally re-reads the original scene and prefab read-only.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
from pathlib import Path

HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*$", re.M)
FIELD = lambda key: re.compile(r"^  " + re.escape(key) + r":\s*([^\r\n]*)", re.M)
ROOT = Path(__file__).resolve().parents[2]
REFERENCE = Path(__file__).with_name("reference.json")


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def field(block: str, key: str, default: str | None = None) -> str:
    match = FIELD(key).search(block)
    if match:
        return match[1].strip()
    if default is not None:
        return default
    raise ValueError(f"Missing Unity field {key}")


def ref(value: str) -> int:
    match = re.search(r"fileID:\s*(-?\d+)", value)
    return int(match[1]) if match else 0


def vector(value: str, keys: str) -> dict:
    values = dict(re.findall(r"([xyzw]):\s*([-+\d.eE]+)", value))
    return {key: float(values[key]) for key in keys}


def documents(text: str) -> list[tuple[int, int, str]]:
    matches = list(HEADER.finditer(text))
    return [(int(m[1]), int(m[2]), text[m.end():matches[i + 1].start()
             if i + 1 < len(matches) else len(text)]) for i, m in enumerate(matches)]


def read_reference(scene: Path, prefab: Path) -> dict:
    docs = documents(scene.read_text(encoding="utf-8-sig"))
    objects = {i: b for kind, i, b in docs if kind == 1}
    components: dict[int, list[tuple[int, str]]] = {i: [] for i in objects}
    for kind, _, block in docs:
        if kind in (4, 23, 33, 64, 65, 108):
            owner = ref(field(block, "m_GameObject", ""))
            if owner in components:
                components[owner].append((kind, block))
    result, lights = [], []
    for oid, obj in objects.items():
        if field(obj, "m_IsActive", "1") != "1":
            continue
        group = dict(components[oid])
        transform = group[4]
        if ref(field(transform, "m_Father", "")):
            raise ValueError("This reference expects root scene objects")
        name = field(obj, "m_Name")
        transform = {"position": vector(field(transform, "m_LocalPosition"), "xyz"),
                     "rotation": vector(field(transform, "m_LocalRotation"), "xyzw"),
                     "scale": vector(field(transform, "m_LocalScale"), "xyz")}
        if 108 in group:
            light = group[108]
            lights.append({"name": name, "transform": transform,
                           "type": int(field(light, "m_Type")),
                           "intensity": float(field(light, "m_Intensity"))})
            continue
        if 33 not in group or 23 not in group:
            raise ValueError(f"Missing mesh or renderer for {name}")
        mesh_id = ref(field(group[33], "m_Mesh"))
        mesh = {10202: "cube", 10209: "plane"}[mesh_id]
        kind = "Mesh" if 64 in group else "Box" if 65 in group else None
        if kind is None:
            raise ValueError(f"Missing collider for {name}")
        collider = group[64 if kind == "Mesh" else 65]
        entry = {"name": name, **transform, "mesh": mesh, "collider": kind,
                 "layer": int(field(obj, "m_Layer", "0")),
                 "tag": field(obj, "m_TagString", "Untagged"),
                 "visible": field(group[23], "m_Enabled", "1") == "1",
                 "sensor": field(collider, "m_IsTrigger", "0") == "1"}
        if kind == "Box":
            entry["center"] = vector(field(collider, "m_Center"), "xyz")
            entry["halfExtents"] = {k: v / 2 for k, v in vector(field(collider, "m_Size"), "xyz").items()}
        result.append(entry)
    prefabs = [b for kind, _, b in docs if kind == 1001]
    if len(prefabs) != 1:
        raise ValueError("Expected one prefab instance")
    overrides = dict(re.findall(r"propertyPath: ([^\r\n]+)\r?\n\s*value: ?([^\r\n]*)", prefabs[0]))
    guid = re.search(r"m_SourcePrefab:.*guid: ([0-9a-f]{32})", prefabs[0])[1]
    prefab_guid = re.search(r"^guid: ([0-9a-f]{32})", Path(str(prefab) + ".meta").read_text(encoding="utf-8-sig"), re.M)[1]
    if guid != prefab_guid:
        raise ValueError("Player prefab GUID does not match the scene")
    player = {"name": overrides["m_Name"], "mode": int(overrides["mode"]), "guid": guid,
              "position": {k: float(overrides["m_LocalPosition." + k]) for k in "xyz"},
              "rotation": {k: float(overrides["m_LocalRotation." + k]) for k in "xyzw"}}
    return {"scene": {"path": "Assets/_Recovery/0.unity", "sha256": digest(scene)},
            "prefab": {"path": "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab", "sha256": digest(prefab)},
            "player": player, "objects": sorted(result, key=lambda x: x["name"]), "lights": lights}


def close(a, b, tol=0.00002) -> bool:
    if isinstance(a, dict):
        return isinstance(b, dict) and all(k in b and close(v, b[k], tol) for k, v in a.items())
    if isinstance(a, (float, int)):
        return isinstance(b, (float, int)) and math.isclose(a, b, abs_tol=tol, rel_tol=tol)
    return a == b


def same_rotation(a, b) -> bool:
    return close(a, b) or close(a, {k: -v for k, v in b.items()})


def verify(level: dict, reference: dict) -> list[str]:
    errors = []
    player = reference["player"]
    for key, actual in (("position", level.get("spawnPosition")), ("rotation", level.get("spawnRotation"))):
        expected = player[key]
        if not (same_rotation(expected, actual or {}) if key == "rotation" else close(expected, actual)):
            errors.append(f"Player {key} differs: {actual}")
    objects = level.get("objects", [])
    for expected in reference["objects"]:
        matches = [o for o in objects if o.get("name") == expected["name"]]
        if len(matches) != 1:
            errors.append(f"{expected['name']}: expected one object, found {len(matches)}")
            continue
        obj = matches[0]
        for key in ("position", "rotation", "scale", "mesh", "visible", "layer", "tag"):
            actual = obj.get(key)
            if not (same_rotation(expected[key], actual or {}) if key == "rotation" else close(expected[key], actual)):
                errors.append(f"{expected['name']}: {key} differs")
        col = obj.get("collider") or {}
        if col.get("layer") != expected["layer"]:
            errors.append(f"{expected['name']}: collider layer differs from source object layer")
        for key, actual in (("collider", col.get("kind")), ("sensor", col.get("sensor"))):
            if not close(expected[key], actual):
                errors.append(f"{expected['name']}: {key} differs ({actual})")
        if col.get("motion") != "Static":
            errors.append(f"{expected['name']}: collider is not static")
        if expected["collider"] == "Box":
            for key in ("center", "halfExtents"):
                if not close(expected[key], col.get(key)):
                    errors.append(f"{expected['name']}: collider {key} differs")
        if expected["collider"] == "Mesh":
            vertices, indices = col.get("meshVertices") or [], col.get("meshIndices") or []
            if (len(vertices) < 4 or len(indices) < 6 or len(indices) % 3 or
                    any(not isinstance(i, int) or i < 0 or i >= len(vertices) for i in indices)):
                errors.append(f"{expected['name']}: invalid collision mesh")
            else:
                for axis in ("x", "z"):
                    values = [v[axis] for v in vertices]
                    if not (close(min(values), -5) and close(max(values), 5)):
                        errors.append(f"{expected['name']}: plane {axis} extent differs")
                if any(not close(v["y"], 0) for v in vertices):
                    errors.append(f"{expected['name']}: plane is not in its local XZ plane")
    for light in reference["lights"]:
        if light["type"] != 1:
            continue
        if not close(light["intensity"], level.get("lightIntensity")):
            errors.append("Directional light intensity differs")
        q = light["transform"]["rotation"]
        x, y, z, w = (q[k] for k in "xyzw")
        direction = {"x": 2 * (x*z + w*y), "y": 2 * (y*z - w*x), "z": 1 - 2 * (x*x + y*y)}
        if not close(direction, level.get("lightDirection")):
            errors.append("Directional light direction differs")
    return errors


def verify_package_material(level: dict) -> list[str]:
    # The source record is independently checked against the locked URP package.
    audit_path = ROOT / "Games/LUO/Content/first-level-urp-lit-source.json"
    audit = json.loads(audit_path.read_text(encoding="utf-8-sig"))
    objects = [o for o in level.get("objects", [])
               if (o.get("properties") or {}).get("sourceMaterialGuid") == audit["guid"]]
    if len(objects) != audit["referenceCount"]:
        return ["URP Lit material reference count differs"]
    errors = []
    color = audit["serializedColors"]["_BaseColor"]
    def linear(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    expected = dict(zip("xyzw", [linear(c) for c in color[:3]] + [color[3]]))
    for obj in objects:
        material = obj.get("material") or {}
        if (obj["properties"].get("materialStatus") != "resolved-urp-package" or
                not close(expected, material.get("baseColor")) or
                not close(audit["serializedFloats"]["_Metallic"], material.get("metallic")) or
                not close(audit["serializedFloats"]["_Smoothness"], material.get("smoothness"))):
            errors.append(f"{obj.get('name')}: URP Lit material differs")
    return errors


def verify_sampled_ground(level: dict) -> list[str]:
    sample = json.loads((ROOT / "Games/LUO/Content/first-level-ground-color.json").read_text(encoding="utf-8-sig"))
    objects = [o for o in level.get("objects", [])
               if (o.get("properties") or {}).get("sourceMaterialGuid") == sample["sourceMaterialGuid"]]
    if sorted(o.get("name") for o in objects) != sorted(sample["sharedObjectNames"]):
        return ["Sampled ground material references differ"]
    expected = dict(zip("xyzw", (sample["baseColorLinear"][c] for c in "rgba")))
    for obj in objects:
        if ((obj.get("properties") or {}).get("materialStatus") != "sampled-base-color" or
                not close(expected, (obj.get("material") or {}).get("baseColor"), 0.000002)):
            return ["Sampled ground base color differs"]
    return []

def main() -> int:
    parser = argparse.ArgumentParser()
    target = parser.add_mutually_exclusive_group()
    target.add_argument("--level", type=Path)
    target.add_argument("--project", type=Path, help="Find the first level by its source spawn")
    parser.add_argument("--check-source", type=Path, help="Original Unity project root, read only")
    parser.add_argument("--create-reference", type=Path, help="Write reference from this Unity project")
    args = parser.parse_args()
    if args.create_reference:
        root = args.create_reference
        data = read_reference(root / "Assets/_Recovery/0.unity",
                              root / "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab")
        REFERENCE.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        return 0
    reference = json.loads(REFERENCE.read_text(encoding="utf-8"))
    errors = []
    if args.check_source:
        root = args.check_source
        actual = read_reference(root / reference["scene"]["path"], root / reference["prefab"]["path"])
        if actual != reference:
            errors.append("Original source differs from the pinned reference")
    if args.project:
        project = json.loads(args.project.read_text(encoding="utf-8-sig"))
        matches = []
        for relative in project["levels"].values():
            path = args.project.parent / relative
            level = json.loads(path.read_text(encoding="utf-8-sig"))
            if close(reference["player"]["position"], level.get("spawnPosition")):
                matches.append(path)
        if len(matches) != 1:
            print(json.dumps({"errors": [f"Expected one first-level spawn, found {len(matches)}"]}, indent=2))
            return 1
        args.level = matches[0]
    if not args.level:
        parser.error("--level or --project is required")
    level = json.loads(args.level.read_text(encoding="utf-8-sig"))
    errors.extend(verify(level, reference))
    errors.extend(verify_package_material(level))
    errors.extend(verify_sampled_ground(level))
    print(json.dumps({"level": str(args.level), "sceneSha256": reference["scene"]["sha256"],
                      "objectsChecked": len(reference["objects"]), "errors": errors}, indent=2, ensure_ascii=False))
    return bool(errors)


if __name__ == "__main__":
    raise SystemExit(main())
