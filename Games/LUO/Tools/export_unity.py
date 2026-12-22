"""Read saved Unity YAML for LUO's simple root-level test scenes.

The input project is never modified. Unsupported shapes, hierarchy, materials,
and behaviour fail the export rather than silently becoming approximations.
Run with Python 3.10+.
"""
from __future__ import annotations

import argparse
import ast
import hashlib
import json
import math
import re
import struct
import zlib
from collections import Counter, defaultdict
from pathlib import Path

HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*$", re.M)
SCENES = ("Test_A", "Test_B", "Test_C")
SCRIPTS = {
    "LuoLevelRuntime.cs": "runtime",
    "LuoSpawnPoint.cs": "spawn",
    "LuoCheckpointAnchor.cs": "checkpoint",
    "LuoFinishTrigger.cs": "finish",
}
BUILTIN_TAGS = ("Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController")


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def guid(text: str) -> str:
    m = re.search(r"\bguid:\s*([0-9a-f]{32})", text)
    return m.group(1) if m else ""


def ref(text: str) -> int:
    m = re.search(r"fileID:\s*(-?\d+)", text)
    return int(m.group(1)) if m else 0


def field(block: str, key: str, default: str | None = None) -> str:
    m = re.search(r"^  " + re.escape(key) + r":\s*([^\r\n]*)", block, re.M)
    if m:
        return m.group(1).strip()
    if default is not None:
        return default
    raise ValueError(f"Missing {key}: {block[:80]}")


def string(value: str) -> str:
    value = value.strip()
    if value.startswith('"') or value.startswith("'"):
        return str(ast.literal_eval(value))
    return value


def vector(value: str, keys: str = "xyz") -> dict:
    pairs = dict(re.findall(r"([a-z]):\s*([-+\d.eE]+)", value))
    return {k: float(pairs[k]) for k in keys}


def parts(text: str) -> dict[int, tuple[int, str]]:
    matches = list(HEADER.finditer(text))
    result = {}
    for i, m in enumerate(matches):
        body = text[m.end():matches[i + 1].start() if i + 1 < len(matches) else len(text)]
        result[int(m.group(2))] = (int(m.group(1)), body)
    return result


def file_guid(path: Path) -> str:
    return guid(read(Path(str(path) + ".meta")))


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def yaml_string_list(text: str, key: str) -> list[str]:
    """Read the flat, two-space Unity YAML string lists used by TagManager."""
    match = re.search(r"^  " + re.escape(key) + r":\s*\r?\n((?:  -[^\r\n]*\r?\n)*)", text, re.M)
    if not match:
        raise ValueError(f"Missing TagManager list {key}")
    return [string(line[3:].strip()) for line in match.group(1).splitlines()]


def read_layer_tags(root: Path) -> dict:
    tag_manager = read(root / "ProjectSettings/TagManager.asset")
    dynamics = read(root / "ProjectSettings/DynamicsManager.asset")
    layers = yaml_string_list(tag_manager, "layers")
    tags = [*BUILTIN_TAGS, *yaml_string_list(tag_manager, "tags")]
    if len(layers) != 32 or len(set(filter(None, layers))) != len(list(filter(None, layers))):
        raise ValueError("Expected 32 unique Unity layer slots")
    if any(not tag for tag in tags) or len(tags) != len(set(tags)):
        raise ValueError("Empty or duplicate Unity tag")
    matrix = re.search(r"^  m_LayerCollisionMatrix:\s*([0-9a-fA-F]+)\s*$", dynamics, re.M)
    if not matrix or len(matrix.group(1)) != 256:
        raise ValueError("Expected 32 little-endian 32-bit Unity collision masks")
    masks = list(struct.unpack("<32I", bytes.fromhex(matrix.group(1))))
    if any(((masks[a] >> b) & 1) != ((masks[b] >> a) & 1)
           for a in range(32) for b in range(a + 1, 32)):
        raise ValueError("Unity collision matrix is not symmetric")
    return {"layers": {str(i): name for i, name in enumerate(layers) if name},
            "tags": tags, "collisionMasks": masks}


# Unity 6000.6.8f1 legacy Input: one raw WM_INPUT count advances
# Input.GetAxisRaw("Mouse X") by 0.5 * axis.sensitivity (measured 2026-12-22:
# 1000 injected counts -> 50.0 at sensitivity 0.1).
UNITY_AXIS_UNITS_PER_RAW_COUNT = 0.5


