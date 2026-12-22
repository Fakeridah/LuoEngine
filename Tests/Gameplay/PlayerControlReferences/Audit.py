"""Read-only reachability audit for the PlayerAction script in Unity assets."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re


ROOTS = ["Assets/_Recovery/0.unity", "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab"]
ROOTS += [f"Assets/Ridah/GameFramework/Scenes/Test_{name}.unity" for name in "ABC"]
SCRIPT_META = "Assets/Ridah/RidahPlayer/Gameplay/PlayerAction.cs.meta"
GUID = re.compile(r"\bguid:\s*([0-9a-f]{32})\b", re.I)
HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)[^\r\n]*", re.M)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def meta_guid(data):
    match = re.search(r"^guid:\s*([0-9a-f]{32})\s*$", data.decode("utf-8-sig"), re.M | re.I)
    if not match:
        raise ValueError("Missing asset GUID")
    return match.group(1).lower()


def summarize(data, target):
    text = data.decode("utf-8-sig")
    headers = list(HEADER.finditer(text))
    result = {"prefabs": [], "scriptDocuments": [], "targetMentions": 0,
              "overrideProperties": 0, "removedComponents": 0,
              "removedObjects": 0, "addedComponents": 0, "missingPrefabSources": 0}
    for i, header in enumerate(headers):
        block = text[header.end():headers[i + 1].start() if i + 1 < len(headers) else len(text)]
        result["targetMentions"] += sum(g.lower() == target for g in GUID.findall(block))
        if header.group(1) == "114":
            script = re.search(r"^  m_Script:[ \t]*\{([^}]*)\}", block, re.M)
            if script and target in (g.lower() for g in GUID.findall(script.group(1))):
                result["scriptDocuments"].append(header.group(2))
        if header.group(1) != "1001":
            continue
        source = re.search(r"^  m_SourcePrefab:[ \t]*\{([^}]*)\}", block, re.M)
        guids = GUID.findall(source.group(1)) if source else []
        if guids:
            result["prefabs"].append(guids[0].lower())
        else:
            result["missingPrefabSources"] += 1
        result["overrideProperties"] += len(re.findall(r"^\s*(?:-\s*)?propertyPath:", block, re.M))
        for field, key in (("m_RemovedComponents", "removedComponents"),
                           ("m_RemovedGameObjects", "removedObjects"),
                           ("m_AddedComponents", "addedComponents")):
            # Unity lists are indented at the same level as the field's dash.
            match = re.search(r"^(\s*?)" + field + r":([^\r\n]*)(?:\r?\n|$)", block, re.M)
            if not match or match.group(2).strip() == "[]":
                continue
            for line in block[match.end():].splitlines():
                if not line.strip():
                    continue
                if re.match(r"^\s*-\s", line):
                    result[key] += 1
                elif line.startswith("      "):
                    continue
                else:
                    break
    return result


def build_index(assets):
    index = {}
    for directory, _, names in os.walk(assets):
        for name in names:
            if not name.lower().endswith(".prefab.meta"):
                continue
            meta = Path(directory) / name
            guid = meta_guid(meta.read_bytes())
            if guid in index:
                raise ValueError("Duplicate prefab GUID")
            index[guid] = meta
    return index


def walk_root(root_path, index, target, read_asset):
    root = read_asset(root_path)
    first = summarize(root, target)
    pending = list(first["prefabs"])
    seen = set()
    missing = set()
    matches = []
    nodes = []

    def record(identifier, data, summary):
        nodes.append({"id": identifier, "sha256": digest(data)})
        if summary["targetMentions"] or summary["scriptDocuments"]:
            matches.append({"id": identifier, "scriptDocuments": summary["scriptDocuments"],
                            "targetMentions": summary["targetMentions"]})
        return {key: summary[key] for key in ("overrideProperties", "removedComponents",
                "removedObjects", "addedComponents", "missingPrefabSources")}

    counts = record("root", root, first)
    while pending:
        guid = pending.pop()
        if guid in seen:
            continue
        seen.add(guid)
        if guid not in index:
            missing.add(guid)
            continue
        data = read_asset(index[guid].with_suffix(""))
        summary = summarize(data, target)
        extra = record(guid, data, summary)
        for key, value in extra.items():
            counts[key] += value
        pending.extend(summary["prefabs"])
    return {"rootSha256": digest(root), "reachablePrefabAssets": len(seen - missing),
            "unresolvedPrefabCount": len(missing), "targetMatches": matches,
            "overrideSummary": counts, "assets": sorted(nodes, key=lambda n: n["id"])}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("unity_root", type=Path)
    args = parser.parse_args()
    root = args.unity_root.resolve()
    meta = root / SCRIPT_META
    meta_data = meta.read_bytes()
    target = meta_guid(meta_data)
    index = build_index(root / "Assets")
    observed = {meta: digest(meta_data)}

    def read_asset(path):
        data = path.read_bytes()
        hashed = digest(data)
        previous = observed.setdefault(path, hashed)
        if previous != hashed:
            raise ValueError("Source changed during audit")
        return data

    reports = {name: walk_root(root / name, index, target, read_asset) for name in ROOTS}
    # Include metadata used to resolve reachable assets in the stability check.
    used = {node["id"] for report in reports.values() for node in report["assets"]} - {"root"}
    for guid in used:
        read_asset(index[guid])
    if any(digest(path.read_bytes()) != value for path, value in observed.items()):
        raise ValueError("Source changed during audit")
    print(json.dumps({"scope": "Static prefab reachability. Matches may be removed, disabled, or overridden. Runtime creation is not resolved.",
                      "scriptMetaSha256": digest(meta_data), "roots": reports}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
