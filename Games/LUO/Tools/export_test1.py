"""Export the enabled Test1 rendering diagnostic from saved Unity scene data.

The diagnostic remains separate from the playable catalog. The export includes
source metadata and assets needed by the renderer bridge. It does not establish
runtime parity with Unity.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import sys

sys.dont_write_bytecode = True
import export_unity as unity

SCENE = Path("Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity")
DIRECTORY = SCENE.parent


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def mul(a, b):
    x, y, z, w = a
    X, Y, Z, W = b
    return (w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X,
            w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z)


def rotate(q, v):
    x, y, z, w = q
    return mul(mul(q, (*v, 0)), (-x, -y, -z, w))[:3]


def values(block, key, keys="xyz"):
    v = unity.vector(unity.field(block, key), keys)
    return tuple(v[k] for k in keys)


def mapping(v, keys="xyz"):
    return dict(zip(keys, v))


def build(root: Path):
    folder = root / DIRECTORY
    scene = root / SCENE
    docs = unity.parts(unity.read(scene))
    objects = {i: b for i, (t, b) in docs.items() if t == 1}
    groups = {i: [] for i in objects}
    transforms = {}
    for i, (kind, block) in docs.items():
        if kind not in (4, 20, 23, 33, 64, 108, 114, 224, 328):
            continue
        owner = unity.ref(unity.field(block, "m_GameObject", "{fileID: 0}"))
        if owner not in groups:
            continue
        groups[owner].append((kind, block))
        if kind in (4, 224):
            transforms[i] = (owner, block)

    def world(tid, seen=()):
        if tid in seen or tid not in transforms:
            raise ValueError("Invalid transform hierarchy")
        owner, t = transforms[tid]
        p = values(t, "m_LocalPosition")
        q = values(t, "m_LocalRotation", "xyzw")
        norm = math.sqrt(sum(x*x for x in q))
        if norm == 0:
            raise ValueError("Invalid rotation")
        q = tuple(x / norm for x in q)
        s = values(t, "m_LocalScale")
        active = unity.field(objects[owner], "m_IsActive", "1") == "1"
        parent = unity.ref(unity.field(t, "m_Father", "{fileID: 0}"))
        if parent:
            pp, pq, ps, pa = world(parent, (*seen, tid))
            if not active or not pa:
                return p, q, s, False
            if max(ps) - min(ps) > 1e-5 and sum(abs(q[i]) for i in range(3)) > 1e-5:
                raise ValueError("Rotated child of nonuniform scale needs a matrix")
            p = tuple(a+b for a, b in zip(pp, rotate(pq, tuple(a*b for a, b in zip(p, ps)))))
            q = mul(pq, q)
            s = tuple(a*b for a, b in zip(s, ps))
            active = active and pa
        return p, q, s, active

    files = {}
    for meta in folder.glob("*.meta"):
        g = unity.guid(unity.read(meta)[:200])
        if g:
            files[g] = Path(str(meta)[:-5])
    copied = {}

    def asset(g):
        if g not in files or not files[g].is_file():
            raise ValueError("Missing Test1 asset " + g)
        source = files[g]
        name = g + source.suffix.lower()
        data = source.read_bytes()
        copied[name] = data
        return {"path": name, "sha256": digest(data), "source": source.relative_to(root).as_posix()}

    def texture_asset(g):
        result = asset(g)
        meta = unity.read(Path(str(files[g]) + ".meta"))
        level = re.search(r"^\s*aniso:\s*(\d+)\s*$", meta, re.M)
        if "TextureImporter:" not in meta or level is None or not 0 <= int(level[1]) <= 16:
            raise ValueError("Missing or invalid texture anisotropy: " + g)
        result["anisotropy"] = max(1, int(level[1]))
        return result

    def material(g):
        if g not in files:
            raise ValueError("Missing Test1 material " + g)
        path = files[g]
        text = unity.read(path)
        name = unity.field(text, "m_Name")
        if name not in ("New Material 1", "Distort", "glitch"):
            raise ValueError("Unexpected active Test1 material " + name)
        textures = {}
        for m in re.finditer(r"^\s*- (_\w+):\s*\r?\n\s+m_Texture:\s*([^\r\n]+)"
                             r"\r?\n\s+m_Scale:\s*([^\r\n]+)\r?\n\s+m_Offset:\s*([^\r\n]+)", text, re.M):
            key, reference, scale, offset = m.groups()
            tex = unity.guid(reference)
            if tex:
                textures[key] = {"asset": texture_asset(tex), "scale": unity.vector(scale, "xy"),
                                 "offset": unity.vector(offset, "xy")}
        def scalar(key, default):
            m = re.search(r"^\s*- " + re.escape(key) + r":\s*([-+.\dEe]+)", text, re.M)
            return float(m[1]) if m else default
        def color(key, default):
            m = re.search(r"^\s*- " + re.escape(key) + r":\s*([^\r\n]+)", text, re.M)
            c = unity.vector(m[1], "rgba") if m else default
            return {**{k: unity.srgb_to_linear(c[k]) for k in "rgb"}, "a": c["a"]}
        white = dict.fromkeys("rgba", 1.0)
        base = color("_BaseColor", color("_Color", white))
        emission = color("_EmissionColor", {**dict.fromkeys("rgb", 0.0), "a": 1.0})
        return {"name": name, "source": path.relative_to(root).as_posix(),
                "sha256": digest(path.read_bytes()), "textures": textures,
                "baseColorLinear": base, "emissionLinear": emission,
                "metallic": scalar("_Metallic", 0), "smoothness": scalar("_Smoothness", .5),
                "transparent": scalar("_Surface", 0) == 1, "alphaClip": scalar("_AlphaClip", 0) == 1,
                "doubleSided": scalar("_Cull", 2) == 0, "alphaCutoff": scalar("_Cutoff", .5)}

    planes = []
    camera = light = video = text_record = None
    for owner, components in sorted(groups.items()):
        tr = next(((i, b) for i, (t, b) in transforms.items() if i in docs and t == owner), None)
        if tr is None:
            continue
        pos, rot, scale, active = world(tr[0])
        if not active:
            continue
        name = unity.field(objects[owner], "m_Name")
        enabled = lambda b: unity.field(b, "m_Enabled", "1") == "1"
        for kind, block in components:
            if kind == 20 and enabled(block):
                if camera or unity.field(block, "orthographic") != "1":
                    raise ValueError("Expected one orthographic camera")
                camera_id = next(i for i, (kind, b) in docs.items() if kind == 20 and b == block)
                camera = {"sourceId": camera_id, "position": mapping(pos), "rotation": mapping(rot, "xyzw"),
                          "orthographicSize": float(unity.field(block, "orthographic size")),
                          "near": float(unity.field(block, "near clip plane")),
                          "far": float(unity.field(block, "far clip plane")),
                          "clearColor": unity.vector(unity.field(block, "m_BackGroundColor"), "rgba")}
            elif kind == 108 and enabled(block):
                color = unity.vector(unity.field(block, "m_Color"), "rgba")
                light = {"direction": mapping(rotate(rot, (0, 0, 1))),
                         "colorLinear": {k: unity.srgb_to_linear(color[k]) for k in "rgb"},
                         "intensity": float(unity.field(block, "m_Intensity"))}
            elif kind == 328 and enabled(block):
                video = {"asset": asset(unity.guid(unity.field(block, "m_VideoClip"))),
                         "playOnAwake": unity.field(block, "m_PlayOnAwake") == "1",
                         "loop": unity.field(block, "m_Looping") == "1",
                         "aspectRatioMode": int(unity.field(block, "m_AspectRatio")),
                         "timeUpdateMode": int(unity.field(block, "m_TimeUpdateMode")),
                         "audioOutputMode": int(unity.field(block, "m_AudioOutputMode")),
                         "renderMode": int(unity.field(block, "m_RenderMode")),
                         "targetCamera": unity.ref(unity.field(block, "m_TargetCamera")),
                         "targetCameraAlpha": float(unity.field(block, "m_TargetCameraAlpha")),
                         "playbackSpeed": float(unity.field(block, "m_PlaybackSpeed"))}
            elif kind == 114 and enabled(block) and re.search(r"^  m_text:", block, re.M):
                text_record = {"text": unity.string(unity.field(block, "m_text")),
                               "position": mapping(pos), "rotation": mapping(rot, "xyzw"),
                               "scale": mapping(scale), "fontSize": float(unity.field(block, "m_fontSize"))}
            elif kind == 23 and enabled(block):
                mesh = next((b for t, b in components if t == 33), None)
                if mesh is None:
                    # TextMeshPro generates its mesh at runtime.
                    continue
                if unity.ref(unity.field(mesh, "m_Mesh")) != 10209:
                    raise ValueError("Unexpected active Test1 mesh " + name)
                m = re.search(r"^  m_Materials:\s*\r?\n  - ([^\r\n]+)", block, re.M)
                mat = material(unity.guid(m[1]) if m else "")
                effect = {"Distort": "Distort", "glitch": "Glitch"}.get(mat["name"])
                planes.append({"sourceId": owner, "name": name, "position": mapping(pos),
                               "rotation": mapping(rot, "xyzw"), "scale": mapping(scale),
                               "castsShadows": unity.field(block, "m_CastShadows", "1") != "0",
                               "mesh": "plane", "material": mat, "surfaceEffect": effect})
    if not camera or not light or not video or not text_record or len(planes) != 3:
        raise ValueError("Test1 active component layout changed")
    result = {"formatVersion": 1, "source": SCENE.as_posix(), "sourceSha256": digest(scene.read_bytes()),
              "camera": camera, "light": light, "video": video, "planes": sorted(planes, key=lambda p: p["sourceId"]),
              "text": text_record}
    ambient = unity.vector(unity.field(docs[2][1], "m_AmbientSkyColor"), "rgba")
    def rgba(v):
        return dict(zip("xyzw", (v[k] for k in "rgba")))
    level_objects = []
    for plane in result["planes"]:
        mat = plane["material"]
        textures = mat["textures"]
        main = textures.get("_BaseMap") or textures.get("_MainTex")
        base = mat["baseColorLinear"]
        emission = mat["emissionLinear"]
        material = {"baseColor": rgba(base), "emission": {k: emission[c] for k, c in zip("xyz", "rgb")},
                    "metallic": mat["metallic"], "smoothness": mat["smoothness"],
                    "transparent": mat["transparent"], "alphaClip": mat["alphaClip"],
                    "doubleSided": mat["doubleSided"], "alphaCutoff": mat["alphaCutoff"],
                    "baseTexture": "Diagnostics/Test1/" + main["asset"]["path"] if main else ""}
        props = {"castsMainShadow": str(plane["castsShadows"]).lower()}
        if plane["surfaceEffect"]:
            props["surfaceEffect"] = plane["surfaceEffect"]
        level_objects.append({"id": plane["sourceId"], "name": plane["name"], "position": plane["position"],
                              "rotation": plane["rotation"], "scale": plane["scale"], "mesh": plane["mesh"],
                              "material": material, "visible": True, "properties": props})
    level = {"id": "diagnostic.test1", "name": "Test1", "spawnPosition": camera["position"],
             "spawnRotation": camera["rotation"], "ambient": {k: ambient[c] for k, c in zip("xyz", "rgb")},
             "lightDirection": light["direction"], "lightColor": {k: light["colorLinear"][c] for k, c in zip("xyz", "rgb")},
             "lightIntensity": light["intensity"], "clearColor": rgba(camera["clearColor"]),
             "textureAnisotropy": {"Diagnostics/Test1/" + t["asset"]["path"]: t["asset"]["anisotropy"]
                 for plane in planes for t in plane["material"]["textures"].values()},
             "objects": level_objects}
    def encode(value):
        return (json.dumps(value, indent=2, ensure_ascii=False, sort_keys=True) + "\n").encode("utf-8")
    return encode(result), encode(level), copied


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--unity-root", required=True, type=Path)
    p.add_argument("--output", type=Path, default=Path(__file__).resolve().parents[1] / "Diagnostics/Test1")
    p.add_argument("--check", action="store_true")
    args = p.parse_args()
    manifest, level, assets = build(args.unity_root.resolve())
    expected = {"scene.json": manifest, "level.json": level, **assets}
    for name, data in expected.items():
        path = args.output / name
        if args.check:
            if not path.is_file() or path.read_bytes() != data:
                raise SystemExit("Mismatch: " + str(path))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    print(f"Test1 diagnostic {'verified' if args.check else 'exported'}: {len(assets)} assets")


if __name__ == "__main__":
    main()
