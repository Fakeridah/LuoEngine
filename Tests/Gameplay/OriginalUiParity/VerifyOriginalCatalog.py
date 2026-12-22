"""Compare the original Unity catalog's UI fields with the exported catalog."""

import argparse
import hashlib
import json
import re
from collections import Counter
from pathlib import Path


def scalar(value):
    if value.startswith('"'):
        # Unity YAML also uses the two-digit hexadecimal escape.
        return json.loads(re.sub(r"\\x([0-9a-fA-F]{2})", r"\\u00\1", value))
    return value


def read_records(path):
    records = []
    current = None
    alias_indent = None
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        start = re.match(r"^( *)- stableId: (.*)$", line)
        if start:
            current = {"indent": len(start[1]), "id": scalar(start[2]), "aliases": []}
            records.append(current)
            alias_indent = None
            continue
        if current is None:
            continue
        if alias_indent is not None:
            item = re.match(r"^( *)- (.*)$", line)
            if item and len(item[1]) == alias_indent:
                current["aliases"].append(scalar(item[2]))
                continue
            alias_indent = None
        field = re.match(r"^( *)(\w+):(?: (.*))?$", line)
        if field and len(field[1]) == current["indent"] + 2:
            if field[2] == "searchAliases" and not field[3]:
                alias_indent = len(field[1])
            if field[2] in {
                "displayNumber", "nameZh", "nameEn", "sortOrder", "descriptionZh",
                "descriptionEn", "status", "previewImage",
                "technicalNotesZh", "technicalNotesEn",
                "allowTimerHudSetting", "allowSpeedHudSetting", "allowMovementDataSetting",
                "allowTipsSetting", "allowAutoSaveSetting", "forceAntiAliasing",
                "forcedAntiAliasing", "overrideTimerHud", "showTimerHud",
                "overrideSpeedHud", "showSpeedHud", "overrideMovementDataHud",
                "showMovementData", "overrideTips", "showTips",
                "saveCheckpoints", "saveCompletion", "recordBestTime",
            }:
                current[field[2]] = scalar(field[3] or "")
    return records


def main():
    root = Path(__file__).resolve().parents[3]
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, default=Path(
        "D:/Unity/LUO/Assets/Ridah/GameFramework/Resources/LuoGameCatalog.asset"))
    parser.add_argument("--catalog", type=Path, default=root / "Games/LUO/Content/catalog.json")
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    records = read_records(args.source)
    exported = json.loads(args.catalog.read_text(encoding="utf-8-sig"))
    index = {entry["id"]: entry for entry in exported}
    fields = {
        "displayNumber": "number", "nameZh": "nameZh", "nameEn": "nameEn",
        "sortOrder": "sortOrder", "descriptionZh": "descriptionZh",
        "descriptionEn": "descriptionEn", "status": "status",
    }
    level_flags = {
        "allowTimerHudSetting": ("allowTimerSetting", True),
        "allowSpeedHudSetting": ("allowSpeedSetting", True),
        "allowMovementDataSetting": ("allowMovementSetting", True),
        "allowTipsSetting": ("allowTipsSetting", True),
        "allowAutoSaveSetting": ("allowAutoSaveSetting", True),
        "forceAntiAliasing": ("forceAntiAliasing", False),
        "saveCheckpoints": ("saveCheckpoints", True),
        "saveCompletion": ("saveCompletion", True),
        "recordBestTime": ("recordBestTime", True),
    }
    overrides = {
        "forcedTimer": ("overrideTimerHud", "showTimerHud"),
        "forcedSpeed": ("overrideSpeedHud", "showSpeedHud"),
        "forcedMovement": ("overrideMovementDataHud", "showMovementData"),
        "forcedTips": ("overrideTips", "showTips"),
    }
    kinds = {2: "category", 4: "chapter", 6: "level"}
    parents = {}
    errors = Counter()
    for record in records:
        indent = record["indent"]
        if indent not in kinds:
            errors["unexpectedIndent"] += 1
            continue
        parent = parents.get(indent - 2, "")
        parents[indent] = record["id"]
        for deeper in list(parents):
            if deeper > indent:
                del parents[deeper]
        entry = index.get(record["id"])
        if entry is None:
            errors["missingId"] += 1
            continue
        if entry.get("kind") != kinds[indent]:
            errors["kind"] += 1
        if (entry.get("parentId") or "") != parent:
            errors["parentId"] += 1
        for source_field, target_field in fields.items():
            if str(record.get(source_field, "")) != str(entry.get(target_field, "")):
                errors[source_field] += 1
        if kinds[indent] == "level":
            if record["aliases"] != entry.get("aliases", []):
                errors["aliases"] += 1
            for field in ("technicalNotesZh", "technicalNotesEn"):
                if record.get(field, "") != entry.get(field, ""):
                    errors[field] += 1
            for source_field, (target_field, default) in level_flags.items():
                value = record.get(source_field)
                if value not in ("0", "1") or (value == "1") != entry.get(target_field, default):
                    errors[source_field] += 1
            for target_field, (flag, value) in overrides.items():
                expected = record.get(value) == "1" if record.get(flag) == "1" else None
                if expected != entry.get(target_field):
                    errors[target_field] += 1
            if int(record.get("forcedAntiAliasing", "2")) != entry.get("forcedAntiAliasing", 2):
                errors["forcedAntiAliasing"] += 1
    if len(index) != len(exported):
        errors["duplicateExportId"] += len(exported) - len(index)
    if len({r["id"] for r in records}) != len(records):
        errors["duplicateSourceId"] += 1
    if len(records) != len(exported):
        errors["recordCount"] += 1
    result = {
        "sourceSha256": hashlib.sha256(args.source.read_bytes()).hexdigest().upper(),
        "catalogSha256": hashlib.sha256(args.catalog.read_bytes()).hexdigest().upper(),
        "sourceRecords": len(records),
        "exportRecords": len(exported),
        "kinds": dict(Counter(kinds.get(r["indent"], "unknown") for r in records)),
        "previewReferences": sum("guid:" in r.get("previewImage", "") for r in records),
        "checkedFields": [*fields, "kind", "parentId", "aliases", "technicalNotesZh",
                          "technicalNotesEn", *level_flags, *overrides, "forcedAntiAliasing"],
        "errors": dict(errors),
        "passed": not errors,
    }
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result))
    return 0 if not errors else 1


if __name__ == "__main__":
    raise SystemExit(main())