def read_mouse_radians(root: Path) -> dict:
    """Convert saved mouse-axis degrees to radians per raw mouse count.

    Measured on Unity 6000.6.8f1 (same editor version as this project): with
    Cursor.lockState = Locked and a default Mouse X/Y axis (sensitivity 0.1),
    injecting 1000 raw counts yields Input.GetAxisRaw total 50.0, i.e. 0.5 axis
    units per raw count (0.05 at sensitivity 0.1). The engine consumes raw
    WM_INPUT counts, so the conversion is radians(axis sensitivity * 0.5).
    """
    text = read(root / "ProjectSettings/InputManager.asset")
    values = {}
    for index, axis in enumerate(("X", "Y")):
        blocks = re.findall(r"^    m_Name: Mouse " + axis + r"[ \t]*\n((?:    [^\n]*\n)*)", text, re.M)
        if len(blocks) != 1:
            raise ValueError(f"Expected one Mouse {axis} axis")
        def axis_field(key: str) -> str:
            match = re.search(r"^    " + key + r":\s*([^\n]+)", blocks[0], re.M)
            if not match:
                raise ValueError(f"Missing Mouse {axis} {key}")
            return match.group(1).strip()
        if axis_field("type") != "1" or axis_field("axis") != str(index) or axis_field("invert") != "0":
            raise ValueError(f"Unsupported Mouse {axis} mapping")
        sensitivity = float(axis_field("sensitivity"))
        if not math.isfinite(sensitivity) or sensitivity <= 0:
            raise ValueError(f"Invalid Mouse {axis} sensitivity")
        values[axis.lower()] = math.radians(sensitivity * UNITY_AXIS_UNITS_PER_RAW_COUNT)
    return values


def forward(q: dict) -> dict:
    x, y, z, w = (q[k] for k in "xyzw")
    return {"x": 2 * (x*z + w*y), "y": 2 * (y*z - w*x), "z": 1 - 2 * (x*x + y*y)}


def srgb_to_linear(value: float) -> float:
    """Decode a normalized sRGB channel. Alpha remains linear and is handled separately."""
    if not 0 <= value <= 1:
        raise ValueError(f"Expected a normalized sRGB channel, got {value}")
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def read_material(path: Path) -> dict:
    text = read(path)
    def prop(name: str, default: str) -> str:
        m = re.search(r"^\s*- " + re.escape(name) + r":\s*([^\r\n]+)", text, re.M)
        return m.group(1).strip() if m else default
    color = vector(prop("_BaseColor", "{r: 1, g: 1, b: 1, a: 1}"), "rgba")
    emission = vector(prop("_EmissionColor", "{r: 0, g: 0, b: 0, a: 1}"), "rgba")
    # The three test materials have no assigned textures.
    for m in re.finditer(r"m_Texture:\s*\{fileID:\s*(-?\d+)", text):
        if int(m.group(1)) != 0:
            raise ValueError(f"Assigned texture is not supported by this exporter: {path}")
    return {
        "baseColor": dict(zip("xyzw", (*[srgb_to_linear(color[k]) for k in "rgb"], color["a"]))),
        "metallic": float(prop("_Metallic", "0")),
        "smoothness": float(prop("_Smoothness", "0.5")),
        "emission": dict(zip("xyz", (emission[k] for k in "rgb"))),
    }


