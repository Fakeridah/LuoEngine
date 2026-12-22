"""Export the pinned first scene's world geometry and player spawn."""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import zlib
from pathlib import Path

import export_unity as unity

GAME = Path(__file__).resolve().parents[1]
ROOT = GAME.parents[1]
REFERENCE = ROOT / "Tests/FirstLevelAudit/reference.json"
URP_LIT_SOURCE = GAME / "Content/first-level-urp-lit-source.json"
URP_LIT_SOURCE_SHA256 = "1fe95b8ebadd5c9d740ad87e7cc9ab4544407d50e81c76892b5e410d736ff411"
GROUND_SOURCE = GAME / "Content/first-level-ground-color.json"
GROUND_SOURCE_SHA256 = "8e08f8cc7311ad83e07f559c8257dc30852353133f331fae37fc0dce089709c0"
SCALARS_SOURCE = GAME / "Content/first-level-material-scalars.json"
SCALARS_SOURCE_SHA256 = "36ebadc7e3cfea484d14af3b7cb5b28c7568a119cad5cc2f1ea497a475198086"
SURFACES_SOURCE = GAME / "Content/first-level-surface-maps.json"
SURFACES_SOURCE_SHA256 = "e32a60f682d89f431c86357a2cde4cd8394d928390af9e7291f2a7486bae2433"
LEVEL_ID = "luo.first-level"


def ground_base_color(sample: dict, scene_sha: str, name: str, material_guid: str, material_file_id: int) -> dict:
    """Use the editor's linear sample only for its pinned scene renderer."""
    if (sample["version"] != 1 or sample["sceneSha256"] != scene_sha.lower() or
            name not in sample["sharedObjectNames"] or sample["sourceMaterialGuid"] != material_guid or
            sample["sourceMaterialLocalId"] != material_file_id or
            sample["shader"] != "Universal Render Pipeline/Lit"):
        raise ValueError("The sampled first-level ground binding changed.")
    srgb = [sample["baseColorSrgb"][c] for c in "rgba"]
    linear = [sample["baseColorLinear"][c] for c in "rgba"]
    if not all(math.isfinite(c) and 0 <= c <= 1 for c in srgb + linear):
        raise ValueError("Invalid ground color sample.")
    expected = [unity.srgb_to_linear(c) for c in srgb[:3]] + [srgb[3]]
    if any(abs(a-b) > 2e-6 for a, b in zip(expected, linear)):
        raise ValueError("Ground color sample has inconsistent color spaces.")
    return dict(zip("xyzw", linear))


def static_material_scalars(scene_sha: str) -> dict:
    sample = json.loads(SCALARS_SOURCE.read_text(encoding="utf-8-sig"))
    canonical = json.dumps(sample, sort_keys=True, separators=(",", ":")).encode("utf-8")
    if (hashlib.sha256(canonical).hexdigest() != SCALARS_SOURCE_SHA256 or
            sample["version"] != 1 or sample["sceneSha256"] != scene_sha.lower()):
        raise ValueError("The pinned static material sample changed.")
    objects = {item["name"]: item for item in sample["objects"]}
    if len(objects) != len(sample["objects"]):
        raise ValueError("Duplicate static material sample.")
    return objects


def static_material(sample: dict, item: dict) -> dict:
    if sample["shader"] != "GLTFUtility/URP/Standard (Metallic)" or not sample["textureProperties"]:
        raise ValueError("Unexpected static material shader or texture slots.")
    for field in ("position", "scale"):
        if any(abs(sample[field][axis] - item[field][axis]) >= .0001 for axis in "xyz"):
            raise ValueError("Static material object transform changed: " + item["name"])
    color = [sample["baseColorLinear"][c] for c in "rgba"]
    values = [*color, sample["metallic"], sample["smoothness"]]
    if not all(math.isfinite(v) and 0 <= v <= 1 for v in values):
        raise ValueError("Invalid static material scalar.")
    return {"baseColor": dict(zip("xyzw", color)), "metallic": values[4], "smoothness": values[5]}


def static_surface_maps(scene_sha: str, samples: dict) -> dict:
    """Validate the pinned, converted static scene textures before binding them."""
    record = json.loads(SURFACES_SOURCE.read_text(encoding="utf-8-sig"))
    canonical = json.dumps(record, sort_keys=True, separators=(",", ":")).encode("utf-8")
    if (hashlib.sha256(canonical).hexdigest() != SURFACES_SOURCE_SHA256 or
            record["version"] != 1 or record["sceneSha256"] != scene_sha.lower() or
            record["scalarSourceSha256"] != SCALARS_SOURCE_SHA256 or
            set(record["surfaces"]) != set(samples)):
        raise ValueError("The pinned static surface maps changed.")
    assets = record["assets"]
    used = set()
    for name, surface in record["surfaces"].items():
        sample = samples[name]
        if (surface["family"] != "GLTF-Standard" or surface["metallic"] != sample["metallic"] or
                abs(1 - surface["roughness"] - sample["smoothness"]) > 1e-6 or
                surface["normalScale"] != 1):
            raise ValueError("Static surface parameters changed: " + name)
        for key in ("baseMap", "normalMap", "metalMap", "occlusionMap"):
            path = surface[key]
            if not path:
                continue
            if not path.startswith("Content/FirstLevelSurfaces/") or path not in assets:
                raise ValueError("Invalid static surface texture: " + path)
            used.add(path)
    if used != set(assets):
        raise ValueError("Unexpected static surface texture set.")
    for path, expected in assets.items():
        if unity.sha(GAME / path).lower() != expected:
            raise ValueError("Static surface texture changed: " + path)
    return record["surfaces"]


