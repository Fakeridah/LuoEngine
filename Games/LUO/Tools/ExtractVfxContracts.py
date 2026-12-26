#!/usr/bin/env python3
"""Extract reviewable data from Unity Visual Effect Graph YAML assets.

This parser records serialized values and references without trying to compile
or reinterpret the VFX Graph. It reads the Unity project and writes contract
sidecars, supported PNG textures, and data-driven runtime assets to LuoEngine.
"""

from __future__ import annotations

import argparse
import ast
import binascii
import hashlib
import json
import math
import re
import shutil
import struct
import zlib
from pathlib import Path
from typing import Any


DOC = re.compile(r"^--- !u!(\d+) &([0-9]+)\s*$", re.MULTILINE)
GUID = re.compile(r"\bguid[\"']?\s*:\s*[\"']?([0-9a-fA-F]{32})\b")
ASSET_REF = re.compile(
    r"\{\s*fileID:\s*(-?\d+)\s*,\s*guid:\s*([0-9a-fA-F]{32})\s*,\s*type:\s*(-?\d+)\s*\}"
)


def decode_serialized(raw: str) -> Any:
    value = raw.strip()
    if not value:
        return None
    if value.startswith("'") and value.endswith("'"):
        try:
            value = ast.literal_eval(value)
        except (SyntaxError, ValueError):
            value = value[1:-1].replace("''", "'")
    elif value.startswith('"') and value.endswith('"'):
        try:
            value = ast.literal_eval(value)
        except (SyntaxError, ValueError):
            value = value[1:-1]
    try:
        return json.loads(value)
    except (json.JSONDecodeError, TypeError):
        pass
    if value in {"true", "false"}:
        return value == "true"
    if value in {"null", "None"}:
        return None
    try:
        number = float(value)
        return int(number) if number.is_integer() else number
    except ValueError:
        return value


def parse_parameters(text: str) -> list[dict[str, Any]]:
    start = re.search(r"^  m_ParameterInfo:[ \t]*$", text, re.MULTILINE)
    if not start:
        return []
    end = re.search(r"^  m_(?:GraphVersion|ResourceVersion|SubgraphDependencies):", text[start.end():], re.MULTILINE)
    block_end = start.end() + end.start() if end else len(text)
    lines = text[start.end():block_end].splitlines()
    parameters: list[dict[str, Any]] = []
    current: dict[str, Any] | None = None
    for line in lines:
        entry = re.match(r"^  - name:[ \t]*(.*)$", line)
        if entry:
            if current is not None:
                parameters.append(current)
            current = {"name": decode_serialized(entry.group(1)), "value": None}
            continue
        if current is None:
            continue
        field = re.match(r"^    (path|sheetType|realType):[ \t]*(.*)$", line)
        if field:
            current[field.group(1)] = decode_serialized(field.group(2))
            continue
        serialized = re.match(r"^[ \t]+m_SerializableObject:[ \t]*(.*)$", line)
        if serialized:
            current["rawValue"] = serialized.group(1)
            current["value"] = decode_serialized(serialized.group(1))
    if current is not None:
        parameters.append(current)
    return parameters