def catalog(path: Path) -> list[dict]:
    # Unity's serialized list indentation distinguishes categories, chapters,
    # and levels. Only direct properties of each entry are read.
    lines = read(path).splitlines()
    starts = [(i, len(m.group(1))) for i, line in enumerate(lines)
              if (m := re.match(r"^(\s*)- stableId:\s*(.+)$", line))]
    result: list[dict] = []
    parents: dict[int, str] = {}
    depths = sorted(set(n for _, n in starts))
    if len(depths) != 3:
        raise ValueError(f"Expected three catalog levels, found {depths}")
    seen = set()
    for n, (start, indent) in enumerate(starts):
        end = starts[n + 1][0] if n + 1 < len(starts) else len(lines)
        kind = depths.index(indent)
        props = {"stableId": string(lines[start].split(":", 1)[1])}
        lists: dict[str, list[str]] = {}
        current_list = None
        for line in lines[start + 1:end]:
            m = re.match(r"^" + " " * (indent + 2) + r"([A-Za-z]\w*):\s*(.*)$", line)
            if m:
                key, value = m.groups()
                props[key] = string(value) if value and not value.startswith(("{", "[")) else value
                current_list = key if not value else None
                if current_list:
                    lists[current_list] = []
                continue
            m = re.match(r"^" + " " * (indent + 2) + r"-\s+(.+)$", line)
            if m and current_list in ("prerequisiteIds", "searchAliases", "checkpointIds"):
                lists[current_list].append(string(m.group(1)))
            elif line.strip() and not line.startswith(" " * (indent + 2) + "-"):
                current_list = None
        ident = props["stableId"]
        if ident in seen:
            raise ValueError(f"Duplicate catalog ID {ident}")
        seen.add(ident)
        parents[kind] = ident
        for deeper in list(parents):
            if deeper > kind:
                del parents[deeper]
        if kind and kind - 1 not in parents:
            raise ValueError(f"Missing parent for {ident}")
        result.append({
            "id": ident, "parentId": parents.get(kind - 1, "") if kind else "",
            "kind": ("category", "chapter", "level")[kind], "playable": False,
            "number": props.get("displayNumber", ""),
            "nameZh": props.get("nameZh", ""), "nameEn": props.get("nameEn", ""),
            "descriptionZh": props.get("descriptionZh", ""),
            "descriptionEn": props.get("descriptionEn", ""),
            **({"technicalNotesZh": props.get("technicalNotesZh", ""),
                "technicalNotesEn": props.get("technicalNotesEn", "")}
               if props.get("technicalNotesZh") or props.get("technicalNotesEn") else {}),
            "sortOrder": int(props.get("sortOrder", 0)),
            "status": int(props.get("status", 2)),
            "scenePath": props.get("scenePath", "") if kind == 2 else "",
            "prerequisites": lists.get("prerequisiteIds", []),
            "aliases": lists.get("searchAliases", []),
            "saveCheckpoints": props.get("saveCheckpoints", "1") == "1",
            "saveCompletion": props.get("saveCompletion", "1") == "1",
            "recordBestTime": props.get("recordBestTime", "1") == "1",
            **({
                "startPointId": props.get("startPointId", "start") or "start",
                "checkpointIds": lists.get("checkpointIds", []),
                "allowTimerSetting": props.get("allowTimerHudSetting", "1") == "1",
                "allowSpeedSetting": props.get("allowSpeedHudSetting", "1") == "1",
                "allowMovementSetting": props.get("allowMovementDataSetting", "1") == "1",
                "allowTipsSetting": props.get("allowTipsSetting", "1") == "1",
                "allowAutoSaveSetting": props.get("allowAutoSaveSetting", "1") == "1",
                "forcedTimer": props.get("showTimerHud", "1") == "1" if props.get("overrideTimerHud", "0") == "1" else None,
                "forcedSpeed": props.get("showSpeedHud", "1") == "1" if props.get("overrideSpeedHud", "0") == "1" else None,
                "forcedMovement": props.get("showMovementData", "1") == "1" if props.get("overrideMovementDataHud", "0") == "1" or props.get("allowMovementDataSetting", "1") != "1" else None,
                "forcedTips": props.get("showTips", "1") == "1" if props.get("overrideTips", "0") == "1" or props.get("allowTipsSetting", "1") != "1" else None,
            } if kind == 2 and any(props.get("scenePath", "").endswith(f"/{name}.unity") for name in SCENES) else {}),
            **({"forceAntiAliasing": True, "forcedAntiAliasing": int(props.get("forcedAntiAliasing", 2))}
               if kind == 2 and props.get("forceAntiAliasing", "0") == "1" else {}),
        })
    return result


def entity_id(scene_name: str, game_object: int) -> int:
    return zlib.crc32(f"{scene_name}:{game_object}".encode()) or 1


def unity_bool(block: str, key: str, default: bool) -> str:
    value = field(block, key, "1" if default else "0")
    if value not in ("0", "1"):
        raise ValueError(f"Invalid Unity boolean {key}: {value}")
    return "true" if value == "1" else "false"


