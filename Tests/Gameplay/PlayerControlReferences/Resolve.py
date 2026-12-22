"""Classify unresolved prefab sources without exposing unrelated asset names."""

import argparse
import json
import os
from pathlib import Path
import re

from Audit import ROOTS, SCRIPT_META, build_index, digest, meta_guid, summarize


META_GUID = re.compile(rb"^guid:[ \t]*([0-9a-f]{32})[ \t]*\r?$", re.M | re.I)
IMPORTER = re.compile(rb"^([A-Za-z][A-Za-z0-9]*Importer):", re.M)


def classify(meta, extension, origin):
    importer = IMPORTER.search(meta[:4096])
    return {"origin": origin, "extension": extension.lower() or "none",
            "importer": importer.group(1).decode("ascii") if importer else "unknown",
            "metaSha256": digest(meta)}


def find_metadata(bases, wanted):
    found = {guid: [] for guid in wanted}
    paths = {}
    def on_error(error):
        raise error
    for origin, base in bases:
        if not base.is_dir():
            continue
        for directory, _, names in os.walk(base, onerror=on_error):
            for name in names:
                if not name.lower().endswith(".meta"):
                    continue
                path = Path(directory) / name
                with path.open("rb") as stream:
                    head = stream.read(256)
                match = META_GUID.search(head)
                guid = match.group(1).decode("ascii").lower() if match else None
                if guid not in found:
                    continue
                data = path.read_bytes()
                found[guid].append(classify(data, path.with_suffix("").suffix, origin))
                paths[path] = digest(data)
    return found, paths


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("unity_root", type=Path)
    root = parser.parse_args().unity_root.resolve()
    observed = {}
    def read(path):
        data = path.read_bytes()
        if observed.setdefault(path, digest(data)) != digest(data):
            raise ValueError("Source changed during classification")
        return data
    target = meta_guid(read(root / SCRIPT_META))
    index = build_index(root / "Assets")
    missing, roots = set(), {}
    for name in ROOTS:
        pending = [summarize(read(root / name), target)]
        seen, absent = set(), set()
        no_source = 0
        while pending:
            node = pending.pop()
            no_source += node["missingPrefabSources"]
            for guid in node["prefabs"]:
                if guid in seen:
                    continue
                seen.add(guid)
                if guid not in index:
                    absent.add(guid)
                    continue
                meta = read(index[guid])
                if meta_guid(meta) != guid:
                    raise ValueError("Prefab index changed")
                pending.append(summarize(read(index[guid].with_suffix("")), target))
        missing.update(absent)
        roots[name] = {"missingGuids": sorted(absent), "instancesWithoutSourceGuid": no_source}
    bases = [("Assets", root / "Assets"), ("Packages", root / "Packages"),
             ("PackageCache", root / "Library/PackageCache")]
    found, metadata = find_metadata(bases, missing)
    observed.update(metadata)
    if any(digest(path.read_bytes()) != value for path, value in observed.items()):
        raise ValueError("Source changed during classification")
    print(json.dumps({"scope": "Metadata classification only. Imported assets and runtime behavior remain unverified.",
                      "roots": roots, "sources": found}, indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
