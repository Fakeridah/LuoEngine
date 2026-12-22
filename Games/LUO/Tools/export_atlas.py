"""Export the saved LUO atlas catalog without modifying the Unity project."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def scalar(value: str) -> str:
    value = value.strip()
    if value.startswith('"'):
        # Unity can emit YAML's two-digit hexadecimal escapes.
        value = re.sub(r"\\x([0-9a-fA-F]{2})", r"\\u00\1", value)
        return json.loads(value)
    if value.startswith("'") and value.endswith("'"):
        return value[1:-1].replace("''", "'")
    if value in ("|", ">", "|-", ">-"):
        raise ValueError("Multiline YAML values need an explicit exporter update")
    return value


def field(lines: list[str], name: str) -> str:
    pattern = re.compile(r"^  " + re.escape(name) + r":(?:\s*(.*))?$")
    for line in lines:
        match = pattern.match(line)
        if match:
            return scalar(match.group(1) or "")
    raise ValueError(f"Missing field {name}")


def section(lines: list[str], name: str) -> list[str]:
    pattern = re.compile(r"^  " + re.escape(name) + r":(?:\s.*)?$")
    for index, line in enumerate(lines):
        if pattern.match(line):
            result = []
            for following in lines[index + 1:]:
                if re.match(r"^  [A-Za-z]\w*:", following) or following.startswith("..."):
                    break
                if following.startswith("  - ") or following.startswith("    "):
                    result.append(following)
            return result
    raise ValueError(f"Missing section {name}")


def array(lines: list[str], name: str) -> list[str]:
    result = []
    for line in section(lines, name):
        if not line.startswith("  - "):
            raise ValueError(f"Unsupported array item in {name}")
        result.append(scalar(line[4:]))
    return result


def guid(text: str) -> str:
    match = re.search(r"\bguid:\s*([0-9a-f]{32})", text)
    if not match:
        raise ValueError(f"Missing GUID: {text}")
    return match.group(1)


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def lines(path: Path) -> list[str]:
    return path.read_text(encoding="utf-8-sig").splitlines()


def export(unity: Path) -> tuple[dict, dict]:
    resources = unity / "Assets/Ridah/GameFramework/Resources"
    catalog_path = resources / "LuoAtlasCatalog.asset"
    catalog = lines(catalog_path)
    if field(catalog, "schemaVersion") != "1":
        raise ValueError("Unsupported atlas schema")
    categories = []
    for line in section(catalog, "categories"):
        if line.startswith("  - stableId:"):
            categories.append({"id": scalar(line.split(":", 1)[1])})
        elif categories:
            key, value = line.strip().split(":", 1)
            if key not in ("nameZh", "nameEn", "sortOrder"):
                raise ValueError(f"Unsupported category field {key}")
            categories[-1][key] = int(value) if key == "sortOrder" else scalar(value)
        else:
            raise ValueError("Invalid category")
    by_guid = {}
    for path in sorted((resources / "AtlasEntries").glob("*.asset")):
        meta = Path(str(path) + ".meta")
        key = guid(meta.read_text(encoding="utf-8-sig"))
        if key in by_guid:
            raise ValueError(f"Duplicate asset GUID {key}")
        by_guid[key] = path

    entries, sources = [], []
    for reference in array(catalog, "entries"):
        path = by_guid.get(guid(reference))
        if path is None:
            raise ValueError(f"Missing referenced atlas entry {reference}")
        content = lines(path)
        if field(content, "illustration") != "{fileID: 0}":
            raise ValueError(f"Illustration export required for {path}")
        entry = {
            "id": field(content, "entryId"),
            "number": field(content, "indexNumber"),
            "categoryId": field(content, "categoryId"),
            "sortOrder": int(field(content, "sortOrder")),
            "nameZh": field(content, "nameZh"),
            "nameEn": field(content, "nameEn"),
            "abbreviation": field(content, "abbreviation"),
            "aliases": array(content, "searchAliases"),
            "relatedTerms": array(content, "relatedTerms"),
            "relatedLevelIds": array(content, "relatedLevelIds"),
            "relatedEntryIds": array(content, "relatedEntryIds"),
            "prerequisiteLevelIds": array(content, "prerequisiteLevelIds"),
            "visible": field(content, "visible") == "1",
        }
        for key in ("summaryZh", "summaryEn", "principleZh", "principleEn",
                    "keyParametersZh", "keyParametersEn", "referencesZh", "referencesEn"):
            entry[key] = field(content, key)
        entries.append(entry)
        sources.append({"path": path.relative_to(unity).as_posix(), "sha256": digest(path)})

    category_ids = {c["id"] for c in categories}
    entry_ids = {e["id"] for e in entries}
    if len(category_ids) != len(categories) or len(entry_ids) != len(entries):
        raise ValueError("Duplicate atlas ID")
    for entry in entries:
        if entry["categoryId"] not in category_ids or any(
            other not in entry_ids for other in entry["relatedEntryIds"]
        ):
            raise ValueError(f"Invalid atlas reference in {entry['id']}")
    result = {"version": 1, "categories": categories, "entries": entries}
    report = {"version": 1, "catalog": {
        "path": catalog_path.relative_to(unity).as_posix(),
        "sha256": digest(catalog_path)}, "entries": sources}
    return result, report


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    catalog, report = export(args.unity_root.resolve())
    valid = True
    for filename, data in (("atlas.json", catalog), ("atlas-report.json", report)):
        path = ROOT / "Content" / filename
        text = json.dumps(data, ensure_ascii=False, indent=2) + "\n"
        if args.check:
            if not path.exists() or path.read_text(encoding="utf-8") != text:
                print(f"Out of date: {path}")
                valid = False
        else:
            path.write_text(text, encoding="utf-8", newline="\n")
    print(f"Atlas: {len(catalog['categories'])} categories, {len(catalog['entries'])} entries")
    return 0 if valid else 1


if __name__ == "__main__":
    raise SystemExit(main())
