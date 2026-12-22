"""Export the pinned player's supported GokzPlayerFeatures settings."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re

import export_unity as unity

GAME = Path(__file__).resolve().parents[1]
AUDIT = GAME / "Content/first-level-player-spawn-audit.json"
PREFAB = "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab"
SCRIPT = "Assets/Ridah/RidahPlayer/Movement/GokzPlayerFeatures.cs"
SCENE = "Assets/_Recovery/0.unity"
FIELDS = ("jumpStatsEnabled", "paintEnabled", "paintInterval", "maximumPaintMarks", "maximumRecords", "recordOnStart", "paintCamera", "teleportAngleFixEnabled", "autoFinishLocalRuntime", "slayOnEnd")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def extract(root):
    expected = json.loads(AUDIT.read_text(encoding="utf-8-sig"))["sourceSha256"]
    sources = {name: digest(root / name) for name in (SCENE, PREFAB, SCRIPT)}
    if any(expected.get(name) != value for name, value in sources.items()):
        raise ValueError("Pinned player feature sources changed")
    script_guid = unity.file_guid(root / SCRIPT)
    docs = unity.parts(unity.read(root / PREFAB))
    components = [(ident, block) for ident, (kind, block) in docs.items()
                  if kind == 114 and unity.guid(unity.field(block, "m_Script")) == script_guid]
    if len(components) != 1 or unity.field(components[0][1], "m_Enabled", "1") != "1":
        raise ValueError("Expected one enabled player features component")
    scene = unity.read(root / SCENE)
    if re.search(r"^\s*propertyPath:\s*(?:" + "|".join(FIELDS) + r")\s*$", scene, re.M):
        raise ValueError("Player feature scene overrides need explicit mapping")
    ident, block = components[0]
    def boolean(name):
        value = unity.field(block, name)
        if value not in ("0", "1"):
            raise ValueError("Invalid boolean: " + name)
        return value == "1"
    interval = float(unity.field(block, "paintInterval"))
    marks = int(unity.field(block, "maximumPaintMarks"))
    records = int(unity.field(block, "maximumRecords"))
    if not math.isfinite(interval) or marks < 1 or records < 1 or unity.ref(unity.field(block, "paintCamera")):
        raise ValueError("Unsupported player feature settings")
    settings = {"version": 1, "jumpStatsEnabled": boolean("jumpStatsEnabled"),
                "paintEnabled": boolean("paintEnabled"), "paintInterval": interval,
                "maximumPaintMarks": marks, "maximumRecords": records,
                "recordOnStart": boolean("recordOnStart"), "teleportAngleFixEnabled": boolean("teleportAngleFixEnabled"),
                "autoFinishLocalRuntime": boolean("autoFinishLocalRuntime"), "slayOnEnd": boolean("slayOnEnd")}
    audit = {"sourceSha256": sources, "scriptMetaSha256": digest(root / (SCRIPT + ".meta")),
             "componentFileId": ident, "paintCamera": "fallback to player camera", "settings": settings}
    return settings, audit


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    settings, audit = extract(args.unity_root.resolve())
    for name, data in (("first-level-player-features.json", settings), ("first-level-player-features-audit.json", audit)):
        path = GAME / "Content" / name
        output = json.dumps(data, indent=2, allow_nan=False) + "\n"
        if args.check:
            if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
                raise SystemExit("Player feature export differs: " + str(path))
        else:
            path.write_text(output, encoding="utf-8", newline="\n")
    print("Player feature settings " + ("verified" if args.check else "exported"))


if __name__ == "__main__":
    main()
