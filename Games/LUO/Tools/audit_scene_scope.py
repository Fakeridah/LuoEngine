"""Audit saved scene roles and player movement mode without launching Unity.

The output describes serialized references only. Dynamic scene loads and
runtime changes still require separate verification. Python 3.10+.
"""
import argparse
import collections
import json
import pathlib
import re

from export_unity import field, file_guid, guid, parts, read, ref, sha

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--check", action="store_true")
args = parser.parse_args()
root = args.unity_root.resolve()
output = pathlib.Path(__file__).resolve().parents[1] / "Content/scene-scope-audit.json"

roles = {
    "Assets/Ridah/GameFramework/Scenes/Bootstrap.unity": "bootstrap",
    "Assets/Ridah/GameFramework/Scenes/MainMenu.unity": "menu",
    **{f"Assets/Ridah/GameFramework/Scenes/Test_{c}.unity": "catalog-level" for c in "ABC"},
    "Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity": "render-test",
    "Assets/Ridah/GameFramework/UI/Menu/Art/MenuBackground.unity": "conditional-menu-background",
}
build_path = root / "ProjectSettings/EditorBuildSettings.asset"
catalog_path = root / "Assets/Ridah/GameFramework/Resources/LuoGameCatalog.asset"
player_path = root / "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab"
runtime_path = root / "Assets/Ridah/RidahPlayer/Movement/GokzRuntime.cs"
menu_path = root / "Assets/Ridah/GameFramework/LuoMainMenuRuntime.cs"
player_guid = file_guid(player_path)
runtime_guid = file_guid(runtime_path)
enum_source = read(runtime_path)
if not re.search(r"enum GokzMode\s*\{[^}]*\bSimpleKz\s*=\s*1\s*,", enum_source):
    raise SystemExit("GokzMode.SimpleKz value changed")

player_docs = parts(read(player_path))
runtimes = [(i, b) for i, (kind, b) in player_docs.items()
            if kind == 114 and guid(field(b, "m_Script", "")) == runtime_guid]
if len(runtimes) != 1:
    raise SystemExit("Expected one GokzRuntime in Player.prefab")
runtime_id, runtime = runtimes[0]
owner_id = ref(field(runtime, "m_GameObject"))
owner = player_docs.get(owner_id)
if not owner or owner[0] != 1:
    raise SystemExit("Missing GokzRuntime GameObject")
# Player.prefab adds the runtime to a stripped GameObject from RidahFPS.
base_path = root / "Assets/Ridah/RidahPlayer/RidahFPS.prefab"
base_guid = file_guid(base_path)
base_docs = parts(read(base_path))
owner_body = owner[1]
source_owner = field(owner_body, "m_CorrespondingSourceObject")
if guid(source_owner) != base_guid or ref(source_owner) not in base_docs:
    raise SystemExit("Unexpected inherited runtime GameObject")
base_owner = base_docs[ref(source_owner)]
if base_owner[0] != 1 or field(base_owner[1], "m_IsActive") != "1":
    raise SystemExit("Inherited runtime GameObject is disabled")
base_transforms = [b for kind, b in base_docs.values()
                   if kind == 4 and ref(field(b, "m_GameObject", "")) == ref(source_owner)]
if len(base_transforms) != 1 or ref(field(base_transforms[0], "m_Father")) != 0:
    raise SystemExit("Inherited runtime has an unverified parent")
nested_id = ref(field(owner_body, "m_PrefabInstance"))
nested = player_docs.get(nested_id)
if not nested or nested[0] != 1001:
    raise SystemExit("Missing inherited runtime prefab instance")
for target, prop, value in re.findall(
        r"- target: (\{[^\r\n]+\})\r?\n\s+propertyPath: ([^\r\n]+)\r?\n\s+value: ([^\r\n]*)",
        nested[1]):
    if guid(target) == base_guid and ref(target) == ref(source_owner):
        if prop == "m_IsActive" and value.strip() != "1":
            raise SystemExit("Inherited runtime GameObject is disabled by Player")
if field(runtime, "m_Enabled") != "1":
    raise SystemExit("GokzRuntime is disabled in Player.prefab")
parent = re.search(r"m_TransformParent: (\{[^\r\n]+\})", nested[1])
if not parent or ref(parent.group(1)) not in player_docs:
    raise SystemExit("Missing inherited runtime parent")
parent_transform = player_docs[ref(parent.group(1))]
if parent_transform[0] != 4 or ref(field(parent_transform[1], "m_Father")) != 0:
    raise SystemExit("Player has an unverified parent")
parent_owner_id = ref(field(parent_transform[1], "m_GameObject"))
parent_owner = player_docs.get(parent_owner_id)
if not parent_owner or field(parent_owner[1], "m_IsActive") != "1":
    raise SystemExit("Player parent GameObject is disabled")
mode = field(runtime, "mode")
if mode != "1":
    raise SystemExit("Player mode changed, update game mapping and tests")