def gokz_surface(block: str) -> dict[str, str]:
    """Translate the movement fields of a root GokzSurfaceProperties component."""
    if unity_bool(block, "overrideSourceCollisionData", False) == "true" or ref(
            field(block, "sourceOwner", "{fileID: 0}")):
        raise ValueError("Explicit Gokz surface collision data needs a collision mapping")
    override = unity_bool(block, "overridePreset", False)
    if override == "false":
        preset = int(field(block, "preset", "0"))
        if not 0 <= preset <= 2:
            raise ValueError(f"Invalid Gokz surface preset: {preset}")
        return {"surfacePreset": ("Default", "Ice", "Ladder")[preset]}
    props = {"surfaceOverride": "true"}
    for key in ("sourceFriction", "sourceMaxSpeedFactor", "sourceJumpFactor"):
        value = float(field(block, key, "1"))
        if not math.isfinite(value):
            raise ValueError(f"Non-finite Gokz surface {key}")
        props[key] = str(max(0.0, value))
    props["sourceClimbable"] = unity_bool(block, "sourceClimbable", False)
    return props


def player_zone_auto_start(root: Path) -> bool:
    player_dir = root / "Assets/Ridah/RidahPlayer"
    runtime_guid = file_guid(player_dir / "Movement/GokzRuntime.cs")
    prefab = read(player_dir / "Prefabs/Player.prefab")
    matches = [block for kind, block in parts(prefab).values()
               if kind == 114 and guid(field(block, "m_Script", "")) == runtime_guid]
    if len(matches) != 1:
        raise ValueError("Expected exactly one GokzRuntime in Player.prefab")
    return unity_bool(matches[0], "autoStartOnStartZone", True) == "true"


def gokz_zone(block: str, auto_start: bool) -> tuple[str, dict[str, str], int]:
    # GokzZoneType and GokzTeleportType follow the serialized enum order.
    roles = ("run-start", "run-end", "run-stop", "run-checkpoint", "run-reset",
             "run-start", "run-end", "teleport", "anti-bhop", "anti-checkpoint",
             "anti-pause", "anti-jumpstats", "bhop-reset")
    teleports = ("Normal", "MultiBhop", "SingleBhop", "SequentialBhop")
    zone_type = int(field(block, "zoneType", "0"))
    if not 0 <= zone_type < len(roles):
        raise ValueError(f"Unsupported GokzZone type {zone_type}")
    role = roles[zone_type]
    props = {"course": str(int(field(block, "course", "0")))}
    target = 0
    if role == "run-start":
        props["autoStart"] = str(auto_start).lower()
    elif role == "run-checkpoint":
        props["checkpoint"] = str(int(field(block, "checkpoint", "0")))
    elif role == "teleport":
        teleport_type = int(field(block, "teleportType", "0"))
        if not 0 <= teleport_type < len(teleports):
            raise ValueError(f"Unsupported GokzTeleportType {teleport_type}")
        delay = float(field(block, "teleportDelay", "0"))
        if not math.isfinite(delay):
            raise ValueError("Non-finite GokzZone teleport delay")
        destination = field(block, "teleportDestination", "{fileID: 0}")
        if guid(destination) or not re.search(r"fileID:\s*-?\d+", destination):
            raise ValueError("GokzZone destination must be a scene Transform reference")
        target = ref(destination)
        props.update(teleportType=teleports[teleport_type], teleportDelay=str(delay))
        for key, default in (("useDestinationAngles", True), ("resetVelocity", True),
                             ("relativeDestination", False), ("reorientPlayer", False)):
            props[key] = unity_bool(block, key, default)
    return role, props, target