def parse_nodes(text: str) -> list[dict[str, Any]]:
    markers = list(DOC.finditer(text))
    nodes: list[dict[str, Any]] = []
    for index, marker in enumerate(markers):
        end = markers[index + 1].start() if index + 1 < len(markers) else len(text)
        block = text[marker.end():end]
        name = re.search(r"^  m_Name:[ \t]*(.*)$", block, re.MULTILINE)
        script = re.search(r"^  m_Script:\s*\{[^\n]*guid:\s*([0-9a-fA-F]{32})", block, re.MULTILINE)
        label = re.search(r"^  m_Label:[ \t]*(.*)$", block, re.MULTILINE)
        owner = re.search(r"\bm_Owner:\s*\{fileID:\s*(-?\d+)", block)
        property_block = re.search(r"^  m_Property:[ \t]*\n((?:^    .*\n?)*)", block, re.MULTILINE)
        property_name = re.search(r"^    name:[ \t]*(.*)$", property_block.group(1), re.MULTILINE) if property_block else None
        serialized_values = []
        for line_number, line in enumerate(block.splitlines(), 1):
            raw = re.search(r"m_SerializableObject:\s*(.*)$", line)
            if raw:
                serialized_values.append({"line": line_number, "raw": raw.group(1),
                                          "value": decode_serialized(raw.group(1))})
        nodes.append({
            "typeId": int(marker.group(1)),
            "fileId": int(marker.group(2)),
            "name": decode_serialized(name.group(1)) if name else None,
            "scriptGuid": script.group(1).lower() if script else None,
            "label": decode_serialized(label.group(1)) if label else None,
            "ownerFileId": int(owner.group(1)) if owner else None,
            "property": decode_serialized(property_name.group(1)) if property_name else None,
            "serializedValues": serialized_values,
        })
    by_id = {node["fileId"]: node for node in nodes}
    for node in nodes:
        owner = by_id.get(node.get("ownerFileId"))
        if owner:
            node["ownerName"] = owner["name"]
            node["ownerScriptGuid"] = owner["scriptGuid"]
    return nodes


def guid_index(unity_root: Path) -> dict[str, str]:
    result: dict[str, str] = {}
    assets = unity_root / "Assets"
    for meta in assets.rglob("*.meta"):
        try:
            text = meta.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        match = re.search(r"^guid:\s*([0-9a-fA-F]{32})\s*$", text, re.MULTILINE)
        if match:
            result[match.group(1).lower()] = meta.with_suffix("").relative_to(unity_root).as_posix()
    return result


def extract_asset(path: Path, unity_root: Path, asset_paths: dict[str, str]) -> dict[str, Any]:
    text = path.read_text(encoding="utf-8", errors="replace")
    references = []
    seen = set()
    for match in ASSET_REF.finditer(text):
        file_id, guid, asset_type = int(match.group(1)), match.group(2).lower(), int(match.group(3))
        key = (file_id, guid, asset_type)
        if key in seen:
            continue
        seen.add(key)
        references.append({"fileId": file_id, "guid": guid, "type": asset_type,
                           "path": asset_paths.get(guid)})
    all_guids = sorted(set(g.lower() for g in GUID.findall(text)))
    for guid in all_guids:
        if not any(ref["guid"] == guid for ref in references):
            references.append({"fileId": None, "guid": guid, "type": None, "path": asset_paths.get(guid)})
    relative = path.relative_to(unity_root).as_posix()
    return {
        "format": "luo.unity-vfx-contract.v1",
        "name": path.stem,
        "source": relative,
        "sourceSha256": hashlib.sha256(text.encode("utf-8")).hexdigest(),
        "graphVersion": int((re.search(r"^  m_GraphVersion:[ \t]*(\d+)", text, re.MULTILINE) or [None, None])[1])
            if re.search(r"^  m_GraphVersion:[ \t]*(\d+)", text, re.MULTILINE) else None,
        "parameters": parse_parameters(text),
        "nodes": parse_nodes(text),
        "assetReferences": references,
        "assetGuids": all_guids,
        "features": {
            "softParticles": bool(re.search(r"useSoftParticle:\s*1", text)),
            "hasTrailTerms": bool(re.search(r"trail|ribbon", text, re.IGNORECASE)),
            "hasMeshOutput": bool(re.search(r"VFXStaticMeshOutput|VFXDataMesh", text)),
            "hasTextureReferences": bool(re.search(r"m_SerializableObject:.*(?:Texture|guid)", text)),
            "hasShaderGraphReferences": bool(re.search(r"shadergraph|ShaderGraph", text, re.IGNORECASE)),
        },
    }


def json_safe(value: Any) -> Any:
    """Keep contract snapshots strict JSON while retaining non-finite tangent labels."""
    if isinstance(value, float) and not math.isfinite(value):
        return "Infinity" if value > 0 else "-Infinity"
    if isinstance(value, dict):
        return {str(key): json_safe(item) for key, item in value.items()}
    if isinstance(value, list):
        return [json_safe(item) for item in value]
    return value


