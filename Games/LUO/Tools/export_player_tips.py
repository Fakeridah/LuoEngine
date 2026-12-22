"""Export saved tip text and timing from the pinned first-level player."""
import argparse
import json
import math
from pathlib import Path
import re

import export_unity as unity
from export_player_features import GAME, PREFAB, SCENE, SCRIPT, digest


def extract(root):
    pinned = json.loads((GAME / "Content/first-level-player-features-audit.json").read_text(encoding="utf-8-sig"))
    sources = {name: digest(root / name) for name in (SCENE, PREFAB, SCRIPT)}
    if sources != pinned["sourceSha256"]:
        raise ValueError("Pinned player sources changed")
    component = pinned["componentFileId"]
    prefab_guid = unity.file_guid(root / PREFAB)
    matches = [block for ident, (kind, block) in unity.parts(unity.read(root / PREFAB)).items()
               if kind == 114 and ident == component]
    if len(matches) != 1:
        raise ValueError("Missing player features component")
    scene = unity.read(root / SCENE)
    for target in re.findall(r"\btarget:\s*(\{[^}]*\})", scene):
        if unity.ref(target) == component and unity.guid(target) == prefab_guid:
            raise ValueError("Scene overrides of player tips need explicit mapping")
    block = matches[0]
    match = re.search(r"^  tips:[ \t]*(?:\[\])?[ \t]*\r?\n((?:  - [^\r\n]*\r?\n)*)", block, re.M)
    if not match:
        raise ValueError("Unsupported tips serialization")
    tips = [unity.string(line[4:].strip()) for line in match.group(1).splitlines()]
    prefix = unity.string(unity.field(block, "chatPrefix"))
    interval = float(unity.field(block, "tipInterval"))
    if not math.isfinite(interval) or interval < 1 or any(not isinstance(t, str) for t in tips):
        raise ValueError("Unsupported tip settings")
    settings = {"version": 1, "chatPrefix": prefix, "intervalSeconds": interval, "tips": tips}
    audit = {"sourceSha256": sources, "componentFileId": component, "settings": settings,
             "scope": "Saved first-level player component. Runtime changes are unverified."}
    return settings, audit


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    settings, audit = extract(args.unity_root.resolve())
    for name, data in (("first-level-player-tips.json", settings), ("first-level-player-tips-audit.json", audit)):
        path = GAME / "Content" / name
        output = json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
        if args.check:
            if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
                raise SystemExit("Player tips export differs: " + str(path))
        else:
            path.write_text(output, encoding="utf-8", newline="\n")
    print("Player tips " + ("verified" if args.check else "exported"))


if __name__ == "__main__":
    main()
