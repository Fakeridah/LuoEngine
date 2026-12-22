"""Audit saved direct gameplay behaviours in the three published test scenes.

Player prefab internals and runtime-created objects need separate evidence.
Run with Python 3.10+ and --unity-root pointing at the read-only Unity project.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import zlib
from pathlib import Path

from export_unity import field, file_guid, guid, parts, read, ref, sha, string, vector

GAME = Path(__file__).resolve().parents[1]
FRAMEWORK = "Assets/Ridah/GameFramework"
MAPPING = {
    "LuoLevelRuntime.cs": {
        "kind": "runtime", "sourceMembers": ["Start", "RestoreStart", "RestoreCheckpoint"],
        "targets": [("LuoGameModule.cs", "Initialize"), ("LuoGameModule.cs", "RestoreLevelAnchor"),
                    ("LuoGameModule.Entry.cs", "SessionSpawn")]},
    "LuoSpawnPoint.cs": {
        "kind": "spawn", "sourceMembers": ["PointId"],
        "targets": [("LuoGameModule.Entry.cs", "SessionSpawn")]},
    "LuoCheckpointAnchor.cs": {
        "kind": "checkpoint", "sourceMembers": ["OnTriggerEnter", "CheckpointId"],
        "targets": [("LuoGameModule.cs", "CheckTriggers"), ("LuoGameModule.cs", "RestoreLevelAnchor")]},
    "LuoFinishTrigger.cs": {
        "kind": "finish", "sourceMembers": ["OnTriggerEnter"],
        "targets": [("LuoGameModule.cs", "CheckTriggers"), ("LuoGameModule.cs", "Complete")]},
}


def audit(root: Path) -> dict:
    scripts = {}
    for filename, mapping in MAPPING.items():
        path = root / FRAMEWORK / filename
        text = read(path)
        for member in mapping["sourceMembers"]:
            if not re.search(r"\b" + re.escape(member) + r"\b", text):
                raise ValueError(f"Missing source member {filename}.{member}")
        targets = []
        for target_file, method in mapping["targets"]:
            target = read(GAME / target_file)
            declaration = r"^\s*(?:public|private|internal|protected)\s+[^\r\n]+\b" + re.escape(method) + r"\s*\("
            if not re.search(declaration, target, re.M):
                raise ValueError(f"Missing game method {target_file}.{method}")
            targets.append({"file": target_file, "method": method})
        scripts[file_guid(path)] = {
            "kind": mapping["kind"], "source": f"{FRAMEWORK}/{filename}",
            "sourceSha256": sha(path), "sourceMembers": mapping["sourceMembers"], "targets": targets}

    scenes = []
    for name in ("Test_A", "Test_B", "Test_C"):
        relative = f"{FRAMEWORK}/Scenes/{name}.unity"
        path = root / relative
        exported_path = GAME / "Levels" / f"{name}.json"
        exported = json.loads(exported_path.read_text(encoding="utf-8"))
        objects = {obj["id"]: obj for obj in exported["objects"]}
        docs = parts(read(path))
        owners = {i: body for i, (kind, body) in docs.items() if kind == 1}
        transforms = {}
        for kind, body in docs.values():
            if kind == 4:
                transforms[ref(field(body, "m_GameObject", "{fileID: 0}"))] = body
        entries, counts = [], {}
        for kind, body in docs.values():
            if kind != 114:
                continue
            script = guid(field(body, "m_Script"))
            if script not in scripts:
                raise ValueError(f"{name} has an unmapped direct behaviour {script}")
            owner_id = ref(field(body, "m_GameObject"))
            if owner_id not in owners:
                raise ValueError(f"{name} has an unresolved direct behaviour owner")
            owner = owners[owner_id]
            active = field(owner, "m_IsActive", "1") == "1" and field(body, "m_Enabled", "1") == "1"
            info = scripts[script]
            role = info["kind"]
            entry = {"object": string(field(owner, "m_Name")), "gameObjectFileId": owner_id,
                     "kind": role, "source": info["source"], "activeAndEnabled": active}
            if active:
                transform = transforms.get(owner_id)
                if transform is None or ref(field(transform, "m_Father")) != 0:
                    raise ValueError(f"{name} has an unsupported behaviour hierarchy")
                counts[role] = counts.get(role, 0) + 1
                if role == "runtime":
                    if field(body, "levelId") != exported["id"]:
                        raise ValueError(f"{name} level ID differs")
                elif role == "spawn":
                    point = field(body, "pointId")
                    entry["pointId"] = point
                    if point != "start":
                        raise ValueError(f"{name} start point ID changed")
                    for unity_field, target_field, keys in (
                        ("m_LocalPosition", "spawnPosition", "xyz"),
                        ("m_LocalRotation", "spawnRotation", "xyzw")):
                        actual = vector(field(transform, unity_field), keys)
                        if any(not math.isclose(actual[k], exported[target_field][k], abs_tol=1e-6) for k in keys):
                            raise ValueError(f"{name} start transform differs")
                else:
                    entity = zlib.crc32(f"{name}:{owner_id}".encode()) or 1
                    obj = objects.get(entity)
                    if not obj or obj["role"] != role or not (obj.get("collider") or {}).get("sensor"):
                        raise ValueError(f"{name} {role} trigger is missing from the export")
                    entry["exportedEntityId"] = entity
                    if role == "checkpoint":
                        checkpoint = field(body, "checkpointId")
                        entry["checkpointId"] = checkpoint
                        if obj["properties"].get("checkpointId") != checkpoint:
                            raise ValueError(f"{name} checkpoint ID differs")
            entries.append(entry)
        if counts.get("runtime") != 1 or counts.get("spawn") != 1 or counts.get("finish") != 1:
            raise ValueError(f"{name} has unexpected active behaviour counts: {counts}")
        scenes.append({"source": relative, "sourceSha256": sha(path), "levelId": exported["id"],
                       "exportSha256": sha(exported_path), "activeCounts": counts,
                       "behaviours": sorted(entries, key=lambda e: (e["kind"], e["gameObjectFileId"]))})
    return {"formatVersion": 1, "scope": "direct saved scene behaviours and exported trigger mapping",
            "runtimeVerified": False, "scripts": {v["source"]: {k: x for k, x in v.items() if k != "source"}
                                                   for v in scripts.values()},
            "scenes": scenes, "limitations": [
                "The player prefab is handled by scene-scope-audit.json.",
                "Runtime creation, reflection, event order and Unity physics are not verified."]}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    report = audit(args.unity_root.resolve())
    text = json.dumps(report, ensure_ascii=False, indent=2) + "\n"
    output = GAME / "Content/scene-behaviour-audit.json"
    if args.check:
        if not output.exists() or output.read_text(encoding="utf-8") != text:
            raise SystemExit("Scene behaviour audit differs")
    else:
        output.write_text(text, encoding="utf-8", newline="\n")
    for scene in report["scenes"]:
        print(scene["levelId"], scene["activeCounts"])


if __name__ == "__main__":
    main()