def parameter_map(contract: dict[str, Any]) -> dict[str, Any]:
    return {str(item.get("name")): item.get("value") for item in contract.get("parameters", [])}


def property_values(contract: dict[str, Any], *names: str) -> list[Any]:
    wanted = {name.casefold() for name in names}
    values: list[Any] = []
    for node in contract.get("nodes", []):
        prop = node.get("property")
        if not isinstance(prop, str) or prop.casefold() not in wanted:
            continue
        values.extend(item.get("value") for item in node.get("serializedValues", [])
                      if item.get("value") is not None)
    return values


def pick_property(contract: dict[str, Any], *names: str, kind: str | None = None) -> Any:
    for value in property_values(contract, *names):
        if kind == "gradient" and isinstance(value, dict) and "colorKeys" in value:
            return value
        if kind == "curve" and isinstance(value, dict) and "frames" in value:
            return value
        if kind is None:
            return value
    return None


def curve_keys(raw: Any, fallback: list[dict[str, float]]) -> list[dict[str, float]]:
    if not isinstance(raw, dict) or not isinstance(raw.get("frames"), list):
        return fallback
    frames = [frame for frame in raw["frames"] if isinstance(frame, dict) and
              isinstance(frame.get("time"), (int, float)) and isinstance(frame.get("value"), (int, float))]
    if len(frames) < 2:
        return fallback
    low, high = float(frames[0]["time"]), float(frames[-1]["time"])
    span = high-low
    if span <= 0:
        return fallback
    result: list[dict[str, float]] = []
    for frame in frames:
        time = max(0.0, min(1.0, (float(frame["time"])-low)/span))
        key = {"time": time, "value": float(frame["value"])}
        if result and time <= result[-1]["time"]:
            result[-1] = key
        else:
            result.append(key)
    return result if len(result) >= 2 else fallback


def gradient_keys(raw: Any, fallback_color: dict[str, float] | None = None) -> tuple[list[dict[str, Any]], list[dict[str, float]]]:
    if not isinstance(raw, dict):
        color = fallback_color or {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0}
        return ([{"time": 0.0, "color": color}], [{"time": 0.0, "alpha": color["w"]}])
    colors = []
    for item in raw.get("colorKeys", []):
        color = item.get("color", {})
        if not isinstance(color, dict):
            continue
        colors.append({"time": float(item.get("time", 0)), "color": {
            "x": float(color.get("r", 1)), "y": float(color.get("g", 1)),
            "z": float(color.get("b", 1)), "w": float(color.get("a", 1))}})
    alphas = [{"time": float(item.get("time", 0)), "alpha": float(item.get("alpha", 1))}
              for item in raw.get("alphaKeys", []) if isinstance(item, dict)]
    if not colors:
        colors = [{"time": 0.0, "color": fallback_color or {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0}}]
    if not alphas:
        alphas = [{"time": item["time"], "alpha": item["color"]["w"]} for item in colors]
    return colors, alphas


def vector(value: Any, default: tuple[float, float, float]) -> dict[str, float]:
    if isinstance(value, dict) and isinstance(value.get("vector"), dict):
        value = value["vector"]
    if not isinstance(value, dict):
        return {"x": default[0], "y": default[1], "z": default[2]}
    return {"x": float(value.get("x", default[0])), "y": float(value.get("y", default[1])),
            "z": float(value.get("z", default[2]))}


