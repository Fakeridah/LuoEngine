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
import copy
import hashlib
import json
import math
import re
import shutil
import struct
import subprocess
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

        def referenced_file_ids(field: str) -> list[int]:
            match = re.search(rf"^  {re.escape(field)}:[ \t]*(?:\n((?:^  - .*\n?)*)?)?", block, re.MULTILINE)
            if not match:
                return []
            return [int(value) for value in re.findall(r"fileID:\s*(-?\d+)", match.group(0))]

        fields = {}
        settings = {}
        for line in block.splitlines():
            setting = re.match(r"^  ([A-Za-z][A-Za-z0-9_]*):[ \t]*(.*?)\s*$", line)
            if setting and setting.group(2):
                value = decode_serialized(setting.group(2))
                fields[setting.group(1)] = value
                if not setting.group(1).startswith("m_"):
                    settings[setting.group(1)] = value

        flow_links = []
        for direction in ("Input", "Output"):
            flow = re.search(rf"^  m_{direction}FlowSlot:[ \t]*\n(?P<body>.*?)(?=^  [A-Za-z_][A-Za-z0-9_]*:|\Z)",
                             block, re.MULTILINE | re.DOTALL)
            if not flow:
                continue
            contexts = re.findall(r"context:\s*\{fileID:\s*(-?\d+)", flow.group("body"))
            indices = re.findall(r"slotIndex:\s*(\d+)", flow.group("body"))
            for index, context_id in enumerate(contexts):
                flow_links.append({"direction": direction.lower(), "contextFileId": int(context_id),
                                   "slotIndex": int(indices[index]) if index < len(indices) else 0})

        parent = re.search(r"^  m_Parent:\s*\{fileID:\s*(-?\d+)", block, re.MULTILINE)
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
            "parentFileId": int(parent.group(1)) if parent else None,
            "childFileIds": referenced_file_ids("m_Children"),
            "inputSlotFileIds": referenced_file_ids("m_InputSlots"),
            "outputSlotFileIds": referenced_file_ids("m_OutputSlots"),
            "linkedSlotFileIds": referenced_file_ids("m_LinkedSlots"),
            "flowLinks": flow_links,
            "settings": settings,
            "serializedFields": fields,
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
    roots = (unity_root / "Assets", unity_root / "Library" / "PackageCache")
    for root in roots:
        if not root.is_dir():
            continue
        for meta in root.rglob("*.meta"):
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
    nodes = parse_nodes(text)
    for node in nodes:
        script_guid = node.get("scriptGuid")
        if script_guid:
            node["scriptPath"] = asset_paths.get(script_guid)
    return {
        "format": "luo.unity-vfx-contract.v2",
        "name": path.stem,
        "source": relative,
        "sourceSha256": hashlib.sha256(text.encode("utf-8")).hexdigest(),
        "graphVersion": int((re.search(r"^  m_GraphVersion:[ \t]*(\d+)", text, re.MULTILINE) or [None, None])[1])
            if re.search(r"^  m_GraphVersion:[ \t]*(\d+)", text, re.MULTILINE) else None,
        "parameters": parse_parameters(text),
        "nodes": nodes,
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


def operator_input_value(contract: dict[str, Any], operator: dict[str, Any], name: str,
                         default: Any = None) -> Any:
    nodes = contract_node_map(contract)
    wanted = name.casefold()
    for slot_id in operator.get("inputSlotFileIds", []):
        slot = nodes.get(int(slot_id))
        if not slot or str(slot.get("property", "")).casefold() != wanted:
            continue
        value = next((item.get("value") for item in slot.get("serializedValues", [])
                      if item.get("value") is not None), None)
        return default if value is None else value
    return default


def pick_property(contract: dict[str, Any], *names: str, kind: str | None = None) -> Any:
    for value in property_values(contract, *names):
        if kind == "gradient" and isinstance(value, dict) and "colorKeys" in value:
            return value
        if kind == "curve" and isinstance(value, dict) and "frames" in value:
            return value
        if kind is None:
            return value
    return None


def set_attribute_range(contract: dict[str, Any], attribute: str) -> tuple[float, float] | None:
    nodes = contract.get("nodes", [])
    by_id = {int(node["fileId"]): node for node in nodes if isinstance(node.get("fileId"), int)}
    for block in nodes:
        settings = block.get("settings", {})
        if (not str(block.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") or
                str(settings.get("attribute", "")).casefold() != attribute.casefold() or
                settings.get("Random") != 2):
            continue
        values: dict[str, float] = {}
        for slot_id in block.get("inputSlotFileIds", []):
            slot = by_id.get(int(slot_id))
            if not slot or slot.get("linkedSlotFileIds"):
                continue
            slot_name = str(slot.get("property", "")).casefold()
            if slot_name not in {"a", "b"}:
                continue
            raw = next((item.get("value") for item in slot.get("serializedValues", [])
                        if isinstance(item.get("value"), (int, float))), None)
            if raw is not None:
                values[slot_name] = float(raw)
        if "a" in values and "b" in values:
            return values["a"], values["b"]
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


def absolute_curve_keys(raw: Any, fallback: list[dict[str, float]]) -> list[dict[str, float]]:
    if not isinstance(raw, dict) or not isinstance(raw.get("frames"), list):
        return fallback
    frames = [frame for frame in raw["frames"] if isinstance(frame, dict) and
              isinstance(frame.get("time"), (int, float)) and isinstance(frame.get("value"), (int, float))]
    if len(frames) < 2:
        return fallback
    return [{"time": float(frame["time"]), "value": float(frame["value"])} for frame in frames]


def sampled_curve_keys(raw: Any, samples: int = 16) -> list[dict[str, float]] | None:
    if not isinstance(raw, dict) or not isinstance(raw.get("frames"), list) or samples<2:
        return None
    frames = [frame for frame in raw["frames"] if isinstance(frame, dict) and
              isinstance(frame.get("time"), (int, float)) and isinstance(frame.get("value"), (int, float))]
    frames.sort(key=lambda frame: float(frame["time"]))
    if len(frames)<2:
        return None
    low, high = float(frames[0]["time"]), float(frames[-1]["time"])
    if not math.isfinite(low) or not math.isfinite(high) or high<=low:
        return None

    def evaluate(time: float) -> float:
        if time<=low:
            return float(frames[0]["value"])
        if time>=high:
            return float(frames[-1]["value"])
        for index in range(1,len(frames)):
            right=frames[index]
            left=frames[index-1]
            right_time,left_time=float(right["time"]),float(left["time"])
            if time>right_time:
                continue
            span=right_time-left_time
            if span<=0:
                return float(right["value"])
            t=(time-left_time)/span
            t2,t3=t*t,t*t*t
            out_tangent=float(left.get("outTangent",0))
            in_tangent=float(right.get("inTangent",0))
            return ((2*t3-3*t2+1)*float(left["value"])+(t3-2*t2+t)*span*out_tangent+
                    (-2*t3+3*t2)*float(right["value"])+(t3-t2)*span*in_tangent)
        return float(frames[-1]["value"])

    return [{"time":index/(samples-1),"value":evaluate(low+(high-low)*index/(samples-1))}
            for index in range(samples)]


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
    if isinstance(value, dict):
        for wrapper in ("vector", "direction", "position"):
            if isinstance(value.get(wrapper), dict):
                value = value[wrapper]
                break
    if not isinstance(value, dict):
        return {"x": default[0], "y": default[1], "z": default[2]}
    return {"x": float(value.get("x", default[0])), "y": float(value.get("y", default[1])),
            "z": float(value.get("z", default[2]))}


def contract_node_map(contract: dict[str, Any]) -> dict[int, dict[str, Any]]:
    return {int(node["fileId"]): node for node in contract.get("nodes", [])
            if isinstance(node.get("fileId"), int)}


def slot_value(contract: dict[str, Any], slot: dict[str, Any], parameters: dict[str, Any] | None = None) -> Any:
    value = next((item.get("value") for item in slot.get("serializedValues", [])
                  if item.get("value") is not None), None)
    if value is not None:
        return value
    if parameters is None:
        return None
    nodes = contract_node_map(contract)
    for linked_id in slot.get("linkedSlotFileIds", []):
        linked = nodes.get(int(linked_id))
        owner_id = linked.get("ownerFileId") if linked else None
        owner = nodes.get(owner_id) if isinstance(owner_id, int) else None
        exposed_name = owner.get("serializedFields", {}).get("m_ExposedName") if owner else None
        if isinstance(exposed_name, str) and exposed_name in parameters:
            return parameters[exposed_name]
    return None


def property_uses_vfx_total_time(contract: dict[str, Any], property_name: str) -> bool:
    nodes = contract_node_map(contract)
    wanted = property_name.casefold()
    for slot in nodes.values():
        if str(slot.get("property", "")).casefold() != wanted:
            continue
        for linked_id in slot.get("linkedSlotFileIds", []):
            linked = nodes.get(int(linked_id))
            output_slot_id = int(linked.get("fileId", -1)) if linked else -1
            source = next((node for node in contract.get("nodes", [])
                           if output_slot_id in node.get("outputSlotFileIds", [])), None)
            if not source or not str(source.get("scriptPath", "")).endswith(
                    "/Parameters/VFXDynamicBuiltInParameter.cs"):
                continue
            serialized = source.get("serializedFields", {})
            settings = source.get("settings", {})
            flags = settings.get("m_BuiltInParameters", serialized.get("m_BuiltInParameters", 0))
            try:
                # Unity VFXDynamicBuiltInParameter.BuiltInFlag.VfxTotalTime = 1 << 2.
                if int(flags) & (1 << 2):
                    return True
            except (TypeError, ValueError):
                continue
    return False


def input_slot(contract: dict[str, Any], node: dict[str, Any], name: str) -> dict[str, Any] | None:
    nodes = contract_node_map(contract)
    wanted = name.casefold()
    for slot_id in node.get("inputSlotFileIds", []):
        slot = nodes.get(int(slot_id))
        if slot and str(slot.get("property", "")).casefold() == wanted:
            return slot
    return None


def child_nodes(contract: dict[str, Any], parent: dict[str, Any]) -> list[dict[str, Any]]:
    parent_id = int(parent["fileId"])
    return [node for node in contract.get("nodes", []) if node.get("parentFileId") == parent_id]


def set_attribute_node(contract: dict[str, Any], parent: dict[str, Any], attribute: str) -> dict[str, Any] | None:
    wanted = attribute.casefold()
    return next((node for node in child_nodes(contract, parent)
                 if str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                 str(node.get("settings", {}).get("attribute", "")).casefold() == wanted), None)


def set_attribute_inputs(contract: dict[str, Any], block: dict[str, Any],
                         parameters: dict[str, Any]) -> dict[str, Any]:
    values: dict[str, Any] = {}
    for prop in ("A", "B", "Lifetime", "Size", "Position"):
        slot = input_slot(contract, block, prop)
        if slot:
            value = slot_value(contract, slot, parameters)
            if value is not None:
                values[prop] = value
    return values


def context_data_capacity(contract: dict[str, Any], context: dict[str, Any], fallback: int) -> int:
    data_ref = str(context.get("serializedFields", {}).get("m_Data", ""))
    match = re.search(r"fileID:\s*(-?\d+)", data_ref)
    if not match:
        return fallback
    data = contract_node_map(contract).get(int(match.group(1)))
    capacity = data.get("settings", {}).get("capacity") if data else None
    return int(capacity) if isinstance(capacity, (int, float)) and capacity > 0 else fallback


def connected_operator(contract: dict[str, Any], node: dict[str, Any], slot_name: str) -> dict[str, Any] | None:
    slot = input_slot(contract, node, slot_name)
    if not slot:
        return None
    nodes = contract_node_map(contract)
    for linked_id in slot.get("linkedSlotFileIds", []):
        linked = nodes.get(int(linked_id))
        owner_id = linked.get("ownerFileId") if linked else None
        if isinstance(owner_id, int) and owner_id in nodes:
            return nodes[owner_id]
    return None


def find_context(contract: dict[str, Any], script_suffix: str, label: str | None = None) -> dict[str, Any] | None:
    return next((node for node in contract.get("nodes", [])
                 if str(node.get("scriptPath", "")).endswith(script_suffix) and
                 (label is None or str(node.get("label", "")) == label)), None)


def output_contexts(contract: dict[str, Any], script_suffix: str | None = None) -> list[dict[str, Any]]:
    return [node for node in contract.get("nodes", [])
            if isinstance(node.get("settings", {}).get("blendMode"), int) and
            "Output" in str(node.get("scriptPath", "")).rsplit("/", 1)[-1] and
            (script_suffix is None or str(node.get("scriptPath", "")).endswith(script_suffix))]


def output_blend(context: dict[str, Any] | None, fallback: str = "Additive") -> str:
    value = (context or {}).get("settings", {}).get("blendMode")
    return {0: "Additive", 1: "Alpha", 2: "Premultiplied", 3: "Opaque"}.get(value, fallback)


def output_sorting(context: dict[str, Any] | None) -> dict[str, Any] | None:
    if context is None:
        return None
    settings = context.get("settings", {})
    blend = settings.get("blendMode", 1)
    activation = settings.get("sort", 0)
    mode = settings.get("sortMode", 0)
    if not all(isinstance(value, int) for value in (blend, activation, mode)):
        return None
    if activation not in (0, 1, 2) or mode not in range(4):
        return None
    enabled = activation == 2 or (activation == 0 and blend in (1, 2))
    return {
        "enabled": enabled,
        "mode": {0: "DistanceToCamera", 1: "YoungestInFront",
                 2: "CameraDepth", 3: "Custom"}[mode],
        "reversed": bool(settings.get("revertSorting", 0)),
        "ownOutput": bool(settings.get("needsOwnSort", 0)),
    }


def apply_output_sorting(target: dict[str, Any], context: dict[str, Any] | None) -> bool:
    sorting = output_sorting(context)
    if sorting is None:
        return False
    target["sorting"] = sorting
    return True


def apply_contract_output_sorting(emitter: dict[str, Any], additional_emitters: list[dict[str, Any]],
                                  outputs: list[dict[str, Any]]) -> bool:
    if not outputs:
        return False

    def normalize(value: Any) -> str:
        return re.sub(r"[^a-z0-9]", "", str(value).casefold())

    def matching_output(name: Any) -> dict[str, Any] | None:
        key = normalize(name)
        if not key:
            return None
        for output in outputs:
            label = normalize(output.get("label"))
            if label and (key in label or label in key):
                return output
        return None

    primary = matching_output(emitter.get("name")) or outputs[0]
    any_sorted = apply_output_sorting(emitter, primary) and bool(emitter["sorting"]["enabled"])
    for index, child in enumerate(additional_emitters):
        context = matching_output(child.get("name")) or outputs[min(index + 1, len(outputs) - 1)]
        if apply_output_sorting(child, context):
            any_sorted = any_sorted or bool(child["sorting"]["enabled"])

    extra_outputs = emitter.get("additionalOutputs", [])
    for index, child_output in enumerate(extra_outputs):
        context = matching_output(child_output.get("name")) or outputs[min(index + 1, len(outputs) - 1)]
        if apply_output_sorting(child_output, context):
            any_sorted = any_sorted or bool(child_output["sorting"]["enabled"])
    return any_sorted


def apply_output_orientation(contract: dict[str, Any], output: dict[str, Any] | None,
                             emitter: dict[str, Any], parameters: dict[str, Any]) -> None:
    if output is None:
        return
    orient = next((node for node in child_nodes(contract, output)
                   if str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/Orientation/Orient.cs")), None)
    if orient is None:
        return
    mode = int(orient.get("settings", {}).get("mode", 0))
    if mode == 0:
        return
    elif mode == 1:
        emitter["alignment"] = "CameraPosition"
    elif mode == 2:
        target_slot = input_slot(contract, orient, "Position")
        target = slot_value(contract, target_slot, parameters) if target_slot else None
        if target is None:
            emitter["alignment"] = "LookAtEmitterOrigin"
    elif mode == 4:
        axes = int(orient.get("settings", {}).get("axes", -1))
        axis_x_slot = input_slot(contract, orient, "AxisX")
        axis_y_slot = input_slot(contract, orient, "AxisY")
        axis_x = slot_value(contract, axis_x_slot, parameters) if axis_x_slot else None
        axis_y = slot_value(contract, axis_y_slot, parameters) if axis_y_slot else None
        if isinstance(axis_x, dict) and isinstance(axis_x.get("direction"), dict):
            axis_x = axis_x["direction"]
        if isinstance(axis_y, dict) and isinstance(axis_y.get("direction"), dict):
            axis_y = axis_y["direction"]
        if axes == 0 and vector(axis_x, (0, 0, 0)) == {"x": 1.0, "y": 0.0, "z": 0.0} and \
           vector(axis_y, (0, 0, 0)) == {"x": 0.0, "y": 1.0, "z": 0.0}:
            emitter["alignment"] = "Fixed"
    elif mode == 6:
        emitter["alignment"] = "Velocity"


def context_curve(contract: dict[str, Any], context: dict[str, Any], attribute: str) -> Any:
    _, value = context_attribute_curve(contract, context, attribute)
    return value


def context_attribute_curve(contract: dict[str, Any], context: dict[str, Any] | None,
                            attribute: str) -> tuple[dict[str, Any] | None, Any]:
    if context is None:
        return None, None
    wanted = attribute.casefold()
    for block in child_nodes(contract, context):
        if (str(block.get("scriptPath", "")).endswith("/Blocks/Implementations/Attribute/AttributeFromCurve.cs") and
                str(block.get("settings", {}).get("attribute", "")).casefold() == wanted):
            slot = input_slot(contract, block, attribute.capitalize())
            return block, slot_value(contract, slot, parameter_map(contract)) if slot else None
    return None, None


def attribute_curve_modes(block: dict[str, Any] | None) -> tuple[str, str, str]:
    settings = (block or {}).get("settings", {})
    compositions = {0: "Add", 1: "Overwrite", 2: "Multiply"}
    samples = {0: "OverLife", 1: "BySpeed", 2: "Random", 3: "RandomConstantPerParticle", 4: "Custom"}
    composition = compositions.get(settings.get("Composition"), "Multiply")
    alpha_composition = compositions.get(settings.get("AlphaComposition"), composition)
    sample_mode = samples.get(settings.get("SampleMode"), "OverLife")
    return composition, alpha_composition, sample_mode


def attribute_curve_speed_range(contract: dict[str, Any], block: dict[str, Any] | None) -> dict[str, float]:
    slot = input_slot(contract, block, "SpeedRange") if block else None
    value = slot_value(contract, slot, parameter_map(contract)) if slot else None
    minimum = float(value.get("x", 0)) if isinstance(value, dict) else 0.0
    inverse_span = float(value.get("y", 1)) if isinstance(value, dict) else 1.0
    maximum = minimum + (1.0 / inverse_span if inverse_span > 0 else 1.0)
    return {"min": minimum, "max": maximum}


def apply_attribute_curve(emitter: dict[str, Any], contract: dict[str, Any], block: dict[str, Any] | None,
                          attribute: str, raw: Any) -> None:
    if block is None:
        return
    composition, alpha_composition, sample_mode = attribute_curve_modes(block)
    settings = block.get("settings", {})
    if attribute.casefold() == "scale":
        # Unity's planar output multiplies the particle size by its scale attribute.
        # The default scale is one, so lower the composition into the size LUT.
        values = curve_keys(raw, [{"time": 0, "value": 0}, {"time": 1, "value": 0}])
        if composition == "Add":
            values = [{"time": key["time"], "value": 1.0 + key["value"]} for key in values]
        emitter["sizeOverLife"] = values
        emitter["sizeOverLifeComposition"] = "Multiply" if composition == "Add" else composition
        emitter["sizeOverLifeSampleMode"] = sample_mode
        if sample_mode == "BySpeed":
            emitter["curveSpeedRange"] = attribute_curve_speed_range(contract, block)
        elif sample_mode == "Custom":
            slot = input_slot(contract, block, "SampleTime")
            emitter["sizeOverLifeSampleTime"] = float(slot_value(contract, slot, parameter_map(contract)) or 0) if slot else 0.0
        return
    if attribute.casefold() == "size":
        emitter["sizeOverLife"] = curve_keys(raw, [{"time": 0, "value": 1}, {"time": 1, "value": 1}])
        emitter["sizeOverLifeComposition"] = composition
        emitter["sizeOverLifeSampleMode"] = sample_mode
        if sample_mode == "BySpeed":
            emitter["curveSpeedRange"] = attribute_curve_speed_range(contract, block)
        elif sample_mode == "Custom":
            slot = input_slot(contract, block, "SampleTime")
            emitter["sizeOverLifeSampleTime"] = float(slot_value(contract, slot, parameter_map(contract)) or 0) if slot else 0.0
        return
    if attribute.casefold() == "color":
        colors, alphas = gradient_keys(raw)
        color_mode = int(settings.get("ColorMode", 3))
        if not (color_mode & 1):
            colors = [{"time": key["time"], "color": {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0}}
                      for key in colors]
        if not (color_mode & 2):
            colors = [{"time": key["time"],
                       "color": {**key["color"], "w": 1.0}} for key in colors]
            alphas = []
            alpha_composition = "Multiply"
        emitter["colorOverLife"] = colors
        emitter["alphaOverLife"] = alphas
        emitter["colorOverLifeComposition"] = composition
        emitter["alphaOverLifeComposition"] = alpha_composition
        emitter["colorOverLifeSampleMode"] = sample_mode
        if sample_mode == "BySpeed":
            emitter["curveSpeedRange"] = attribute_curve_speed_range(contract, block)
        elif sample_mode == "Custom":
            slot = input_slot(contract, block, "SampleTime")
            emitter["colorOverLifeSampleTime"] = float(slot_value(contract, slot, parameter_map(contract)) or 0) if slot else 0.0


def context_gradient(contract: dict[str, Any], context: dict[str, Any]) -> Any:
    for block in child_nodes(contract, context):
        if str(block.get("scriptPath", "")).endswith("/Blocks/Implementations/Color/ColorOverLife.cs"):
            slot = input_slot(contract, block, "gradient")
            return slot_value(contract, slot, parameter_map(contract)) if slot else None
    return None


def context_set_attribute(contract: dict[str, Any], context: dict[str, Any], attribute: str) -> dict[str, Any] | None:
    return set_attribute_node(contract, context, attribute)


def tga_rgba(path: Path, alpha_source: int | None = None) -> tuple[int, int, bytes]:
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
    has_alpha = depth == 32 and (alpha_source != 0 if alpha_source is not None else (descriptor & 0x0f) > 0)
    output = bytearray(width * height * 4)
    for raw_index, pixel in enumerate(pixels):
        raw_y, raw_x = divmod(raw_index, width)
        x = width - 1 - raw_x if right_origin else raw_x
        y = raw_y if top_origin else height - 1 - raw_y
        target = (y * width + x) * 4
        red, green, blue = pixel[2], pixel[1], pixel[0]
        if alpha_source == 2:
            alpha = int(0.299 * red + 0.587 * green + 0.114 * blue + 0.5)
        else:
            alpha = pixel[3] if has_alpha else 255
        output[target:target + 4] = bytes((red, green, blue, alpha))
    return width, height, bytes(output)


def unity_texture_alpha_source(path: Path) -> int | None:
    meta = path.with_name(path.name + ".meta")
    if not meta.is_file():
        return None
    try:
        text = meta.read_text(encoding="utf-8", errors="replace")
    except OSError:
        return None
    match = re.search(r"^  (?:alphaSource|alphaUsage):\s*(\d+)\s*$", text, re.MULTILINE)
    if not match:
        return None
    # Unity TextureImporterAlphaSource: 0=None, 1=FromInput, 2=FromGrayScale.
    return int(match.group(1))


def png_chunk(kind: bytes, payload: bytes) -> bytes:
    body = kind + payload
    return struct.pack(">I", len(payload)) + body + struct.pack(">I", binascii.crc32(body) & 0xffffffff)


def write_png(path: Path, width: int, height: int, rgba: bytes) -> None:
    rows = b"".join(b"\0" + rgba[y * width * 4:(y + 1) * width * 4] for y in range(height))
    data = b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    data += png_chunk(b"IDAT", zlib.compress(rows, 9)) + png_chunk(b"IEND", b"")
    path.write_bytes(data)


def psd_rgba(path: Path) -> tuple[int, int, bytes]:
    """Decode the merged RGB/RGBA image from an 8-bit PSD (raw or PackBits)."""
    data = path.read_bytes()
    if len(data) < 30 or data[:4] != b"8BPS" or struct.unpack_from(">H", data, 4)[0] != 1:
        raise ValueError(f"Unsupported or truncated PSD header: {path}")
    channels, height, width, depth, mode = struct.unpack_from(">HIIHH", data, 12)
    if mode != 3 or depth != 8 or channels not in (3, 4) or width < 1 or height < 1:
        raise ValueError(f"Unsupported PSD composite format (mode={mode}, depth={depth}, channels={channels}): {path}")

    offset = 26
    for section in ("color mode", "image resources", "layer and mask"):
        if offset + 4 > len(data):
            raise ValueError(f"Truncated PSD {section} length: {path}")
        section_length = struct.unpack_from(">I", data, offset)[0]
        offset += 4 + section_length
        if offset > len(data):
            raise ValueError(f"Truncated PSD {section} data: {path}")
    if offset + 2 > len(data):
        raise ValueError(f"Missing PSD composite image: {path}")
    compression = struct.unpack_from(">H", data, offset)[0]
    offset += 2
    plane_size = width * height
    planes = [bytearray(plane_size) for _ in range(channels)]
    if compression == 0:
        if len(data) - offset < plane_size * channels:
            raise ValueError(f"Truncated raw PSD composite image: {path}")
        for channel in range(channels):
            planes[channel][:] = data[offset:offset + plane_size]
            offset += plane_size
    elif compression == 1:
        row_count = channels * height
        table_size = row_count * 2
        if len(data) - offset < table_size:
            raise ValueError(f"Truncated PSD PackBits row table: {path}")
        row_lengths = struct.unpack_from(f">{row_count}H", data, offset)
        offset += table_size
        for row_index, encoded_length in enumerate(row_lengths):
            end = offset + encoded_length
            if end > len(data):
                raise ValueError(f"Truncated PSD PackBits row {row_index}: {path}")
            encoded = data[offset:end]
            offset = end
            decoded = bytearray()
            index = 0
            while index < len(encoded):
                control = encoded[index] if encoded[index] < 128 else encoded[index] - 256
                index += 1
                if 0 <= control <= 127:
                    count = control + 1
                    if index + count > len(encoded):
                        raise ValueError(f"Invalid PSD PackBits literal in row {row_index}: {path}")
                    decoded.extend(encoded[index:index + count])
                    index += count
                elif -127 <= control <= -1:
                    if index >= len(encoded):
                        raise ValueError(f"Invalid PSD PackBits repeat in row {row_index}: {path}")
                    decoded.extend(encoded[index:index + 1] * (1 - control))
                    index += 1
            if len(decoded) != width:
                raise ValueError(f"PSD PackBits row {row_index} decoded to {len(decoded)} bytes, expected {width}: {path}")
            channel, y = divmod(row_index, height)
            planes[channel][y * width:(y + 1) * width] = decoded
    else:
        raise ValueError(f"Unsupported PSD composite compression {compression}: {path}")

    rgba = bytearray(plane_size * 4)
    for pixel in range(plane_size):
        base = pixel * 4
        rgba[base:base + 3] = bytes((planes[0][pixel], planes[1][pixel], planes[2][pixel]))
        rgba[base + 3] = planes[3][pixel] if channels == 4 else 255
    return width, height, bytes(rgba)


def convert_tiff_with_system_drawing(source: Path, target: Path) -> bool:
    temporary = target.with_name(f".{target.stem}.converted.png")
    source_ps = str(source.resolve()).replace("'", "''")
    target_ps = str(temporary.resolve()).replace("'", "''")
    script = (
        "Add-Type -AssemblyName System.Drawing; "
        f"$image = [System.Drawing.Image]::FromFile('{source_ps}'); "
        f"try {{ $image.Save('{target_ps}', [System.Drawing.Imaging.ImageFormat]::Png) }} "
        "finally { $image.Dispose() }"
    )
    try:
        subprocess.run(
            ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
            check=True, capture_output=True, text=True, timeout=30,
        )
        if not temporary.is_file():
            return False
        temporary.replace(target)
        return True
    except (FileNotFoundError, subprocess.CalledProcessError, subprocess.TimeoutExpired):
        return False
    finally:
        temporary.unlink(missing_ok=True)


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
        alpha_source = unity_texture_alpha_source(source)
        if alpha_source is not None:
            reference["alphaSource"] = alpha_source
        target = texture_dir / f"{source.stem}.png"
        converted = False
        if suffix == ".png" and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
            converted = True
        elif suffix == ".tga" and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            write_png(target, *tga_rgba(source, alpha_source))
            converted = True
        elif suffix in {".tif", ".tiff"} and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            converted = convert_tiff_with_system_drawing(source, target)
        elif suffix == ".psd" and source.is_file():
            texture_dir.mkdir(parents=True, exist_ok=True)
            write_png(target, *psd_rgba(source))
            converted = True
        if converted and target.is_file():
            reference["runtimePath"] = f"Content/Vfx/Textures/{target.name}"
            reference.pop("conversionNote", None)
        elif suffix in {".tif", ".tiff", ".psd"}:
            reference["conversionNote"] = "Local conversion failed for this format; source GUID/path remains in the contract."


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


def color_value(raw: Any, fallback: dict[str, float]) -> dict[str, float]:
    if not isinstance(raw, dict):
        return fallback
    if all(key in raw for key in ("x", "y", "z")):
        return {"x": float(raw["x"]), "y": float(raw["y"]), "z": float(raw["z"]),
                "w": float(raw.get("w", 1.0))}
    if all(key in raw for key in ("r", "g", "b")):
        return {"x": float(raw["r"]), "y": float(raw["g"]), "z": float(raw["b"]),
                "w": float(raw.get("a", 1.0))}
    return fallback


def shadergraph_alpha_clip_threshold(contract: dict[str, Any], unity_root: Path | None) -> float | None:
    if unity_root is None:
        return None
    graph_reference = next((reference for reference in contract.get("assetReferences", [])
                            if str(reference.get("path", "")).casefold().endswith(".shadergraph")), None)
    if graph_reference is None:
        return None
    graph_path = unity_root / str(graph_reference.get("path", ""))
    if not graph_path.is_file():
        return None
    source = graph_path.read_text(encoding="utf-8")
    decoder = json.JSONDecoder()
    objects: list[dict[str, Any]] = []
    cursor = 0
    while cursor < len(source):
        while cursor < len(source) and source[cursor].isspace():
            cursor += 1
        if cursor >= len(source):
            break
        value, cursor = decoder.raw_decode(source, cursor)
        if isinstance(value, dict):
            objects.append(value)
    graph = objects[0] if objects else {}
    target = next((value for value in objects
                   if str(value.get("m_Type", "")).endswith("UniversalTarget")), None)
    if target is None or not bool(target.get("m_AlphaClip", False)):
        return None
    output_clip_flags = [
        str(node.get("serializedFields", {}).get("useAlphaClipping")).strip().casefold() in {"1", "true"}
        for node in contract.get("nodes", [])
        if "useAlphaClipping" in node.get("serializedFields", {})
    ]
    if output_clip_flags and not all(output_clip_flags):
        return None
    objects_by_id = {str(value.get("m_ObjectId")): value for value in objects if value.get("m_ObjectId")}
    connected_slots = {(edge.get("m_InputSlot", {}).get("m_Node", {}).get("m_Id"),
                        str(edge.get("m_InputSlot", {}).get("m_SlotId")))
                       for edge in graph.get("m_Edges", [])}
    for reference in graph.get("m_Nodes", []):
        node = objects_by_id.get(str(reference.get("m_Id")), {})
        if not str(node.get("m_Type", "")).endswith("BlockNode") or \
                not str(node.get("m_Name", "")).endswith("AlphaClipThreshold"):
            continue
        for slot_reference in node.get("m_Slots", []):
            slot = objects_by_id.get(str(slot_reference.get("m_Id")), {})
            if str(slot.get("m_DisplayName", "")).casefold() != "alpha clip threshold":
                continue
            if (node.get("m_ObjectId"), str(slot.get("m_Id"))) in connected_slots:
                return None
            raw = slot.get("m_Value")
            return float(raw) if isinstance(raw, (int, float)) else None
    return None


def shadergraph_pixel_depth_divisor(contract: dict[str, Any], unity_root: Path | None) -> float | None:
    if unity_root is None:
        return None
    graph_reference = next((reference for reference in contract.get("assetReferences", [])
                            if str(reference.get("path", "")).casefold().endswith(".shadergraph")), None)
    if graph_reference is None:
        return None
    graph_path = unity_root / str(graph_reference.get("path", ""))
    if not graph_path.is_file():
        return None
    source = graph_path.read_text(encoding="utf-8")
    decoder = json.JSONDecoder()
    objects: list[dict[str, Any]] = []
    cursor = 0
    while cursor < len(source):
        while cursor < len(source) and source[cursor].isspace():
            cursor += 1
        if cursor >= len(source):
            break
        value, cursor = decoder.raw_decode(source, cursor)
        if isinstance(value, dict):
            objects.append(value)
    graph = objects[0] if objects else {}
    objects_by_id = {str(value.get("m_ObjectId")): value for value in objects if value.get("m_ObjectId")}
    edges = {(edge.get("m_InputSlot", {}).get("m_Node", {}).get("m_Id"),
              int(edge.get("m_InputSlot", {}).get("m_SlotId", -1))):
             edge.get("m_OutputSlot", {}) for edge in graph.get("m_Edges", [])}
    pixel_depth_nodes = {str(node.get("m_ObjectId")) for node in objects
                         if node.get("m_Type", "").endswith("SubGraphNode") and
                         node.get("m_Name") == "Pixel Depth"}
    for node in objects:
        if not node.get("m_Type", "").endswith("DivideNode"):
            continue
        a_slot = next((objects_by_id.get(str(reference.get("m_Id")), {})
                       for reference in node.get("m_Slots", [])
                       if objects_by_id.get(str(reference.get("m_Id")), {}).get("m_DisplayName") == "A"), {})
        a_source = edges.get((node.get("m_ObjectId"), int(a_slot.get("m_Id", -1))))
        if not a_source or str(a_source.get("m_Node", {}).get("m_Id")) not in pixel_depth_nodes:
            continue
        b_slot = next((objects_by_id.get(str(reference.get("m_Id")), {})
                       for reference in node.get("m_Slots", [])
                       if objects_by_id.get(str(reference.get("m_Id")), {}).get("m_DisplayName") == "B"), {})
        raw = b_slot.get("m_Value")
        if isinstance(raw, dict):
            raw = raw.get("x")
        return float(raw) if isinstance(raw, (int, float)) and float(raw) > 0 else None
    return None


def runtime_asset(contract: dict[str, Any], contract_lookup: dict[str, dict[str, Any]] | None = None,
                  subgraph_stack: frozenset[str] = frozenset(), unity_root: Path | None = None) -> dict[str, Any]:
    name = str(contract["name"])
    profile = "MagnetWave-1" if name == "MagnetWave 1" else name
    params = parameter_map(contract)
    notes: list[str] = []
    emitter: dict[str, Any]
    additional_emitters: list[dict[str, Any]] = []
    parameters: list[dict[str, Any]] = []
    source_path = str(contract.get("source", ""))
    subgraph_contexts = [node for node in contract.get("nodes", [])
                         if str(node.get("scriptPath", "")).endswith("/Contexts/VFXSubgraphContext.cs")]
    if contract_lookup and subgraph_contexts and source_path not in subgraph_stack:
        nodes_by_id = {int(node["fileId"]): node for node in contract.get("nodes", [])
                       if isinstance(node.get("fileId"), int)}
        flattened_emitters: list[dict[str, Any]] = []
        flattened_parameters: list[dict[str, Any]] = []
        flattened_events: list[dict[str, Any]] = []
        flattened_notes: list[str] = []
        next_stack = subgraph_stack | {source_path}
        for context in subgraph_contexts:
            overrides: dict[str, Any] = {}
            for slot_id in context.get("inputSlotFileIds", []):
                slot = nodes_by_id.get(int(slot_id))
                if not slot or not isinstance(slot.get("property"), str):
                    continue
                value = next((item.get("value") for item in slot.get("serializedValues", [])
                              if item.get("value") is not None), None)
                if value is not None:
                    overrides[slot["property"]] = value
            subgraph_ref = str(context.get("serializedFields", {}).get("m_Subgraph", ""))
            subgraph_guid = re.search(r"guid:\s*([0-9a-fA-F]{32})", subgraph_ref)
            references = contract.get("assetReferences", [])
            if subgraph_guid:
                references = [reference for reference in references
                              if str(reference.get("guid", "")).casefold() == subgraph_guid.group(1).casefold()]
            else:
                references = [reference for reference in references
                              if str(reference.get("path", "")).casefold().endswith(".vfx")]
            for reference in references:
                child_path = reference.get("path")
                child_contract = contract_lookup.get(str(child_path)) if child_path else None
                if not child_contract or str(child_path) in next_stack:
                    continue
                child_contract = copy.deepcopy(child_contract)
                for child_parameter in child_contract.get("parameters", []):
                    parameter_name = child_parameter.get("name")
                    if parameter_name in overrides:
                        child_parameter["value"] = overrides[parameter_name]
                child_asset = runtime_asset(child_contract, contract_lookup, next_stack, unity_root)
                flattened_emitters.extend(child_asset.get("emitters", []))
                flattened_parameters.extend(child_asset.get("parameters", []))
                flattened_events.extend(child_asset.get("events", []))
                flattened_notes.extend(child_asset.get("compatibilityNotes", []))
        if flattened_emitters:
            asset_name = re.sub(r"[^A-Za-z0-9._-]+", "-", name).strip("-") or "Vfx"
            contract_file = re.sub(r"[^A-Za-z0-9._-]+", "-", name).strip("-") or "Vfx"
        return {"name": asset_name, "maxInstances": 1,
                    "sourceContract": f"Contracts/{contract_file}.contract.json",
                    "sourceParameters": contract.get("parameters", []),
                    "compatibilityNotes": ["Unity VFX subgraph inputs are applied and the referenced VFX graph is flattened into generic emitters."] + flattened_notes,
                    "emitters": flattened_emitters, "parameters": flattened_parameters,
                    "events": flattened_events}
    if profile == "Sparks":
        burst = params.get("Burst Count Min/Max", {"x": 10, "y": 320})
        duration = params.get("Loop Duration Min/Max", {"x": 0.2, "y": 1})
        life = params.get("Lifetime Min/Max", {"x": 0.5, "y": 2})
        size = params.get("Size Min/Max", {"x": 0.01, "y": 0.04})
        initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
        capacity = context_data_capacity(contract, initialize, 320) if initialize else 320
        emitter = make_emitter("Sparks", rate=float(params.get("Spawn Rate", 10)), duration=float(duration["y"]),
            lifetime=(float(life["x"]), float(life["y"])), size=(float(size["x"]), float(size["x"])),
            color_gradient=params.get("Sparkle Fire Gradient"), input_name="Rate", max_particles=capacity,
            shape="Sphere", extents=(0.04, 0.04, 0.04),
            texture=contract_texture(contract, "Sparkle.tga", "Content/Vfx/Sparkle.png"))
        emitter["durationRangeSeconds"] = {"min": float(duration["x"]), "max": float(duration["y"])}
        emitter["startSizeRange"] = {"min": float(size["x"]), "max": float(size["y"])}
        emitter["bursts"] = [{"timeSeconds": 0, "count": 0, "minCount": int(burst["x"]), "maxCount": int(burst["y"])}]
        emitter["gravity"] = vector(params.get("Gravity Vector"), (0, -9.81, 0))
        emitter["velocityDivergenceRadians"] = float(params.get("Initial Velocity Divergence", 1.5))
        emitter["drag"] = float(params.get("Drag", 0.1))
        emitter["turbulenceIntensity"] = float(params.get("Turbulence Intensity", 0.02))
        emitter["turbulenceOffset"] = vector(params.get("Turbulence Noise Position"), (0, 0, 0))
        curl_noise = find_context(contract, "/Operators/Implementations/CurlNoise.cs")
        if curl_noise:
            noise_settings = curl_noise.get("settings", {})
            if int(noise_settings.get("type", -1)) == 1 and int(noise_settings.get("dimensions", -1)) == 1:
                emitter["turbulenceMode"] = "PerlinCurl"
                emitter["turbulenceFrequency"] = float(operator_input_value(contract, curl_noise, "frequency", 1.0))
                emitter["turbulenceOctaves"] = int(operator_input_value(contract, curl_noise, "octaves", 1))
                emitter["turbulencePersistence"] = float(operator_input_value(contract, curl_noise, "roughness", 0.5))
                emitter["turbulenceLacunarity"] = float(operator_input_value(contract, curl_noise, "lacunarity", 2.0))
            else:
                notes.append("Curl Noise settings are outside the implemented Perlin 3D contract and use the generic hash turbulence fallback.")
        emitter["massDensityKgPerCubicMeter"] = float(params.get("Density", 0.0)) * 1000.0
        emitter["initialVelocity"] = vector(params.get("vector"), (-10, 5, 0))
        output_context = output_contexts(contract)[0] if output_contexts(contract) else None
        scale_block, scale_curve = context_attribute_curve(contract, output_context, "scale")
        apply_attribute_curve(emitter, contract, scale_block, "scale", scale_curve)
        multiply = params.get("Color Over Life")
        if isinstance(multiply, dict) and "colorKeys" in multiply:
            emitter["colorMultiplyOverLife"], emitter["alphaMultiplyOverLife"] = gradient_keys(multiply)
        notes += ["Unity Fire and Color Over Life gradients are independently baked and multiplied in the GPU vertex shader.",
                  "The output scale curve keeps its serialized Add composition and BySpeed sampling, lowered into a size multiplier LUT.",
                  "Sparkle.tga resolves from the Unity VFXGraph PackageCache; Content/Vfx/Textures/Sparkle.png uses luminance-derived alpha for Unity alphaSource=FromGrayScale. Exact output comparison remains pending.",
                  "The serialized Perlin 3D Curl noise, density-derived mass, absolute force mode, and exponential drag are evaluated by the generic GPU update shader."]
    elif profile in {"WhiteGlow", "BlackGlow", "Trails"}:
        rate = float(next((v for v in property_values(contract, "Rate") if isinstance(v, (int, float))), 15.92))
        life = float(next((v for v in property_values(contract, "_Lifetime", "Lifetime") if isinstance(v, (int, float))), 1))
        initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
        capacity = context_data_capacity(contract, initialize, 64) if initialize else 64
        render_output = output_contexts(contract)[0] if output_contexts(contract) else None
        size_block, size_curve = context_attribute_curve(contract, render_output, "size")
        if size_curve is None:
            size_curve = pick_property(contract, "Size", kind="curve")
        # VFX Basic Initialize keeps the default white Color and Alpha unless a
        # separate SetAttribute block overrides them. BlackGlow's shader graph
        # owns its surface color and computes alpha from texture alpha.
        start = {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0}
        emitter = make_emitter(name, rate=rate, lifetime=(life, life), size=(1.0, 1.0),
            color=start, size_curve=size_curve, input_name="Rate",
            max_particles=capacity, texture="Content/Vfx/Textures/DefaultDot.png",
            blend=output_blend(render_output, "Alpha"))
        apply_attribute_curve(emitter, contract, size_block, "size", size_curve)
        emitter["initialVelocity"] = {"x": 0.0, "y": 0.0, "z": 0.0}
        emitter["speed"] = {"min": 0.0, "max": 0.0}
        emitter["useSpeedRange"] = False
        material_color = params.get("Color") if name == "Trails" else None
        if material_color is not None:
            material_color_value = color_value(material_color, {"x": 1.0, "y": 1.0, "z": 1.0, "w": 1.0})
            emitter["outputColor"] = {axis: material_color_value[axis] for axis in ("x", "y", "z")}
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0))
        if name == "Trails":
            emitter["useSpeedRange"] = False
            emitter["useLifetimeRange"] = False
            notes.append("The Unity graph is a local-space Rate emitter with billboard particles; its AlwaysVisible graph color and alpha-power are mapped to the generic output material.")
        if name in {"BlackGlow", "Trails"}:
            emitter["litOutput"] = True
            emitter["materialMode"] = "AlphaPower"
            emitter["alphaPower"] = float(next((v for v in property_values(contract, "_AlphaPower", "AlphaPower")
                                                  if isinstance(v, (int, float))), 1.0))
            emitter["alphaScale"] = 1.0
            notes.append("ShaderGraph texture alpha power is evaluated in the generic particle material stage.")
        if name == "BlackGlow":
            # The Base Color slot's m_Value and m_DefaultValue are black;
            # its auxiliary m_DefaultColor field is not the block default.
            emitter["outputColor"] = {"x": 0.0, "y": 0.0, "z": 0.0}
            notes.append("BlackGlow leaves ShaderGraph Base Color unconnected; its Base Color slot serializes m_Value and m_DefaultValue as black. The 0.02 alpha-clip slot is inactive because both the ShaderGraph target and VFX output disable alpha clipping. Its VFX output also disables soft particles. Particle Color and Alpha remain Unity's default white and one.")
        else:
            notes.append("The Unity VFX Graph default particle texture is DefaultDot.tga; its package pixels are copied to Content/Vfx/Textures/DefaultDot.png and sampled by the generic additive quad. Unity image comparison remains pending.")
    elif profile in {"MagnetWave", "MagnetWave-1"}:
        rate = float(next((v for v in property_values(contract, "Rate") if isinstance(v, (int, float))), 20 if profile == "MagnetWave" else 10))
        initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
        capacity = context_data_capacity(contract, initialize, 128) if initialize else 128
        output_context = output_contexts(contract)[0] if output_contexts(contract) else None
        color_block, color_curve = context_attribute_curve(contract, output_context, "color")
        size_block, size_curve = context_attribute_curve(contract, output_context, "size")
        emitter = make_emitter("Wave", rate=rate, lifetime=(0.5, 0.5), size=(0.6, 0.6),
            size_curve=size_curve, max_particles=capacity, shape="Circle",
            extents=(0.5, 0.5, 0), texture=contract_texture(contract, "shockwave.tif", "Content/Vfx/Textures/shockwave.png"),
            blend=output_blend(output_context))
        apply_attribute_curve(emitter, contract, size_block, "size", size_curve)
        apply_attribute_curve(emitter, contract, color_block, "color", color_curve)
        emitter["initialVelocity"] = vector(pick_property(contract, "Velocity"), (0, 1, 0))
        emitter["force"] = vector(pick_property(contract, "Force"), (0, 0, 0))
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0))
        parameters = [{"name": "EmissionRate", "emitter": "Wave", "target": "RatePerSecond",
                       "default": rate, "min": 0, "max": rate}]
        notes.append("Output size and color keep their serialized additive over-life compositions; the original shockwave.tif is converted to Content/Vfx/Textures/shockwave.png.")
    elif profile == "Portal":
        emitter = make_emitter("PortalMesh", rate=0, duration=3600, lifetime=(3600, 3600), size=(2, 2),
            input_name="Rate", loop=False, max_particles=1, shape="Point", blend="Alpha")
        emitter["output"] = "Mesh"
        emitter["meshPrimitive"] = "Sphere"
        emitter["materialMode"] = "PortalDistortion"
        emitter["alphaScale"] = float(next((v for v in property_values(contract, "Alpha Scale") if isinstance(v, (int, float))), 1.0))
        emitter["portalRadius"] = 1.0
        emitter["distortionThickness"] = float(next((v for v in property_values(contract, "Displacement Thickness") if isinstance(v, (int, float))), 0.7))
        emitter["displacementAngle"] = float(next((v for v in property_values(contract, "Displacement Angle") if isinstance(v, (int, float))), -10.0))
        emitter["distortionIntensity"] = 1.0
        emitter["noiseIntensity"] = 1.0
        emitter["noiseTime"] = 0.0
        emitter["noiseTimeFollowsEffectTime"] = property_uses_vfx_total_time(contract, "NoiseTime")
        emitter["alphaClipThreshold"] = 0.0
        emitter["noiseTexture"] = contract_texture(contract, "perlin.png", "Content/Vfx/Textures/perlin.png")
        emitter["space"] = "Local"
        transform = next((v for v in property_values(contract, "transform") if isinstance(v, dict)), {})
        emitter["emitterOffset"] = vector(transform.get("position"), (0, 0, 0))
        scale = transform.get("scale") if isinstance(transform, dict) else None
        if isinstance(scale, dict):
            emitter["startSize"] = {"x": float(scale.get("x", 2)), "y": float(scale.get("y", 2))}
        emitter["bursts"] = [{"timeSeconds": 0, "count": 1}]
        notes += ["Unity StaticMeshOutput transform is applied to the generic procedural sphere mesh output.",
                  "PortalDistortion samples scene color and the Unity Perlin texture; NoiseTime follows the VFX Total Time built-in, Pixel Depth uses saturate(clipW / 3), and squared inside-edge attenuation is mapped, with final output still awaiting Unity visual comparison."]
    elif profile == "PointerDance":
        nodes = contract_node_map(contract)
        head_output = find_context(contract, "/Contexts/Implementations/VFXPlanarPrimitiveOutput.cs", "Trail head")
        trail_output = find_context(contract, "/Contexts/Implementations/VFXQuadStripOutput.cs", "Trail body")
        position_block = next((node for node in contract.get("nodes", [])
                               if str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/Position/PositionSequential.cs")), None)
        head_init = nodes.get(int(position_block.get("parentFileId", 0))) if position_block else None
        head_spawner = find_context(contract, "/Contexts/Implementations/VFXBasicSpawner.cs")
        rate_block = next((node for node in child_nodes(contract, head_spawner) if
                           str(node.get("scriptPath", "")).endswith("/Spawn/VFXSpawnerConstantRate.cs")), None) if head_spawner else None
        head_velocity_block = context_set_attribute(contract, head_init, "velocity") if head_init else None
        head_lifetime_block = context_set_attribute(contract, head_init, "lifetime") if head_init else None
        circle_params = {name: slot_value(contract, input_slot(contract, position_block, name), params)
                         for name in ("Count", "Center", "Normal", "Up", "Radius")} if position_block else {}
        velocity_values = set_attribute_inputs(contract, head_velocity_block, params) if head_velocity_block else {}
        lifetime_values = set_attribute_inputs(contract, head_lifetime_block, params) if head_lifetime_block else {}
        head_curve_block, head_curve = context_attribute_curve(contract, head_output, "size")
        head_size_block = context_set_attribute(contract, head_output, "size") if head_output else None
        head_size_values = set_attribute_inputs(contract, head_size_block, params) if head_size_block else {}
        head_gradient = context_gradient(contract, head_output) if head_output else params.get("HeadGradient")
        rate_raw = slot_value(contract, input_slot(contract, rate_block, "Rate"), params) if rate_block else None
        head_rate = float(rate_raw) if isinstance(rate_raw, (int, float)) else 10.0
        life_a, life_b = lifetime_values.get("A"), lifetime_values.get("B")
        head_lifetime = (float(life_a), float(life_b)) if isinstance(life_a, (int, float)) and isinstance(life_b, (int, float)) else (2.0, 6.0)
        velocity_min = vector(velocity_values.get("A", params.get("Min")), (-0.333, 0.2, -0.333))
        velocity_max = vector(velocity_values.get("B", params.get("Max")), (0.333, 2.0, 0.333))
        radius_raw = circle_params.get("Radius", 3.43)
        radius = float(radius_raw) if isinstance(radius_raw, (int, float)) else 3.43
        circle_count_raw = circle_params.get("Count", 10)
        circle_count = int(circle_count_raw) if isinstance(circle_count_raw, (int, float)) else 10
        center_raw = circle_params.get("Center")
        normal_raw = circle_params.get("Normal")
        up_raw = circle_params.get("Up")
        output_size = head_size_values.get("Size", 2.0)
        output_size = float(output_size) if isinstance(output_size, (int, float)) else 2.0
        output_settings = head_output.get("settings", {}) if head_output else {}
        blend_name = {0: "Additive", 1: "Alpha", 2: "Premultiplied", 3: "Opaque"}.get(
            int(output_settings.get("blendMode", 1)), "Alpha")
        head_capacity = context_data_capacity(contract, head_init, 64) if head_init else 64
        emitter = make_emitter("Head", rate=head_rate, lifetime=head_lifetime, size=(output_size, output_size),
            color_gradient=head_gradient, size_curve=head_curve, max_particles=head_capacity,
            shape="SequentialCircle", extents=(radius, 0, 0), blend=blend_name,
            texture="Content/Vfx/Textures/DefaultDot.png")
        apply_output_orientation(contract, head_output, emitter, params)
        apply_attribute_curve(emitter, contract, head_curve_block, "size", head_curve)
        emitter["startDelaySeconds"] = float(params.get("InitialDelay", 0))
        emitter["shapeGridCounts"] = {"x": circle_count, "y": 1, "z": 1}
        emitter["sequentialCircleNormal"] = vector(normal_raw, (0, 0, 1))
        emitter["sequentialCircleUp"] = vector(up_raw, (0, 1, 0))
        emitter["initialVelocity"] = {"x": 0, "y": 0, "z": 0}
        emitter["initialVelocityRange"] = {"min": velocity_min, "max": velocity_max}
        emitter["useInitialVelocityRange"] = True
        emitter["speed"] = {"min": 0, "max": 0}
        emitter["useSpeedRange"] = False

        rotation_value = params.get("RotationAngle", 0.25)
        rotation_speed = float(rotation_value) if isinstance(rotation_value, (int, float)) else 0.25
        rotate_node = next((node for node in contract.get("nodes", [])
                            if str(node.get("scriptPath", "")).endswith("/Operators/Implementations/Rotate3D.cs")), None)
        multiply_node = connected_operator(contract, rotate_node, "Angle") if rotate_node else None
        selector_node = connected_operator(contract, multiply_node, "Direction") if multiply_node else None
        randomness_node = connected_operator(contract, multiply_node, "Randomness") if multiply_node else None
        randomness_min = slot_value(contract, input_slot(contract, randomness_node, "min"), params) if randomness_node else 0.8
        randomness_max = slot_value(contract, input_slot(contract, randomness_node, "max"), params) if randomness_node else 1.2
        randomness_min = float(randomness_min) if isinstance(randomness_min, (int, float)) else 0.8
        randomness_max = float(randomness_max) if isinstance(randomness_max, (int, float)) else 1.2
        direction_values = [slot_value(contract, input_slot(contract, selector_node, f"Value {index}"), params)
                            for index in range(2)] if selector_node else []
        orbit_random_direction = (len(direction_values) == 2 and
                                  all(isinstance(value, (int, float)) for value in direction_values) and
                                  float(direction_values[0]) == -float(direction_values[1]))
        orbit_axis = vector(slot_value(contract, input_slot(contract, rotate_node, "RotationAxis"), params)
                            if rotate_node else None, (0, 1, 0))
        orbit_center = vector(slot_value(contract, input_slot(contract, rotate_node, "RotationCenter"), params)
                              if rotate_node else None, (0, 0, 0))
        emitter["orbitCenter"] = orbit_center
        emitter["orbitAxis"] = orbit_axis
        emitter["orbitAngularSpeedRadians"] = rotation_speed
        emitter["orbitRandomness"] = {"min": randomness_min, "max": randomness_max}
        emitter["orbitRandomDirection"] = orbit_random_direction
        emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 1.0))

        trail_init = next((node for node in contract.get("nodes", [])
                           if str(node.get("scriptPath", "")).endswith("/Contexts/Implementations/VFXBasicInitialize.cs") and
                           any(str(child.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                               child.get("settings", {}).get("attribute") == "position" and
                               child.get("settings", {}).get("Source") == 1 for child in child_nodes(contract, node))), None)
        trail_lifetime_block = context_set_attribute(contract, trail_init, "lifetime") if trail_init else None
        trail_lifetime_values = set_attribute_inputs(contract, trail_lifetime_block, params) if trail_lifetime_block else {}
        trail_life_raw = trail_lifetime_values.get("Lifetime", 0.7)
        trail_life = float(trail_life_raw) if isinstance(trail_life_raw, (int, float)) else 0.7
        trail_capacity = context_data_capacity(contract, trail_init, 60000) if trail_init else 60000
        trail_settings = trail_output.get("settings", {}) if trail_output else {}
        trail_soft_fade_slot = input_slot(contract, trail_output, "softParticleFadeDistance") if trail_output else None
        trail_soft_fade_distance = slot_value(contract, trail_soft_fade_slot, params) if trail_soft_fade_slot else None
        trail_blend = {0: "Additive", 1: "Alpha", 2: "Premultiplied", 3: "Opaque"}.get(
            int(trail_settings.get("blendMode", 3)), "Opaque")
        event_rate_node = next((node for node in contract.get("nodes", [])
                                if str(node.get("scriptPath", "")).endswith("/Deprecated/GPUEventRate.cs")), None)
        event_rate_raw = slot_value(contract, input_slot(contract, event_rate_node, "Rate"), params) if event_rate_node else None
        event_rate = float(event_rate_raw) if isinstance(event_rate_raw, (int, float)) else 200.0
        event_rate_settings = event_rate_node.get("settings", {}) if event_rate_node else {}
        event_rate_mode = int(event_rate_settings.get("mode", 0))
        event_rate_trigger = {0: "OverTime", 1: "OverDistance"}.get(event_rate_mode, "OverTime")
        event_rate_clamp = bool(event_rate_settings.get("clampToOne", 0))
        trail_curve_block, trail_curve = context_attribute_curve(contract, trail_output, "size")
        additional_emitter = make_emitter("TrailBody", rate=0, lifetime=(trail_life, trail_life), size=(1, 1),
            color_gradient=context_gradient(contract, trail_output) if trail_output else params.get("TrailGradient"),
            size_curve=trail_curve,
            max_particles=trail_capacity, blend=trail_blend, texture="Content/Vfx/Textures/DefaultDot.png")
        apply_output_orientation(contract, trail_output, additional_emitter, params)
        if bool(trail_settings.get("useSoftParticle", 0)):
            additional_emitter["softParticleFadeDistance"] = (
                float(trail_soft_fade_distance)
                if isinstance(trail_soft_fade_distance, (int, float)) and trail_soft_fade_distance > 0
                else 1.0)
        apply_attribute_curve(additional_emitter, contract, trail_curve_block, "size", trail_curve)
        additional_emitter["useSpeedRange"] = False
        additional_emitter["output"] = "TrailSegment"
        additional_emitters.append(additional_emitter)
        emitter["subEmitter"] = additional_emitter["name"]
        emitter["subEmitterCount"] = 1
        emitter["subEmitterTrigger"] = event_rate_trigger
        emitter["subEmitterClampToOne"] = event_rate_clamp
        if event_rate_trigger == "OverDistance":
            emitter["subEmitterRatePerUnit"] = event_rate
        else:
            emitter["subEmitterRatePerSecond"] = event_rate
        notes += ["Head maps the serialized ten-point sequential circle and the uniformly sampled velocity vector range, 2–6 second lifetime, HDR gradient, and randomized signed 0.25 rad/s Y-axis position rotation.",
                  f"Unity QuadStripOutput is represented by bounded GPU TrailSegment children emitted by the serialized {event_rate_trigger} GPUEventRate at {event_rate:g} per {'unit distance' if event_rate_trigger == 'OverDistance' else 'second'} (clampToOne={str(event_rate_clamp).lower()}); each child inherits event position, size, and color curves.",
                  "The trail output's enabled soft-particle depth fade uses its serialized distance or Unity's 1.0 default.",
                  "The second output temporarily reuses the built-in DefaultDot texture; its original Unity texture GUID is absent from available source assets, so that output's visual parity remains unresolved."]
    else:
        color_gradient = params.get("New Gradient") or params.get("GridColor")
        if profile == "BiggerCloud":
            color = color_value(params.get("Cloud Colors"), {"x": 0.6, "y": 0.6, "z": 0.6, "w": 1.0})
            initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
            capacity = context_data_capacity(contract, initialize, 64) if initialize else 64
            output_context = find_context(contract, "/VFXURPLitPlanarPrimitiveOutput.cs")
            primitive_type = int((output_context or {}).get("settings", {}).get("primitiveType", 1))
            planar_primitive = {0: "Triangle", 1: "Quad", 2: "Octagon"}.get(primitive_type, "Quad")
            crop_values = property_values(contract, "cropFactor")
            crop_factor = next((float(value) for value in crop_values if isinstance(value, (int, float))), 0.293)
            normal_bending = bool((output_context or {}).get("settings", {}).get("normalBending", 0))
            bending_values = property_values(contract, "normalBendingFactor") if normal_bending else []
            normal_bending_factor = next((float(value) for value in bending_values if isinstance(value, (int, float))), 0.1)
            emitter = make_emitter("Cloud", duration=1, lifetime=(1, 1), size=(0.1, 0.1),
                color=color, color_gradient=color_gradient, max_particles=capacity, shape="Torus", extents=(12, 3, 6.283185307179586),
                texture=contract_texture(contract, "WispySmoke03b_8x8.tga"), blend=output_blend(output_context, "Alpha"))
            size_block = next((node for node in child_nodes(contract, initialize) if
                               str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                               str(node.get("settings", {}).get("attribute", "")).casefold() == "size"), None) if initialize else None
            if size_block:
                size_min = slot_value(contract, input_slot(contract, size_block, "A"), params)
                size_max = slot_value(contract, input_slot(contract, size_block, "B"), params)
                if isinstance(size_min, (int, float)) and isinstance(size_max, (int, float)):
                    emitter["startSizeRange"] = {"min": float(size_min), "max": float(size_max)}
            tex_index_block = next((node for node in child_nodes(contract, initialize) if
                                    str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                                    str(node.get("settings", {}).get("attribute", "")).casefold() == "texindex"), None) if initialize else None
            if tex_index_block:
                frame_min = slot_value(contract, input_slot(contract, tex_index_block, "A"), params)
                frame_max = slot_value(contract, input_slot(contract, tex_index_block, "B"), params)
                if isinstance(frame_min, (int, float)) and isinstance(frame_max, (int, float)):
                    emitter["flipbookInitialFrameRange"] = {"min": float(frame_min), "max": float(frame_max)}
            emitter["useSpeedRange"] = False
            emitter["speed"] = {"min": 0.0, "max": 0.0}
            emitter["initialVelocity"] = {"x": 0.0, "y": 0.0, "z": 0.0}
            emitter["flipbookMode"] = "FixedRate"
            emitter["flipbookFrameRate"] = 1.0
            position_blocks = [node for node in child_nodes(contract, initialize) if
                               str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                               str(node.get("settings", {}).get("attribute", "")).casefold() == "position"] if initialize else []
            transform_position = next((connected_operator(contract, block, "Position") for block in position_blocks
                                       if (connected_operator(contract, block, "Position") or {}).get("scriptPath", "").endswith(
                                           "/Operators/Implementations/TransformPosition.cs")), None)
            transform_value = slot_value(contract, input_slot(contract, transform_position, "transform"), params) \
                if transform_position else None
            if isinstance(transform_value, dict):
                emitter["emitterOffset"] = vector(transform_value.get("position"), (0, 0, 0))
                emitter["emitterRotationDegrees"] = vector(transform_value.get("angles"), (0, 0, 0))
                emitter["emitterScale"] = vector(transform_value.get("scale"), (1, 1, 1))
                notes.append("The serialized TransformPosition rotation and scale are retained as a generic local emitter transform.")
            emitter["litOutput"] = True
            emitter["receiveShadows"] = bool((output_context or {}).get("settings", {}).get("receiveShadows", 0))
            emitter["planarPrimitive"] = planar_primitive
            emitter["planarCropFactor"] = crop_factor
            emitter["normalBendingFactor"] = normal_bending_factor if normal_bending else 0.0
            spawner = find_context(contract, "/Contexts/Implementations/VFXBasicSpawner.cs")
            burst = next((node for node in child_nodes(contract, spawner) if
                          str(node.get("scriptPath", "")).endswith("/Spawn/VFXSpawnerBurst.cs")), None) if spawner else None
            burst_count = slot_value(contract, input_slot(contract, burst, "Count"), params) if burst else None
            burst_delay = slot_value(contract, input_slot(contract, burst, "Delay"), params) if burst else None
            burst_count = int(burst_count) if isinstance(burst_count, (int, float)) else 128
            burst_delay = float(burst_delay) if isinstance(burst_delay, (int, float)) else 0.0
            emitter["bursts"] = [{"timeSeconds": burst_delay, "count": burst_count}]
            notes += ["Unity initialization lifetime, size range, uniform position offset, random initial frame, and fixed-rate flipbook are mapped from serialized blocks.",
                      "The Unity planar primitive, crop factor, and normal-bending factor are represented by reusable GPU output settings."]
        elif profile == "Cloud":
            color = color_value(pick_property(contract, "Color"), {"x": 0.6, "y": 0.6, "z": 0.6, "w": 1.0})
            init_context = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
            update_context = find_context(contract, "/Contexts/Implementations/VFXBasicUpdate.cs")
            burst_context = find_context(contract, "/Contexts/Implementations/VFXBasicSpawner.cs")
            output_context = find_context(contract, "/VFXURPLitPlanarPrimitiveOutput.cs", "Cloud")
            burst = next((node for node in child_nodes(contract, burst_context) if
                          str(node.get("scriptPath", "")).endswith("/Spawn/VFXSpawnerBurst.cs")), None) if burst_context else None
            burst_count = slot_value(contract, input_slot(contract, burst, "Count"), params) if burst else None
            burst_delay = slot_value(contract, input_slot(contract, burst, "Delay"), params) if burst else None
            burst_count = int(burst_count) if isinstance(burst_count, (int, float)) else 32
            burst_delay = float(burst_delay) if isinstance(burst_delay, (int, float)) else 0.03
            size_range = set_attribute_range(contract, "size") or (0.5, 1.27)
            initial_frame_range = set_attribute_range(contract, "texIndex") or (0.0, 0.0)
            flipbook = next((node for node in child_nodes(contract, update_context) if
                             str(node.get("scriptPath", "")).endswith("/FlipBook/FlipbookPlay.cs")), None) if update_context else None
            frame_rate_slot = input_slot(contract, flipbook, "FrameRate") if flipbook else None
            frame_rate_value = slot_value(contract, frame_rate_slot, params) if frame_rate_slot else None
            frame_rate = float(frame_rate_value) if isinstance(frame_rate_value, (int, float)) else 3.0
            capacity = context_data_capacity(contract, init_context, 128) if init_context else 128
            color_block, output_color_curve = context_attribute_curve(contract, output_context, "color")
            nodes = contract_node_map(contract)
            init_blocks = [nodes[int(node_id)] for node_id in (init_context or {}).get("childFileIds", [])
                           if int(node_id) in nodes]
            position_blocks = [node for node in init_blocks if
                               str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                               str(node.get("settings", {}).get("attribute", "")).casefold() == "position"]
            position_operator = connected_operator(contract, position_blocks[0], "Position") if position_blocks else None
            position_scale_operator = connected_operator(contract, position_operator, "b") if position_operator else None
            position_curve_operator = connected_operator(contract, position_scale_operator, "b") if position_scale_operator else None
            position_curve = slot_value(contract, input_slot(contract, position_curve_operator, "curve"), params) if position_curve_operator else None
            position_curve_time = connected_operator(contract, position_curve_operator, "time") if position_curve_operator else None
            position_curve_divisor = slot_value(contract, input_slot(contract, position_curve_time, "b"), params) if position_curve_time else None
            position_curve_divisor = float(position_curve_divisor) if isinstance(position_curve_divisor, (int, float)) else 100.0
            position_vector_operator = connected_operator(contract, position_scale_operator, "a") if position_scale_operator else None
            position_vector_slot_ids = (position_vector_operator or {}).get("inputSlotFileIds", [])
            position_vector_slot = nodes.get(int(position_vector_slot_ids[0])) if position_vector_slot_ids else None
            position_vector = vector(slot_value(contract, position_vector_slot, params) if position_vector_slot else None,
                                     (2.5, 0, 1.4))
            shape_rotation_operator = connected_operator(contract, position_blocks[-1], "Position") if len(position_blocks)>1 else None
            shape_rotation_multiply = connected_operator(contract, shape_rotation_operator, "Angle") if shape_rotation_operator else None
            shape_rotation_curve_operator = connected_operator(contract, shape_rotation_multiply, "a") if shape_rotation_multiply else None
            shape_rotation_curve = slot_value(contract, input_slot(contract, shape_rotation_curve_operator, "curve"), params) if shape_rotation_curve_operator else None
            shape_rotation_curve_frames = shape_rotation_curve.get("frames", []) if isinstance(shape_rotation_curve, dict) else []
            shape_rotation_curve_max = max((float(frame.get("time", 0)) for frame in shape_rotation_curve_frames
                                            if isinstance(frame, dict)), default=1.0) or 1.0
            shape_rotation_scale = slot_value(contract, input_slot(contract, shape_rotation_multiply, "b"), params) if shape_rotation_multiply else None
            shape_rotation_scale = float(shape_rotation_scale) if isinstance(shape_rotation_scale, (int, float)) else 10.0
            shape_rotation_center = vector(slot_value(contract, input_slot(contract, shape_rotation_operator, "RotationCenter"), params)
                                           if shape_rotation_operator else None, (0, 0, 0))
            shape_rotation_axis = vector(slot_value(contract, input_slot(contract, shape_rotation_operator, "RotationAxis"), params)
                                         if shape_rotation_operator else None, (0, 1, 0))
            update_blocks = [nodes[int(node_id)] for node_id in (update_context or {}).get("childFileIds", [])
                             if int(node_id) in nodes]
            update_position = next((node for node in update_blocks if
                                    str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                                    str(node.get("settings", {}).get("attribute", "")).casefold() == "position"), None)
            orbit_operator = connected_operator(contract, update_position, "Position") if update_position else None
            orbit_multiply = connected_operator(contract, orbit_operator, "Angle") if orbit_operator else None
            orbit_curve_operator = connected_operator(contract, orbit_multiply, "a") if orbit_multiply else None
            orbit_curve = slot_value(contract, input_slot(contract, orbit_curve_operator, "curve"), params) if orbit_curve_operator else None
            orbit_curve_frames = orbit_curve.get("frames", []) if isinstance(orbit_curve, dict) else []
            orbit_curve_max = max((float(frame.get("time", 0)) for frame in orbit_curve_frames
                                   if isinstance(frame, dict)), default=1.0) or 1.0
            orbit_random_operator = connected_operator(contract, orbit_multiply, "d") if orbit_multiply else None
            orbit_random_min = slot_value(contract, input_slot(contract, orbit_random_operator, "min"), params) if orbit_random_operator else None
            orbit_random_max = slot_value(contract, input_slot(contract, orbit_random_operator, "max"), params) if orbit_random_operator else None
            orbit_center = vector(slot_value(contract, input_slot(contract, orbit_operator, "RotationCenter"), params)
                                  if orbit_operator else None, (0, 0, 0))
            orbit_axis = vector(slot_value(contract, input_slot(contract, orbit_operator, "RotationAxis"), params)
                                if orbit_operator else None, (0, 1, 0))
            camera_fade = next((node for node in child_nodes(contract, output_context) if
                                str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/Output/CameraFade.cs")), None) if output_context else None
            faded_distance = slot_value(contract, input_slot(contract, camera_fade, "FadedDistance"), params) if camera_fade else None
            visible_distance = slot_value(contract, input_slot(contract, camera_fade, "VisibleDistance"), params) if camera_fade else None
            fade_mode = {0: "None", 1: "Color", 2: "Alpha", 3: "ColorAndAlpha"}.get(
                int(camera_fade.get("settings", {}).get("fadeMode", 0)), "None") if camera_fade else "None"
            primitive_type = int((output_context or {}).get("settings", {}).get("primitiveType", 1))
            planar_primitive = {0: "Triangle", 1: "Quad", 2: "Octagon"}.get(primitive_type, "Quad")
            crop_values = property_values(contract, "cropFactor")
            crop_factor = next((float(value) for value in crop_values if isinstance(value, (int, float))), 0.293)
            normal_bending = bool((output_context or {}).get("settings", {}).get("normalBending", 0))
            bending_values = property_values(contract, "normalBendingFactor") if normal_bending else []
            normal_bending_factor = next((float(value) for value in bending_values if isinstance(value, (int, float))), 0.1)
            emitter = make_emitter("Cloud", rate=0, lifetime=(1, 1), size=(1, 1),
                color=color, color_gradient=output_color_curve if output_color_curve is not None else color_gradient,
                max_particles=capacity, shape="Curve", extents=(position_vector["x"], position_vector["y"], position_vector["z"]),
                texture=contract_texture(contract, "WispySmoke01_8x8.tga"), blend=output_blend(output_context, "Alpha"))
            apply_attribute_curve(emitter, contract, color_block, "color", output_color_curve)
            emitter["loop"] = False
            emitter["speed"] = {"min": 0, "max": 0}
            emitter["useSpeedRange"] = False
            emitter["initialVelocity"] = {"x": 0, "y": 0, "z": 0}
            emitter["startSizeRange"] = {"min": float(size_range[0]), "max": float(size_range[1])}
            emitter["bursts"] = [{"timeSeconds": burst_delay, "count": burst_count}]
            emitter["shapePositionCurve"] = sampled_curve_keys(position_curve) or curve_keys(position_curve, [{"time": 0, "value": 0.484405517578125}, {"time": 1, "value": 1}])
            emitter["shapeCurveIndexDivisor"] = position_curve_divisor
            emitter["shapeRotationCurve"] = sampled_curve_keys(shape_rotation_curve) or curve_keys(shape_rotation_curve, [{"time": 0, "value": 0}, {"time": 1, "value": 0}])
            emitter["shapeRotationCurveInputMax"] = shape_rotation_curve_max
            emitter["shapeRotationScale"] = shape_rotation_scale
            emitter["shapeRotationCenter"] = shape_rotation_center
            emitter["shapeRotationAxis"] = shape_rotation_axis
            emitter["planarPrimitive"] = planar_primitive
            emitter["planarCropFactor"] = crop_factor
            emitter["normalBendingFactor"] = normal_bending_factor if normal_bending else 0.0
            emitter["orbitCenter"] = orbit_center
            emitter["orbitAxis"] = orbit_axis
            emitter["orbitDistanceCurve"] = sampled_curve_keys(orbit_curve) or curve_keys(orbit_curve, [{"time": 0, "value": 0}, {"time": 1, "value": 0}])
            emitter["orbitDistanceCurveMax"] = orbit_curve_max
            if isinstance(orbit_random_min, (int, float)) and isinstance(orbit_random_max, (int, float)):
                emitter["orbitRandomness"] = {"min": float(orbit_random_min), "max": float(orbit_random_max)}
            if camera_fade:
                emitter["cameraFadeFadedDistance"] = float(faded_distance) if isinstance(faded_distance, (int, float)) else 1.0
                emitter["cameraFadeVisibleDistance"] = float(visible_distance) if isinstance(visible_distance, (int, float)) else 3.0
                emitter["cameraFadeMode"] = fade_mode
                emitter["cameraFadeCullWhenFaded"] = bool(camera_fade.get("settings", {}).get("cullWhenFaded", False))
            emitter["flipbookInitialFrameRange"] = {"min": float(initial_frame_range[0]), "max": float(initial_frame_range[1])}
            emitter["flipbookMode"] = "FixedRate"
            emitter["flipbookFrameRate"] = frame_rate
            emitter["litOutput"] = True
            emitter["receiveShadows"] = bool((output_context or {}).get("settings", {}).get("receiveShadows", 0))
            notes += ["Burst count, 0.03 second delay, 128-particle capacity, default 1 second lifetime, random size, and 3 fps flipbook are read from the Unity graph contract.",
                      "ParticleId, position-distance, frame rate, and DeltaTime operators use reusable deterministic curve modules in the GPU emitter.",
                      "The Unity planar primitive, crop factor, and normal-bending factor are represented by reusable GPU output settings."]
        elif profile == "CyberLine":
            c = params.get("GridColor", {})
            # Unity's SetAttribute color slot writes VFXAttribute.Color (Float3).
            # GridColor.a is not linked; the independent Alpha attribute stays 1.
            color = {"x": float(c.get("r", 1)), "y": float(c.get("g", 0)), "z": float(c.get("b", 0.32368)), "w": 1.0}
            initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
            spawner = find_context(contract, "/Contexts/Implementations/VFXBasicSpawner.cs")
            burst = next((node for node in child_nodes(contract, spawner) if
                          str(node.get("scriptPath", "")).endswith("/Spawn/VFXSpawnerBurst.cs")), None) if spawner else None
            count_value = slot_value(contract, input_slot(contract, burst, "Count"), params) if burst else 256
            count_value = int(round(float(count_value))) if isinstance(count_value, (int, float)) else 256
            capacity = context_data_capacity(contract, initialize, 256) if initialize else 256
            position_block = next((node for node in contract.get("nodes", []) if
                                   str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/Position/PositionSequential.cs")), None)
            grid_counts = {axis: slot_value(contract, input_slot(contract, position_block, f"Count{axis.upper()}"), params)
                           for axis in ("x", "y", "z")} if position_block else {}
            grid_counts = {axis: int(value) if isinstance(value, (int, float)) else fallback
                           for axis, value, fallback in (("x", grid_counts.get("x"), 8),
                                                         ("y", grid_counts.get("y"), 1),
                                                         ("z", grid_counts.get("z"), 8))}
            line_outputs = output_contexts(contract, "/VFXLineOutput.cs")
            def line_offset(output: dict[str, Any]) -> dict[str, float]:
                slot = input_slot(contract, output, "targetOffset")
                return vector(slot_value(contract, slot, params) if slot else None, (0, 1, 0))
            def line_pivot(output: dict[str, Any]) -> dict[str, float]:
                block = set_attribute_node(contract, output, "pivot")
                slot = input_slot(contract, block, "Pivot") if block else None
                return vector(slot_value(contract, slot, params) if slot else None, (0, 0, 0))
            def line_is_centered(output: dict[str, Any], offset: dict[str, float]) -> bool:
                pivot = line_pivot(output)
                return all(abs(pivot[axis]-offset[axis]*0.5) <= 1e-6 for axis in ("x", "y", "z"))
            main_line = next((output for output in line_outputs if line_offset(output) == {"x": 0.0, "y": 1.0, "z": 0.0}),
                             line_outputs[0] if line_outputs else None)
            offsets = [(output, line_offset(output)) for output in line_outputs if output is not main_line]
            offsets.sort(key=lambda pair: (0 if pair[1]["x"] != 0 else 1, pair[1]["x"], pair[1]["z"]))
            axes = {"x": (20, 0, 0), "y": (0, 20, 0), "z": (0, 0, 20)}
            grid_extents = {axis: math.sqrt(sum(value * value for value in axes[axis])) for axis in axes}
            emitter = make_emitter("Grid", duration=1, lifetime=(1, 1), size=(0.04, 0.04), color=color,
                max_particles=capacity, shape="SequentialGrid", extents=(grid_extents["x"], grid_extents["y"], grid_extents["z"]),
                blend=output_blend(main_line))
            emitter["output"] = "Line"
            emitter["lineTargetOffset"] = line_offset(main_line) if main_line else {"x": 0, "y": 1, "z": 0}
            main_target_offset = line_offset(main_line) if main_line else {"x": 0, "y": 1, "z": 0}
            emitter["lineScaleWithParticleSize"] = bool((main_line or {}).get("settings", {}).get("useTargetOffset", False))
            emitter["lineCentered"] = emitter["lineScaleWithParticleSize"] and main_line is not None and \
                line_is_centered(main_line, main_target_offset)
            size_block = set_attribute_node(contract, initialize, "size") if initialize else None
            size_slot = input_slot(contract, size_block, "Size") if size_block else None
            particle_size = slot_value(contract, size_slot, params) if size_slot else None
            if isinstance(particle_size, (int, float)):
                emitter["startSize"] = {"x": float(particle_size), "y": float(particle_size)}
            emitter["shapeGridCounts"] = grid_counts
            emitter["initialVelocity"] = {"x": 0, "y": 0, "z": 0}
            emitter["speed"] = {"min": 0, "max": 0}
            emitter["useSpeedRange"] = False
            emitter["bursts"] = [{"timeSeconds": 0, "count": count_value}]
            emitter["additionalOutputs"] = [
                {"name": "LineX" if offset["x"] != 0 else "LineZ", "output": "Line",
                 "lineTargetOffset": offset, "blend": output_blend(output),
                 "lineScaleWithParticleSize": bool(output.get("settings", {}).get("useTargetOffset", False)),
                 "lineCentered": bool(output.get("settings", {}).get("useTargetOffset", False)) and
                    line_is_centered(output, offset)}
                for output, offset in offsets
            ]
            notes.append("All three Unity VFXLineOutput axes share one GPU particle simulation. GridColor writes Float3 Color only; its serialized alpha is unused and Unity Alpha stays 1. Each line uses the serialized 40-unit particle size, targetOffset, and centered 0.5 pivot; the sequential 3D position block uses the Unity 8x1x8 index order over three 20-unit axis vectors.")
        elif profile == "Galaxy":
            initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
            spawner = find_context(contract, "/Contexts/Implementations/VFXBasicSpawner.cs")
            burst = next((node for node in child_nodes(contract, spawner) if
                          str(node.get("scriptPath", "")).endswith("/Spawn/VFXSpawnerBurst.cs")), None) if spawner else None
            count_value = slot_value(contract, input_slot(contract, burst, "Count"), params) if burst else 749
            count_value = int(round(float(count_value))) if isinstance(count_value, (int, float)) else 749
            capacity = context_data_capacity(contract, initialize, 768) if initialize else 768
            dots_output = find_context(contract, "/VFXPlanarPrimitiveOutput.cs", "Dots")
            corners_output = find_context(contract, "/VFXPlanarPrimitiveOutput.cs", "Corners")
            sphere = next((node for node in child_nodes(contract, initialize) if
                           str(node.get("scriptPath", "")).endswith("/PositionSphereDeprecatedV2.cs")), None) if initialize else None
            sphere_slot = input_slot(contract, sphere, "arcSphere") if sphere else None
            sphere_value = slot_value(contract, sphere_slot, params) if sphere_slot else None
            sphere_data = sphere_value.get("sphere", {}) if isinstance(sphere_value, dict) else {}
            sphere_radius = sphere_data.get("radius", 0.86) if isinstance(sphere_data, dict) else 0.86
            emitter = make_emitter("Galaxy", duration=1, lifetime=(0.5, 2), size=(0.004, 0.004),
                max_particles=capacity,
                shape="Sphere", extents=(float(sphere_radius), float(sphere_radius), float(sphere_radius)),
                blend=output_blend(dots_output, "Opaque"),
                texture=contract_texture(contract, "DotCircle.tga"))
            emitter["bursts"] = [{"timeSeconds": 0, "count": count_value}]
            def read_input(node: dict[str, Any] | None, name: str, default: Any = None) -> Any:
                slot = input_slot(contract, node, name) if node else None
                return slot_value(contract, slot, params) if slot else default

            def curve_from_operator(operator: dict[str, Any] | None) -> tuple[list[dict[str, float]] | None, float]:
                sample = connected_operator(contract, operator, "a") if operator else None
                raw = read_input(sample, "curve")
                keys = sampled_curve_keys(raw)
                frames = raw.get("frames", []) if isinstance(raw, dict) else []
                end = max((float(frame.get("time", 0)) for frame in frames if isinstance(frame, dict)), default=1)
                return keys, max(end, 1e-6)

            init_position = set_attribute_node(contract, initialize, "position") if initialize else None
            init_rotate = connected_operator(contract, init_position, "Position") if init_position else None
            init_angle = connected_operator(contract, init_rotate, "Angle") if init_rotate else None
            shape_curve, shape_curve_max = curve_from_operator(init_angle)
            if shape_curve:
                emitter["shapeRotationCurve"] = shape_curve
                emitter["shapeRotationCurveInputMax"] = shape_curve_max
                emitter["shapeRotationScale"] = float(read_input(init_angle, "b", 1))
                emitter["shapeRotationCenter"] = vector(read_input(init_rotate, "RotationCenter"), (0, 0, 0))
                emitter["shapeRotationAxis"] = vector(read_input(init_rotate, "RotationAxis"), (0, 1, 0))

            init_position_blocks = [node for node in child_nodes(contract, initialize) if
                str(node.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs") and
                str(node.get("settings", {}).get("attribute", "")).casefold() == "position"] if initialize else []
            scale_multiply = next((node for node in init_position_blocks if
                node.get("settings", {}).get("Composition") == 2 and node is not init_position), None)
            if scale_multiply:
                emitter["shapeScale"] = vector(read_input(scale_multiply, "Position"), (1, 1, 1))

            random_color_curve = next((node for node in child_nodes(contract, dots_output) if
                str(node.get("scriptPath", "")).endswith("/Attribute/AttributeFromCurve.cs") and
                str(node.get("settings", {}).get("attribute", "")).casefold() == "color" and
                node.get("settings", {}).get("Composition") == 2 and
                node.get("settings", {}).get("SampleMode") == 3 and
                int(node.get("settings", {}).get("ColorMode", 0)) & 1), None) if dots_output else None
            color_curve = read_input(random_color_curve, "Color")
            apply_attribute_curve(emitter, contract, random_color_curve, "color", color_curve)

            update = find_context(contract, "/Contexts/Implementations/VFXBasicUpdate.cs")
            update_position = set_attribute_node(contract, update, "position") if update else None
            orbit_rotate = connected_operator(contract, update_position, "Position") if update_position else None
            orbit_angle = connected_operator(contract, orbit_rotate, "Angle") if orbit_rotate else None
            orbit_curve, orbit_curve_max = curve_from_operator(orbit_angle)
            if orbit_curve:
                emitter["orbitDistanceCurve"] = orbit_curve
                emitter["orbitDistanceCurveMax"] = orbit_curve_max
                emitter["orbitCenter"] = vector(read_input(orbit_rotate, "RotationCenter"), (0, 0, 0))
                emitter["orbitAxis"] = vector(read_input(orbit_rotate, "RotationAxis"), (0, 1, 0))
                random_multiplier = connected_operator(contract, orbit_angle, "d")
                if random_multiplier:
                    emitter["orbitRandomness"] = {
                        "min": float(read_input(random_multiplier, "min", 1)),
                        "max": float(read_input(random_multiplier, "max", 1)),
                    }

            emitter["alphaClipThreshold"] = float(next((v for v in property_values(contract, "alphaThreshold")
                                                         if isinstance(v, (int, float))), 0.1496293))
            dots_subpixel_aa = any(str(node.get("scriptPath", "")).endswith(
                "/Blocks/Implementations/Output/SubpixelAA.cs") for node in child_nodes(contract, dots_output)) \
                if dots_output else False
            if dots_subpixel_aa:
                emitter["subpixelAA"] = True
            corner_curve = params.get("Corner Alpha Animation") or pick_property(contract, "Corner Alpha Animation", kind="curve")
            corner_period = params.get("Corner Animation Period")
            if not isinstance(corner_period, (int, float)):
                corner_period = next((v for v in property_values(contract, "Corner Animation Period")
                                      if isinstance(v, (int, float))), 80)
            emitter["additionalOutputs"] = [{
                "name": "Corners",
                "texture": contract_texture(contract, "CornerFrame16.psd", "Content/Vfx/Textures/CornerFrame16.png"),
                "blend": output_blend(corners_output, "Additive"),
                "sizeScale": 12.5,
                "alphaClipThreshold": 0,
                "alphaAnimationOverEffectTime": absolute_curve_keys(corner_curve, [{"time": 0, "value": 0}]),
                "alphaAnimationStep": True,
                "alphaAnimationPeriodSeconds": float(corner_period),
                "randomizeAlphaAnimationPhase": True,
            }]
            notes.append("Sphere volume, uniformly sampled additive position range, nonuniform position scale, initial and per-frame distance-curve rotation, per-particle random Color multiply, and the Corners output size ratio are mapped into generic data-driven modules.")
            if dots_subpixel_aa:
                notes.append("The Dots output Subpixel Anti-Aliasing block clamps each projected particle to at least one pixel and scales alpha by the original-to-clamped area ratio.")
        else:
            color = color_value(pick_property(contract, "Color"), {"x": 0.6, "y": 0.6, "z": 0.6, "w": 1.0})
            initialize = find_context(contract, "/Contexts/Implementations/VFXBasicInitialize.cs")
            capacity = context_data_capacity(contract, initialize, 128) if initialize else 128
            emitter = make_emitter("MainCloud", rate=23.1, lifetime=(0.5, 2), size=(0.5, 0.5),
                color=color, color_gradient=params.get("New Gradient"), max_particles=capacity, shape="Box", extents=(2, 1, 1.5))
            emitter["litOutput"] = True
        if profile in {"BiggerCloud", "Cloud"}:
            emitter["atlasColumns"] = 8
            emitter["atlasRows"] = 8
            emitter["flipbookBlendFrames"] = True
            emitter["normalTexture"] = contract_texture(contract, "WispySmoke03b_8x8_N.tga")
            if profile == "Cloud":
                emitter["softParticleFadeDistance"] = float(next((v for v in property_values(contract, "softParticleFadeDistance") if isinstance(v, (int, float))), 0.1001))
            notes.append("The 8x8 smoke flipbook and paired normal texture are sampled by the generic GPU material stage.")
    angle_range = set_attribute_range(contract, "angle")
    if angle_range is not None:
        radians_per_degree = math.pi / 180.0
        emitter["rotationRadians"] = {"min": min(angle_range) * radians_per_degree,
                                     "max": max(angle_range) * radians_per_degree}
    initialize_contexts = [node for node in contract.get("nodes", []) if
                           str(node.get("scriptPath", "")).endswith("/Contexts/Implementations/VFXBasicInitialize.cs")]
    for initialize in initialize_contexts:
        for block in child_nodes(contract, initialize):
            if not str(block.get("scriptPath", "")).endswith("/Blocks/Implementations/SetAttribute.cs"):
                continue
            settings = block.get("settings", {})
            attribute = str(settings.get("attribute", "")).casefold()
            random_mode = settings.get("Random", 0)
            if random_mode not in (1, 2):
                continue
            if attribute == "position" and settings.get("Composition") == 1:
                minimum = slot_value(contract, input_slot(contract, block, "A"), params)
                maximum = slot_value(contract, input_slot(contract, block, "B"), params)
                if isinstance(minimum, dict) and isinstance(maximum, dict):
                    emitter["initialPositionOffsetMin"] = vector(minimum, (0, 0, 0))
                    emitter["initialPositionOffsetMax"] = vector(maximum, (0, 0, 0))
                    emitter["initialPositionOffsetUniform"] = random_mode == 1
            elif attribute == "velocity":
                minimum = slot_value(contract, input_slot(contract, block, "A"), params)
                maximum = slot_value(contract, input_slot(contract, block, "B"), params)
                if isinstance(minimum, dict) and isinstance(maximum, dict):
                    minimum_vector = vector(minimum, (0, 0, 0))
                    maximum_vector = vector(maximum, (0, 0, 0))
                    if emitter.get("useInitialVelocityRange") is True or any(
                        minimum_vector[axis] != 0 or maximum_vector[axis] != 0 for axis in ("x", "y", "z")
                    ):
                        emitter["initialVelocityRange"] = {"min": minimum_vector, "max": maximum_vector}
                        emitter["useInitialVelocityRange"] = True
                        emitter["initialVelocityRangeUniform"] = random_mode == 1

    outputs = output_contexts(contract)
    if profile != "PointerDance":
        apply_output_orientation(contract, outputs[0] if outputs else None, emitter, params)
    has_sorted_output = apply_contract_output_sorting(emitter, additional_emitters, outputs)
    if has_sorted_output:
        notes.append("Unity sorting is applied per visible GPU particle for DistanceToCamera, YoungestInFront and CameraDepth modes, including reversed order and own-output isolation. Custom sort attributes are not serialized by these assets; Unity visual comparison remains pending.")
    source_spaces = {
        int(node["serializedFields"]["m_Space"])
        for node in contract.get("nodes", [])
        if isinstance(node.get("serializedFields", {}).get("m_Space"), int)
        and node["serializedFields"]["m_Space"] in (0, 1)
    }
    if len(source_spaces) == 1:
        source_space = "Local" if next(iter(source_spaces)) == 0 else "World"
        for output_emitter in [emitter, *additional_emitters]:
            output_emitter.setdefault("space", source_space)
    threshold = shadergraph_alpha_clip_threshold(contract, unity_root)
    if threshold is not None:
        for output_emitter in [emitter, *additional_emitters]:
            output_emitter.setdefault("alphaClipThreshold", threshold)
        notes.append(f"ShaderGraph alpha clip threshold {threshold:.9g} is applied by the generic particle material.")
    depth_fade_distance = shadergraph_pixel_depth_divisor(contract, unity_root)
    if depth_fade_distance is not None:
        for output_emitter in [emitter, *additional_emitters]:
            output_emitter.setdefault("portalDepthFadeDistance", depth_fade_distance)
        notes.append(f"ShaderGraph Pixel Depth fade divisor {depth_fade_distance:.9g} is applied by the generic portal material.")
    asset_name = "MagnetWave1" if profile == "MagnetWave-1" else profile
    contract_file = re.sub(r"[^A-Za-z0-9._-]+", "-", name).strip("-") or "Vfx"
    return {"name": asset_name, "maxInstances": 1, "sourceContract": f"Contracts/{contract_file}.contract.json",
            "sourceParameters": contract.get("parameters", []), "compatibilityNotes": notes,
            "emitters": [emitter, *additional_emitters], "parameters": parameters, "events": []}


def write_runtime_asset(contract: dict[str, Any], output_dir: Path,
                        contract_lookup: dict[str, dict[str, Any]] | None = None,
                        unity_root: Path | None = None) -> Path:
    asset = runtime_asset(contract, contract_lookup, unity_root=unity_root)
    path = output_dir / f"{asset['name']}.json"
    path.write_text(json.dumps(json_safe(asset), ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    return path


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--runtime-output-dir", type=Path)
    parser.add_argument("--contracts-only", action="store_true",
                        help="Rewrite contract sidecars and texture references without regenerating runtime JSON assets.")
    args = parser.parse_args()
    unity_root = args.unity_root.resolve()
    vfx_root = unity_root / "Assets" / "Ridah"
    paths = sorted(vfx_root.rglob("*.vfx"))
    if not paths:
        raise SystemExit(f"No .vfx files found under {vfx_root}")
    index = guid_index(unity_root)
    args.output_dir.mkdir(parents=True, exist_ok=True)
    runtime_dir = args.runtime_output_dir.resolve() if args.runtime_output_dir else args.output_dir.resolve().parent
    if not args.contracts_only:
        runtime_dir.mkdir(parents=True, exist_ok=True)
        texture_dir = runtime_dir / "Textures"
        texture_dir.mkdir(parents=True, exist_ok=True)
        white_texture = texture_dir / "White.png"
        if not white_texture.exists():
            write_png(white_texture, 1, 1, bytes((255, 255, 255, 255)))
        default_dots = sorted((unity_root / "Library" / "PackageCache").glob(
            "com.unity.visualeffectgraph@*/Textures/DefaultDot.tga"))
        if default_dots:
            write_png(texture_dir / "DefaultDot.png", *tga_rgba(default_dots[0]))
    contracts = [extract_asset(source, unity_root, index) for source in paths]
    for contract in contracts:
        resolve_texture_references(contract, unity_root, runtime_dir)
    contract_lookup = {str(contract.get("source", "")): contract for contract in contracts}
    names: dict[str, int] = {}
    for source, contract in zip(paths, contracts):
        base = re.sub(r"[^A-Za-z0-9._-]+", "-", source.stem).strip("-") or "Vfx"
        names[base] = names.get(base, 0) + 1
        suffix = f"-{names[base]}" if names[base] > 1 else ""
        output = args.output_dir / f"{base}{suffix}.contract.json"
        output.write_text(json.dumps(json_safe(contract), ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
        if not args.contracts_only:
            runtime = write_runtime_asset(contract, runtime_dir, contract_lookup, unity_root)
        print(f"{source.relative_to(unity_root).as_posix()} -> {output.name} ({len(contract['parameters'])} parameters, {len(contract['nodes'])} nodes)")
        if not args.contracts_only:
            print(f"  runtime -> {runtime.name}")
    target = "contracts" if args.contracts_only else "contracts and runtime assets"
    print(f"Extracted {len(paths)} VFX {target}.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
