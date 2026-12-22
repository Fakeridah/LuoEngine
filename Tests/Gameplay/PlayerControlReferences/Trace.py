"""Trace serialized movement-control fields and relevant prefab overrides."""

import argparse
import json
from pathlib import Path
import re

from Audit import ROOTS, SCRIPT_META, HEADER, GUID, build_index, digest, meta_guid


def field(body, name):
    match = re.search(r"^  " + re.escape(name) + r":[ \t]*([^\r\n]*)", body, re.M)
    if not match:
        return None
    value = match.group(1).strip()
    if value.startswith("{") and "}" not in value:
        flow = re.match(r"\{[^}]*\}", body[match.start(1):], re.S)
        return flow.group(0) if flow else None
    return value


def reference(value):
    if not value:
        return None
    local = re.search(r"\bfileID:\s*(-?\d+)", value)
    guid = GUID.search(value)
    return (guid.group(1).lower() if guid else None, local.group(1)) if local else None


def enum_values(source):
    match = re.search(r"\benum\s+Action\s*\{([^}]+)\}", source, re.S)
    if not match:
        raise ValueError("PlayerAction enum not found")
    body = re.sub(r"//[^\r\n]*|/\*.*?\*/", "", match.group(1), flags=re.S)
    value, result = 0, {}
    for part in body.split(","):
        if not part.strip():
            continue
        item = re.fullmatch(r"\s*(\w+)\s*(?:=\s*(-?\d+))?\s*", part)
        if not item:
            raise ValueError("Unsupported PlayerAction enum initializer")
        if item.group(2) is not None:
            value = int(item.group(2))
        if item.group(1) in ("LockJump", "Freeze"):
            result[item.group(1)] = value
        value += 1
    if len(result) != 2:
        raise ValueError("Required control actions not found")
    return result


def control_kind(value, enum):
    try:
        number = int(value)
    except (TypeError, ValueError):
        return "unknown"
    return "lock-jump" if number == enum["LockJump"] else "freeze" if number == enum["Freeze"] else "other"


def boolean(value):
    return True if value == "1" else False if value == "0" else None


def documents(data):
    text = data.decode("utf-8-sig")
    heads = list(HEADER.finditer(text))
    return [(h.group(1), h.group(2), text[h.end():heads[i + 1].start() if i + 1 < len(heads) else len(text)])
            for i, h in enumerate(heads)]


def list_field(body, name):
    match = re.search(r"^    " + re.escape(name) + r":[^\r\n]*(?:\r?\n|$)", body, re.M)
    if not match:
        return ""
    lines = []
    for line in body[match.end():].splitlines():
        if line.strip() and not (line.startswith("      ") or line.startswith("    -")):
            break
        lines.append(line)
    return "\n".join(lines)


def parse_node(data, script_guid, enum):
    docs = documents(data)
    aliases, objects, components, instances = {}, {}, [], []
    for kind, local, body in docs:
        corresponding = reference(field(body, "m_CorrespondingSourceObject"))
        if corresponding and corresponding[0]:
            aliases[local] = corresponding
        if kind == "1":
            objects[local] = boolean(field(body, "m_IsActive"))
        if kind == "114" and reference(field(body, "m_Script")) == (script_guid, "11500000"):
            obj = reference(field(body, "m_GameObject"))
            components.append({"id": local, "objectId": obj[1] if obj else None,
                               "enabled": boolean(field(body, "m_Enabled")),
                               "action": control_kind(field(body, "action"), enum),
                               "lockJump": boolean(field(body, "LockJump")),
                               "freeze": boolean(field(body, "freeze"))})
        if kind == "1001":
            source = reference(field(body, "m_SourcePrefab"))
            instances.append((local, source[0] if source else None, body))
    for component in components:
        component["objectActive"] = objects.get(component["objectId"])
    return {"aliases": aliases, "components": components, "instances": instances, "sha256": digest(data)}