def tga_rgba(path: Path) -> tuple[int, int, bytes]:
    data = path.read_bytes()
    if len(data) < 18:
        raise ValueError(f"Truncated TGA: {path}")
    id_length, cmap_type, image_type = data[0], data[1], data[2]
    cmap_length, cmap_depth = struct.unpack_from("<HH", data, 5)
    width, height, depth, descriptor = struct.unpack_from("<HHBB", data, 12)
    if cmap_type or image_type not in (2, 10) or depth not in (24, 32) or width < 1 or height < 1:
        raise ValueError(f"Unsupported TGA encoding: {path}")
    pixel_start = 18 + id_length + (cmap_length * ((cmap_depth + 7) // 8) if cmap_type else 0)
    pixel_size = depth // 8
    pixels: list[bytes] = []
    if image_type == 2:
        expected = width * height * pixel_size
        if len(data) < pixel_start + expected:
            raise ValueError(f"Truncated TGA pixel data: {path}")
        pixels = [data[index:index + pixel_size] for index in range(pixel_start, pixel_start + expected, pixel_size)]
    else:
        index = pixel_start
        total = width * height
        while len(pixels) < total:
            packet = data[index]
            index += 1
            count = (packet & 0x7f) + 1
            if packet & 0x80:
                pixel = data[index:index + pixel_size]
                index += pixel_size
                pixels.extend([pixel] * count)
            else:
                end = index + count * pixel_size
                pixels.extend(data[offset:offset + pixel_size] for offset in range(index, end, pixel_size))
                index = end
            if index > len(data) or len(pixels) > total:
                raise ValueError(f"Invalid TGA RLE packets: {path}")
    top_origin = bool(descriptor & 0x20)
    right_origin = bool(descriptor & 0x10)
    has_alpha = depth == 32 and (descriptor & 0x0f) > 0
    output = bytearray(width * height * 4)
    for raw_index, pixel in enumerate(pixels):
        raw_y, raw_x = divmod(raw_index, width)
        x = width - 1 - raw_x if right_origin else raw_x
        y = raw_y if top_origin else height - 1 - raw_y
        target = (y * width + x) * 4
        output[target:target + 4] = bytes((pixel[2], pixel[1], pixel[0], pixel[3] if has_alpha else 255))
    return width, height, bytes(output)


def png_chunk(kind: bytes, payload: bytes) -> bytes:
    body = kind + payload
    return struct.pack(">I", len(payload)) + body + struct.pack(">I", binascii.crc32(body) & 0xffffffff)


def write_png(path: Path, width: int, height: int, rgba: bytes) -> None:
    rows = b"".join(b"\0" + rgba[y * width * 4:(y + 1) * width * 4] for y in range(height))
    data = b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    data += png_chunk(b"IDAT", zlib.compress(rows, 9)) + png_chunk(b"IEND", b"")
    path.write_bytes(data)


def resolve_texture_references(contract: dict[str, Any], unity_root: Path, vfx_root: Path) -> None:
    texture_dir = vfx_root / "Textures"
    for reference in contract.get("assetReferences", []):
        relative = reference.get("path")
        if not relative:
            continue
        source = unity_root / Path(relative)
        suffix = source.suffix.lower()
        if suffix not in {".png", ".tga", ".tif", ".tiff", ".psd"}:
            continue
        target = texture_dir / f"{source.stem}.png"
        if suffix == ".png" and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
        elif suffix == ".tga" and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            write_png(target, *tga_rgba(source))
        # TIFF/PSD conversion is supplied by an available image tool, if present.
        if target.is_file():
            reference["runtimePath"] = f"Content/Vfx/Textures/{target.name}"
        elif suffix in {".tif", ".tiff", ".psd"}:
            reference["conversionNote"] = "No built-in converter is available for this format; source GUID/path remains in the contract."


def contract_texture(contract: dict[str, Any], contains: str, fallback: str | None = None) -> str | None:
    for reference in contract.get("assetReferences", []):
        source_path = reference.get("path")
        runtime_path = reference.get("runtimePath")
        if source_path and runtime_path and contains.casefold() in Path(source_path).name.casefold():
            return str(runtime_path)
    return fallback


def make_emitter(name: str, *, rate: float = 0, duration: float = 1, lifetime: tuple[float, float] = (1, 1),
                 size: tuple[float, float] = (0.1, 0.1), color: dict[str, float] | None = None,
                 color_gradient: Any = None, size_curve: Any = None, input_name: str = "Rate",
                 loop: bool = True, max_particles: int = 1024, shape: str = "Point",
                 extents: tuple[float, float, float] = (0, 0, 0), texture: str | None = None,
                 blend: str = "Additive", notes: list[str] | None = None) -> dict[str, Any]:
    default_color = color or {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0}
    colors, alphas = gradient_keys(color_gradient, default_color)
    return {"name": name, "input": input_name, "durationSeconds": duration, "loop": loop,
        "ratePerSecond": rate, "maxParticles": max_particles, "seed": 1,
        "lifetimeSeconds": {"min": lifetime[0], "max": lifetime[1]},
        "speed": {"min": 0, "max": 1}, "initialVelocity": {"x": 0, "y": 0, "z": 1},
        "startSize": {"x": size[0], "y": size[1]}, "startColor": default_color,
        "sizeOverLife": curve_keys(size_curve, [{"time": 0, "value": 1}, {"time": 1, "value": 1}]),
        "colorOverLife": colors, "alphaOverLife": alphas,
        "shape": shape, "shapeExtents": {"x": extents[0], "y": extents[1], "z": extents[2]},
        "texture": texture, "blend": blend}


def runtime_asset(contract: dict[str, Any]) -> dict[str, Any]:
    name = str(contract["name"])
    profile = "MagnetWave-1" if name == "MagnetWave 1" else name
    params = parameter_map(contract)
    notes: list[str] = []
    emitter: dict[str, Any]
    parameters: list[dict[str, Any]] = []
    if profile == "Sparks":
        burst = params.get("Burst Count Min/Max", {"x": 10, "y": 320})
        duration = params.get("Loop Duration Min/Max", {"x": 0.2, "y": 1})
        life = params.get("Lifetime Min/Max", {"x": 0.5, "y": 2})
        size = params.get("Size Min/Max", {"x": 0.01, "y": 0.04})
        emitter = make_emitter("Sparks", rate=float(params.get("Spawn Rate", 10)), duration=float(duration["y"]),
            lifetime=(float(life["x"]), float(life["y"])), size=(float(size["x"]), float(size["x"])),
            color_gradient=params.get("Sparkle Fire Gradient"), input_name="Rate", max_particles=4096,
            shape="Sphere", extents=(0.04, 0.04, 0.04), texture="Content/Vfx/Sparkle.png")
        emitter["durationRangeSeconds"] = {"min": float(duration["x"]), "max": float(duration["y"])}
        emitter["startSizeRange"] = {"min": float(size["x"]), "max": float(size["y"])}
        emitter["bursts"] = [{"timeSeconds": 0, "count": 0, "minCount": int(burst["x"]), "maxCount": int(burst["y"])}]
        emitter["gravity"] = vector(params.get("Gravity Vector"), (0, -9.81, 0))
        emitter["velocityDivergenceRadians"] = float(params.get("Initial Velocity Divergence", 1.5))
        emitter["drag"] = float(params.get("Drag", 0.1))
        emitter["turbulenceIntensity"] = float(params.get("Turbulence Intensity", 0.02))
        emitter["initialVelocity"] = vector(params.get("vector"), (-10, 5, 0))
        notes += ["Unity Fire and Color Over Life gradients are both retained in sourceParameters; the runtime maps the HDR Fire Gradient to the single GPU particle color LUT.",
                  "Unity Sparkle Texture GUID has no matching .meta under Assets; desktop uses the existing Sparkle.png fallback."]
    elif profile in {"WhiteGlow", "BlackGlow", "Trails"}:
        rate = float(next((v for v in property_values(contract, "Rate") if isinstance(v, (int, float))), 15.92))
        life = float(next((v for v in property_values(contract, "_Lifetime", "Lifetime") if isinstance(v, (int, float))), 1))
        size_curve = pick_property(contract, "Size", kind="curve")
        start = {"x": 1.0, "y": 1.0, "z": 1.0, "w": 0.0} if name != "BlackGlow" else {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0}
        if name == "Trails":
            start = {"x": 0.0, "y": 0.6842541694641113, "z": 1.0, "w": 0.0}
        emitter = make_emitter(name, rate=rate, lifetime=(life, life), size=(1.0, 1.0),
            color=start, size_curve=size_curve, input_name="Trail" if name == "Trails" else "Rate",
            max_particles=2048, texture="Content/Vfx/Textures/White.png")
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0))
        if name == "Trails":
            emitter["useSpeedRange"] = False
            emitter["useLifetimeRange"] = False
            emitter["space"] = "World"
            emitter["trailLifetimeSeconds"] = life
            emitter["trailWidth"] = 0.086730957
            emitter["lineSubdivisions"] = 8
            notes.append("The ribbon consumes AddTrailPoint history; Unity's AlwaysVisible.shadergraph material is retained as a source reference, not ported.")
        elif name == "BlackGlow":
            notes.append("Rate, lifetime, and size curve are mapped; BlackGlow.shadergraph alpha-power shading is retained in the contract only.")
        else:
            notes.append("Rate, lifetime, size curve, and soft-particle distance are mapped; Unity's output material is not pixel-matched.")
    elif profile in {"MagnetWave", "MagnetWave-1"}:
        rate = float(next((v for v in property_values(contract, "Rate") if isinstance(v, (int, float))), 20 if profile == "MagnetWave" else 10))
        color = pick_property(contract, "Color", "gradient", kind="gradient")
        curve = pick_property(contract, "Size", kind="curve")
        emitter = make_emitter("Wave", rate=rate, lifetime=(0.5, 0.5), size=(0.6, 0.6),
            color_gradient=color, size_curve=curve, max_particles=1024, shape="Circle",
            extents=(0.5, 0.5, 0), texture=contract_texture(contract, "shockwave.tif", "Content/Vfx/Shockwave.png"))
        emitter["initialVelocity"] = vector(pick_property(contract, "Velocity"), (0, 1, 0))
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0))
        parameters = [{"name": "EmissionRate", "emitter": "Wave", "target": "RatePerSecond",
                       "default": rate, "min": 0, "max": rate}]
        notes.append("The original shockwave.tif is converted to Content/Vfx/Textures/shockwave.png; output shading still needs in-game visual comparison.")
    elif profile == "Portal":
        emitter = make_emitter("PortalMesh", rate=0, duration=3600, lifetime=(3600, 3600), size=(2, 2),
            input_name="Rate", loop=False, max_particles=1, shape="Point", blend="Alpha")
        emitter["output"] = "Mesh"
        emitter["bursts"] = [{"timeSeconds": 0, "count": 1}]
        notes += ["Unity StaticMeshOutput and the built-in sphere are approximated by the current procedural cube particle output.",
                  "PortalDistortion.shadergraph is not ported; Perlin.png is copied into Content/Vfx/Textures but is not sampled by the current particle shader."]
    elif profile == "PointerDance":
        gradient = params.get("HeadGradient")
        emitter = make_emitter("Head", rate=10, lifetime=(0.7, 0.7), size=(1.0, 1.0),
            color_gradient=gradient, max_particles=2048, shape="Box", extents=(0.333, 0.9, 0.333),
            blend="Additive", texture="Content/Vfx/Textures/White.png")
        emitter["initialVelocity"] = vector(params.get("StartVelocity"), (0, 1, 0))
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0))
        notes += ["The serialized graph has VFXQuadOutput, not VFXStaticMeshOutput; HeadGradient HDR values are mapped without clamping.",
                  "The second 200/sec spawner, linked trail feedback, and TrailGradient are retained in the contract but not driven as a full Unity graph.",
                  "The Unity texture GUID is unresolved in Assets/**/*.meta; desktop uses the built-in white texture fallback."]
    else:
        count = {"BiggerCloud": 128, "Cloud": 32, "CyberLine": 256, "Galaxy": 749, "MainCloud": 32}.get(profile, 32)
        color_gradient = params.get("New Gradient") or params.get("Cloud Colors") or params.get("GridColor")
        if profile == "BiggerCloud":
            emitter = make_emitter("Cloud", duration=1, lifetime=(4, 12), size=(0.1, 0.1),
                color_gradient=color_gradient, max_particles=1024, shape="Sphere", extents=(12, 3, 12),
                texture=contract_texture(contract, "WispySmoke03b_8x8.tga"))
        elif profile == "Cloud":
            emitter = make_emitter("Cloud", rate=23.1, lifetime=(0.5, 2), size=(0.5, 0.5),
                color_gradient=color_gradient, max_particles=2048, shape="Box", extents=(2, 1, 1.5),
                texture=contract_texture(contract, "WispySmoke01_8x8.tga"))
        elif profile == "CyberLine":
            c = params.get("GridColor", {})
            color = {"x": float(c.get("r", 1)), "y": float(c.get("g", 0)), "z": float(c.get("b", 0.32368)), "w": float(c.get("a", 0))}
            emitter = make_emitter("Grid", duration=1, lifetime=(1, 1), size=(0.04, 0.04), color=color,
                max_particles=1024, shape="Box", extents=(20, 20, 20), blend="Additive")
        elif profile == "Galaxy":
            emitter = make_emitter("Galaxy", duration=1, lifetime=(0.5, 2), size=(0.004, 0.004),
                color_gradient=pick_property(contract, "Color", kind="gradient"), max_particles=2048,
                shape="Sphere", extents=(0.86, 0.86, 0.86), blend="Additive",
                texture=contract_texture(contract, "DotCircle.tga"))
        else:
            emitter = make_emitter("MainCloud", rate=23.1, lifetime=(0.5, 2), size=(0.5, 0.5),
                color_gradient=params.get("New Gradient"), max_particles=2048, shape="Box", extents=(2, 1, 1.5))
        if name in {"BiggerCloud", "CyberLine", "Galaxy"}:
            emitter["bursts"] = [{"timeSeconds": 0, "count": count}]
        notes.append("This content asset is a procedural particle approximation; VFX graph blocks, flipbook/3D textures, and ShaderGraph material behavior remain in the serialized contract.")
    asset_name = "MagnetWave1" if profile == "MagnetWave-1" else profile
    contract_file = re.sub(r"[^A-Za-z0-9._-]+", "-", name).strip("-") or "Vfx"
    return {"name": asset_name, "maxInstances": 1, "sourceContract": f"Contracts/{contract_file}.contract.json",
            "sourceParameters": contract.get("parameters", []), "compatibilityNotes": notes,
            "emitters": [emitter], "parameters": parameters, "events": []}