catalog = read(catalog_path)
catalog_paths = set(re.findall(r"^[ \t]*scenePath:[ \t]*(Assets/[^\r\n]+)", catalog, re.M))
expected_catalog = {p for p, role in roles.items() if role == "catalog-level"}
if catalog_paths != expected_catalog:
    raise SystemExit("Catalog scene set changed: " + repr(sorted(catalog_paths ^ expected_catalog)))
if "Assets/Ridah/GameFramework/UI/Menu/Art/MenuBackground.unity" not in read(menu_path):
    raise SystemExit("Menu background reference changed")

entries = re.findall(r"^  - enabled: ([01])\r?\n\s+path: ([^\r\n]+)\r?\n\s+guid: ([0-9a-f]{32})",
                     read(build_path), re.M)
if not entries:
    raise SystemExit("No build scenes found")
enabled = {p for on, p, _ in entries if on == "1"}
if enabled != set(roles):
    raise SystemExit("Enabled scene set changed: " + repr(sorted(enabled ^ set(roles))))

scenes = []
for on, path, expected_guid in entries:
    file = root / path
    entry = {"path": path, "enabled": on == "1", "role": roles.get(path, "disabled"),
             "catalogReferenced": path in catalog_paths, "savedFileExists": file.is_file()}
    if on == "1":
        if not file.is_file():
            raise SystemExit("Missing scene: " + path)
        actual_guid = file_guid(file)
        entry["buildSettingsGuid"] = expected_guid
        entry["pathMetaGuid"] = actual_guid
        entry["guidMatchesPath"] = actual_guid == expected_guid
        if actual_guid != expected_guid and path != "Assets/Ridah/GameFramework/UI/Menu/Art/MenuBackground.unity":
            raise SystemExit("Unexpected build scene GUID mismatch: " + path)
        docs = parts(read(file))
        counts = collections.Counter(kind for kind, _ in docs.values())
        entry["sha256"] = sha(file)
        entry["serializedComponents"] = {
            "cameras": counts[20], "meshRenderers": counts[23],
            "boxColliders": counts[65], "behaviours": counts[114],
            "prefabInstances": counts[1001],
        }
        if path in catalog_paths:
            instances = [b for kind, b in docs.values()
                         if kind == 1001 and guid(field(b, "m_SourcePrefab", "")) == player_guid]
            if len(instances) != 1:
                raise SystemExit("Expected one Player instance: " + path)
            instance = instances[0]
            for key in ("m_RemovedComponents", "m_RemovedGameObjects"):
                if not re.search(r"^\s*" + key + r": \[\]\s*$", instance, re.M):
                    raise SystemExit("Player structure override: " + path + " " + key)
            if re.search(r"propertyPath:\s*mode\s*$", instance, re.M):
                raise SystemExit("Player mode override: " + path)
            # Check enable/active overrides targeted at the runtime or its owner.
            modifications = re.findall(
                r"- target: (\{[^\r\n]+\})\r?\n\s+propertyPath: ([^\r\n]+)\r?\n\s+value: ([^\r\n]*)",
                instance)
            for target, prop, value in modifications:
                if guid(target) == player_guid and ref(target) in (runtime_id, owner_id, parent_owner_id):
                    if prop in ("m_Enabled", "m_IsActive") and value.strip() != "1":
                        raise SystemExit("Player runtime disabled: " + path)
            entry["playerMode"] = "SimpleKz"
            entry["playerModeEvidence"] = "active saved component, no scene mode override"
    scenes.append(entry)

report = {
    "formatVersion": 1,
    "evidence": "saved-scene-and-prefab-references",
    "runtimeVerified": False,
    "buildSettingsSha256": sha(build_path),
    "catalogSha256": sha(catalog_path),
    "playerPrefabSha256": sha(player_path),
    "basePlayerPrefabSha256": sha(base_path),
    "runtimeSourceSha256": sha(runtime_path),
    "menuSourceSha256": sha(menu_path),
    "scenes": scenes,
    "notes": [
        "Render-test is enabled in build settings and has no catalog reference.",
        "Menu background is a conditional load in LuoMainMenuRuntime; its build-settings GUID currently differs from its path meta GUID. See menu-audit.json.",
        "Component counts are serialized direct entries, excluding nested prefab contents.",
        "Runtime overrides, dynamic loads and scene behavior require separate verification.",
    ],
}
result = json.dumps(report, ensure_ascii=False, indent=2) + "\n"
if args.check:
    if not output.exists() or output.read_text(encoding="utf-8") != result:
        raise SystemExit("Scene scope audit is out of date")
else:
    output.write_text(result, encoding="utf-8")
for scene in scenes:
    if scene.get("guidMatchesPath") is False:
        print("WARNING build GUID differs from path meta: " + scene["path"])
print(f"Audited {len(scenes)} build entries, {len(catalog_paths)} catalog levels, "
      "and saved SimpleKz player mode. Runtime verification remains pending.")
