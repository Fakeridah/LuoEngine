"""Export the pinned first-level player movement Transform from Unity."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import sys

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", type=Path, required=True)
parser.add_argument("--check", action="store_true")
args = parser.parse_args()
repo = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(repo / "Games/LUO/Tools"))
import export_unity as unity

root = args.unity_root
paths = {
    "scene": "Assets/_Recovery/0.unity",
    "player": "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab",
    "fps": "Assets/Ridah/RidahPlayer/RidahFPS.prefab",
    "aim": "Assets/Ridah/RidahPlayer/PlayerAiming.cs",
    "movement": "Assets/Ridah/RidahPlayer/Movement/SurfCharacter.cs",
    "runtime": "Assets/Ridah/RidahPlayer/Movement/GokzRuntime.cs",
    "features": "Assets/Ridah/RidahPlayer/Movement/GokzPlayerFeatures.cs",
}
docs = {k: unity.parts(unity.read(root / paths[k])) for k in ("scene", "player", "fps")}
guids = {k: unity.file_guid(root / paths[k]) for k in ("player", "fps", "aim", "movement", "features")}


def component(doc, guid):
    matches = [b for k, b in doc.values() if k == 114 and unity.guid(unity.field(b, "m_Script", "")) == guid]
    assert len(matches) == 1
    return matches[0]


def instance(doc, guid):
    matches = [b for k, b in doc.values() if k == 1001 and unity.guid(unity.field(b, "m_SourcePrefab", "")) == guid]
    assert len(matches) == 1
    return matches[0]


def modifications(block, guid, ident):
    pattern = (r"(?m)^\s+- target: \{fileID: (-?\d+), guid: ([a-f0-9]+)[^}]*\}\s*\r?\n"
               r"\s+propertyPath: ([^\r\n]+)\r?\n\s+value: ([^\r\n]*)")
    return {m[3]: m[4] for m in re.finditer(pattern, block) if int(m[1]) == ident and m[2] == guid}


def values(block, field, axes, overrides):
    original = unity.vector(unity.field(block, field), axes)
    return [float(overrides.get(field + "." + axis, original[axis])) for axis in axes]


def multiply(a, b):
    x, y, z, w = a
    X, Y, Z, W = b
    return [w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X, w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z]


def rotate(q, v):
    n = math.sqrt(sum(x*x for x in q))
    q = [x/n for x in q]
    return multiply(multiply(q, [*v, 0]), [-q[0], -q[1], -q[2], q[3]])[:3]


fps, player, scene = (docs[k] for k in ("fps", "player", "scene"))
aim = component(fps, guids["aim"])
move = component(player, guids["movement"])
features = component(player, guids["features"])
assert unity.field(features, "m_Enabled") == "1" and unity.field(features, "teleportAngleFixEnabled") == "1"
body_id = unity.ref(unity.field(aim, "bodyTransform"))
body = fps[body_id][1]
body_owner = unity.ref(unity.field(body, "m_GameObject"))
move_owner = unity.ref(unity.field(move, "m_GameObject"))
owner_source = unity.field(player[move_owner][1], "m_CorrespondingSourceObject")
assert unity.ref(owner_source) == body_owner and unity.guid(owner_source) == guids["fps"]
fps_instance = instance(player, guids["fps"])
assert unity.ref(re.search(r"m_TransformParent: ([^\r\n]+)", fps_instance)[1]) != 0
root_id = unity.ref(re.search(r"m_TransformParent: ([^\r\n]+)", fps_instance)[1])
root_transform = player[root_id][1]
assert unity.ref(unity.field(root_transform, "m_Father")) == 0
scene_instance = instance(scene, guids["player"])
if re.search(r"(?m)^\s+propertyPath: teleportAngleFixEnabled\s*$", scene_instance):
    raise ValueError("Scene overrides the player teleport angle setting; audit it before exporting.")
root_overrides = modifications(scene_instance, guids["player"], root_id)
body_overrides = modifications(fps_instance, guids["fps"], body_id)
stripped = [i for i, (k, b) in player.items() if k == 4 and
            unity.ref(unity.field(b, "m_CorrespondingSourceObject", "{fileID: 0}")) == body_id and
            unity.guid(unity.field(b, "m_CorrespondingSourceObject", "")) == guids["fps"]]
assert len(stripped) == 1
base_layer = int(unity.field(fps[body_owner][1], "m_Layer"))
prefab_layer = modifications(fps_instance, guids["fps"], body_owner).get("m_Layer", base_layer)
scene_layers = {**modifications(scene_instance, guids["player"], move_owner),
                **modifications(scene_instance, guids["fps"], body_owner)}
movement_layer = int(scene_layers.get("m_Layer", prefab_layer))
assert 0 <= movement_layer < 32
scene_body = {**modifications(scene_instance, guids["player"], stripped[0]),
              **modifications(scene_instance, guids["fps"], body_id)}
assert not any(k.startswith(("m_LocalPosition", "m_LocalRotation", "m_LocalScale")) for k in scene_body)
root_pos = values(root_transform, "m_LocalPosition", "xyz", root_overrides)
root_rot = values(root_transform, "m_LocalRotation", "xyzw", root_overrides)
root_scale = values(root_transform, "m_LocalScale", "xyz", root_overrides)
body_pos = values(body, "m_LocalPosition", "xyz", body_overrides)
body_rot = values(body, "m_LocalRotation", "xyzw", body_overrides)
offset = rotate(root_rot, [a*b for a, b in zip(body_pos, root_scale)])
world_pos = [round(a+b, 7) for a, b in zip(root_pos, offset)]
world_rot = multiply(root_rot, body_rot)
for name, fragments in {"movement": ("_startPosition = transform.position", "_startRotation = transform.rotation"),
                        "runtime": ("position = player._startPosition", "rotation = player._startRotation", "Teleported?.Invoke(start)"),
                        "features": ("runtime.Teleported += OnTeleported", "aiming.realRotation = PlayerAiming.WrapViewAngles(angles)")}.items():
    source = unity.read(root / paths[name])
    assert all(fragment in source for fragment in fragments), name
report = {
    "scope": "Static scene and nested player Transform audit before runtime callbacks.",
    "sourceSha256": {p: hashlib.sha256((root / p).read_bytes()).hexdigest() for p in paths.values()},
    "scenePlayerRootPosition": root_pos, "scenePlayerRootRotation": root_rot, "scenePlayerRootScale": root_scale,
    "movementLocalPosition": body_pos, "movementLocalRotation": body_rot,
    "movementWorldPosition": world_pos, "movementWorldRotation": world_rot,
    "aimingRealRotationDegrees": unity.vector(unity.field(aim, "realRotation")),
    "teleportAngleFixEnabled": True, "movementLayer": movement_layer,
    "limitations": ["Unity first-frame execution and runtime scene callbacks remain unverified.",
                    "The scene Player root and nested movement Transform are distinct."]}
def vector(values, axes):
    return dict(zip(axes, values))

settings = {"version": 1, "movementLayer": movement_layer, "sceneRootPosition": vector(root_pos, "xyz"),
            "sceneRootRotation": vector(root_rot, "xyzw"),
            "sceneRootScale": vector(root_scale, "xyz"),
            "movementLocalPosition": vector(body_pos, "xyz"),
            "movementLocalRotation": vector(body_rot, "xyzw"),
            "movementPosition": vector(world_pos, "xyz"),
            "movementRotation": vector(world_rot, "xyzw")}
content = Path(__file__).resolve().parents[1] / "Content"
for name, value in (("first-level-player-spawn.json", settings),
                    ("first-level-player-spawn-audit.json", report)):
    path = content / name
    output = json.dumps(value, indent=2) + "\n"
    if args.check:
        if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
            raise SystemExit("First-level player spawn differs: " + str(path))
    else:
        path.write_text(output, encoding="utf-8", newline="\n")
print("First-level player spawn " + ("verified" if args.check else "exported"))