def write_runtime_asset(contract: dict[str, Any], output_dir: Path) -> Path:
    asset = runtime_asset(contract)
    path = output_dir / f"{asset['name']}.json"
    path.write_text(json.dumps(json_safe(asset), ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    return path


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--runtime-output-dir", type=Path)
    args = parser.parse_args()
    unity_root = args.unity_root.resolve()
    vfx_root = unity_root / "Assets" / "Ridah"
    paths = sorted(vfx_root.rglob("*.vfx"))
    if not paths:
        raise SystemExit(f"No .vfx files found under {vfx_root}")
    index = guid_index(unity_root)
    args.output_dir.mkdir(parents=True, exist_ok=True)
    runtime_dir = args.runtime_output_dir.resolve() if args.runtime_output_dir else args.output_dir.resolve().parent
    runtime_dir.mkdir(parents=True, exist_ok=True)
    texture_dir = runtime_dir / "Textures"
    texture_dir.mkdir(parents=True, exist_ok=True)
    white_texture = texture_dir / "White.png"
    if not white_texture.exists():
        write_png(white_texture, 1, 1, bytes((255, 255, 255, 255)))
    names: dict[str, int] = {}
    contracts: list[dict[str, Any]] = []
    for source in paths:
        contract = extract_asset(source, unity_root, index)
        resolve_texture_references(contract, unity_root, runtime_dir)
        contracts.append(contract)
        base = re.sub(r"[^A-Za-z0-9._-]+", "-", source.stem).strip("-") or "Vfx"
        names[base] = names.get(base, 0) + 1
        suffix = f"-{names[base]}" if names[base] > 1 else ""
        output = args.output_dir / f"{base}{suffix}.contract.json"
        output.write_text(json.dumps(json_safe(contract), ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
        runtime = write_runtime_asset(contract, runtime_dir)
        print(f"{source.relative_to(unity_root).as_posix()} -> {output.name} ({len(contract['parameters'])} parameters, {len(contract['nodes'])} nodes)")
        print(f"  runtime -> {runtime.name}")
    print(f"Extracted {len(paths)} VFX contracts and runtime assets.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