def scene(path: Path, root: Path, script_ids: dict, materials: dict, player_guid: str,
          layer_tags: dict) -> tuple[dict, dict]:
    text = read(path)
    docs = parts(text)
    game_objects = {i: b for i, (t, b) in docs.items() if t == 1}
    components: dict[int, list[tuple[int, str]]] = defaultdict(list)
    prefabs = []
    for _, (kind, block) in docs.items():
        if kind == 1001:
            prefabs.append(block)
        if kind in (4, 23, 33, 65, 136, 108, 114):
            owner = ref(field(block, "m_GameObject", "{fileID: 0}"))
            if owner in game_objects:
                components[owner].append((kind, block))
        elif kind not in (1, 29, 104, 157, 196, 1001, 1660057539):
            raise ValueError(f"{path.name}: unsupported Unity class {kind}")
    if len(prefabs) != 1 or guid(field(prefabs[0], "m_SourcePrefab")) != player_guid:
        raise ValueError(f"{path.name}: expected exactly the Player prefab")
    if re.search(r"propertyPath:\s*mode\s*$", prefabs[0], re.M):
        raise ValueError(f"{path.name}: player mode override requires explicit mapping")
    zone_groups = {}
    for go_id, group in components.items():
        if field(game_objects[go_id], "m_IsActive", "1") != "1":
            continue
        zones = [b for kind, b in group if kind == 114
                 and field(b, "m_Enabled", "1") == "1"
                 and script_ids.get(guid(field(b, "m_Script"))) == "gokz-zone"]
        if len(zones) > 1:
            raise ValueError(f"{path.name}: multiple GokzZone components on {go_id}")
        if zones:
            enabled_scripts = [b for kind, b in group if kind == 114 and field(b, "m_Enabled", "1") == "1"]
            if len(enabled_scripts) != 1:
                raise ValueError(f"{path.name}: GokzZone cannot share a role with another script on {go_id}")
            zone_groups[go_id] = zones[0]
    zones = {}
    targets = set()
    if zone_groups:
        if re.search(r"propertyPath:\s*autoStartOnStartZone\s*$", prefabs[0], re.M):
            raise ValueError(f"{path.name}: GokzRuntime auto-start override needs explicit mapping")
        auto_start = player_zone_auto_start(root)
        for go_id, block in zone_groups.items():
            role, props, target = gokz_zone(block, auto_start)
            if target:
                if target not in docs or docs[target][0] != 4:
                    raise ValueError(f"{path.name}: missing GokzZone destination Transform {target}")
                target_go = ref(field(docs[target][1], "m_GameObject"))
                if target_go not in game_objects or ref(field(docs[target][1], "m_Father")):
                    raise ValueError(f"{path.name}: GokzZone destination must be a root Transform")
                targets.add(target_go)
                props["targetId"] = str(entity_id(path.stem, target_go))
            zones[go_id] = (role, props)
    objects = []
    used_ids = set()
    level_id = ""
    spawn = None
    light = None
    counts: Counter = Counter()
    for go_id, go in sorted(game_objects.items()):
        active = field(go, "m_IsActive", "1") == "1"
        if not active and go_id not in targets:
            continue
        group = components[go_id]
        transforms = [b for t, b in group if t == 4]
        if len(transforms) != 1:
            raise ValueError(f"{path.name}: missing transform for {go_id}")
        tr = transforms[0]
        # An inactive destination still supplies its Transform to the zone.
        if not active:
            group = []
        if ref(field(tr, "m_Father")):
            raise ValueError(f"{path.name}: nested object needs hierarchy support")
        pos = vector(field(tr, "m_LocalPosition"))
        rot = vector(field(tr, "m_LocalRotation"), "xyzw")
        scale = vector(field(tr, "m_LocalScale"))
        name = string(field(go, "m_Name"))
        layer = int(field(go, "m_Layer", "0"))
        tag = string(field(go, "m_TagString", "Untagged"))
        if not 0 <= layer < 32 or tag not in layer_tags["tags"]:
            raise ValueError(f"{path.name}: invalid layer or tag on {name}")
        role = ""
        properties = {}
        mesh = ""
        material = {}
        collider = None
        visible = False
        cast_shadows = True
        surface_properties = None
        for kind, b in group:
            if kind == 114:
                script_guid = guid(field(b, "m_Script"))
                if script_guid not in script_ids:
                    raise ValueError(f"{path.name}: unmapped script {name} {script_guid}")
                meaning = script_ids[script_guid]
                # Unity's GetComponentInParent also finds disabled behaviours.
                if meaning == "gokz-surface":
                    if surface_properties is not None:
                        raise ValueError(f"{path.name}: multiple Gokz surfaces on {name}")
                    surface_properties = gokz_surface(b)
                    continue
                if field(b, "m_Enabled", "1") != "1":
                    continue
                if meaning == "gokz-zone":
                    role, properties = zones[go_id]
                elif meaning == "runtime":
                    level_id = field(b, "levelId")
                elif meaning == "spawn":
                    if field(b, "pointId") == "start":
                        if spawn is not None:
                            raise ValueError("Duplicate start")
                        spawn = (pos, rot)
                else:
                    role = meaning
                    if role == "checkpoint":
                        properties["checkpointId"] = field(b, "checkpointId")
            elif kind == 108 and field(b, "m_Enabled", "1") == "1":
                if field(b, "m_Type") != "1" or light is not None:
                    raise ValueError(f"{path.name}: expected one directional light")
                color = vector(field(b, "m_Color"), "rgba")
                if field(b, "m_UseColorTemperature", "0") != "0":
                    raise ValueError(f"{path.name}: color-temperature lighting needs explicit conversion")
                shadow = re.search(r"^  m_Shadows:\s*\r?\n    m_Type: (\d+)", b, re.M)
                if not shadow or int(shadow.group(1)) not in (0, 1, 2):
                    raise ValueError(f"{path.name}: unsupported directional shadow mode")
                light = (forward(rot), dict(zip("xyz", (srgb_to_linear(color[k]) for k in "rgb"))),
                         float(field(b, "m_Intensity")), int(shadow.group(1)) != 0)
            elif kind == 33:
                mesh_ref = ref(field(b, "m_Mesh"))
                mesh = {10202: "cube", 10206: "cylinder", 10207: "sphere",
                        10209: "plane"}.get(mesh_ref, "")
                if not mesh:
                    raise ValueError(f"{path.name}: unsupported mesh {mesh_ref} on {name}")
            elif kind == 23:
                visible = field(b, "m_Enabled", "1") == "1"
                cast_shadows = field(b, "m_CastShadows", "1") != "0"
                m = re.search(r"^  m_Materials:\s*\r?\n  - ([^\r\n]+)", b, re.M)
                mat_guid = guid(m.group(1)) if m else ""
                if mat_guid not in materials:
                    raise ValueError(f"{path.name}: unknown material on {name}: {mat_guid}")
                material = materials[mat_guid]
            elif kind in (65, 136) and field(b, "m_Enabled", "1") == "1":
                if collider is not None:
                    raise ValueError(f"{path.name}: multiple colliders on {name}")
                collider = {
                    "kind": "Box" if kind == 65 else "Capsule",
                    "motion": "Static", "center": vector(field(b, "m_Center")),
                    "layer": layer,
                    "sensor": go_id in zones or field(b, "m_IsTrigger", "0") == "1",
                }
                if kind == 65:
                    collider["halfExtents"] = {k: v * .5 for k, v in vector(field(b, "m_Size")).items()}
                else:
                    if field(b, "m_Direction") != "1":
                        raise ValueError(f"{path.name}: only Y-axis capsules are supported")
                    collider.update(radius=float(field(b, "m_Radius")), height=float(field(b, "m_Height")))
                counts[("sensor" if collider["sensor"] else "solid") + collider["kind"]] += 1
        if surface_properties is not None:
            if collider is None:
                raise ValueError(f"{path.name}: Gokz surface needs a root collider on {name}")
            properties.update(surface_properties)
        if go_id in zones and collider is None:
            raise ValueError(f"{path.name}: GokzZone requires an enabled supported collider on {name}")
        if not mesh and collider is None and go_id not in targets:
            continue
        if collider and collider["sensor"] and not role:
            raise ValueError(f"{path.name}: unmapped trigger {name}")
        if visible and not mesh:
            raise ValueError(f"{path.name}: renderer without mesh on {name}")
        entity = entity_id(path.stem, go_id)
        if entity in used_ids:
            raise ValueError(f"{path.name}: entity ID collision")
        used_ids.add(entity)
        objects.append({"id": entity, "name": name, "layer": layer, "tag": tag,
                        "position": pos, "rotation": rot,
                        "scale": scale, "mesh": mesh, "material": material,
                        "collider": collider, "visible": visible, "role": role,
                        "properties": properties})
        if visible:
            counts["renderers"] += 1
            if not cast_shadows:
                properties["castsMainShadow"] = "false"
    if not level_id or spawn is None or light is None:
        raise ValueError(f"{path.name}: missing level ID, start, or directional light")
    if not light[3]:
        for obj in objects:
            if obj["visible"]:
                obj["properties"]["castsMainShadow"] = "false"
    ambient = vector(field(docs[2][1], "m_AmbientSkyColor"), "rgba")
    level = {"id": level_id, "name": path.stem,
             "spawnPosition": spawn[0], "spawnRotation": spawn[1],
             "ambient": dict(zip("xyz", (ambient[k] for k in "rgb"))),
             "lightDirection": light[0], "lightColor": light[1], "lightIntensity": light[2],
             "clearColor": dict(zip("xyzw", (ambient[k] for k in "rgba"))),
             "objects": objects}
    report = {"source": str(path.relative_to(root)).replace("\\", "/"),
              "sha256": sha(path), "levelId": level_id, "counts": dict(sorted(counts.items()))}
    return level, report


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    root, output = args.unity_root.resolve(), args.output.resolve()
    fw = root / "Assets/Ridah/GameFramework"
    catalog_path = fw / "Resources/LuoGameCatalog.asset"
    scripts = {file_guid(fw / name): role for name, role in SCRIPTS.items()}
    scripts[file_guid(root / "Assets/Ridah/RidahPlayer/Movement/GokzZone.cs")] = "gokz-zone"
    scripts[file_guid(root / "Assets/Ridah/RidahPlayer/Movement/GokzSurfaceProperties.cs")] = "gokz-surface"
    materials = {file_guid(p): read_material(p) for p in (fw / "Materials").glob("*.mat")}
    player = root / "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab"
    layer_tags = read_layer_tags(root)
    entries = catalog(catalog_path)
    files = {"Content/catalog.json": entries}
    levels, reports = {}, []
    for name in SCENES:
        level, report = scene(fw / f"Scenes/{name}.unity", root, scripts, materials, file_guid(player), layer_tags)
        ident = level["id"]
        entry = next((e for e in entries if e["id"] == ident and e["kind"] == "level"), None)
        if not entry or entry["status"] != 0 or not entry["scenePath"].endswith(f"/{name}.unity"):
            raise ValueError(f"Catalog does not publish {ident} at {name}")
        entry["playable"] = True
        levels[ident] = f"Levels/{name}.json"
        files[levels[ident]] = level
        reports.append(report)
    # The Unity menu is a runtime UI, so the standalone menu has no world geometry.
    menu = {"id": "luo.main-menu", "name": "Main Menu",
            "clearColor": {"x": 0, "y": 0, "z": 0, "w": 1}, "objects": []}
    files["Levels/MainMenu.json"] = menu
    # PortalLab is an engine demonstration, maintained separately from the Unity export.
    levels = {"luo.main-menu": "Levels/MainMenu.json", "luo.first-level": "Levels/FirstLevel.json",
              **levels, "luo.portal-lab": "Levels/PortalLab.json"}
    files["LUO.luoproject"] = {"formatVersion": 1, "projectId": "luo", "name": "LUO",
        "moduleType": "LUO.Game.LuoGameModule, LUO.Game", "entryLevel": "luo.main-menu",
        "levels": levels, "tickRate": 128, "mouseRadiansPerPixel": read_mouse_radians(root), "layerTags": layer_tags}
    files["Content/export-report.json"] = {"formatVersion": 1,
        "materialBaseColorEncoding": "linear RGB decoded once from Unity sRGB; alpha unchanged",
        "emissionEncoding": "Unity serialized RGB unchanged; current test materials have zero emission",
        "lightColorEncoding": "sRGB RGB decoded once to linear; intensity unchanged", "catalogSha256": sha(catalog_path),
        "playerPrefabSha256": sha(player),
        "tagManagerSha256": sha(root / "ProjectSettings/TagManager.asset"),
        "dynamicsManagerSha256": sha(root / "ProjectSettings/DynamicsManager.asset"), "scenes": reports,
        "limitations": ["Saved root-level test scenes only; menu artwork is not exported.",
                        "Test scene sky and ambient probe are supplied by the game module.",
                        "Player prefab internals are represented by the game module."]}
    errors = []
    for relative, value in files.items():
        data = json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
        dest = output / relative
        if args.check:
            if not dest.exists() or read(dest) != data:
                errors.append(relative)
        else:
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_text(data, encoding="utf-8", newline="\n")
    if errors:
        raise SystemExit("Export differs: " + ", ".join(errors))
    print(f"Catalog entries: {len(entries)}; levels: {len(reports)}; " +
          ("verified" if args.check else "exported"))
    for report in reports:
        print(report["levelId"], report["counts"])


if __name__ == "__main__":
    main()