def relevant_overrides(node_id, node, targets, enum):
    def resolve(ref):
        if ref is None:
            return None
        guid, local = ref
        return (guid, local) if guid else node["aliases"].get(local, (node_id, local))

    result = []
    for local, source, body in node["instances"]:
        changes, removed = [], []
        mods = list(re.finditer(r"^[ \t]*-[ \t]*target:[ \t]*(\{[^}]*\})", body, re.M))
        for i, match in enumerate(mods):
            target = resolve(reference(match.group(1)))
            if target not in targets:
                continue
            tail = body[match.end():mods[i + 1].start() if i + 1 < len(mods) else len(body)]
            prop = re.search(r"^[ \t]*propertyPath:[ \t]*([^\r\n]*)", tail, re.M)
            value = re.search(r"^[ \t]*value:[ \t]*([^\r\n]*)", tail, re.M)
            key = prop.group(1).strip() if prop else ""
            if key not in ("action", "LockJump", "freeze", "m_Enabled", "m_IsActive"):
                continue
            raw = value.group(1).strip() if value else None
            changes.append({"target": list(target), "property": key,
                            "value": control_kind(raw, enum) if key == "action" else boolean(raw)})
        for field_name, kind in (("m_RemovedComponents", "component"), ("m_RemovedGameObjects", "object")):
            for ref in re.findall(r"\{[^}]*\}", list_field(body, field_name)):
                target = resolve(reference(ref))
                if target in targets:
                    removed.append({"target": list(target), "kind": kind})
        result.append({"id": local, "source": source, "changes": changes, "removed": removed})
    return result


def trace(nodes, root_ids, enum):
    targets = set()
    for node_id, node in nodes.items():
        for component in node["components"]:
            targets.add((node_id, component["id"]))
            if component["objectId"]:
                targets.add((node_id, component["objectId"]))
    edges = {key: relevant_overrides(key, node, targets, enum) for key, node in nodes.items()}
    relevant = {key for key, node in nodes.items() if node["components"]}
    while True:
        expanded = relevant | {key for key, links in edges.items() if any(e["source"] in relevant for e in links)}
        if expanded == relevant:
            break
        relevant = expanded
    output = {}
    for root in root_ids:
        pending, seen = [root], set()
        while pending:
            key = pending.pop()
            if key in seen or key not in nodes:
                continue
            seen.add(key)
            pending.extend(e["source"] for e in edges[key] if e["source"] in relevant)
        output[root] = {key: {"sha256": nodes[key]["sha256"], "components": nodes[key]["components"],
                              "instances": [e for e in edges[key] if e["source"] in relevant or e["changes"] or e["removed"]]}
                        for key in sorted(seen) if key in relevant}
    return output


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("unity_root", type=Path)
    root = parser.parse_args().unity_root.resolve()
    meta = root / SCRIPT_META
    script = root / "Assets/Ridah/RidahPlayer/Gameplay/PlayerAction.cs"
    observed = {}
    def read(path):
        data = path.read_bytes()
        if observed.setdefault(path, digest(data)) != digest(data):
            raise ValueError("Source changed during trace")
        return data
    target = meta_guid(read(meta))
    enum = enum_values(read(script).decode("utf-8-sig"))
    index = build_index(root / "Assets")
    nodes, pending = {}, []
    for name in ROOTS:
        nodes[name] = parse_node(read(root / name), target, enum)
        pending.extend(source for _, source, _ in nodes[name]["instances"] if source)
    missing = set()
    while pending:
        guid = pending.pop()
        if guid in nodes or guid in missing:
            continue
        if guid not in index:
            missing.add(guid)
            continue
        read(index[guid])
        nodes[guid] = parse_node(read(index[guid].with_suffix("")), target, enum)
        pending.extend(source for _, source, _ in nodes[guid]["instances"] if source)
    result = trace(nodes, ROOTS, enum)
    if any(digest(path.read_bytes()) != value for path, value in observed.items()):
        raise ValueError("Source changed during trace")
    print(json.dumps({"scope": "Static candidates and direct overrides only. Ancestor activation, unresolved prefabs and runtime creation are not evaluated.",
                      "scriptSha256": observed[script], "scriptMetaSha256": observed[meta],
                      "unresolvedPrefabCount": len(missing), "roots": result}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