def mapped_static_material(sample: dict, item: dict, surface: dict) -> dict:
    material = static_material(sample, item)
    material.update(
        smoothness=1 if surface["metalMap"] else 1 - surface["roughness"],
        normalStrength=1,
        baseTexture=surface["baseMap"], normalTexture=surface["normalMap"],
        metalSmoothTexture=surface["metalMap"], occlusionTexture=surface["occlusionMap"])
    return material


def export(root: Path) -> tuple[dict, dict]:
    reference = json.loads(REFERENCE.read_text(encoding="utf-8-sig"))
    scene = root / reference["scene"]["path"]
    if unity.sha(scene).upper() != reference["scene"]["sha256"]:
        raise ValueError("The first scene changed. Refresh its independent reference first.")
    if unity.sha(root / reference["prefab"]["path"]).upper() != reference["prefab"]["sha256"]:
        raise ValueError("The player prefab changed. Refresh its independent reference first.")
    urp_lit = json.loads(URP_LIT_SOURCE.read_text(encoding="utf-8-sig"))
    canonical = json.dumps(urp_lit, sort_keys=True, separators=(",", ":")).encode("utf-8")
    if hashlib.sha256(canonical).hexdigest() != URP_LIT_SOURCE_SHA256:
        raise ValueError("The pinned URP material source record changed.")
    ground = json.loads(GROUND_SOURCE.read_text(encoding="utf-8-sig"))
    canonical = json.dumps(ground, sort_keys=True, separators=(",", ":")).encode("utf-8")
    if hashlib.sha256(canonical).hexdigest() != GROUND_SOURCE_SHA256:
        raise ValueError("The pinned ground color sample changed.")
    if (urp_lit["sceneSha256"].upper() != reference["scene"]["sha256"] or
            urp_lit["localId"] != 2100000 or any(urp_lit["textureFileIds"].values()) or
            urp_lit["serializedFloats"]["_Surface"] != 0):
        raise ValueError("The pinned URP material needs explicit mapping.")
    if reference["player"]["mode"] != 2:
        raise ValueError("The first scene player movement mode needs an explicit mapping.")

    docs = unity.parts(unity.read(scene))
    names = {ident: unity.string(unity.field(block, "m_Name"))
             for ident, (kind, block) in docs.items() if kind == 1}
    renderers = {}
    light = None
    ambient = None
    skybox = None
    for kind, block in docs.values():
        if kind == 23:
            owner = unity.ref(unity.field(block, "m_GameObject"))
            material = re.search(r"^  m_Materials:\s*\r?\n  - ([^\r\n]+)", block, re.M)
            renderers[names[owner]] = (unity.guid(material[1]), unity.ref(material[1])) if material else ("", 0)
        elif kind == 108:
            light = block
        elif kind == 104:
            ambient = unity.vector(unity.field(block, "m_AmbientSkyColor"), "rgba")
            sky = unity.field(block, "m_SkyboxMaterial")
            skybox = {"fileId": unity.ref(sky), "guid": unity.guid(sky),
                      "ambientMode": int(unity.field(block, "m_AmbientMode")),
                      "sunFileId": unity.ref(unity.field(block, "m_Sun"))}
    if light is None or ambient is None or skybox is None:
        raise ValueError("Missing first-scene lighting")
    if skybox["fileId"] != 10304 or skybox["guid"] != "0000000000000000f000000000000000" or skybox["ambientMode"] != 0:
        raise ValueError("The first-scene sky or ambient mode needs an explicit mapping.")
    skybox.update(sample="Content/UnityProcedural.hdr",
                  sampleSha256=unity.sha(GAME / "Content/UnityProcedural.hdr"),
                  status="Shared Test_A capture. First-scene sky and ambient probe are approximate.")

    static_samples = static_material_scalars(reference["scene"]["sha256"])
    static_maps = static_surface_maps(reference["scene"]["sha256"], static_samples)
    used_static_samples = set()

    if sum(value == (urp_lit["guid"], urp_lit["localId"]) for value in renderers.values()) != urp_lit["referenceCount"]:
        raise ValueError("The URP material reference count changed.")
    ground_binding = (ground["sourceMaterialGuid"], ground["sourceMaterialLocalId"])
    if (renderers.get(ground["objectName"]) != ground_binding or
            {name for name, binding in renderers.items() if binding == ground_binding} != set(ground["sharedObjectNames"])):
        raise ValueError("The sampled ground material references changed.")
    objects, missing, used, resolved_packages, sampled = [], set(), set(), {}, {}
    for item in reference["objects"]:
        name = item["name"]
        owner = next(ident for ident, value in names.items() if value == name)
        ident = zlib.crc32(f"0:{owner}".encode()) or 1
        if ident in used:
            raise ValueError("First-scene object ID collision")
        used.add(ident)
        material_id, material_file_id = renderers.get(name, ("", 0))
        if (material_id, material_file_id) == ground_binding:
            color = ground_base_color(ground, reference["scene"]["sha256"], name, material_id, material_file_id)
            material = {"baseColor": color, "smoothness": .5}
            material_status = "sampled-base-color"
            sampled[material_id] = {"sampleSha256": GROUND_SOURCE_SHA256,
                "baseColorEncoding": "Unity editor Color.linear sample",
                "pending": ["metallic", "smoothness", "emission", "additional maps"]}
        elif material_id == urp_lit["guid"] and material_file_id == urp_lit["localId"]:
            color = urp_lit["serializedColors"]["_BaseColor"]
            emission = urp_lit["serializedColors"]["_EmissionColor"]
            values = urp_lit["serializedFloats"]
            material = {"baseColor": dict(zip("xyzw", (*[unity.srgb_to_linear(c) for c in color[:3]], color[3]))),
                        "metallic": values["_Metallic"], "smoothness": values["_Smoothness"],
                        "emission": dict(zip("xyz", emission[:3]))}
            material_status = "resolved-urp-package"
            resolved_packages[material_id] = {key: urp_lit[key] for key in
                ("package", "lockedVersion", "material", "materialSha256", "materialMetaSha256")}
            resolved_packages[material_id]["baseColorEncoding"] = "sRGB decoded once to linear"
        elif name in static_samples:
            material = mapped_static_material(static_samples[name], item, static_maps[name])
            material_status = "converted-static-surface"
            used_static_samples.add(name)
        else:
            material = {"baseColor": {"x": .5, "y": .5, "z": .5, "w": 1}, "smoothness": .5}
            material_status = "unresolved-neutral"
            missing.add(material_id or "empty")
        collider = {"kind": item["collider"], "motion": "Static", "layer": item["layer"],
                    "sensor": item["sensor"]}
        if item["collider"] == "Box":
            collider.update(center=item["center"], halfExtents=item["halfExtents"])
        elif item["collider"] == "Mesh" and item["mesh"] == "plane":
            # Unity's built-in plane spans -5 to +5 on X and Z.
            collider.update(meshVertices=[{"x": x, "y": 0, "z": z}
                for x, z in [(-5, -5), (-5, 5), (5, 5), (5, -5)]],
                meshIndices=[0, 1, 2, 0, 2, 3])
        else:
            raise ValueError("Unsupported first-scene collider: " + name)
        objects.append({"id": ident, **{key: item[key] for key in
            ("name", "position", "rotation", "scale", "mesh", "layer", "tag", "visible")},
            "material": material, "collider": collider,
            "properties": {"sourceMaterialGuid": material_id, "materialStatus": material_status}})

    if used_static_samples != set(static_samples):
        raise ValueError("The sampled static object set changed.")

    direction = unity.forward(reference["lights"][0]["transform"]["rotation"])
    color = unity.vector(unity.field(light, "m_Color"), "rgba")
    player = reference["player"]
    level = {"id": LEVEL_ID, "name": "第一关", "spawnPosition": player["position"],
             "spawnRotation": player["rotation"], "ambient": {k: ambient[c] for k, c in zip("xyz", "rgb")},
             "lightDirection": direction, "lightColor": {k: unity.srgb_to_linear(color[c])
                 for k, c in zip("xyz", "rgb")}, "lightIntensity": float(unity.field(light, "m_Intensity")),
             "clearColor": {k: ambient[c] for k, c in zip("xyzw", "rgba")}, "objects": objects}
    report = {"scene": reference["scene"], "playerPrefab": reference["prefab"], "playerMode": player["mode"],
              "objects": len(objects), "unresolvedMaterialGuids": sorted(missing),
              "resolvedPackageMaterials": resolved_packages, "sampledSceneMaterials": sampled,
              "sampledStaticMaterialScalars": {"sampleSha256": SCALARS_SOURCE_SHA256,
                  "objects": sorted(used_static_samples), "pending": ["shader evaluation and visual parity"]},
              "convertedStaticSurfaces": {"sampleSha256": SURFACES_SOURCE_SHA256,
                  "objects": sorted(static_maps), "textureEncoding": "base sRGB, other maps linear",
                  "normalConvention": "native primitive UV with baked Y flip"}, "skybox": skybox,
              "scope": "Root world geometry, collision, directional light and player spawn. Player behavior uses the game module."}
    return level, report


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    level, report = export(args.unity_root.resolve())
    for path, data in [(GAME / "Levels/FirstLevel.json", level),
                       (GAME / "Content/first-level-export.json", report)]:
        output = json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
        if args.check:
            if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
                raise SystemExit("First-level export differs: " + str(path))
        else:
            path.write_text(output, encoding="utf-8", newline="\n")
    print("First-level geometry and spawn " + ("verified" if args.check else "exported"))


if __name__ == "__main__":
    main()
