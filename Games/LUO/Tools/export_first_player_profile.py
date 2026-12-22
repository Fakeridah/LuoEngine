"""Export the supported GOKZ profile defaults from the pinned first-level player.

The report retains source fields without a current runtime mapping. Unity files
are read only. Per-scene saved preferences are loaded separately at runtime.
"""
from __future__ import annotations

import argparse
import json
import math
import re
from pathlib import Path

import export_unity as unity

GAME = Path(__file__).resolve().parents[1]
REFERENCE = GAME.parents[1] / "Tests/FirstLevelAudit/reference.json"
PROFILE_SCRIPT = "Assets/Ridah/RidahPlayer/Movement/GokzProfile.cs"

PRESERVED_ONLY = ("virtualButtonIndicators", "buttonThroughPlayers", "safeguard", "tpAngleFix")

NUMBERS = {
    "safeguard": "safeguard",
    "checkpointVolume": "checkpointVolume",
    "teleportVolume": "teleportVolume",
    "timerVolume": "timerVolume",
    "errorVolume": "errorVolume",
    "jumpstatsVolume": "jumpstatsVolume",
    "jumpstatsMinimumBroadcastTier": "jumpstatsMinimumBroadcastTier",
}

BOOLS = {
    "virtualButtonIndicators": "virtualButtonIndicators",
    "buttonThroughPlayers": "buttonThroughPlayers",
    "tpAngleFix": "tpAngleFix",
    "checkpointSounds": "checkpointSounds",
    "teleportSounds": "teleportSounds",
    "errorSounds": "errorSounds",
    "jumpstatsChatReport": "jumpstatsChatReport",
    "jumpstatsConsoleReport": "jumpstatsConsoleReport",
    "jumpstatsSounds": "jumpstatsSounds",
    "jumpstatsFailstatsChat": "jumpstatsFailstatsChat",
    "jumpstatsFailstatsConsole": "jumpstatsFailstatsConsole",
    "quietSoundscapes": "quietSoundscapes",
    "quietFallDamageSound": "quietFallDamageSound",
    "quietAmbientSounds": "quietAmbientSounds",
    "showPlayers": "showPlayers", "centerPanel": "showCenterPanel", "showTimeType": "showTimeType",
    "timerText": "showTimer", "speedText": "showSpeed", "tips": "showTips",
    "showControls": "showControls", "showKeys": "showKeys", "deadStrafe": "showDeadStrafe",
    "checkpointMessages": "showCheckpointMessages", "jumpstatsEnabled": "showJumpStats",
    "showStrafeStats": "showStrafeStats", "slayOnEnd": "slayOnEnd",
}
PALETTE = {
    "red": (1, 0, 0), "white": (1, 1, 1), "black": (0, 0, 0), "blue": (0, 0, 1),
    "brown": (139 / 255, 69 / 255, 19 / 255), "green": (0, 128 / 255, 0),
    "yellow": (1, 1, 0), "purple": (128 / 255, 0, 128 / 255),
}
SIZES = {"Small": 4 * .05 / .13, "Medium": 4, "Big": 4 * .4 / .13}


def export(root: Path) -> tuple[dict, dict]:
    reference = json.loads(REFERENCE.read_text(encoding="utf-8-sig"))
    prefab = root / reference["prefab"]["path"]
    scene = root / reference["scene"]["path"]
    if unity.sha(prefab).upper() != reference["prefab"]["sha256"] or unity.sha(scene).upper() != reference["scene"]["sha256"]:
        raise ValueError("Refresh the pinned first-level reference before exporting the profile.")
    script = root / PROFILE_SCRIPT
    source = unity.read(script)
    guid = unity.file_guid(script)
    matches = [(ident, block) for ident, (kind, block) in unity.parts(unity.read(prefab)).items()
               if kind == 114 and unity.guid(unity.field(block, "m_Script", "")) == guid]
    if len(matches) != 1:
        raise ValueError("Expected exactly one direct GOKZ profile component.")
    component_id, block = matches[0]
    # Overrides of this component in the scene need explicit support.
    prefab_guid = reference["player"]["guid"]
    if re.search(r"target: \{fileID: " + str(component_id) + r", guid: " + prefab_guid + r",", unity.read(scene)):
        raise ValueError("The first scene overrides the GOKZ profile. Review the override mapping.")

    fields = re.findall(r"\[SerializeField[^\]]*\]\s*private\s+(?:bool|int|float|Color)\s+(\w+)", source)
    profile = {"version": 1}
    defaults = []
    for name, target in BOOLS.items():
        value = unity.field(block, name, "")
        if value == "":
            default = re.search(r"private\s+bool\s+" + name + r"\s*(?:=\s*(true|false))?\s*;", source)
            if not default:
                raise ValueError("Missing profile field: " + name)
            value = "1" if default.group(1) == "true" else "0"
            defaults.append(name)
        if value not in ("0", "1"):
            raise ValueError("Invalid profile boolean: " + name)
        profile[target] = value == "1"

    for name, target in NUMBERS.items():
        value = unity.field(block, name, "")
        if value == "":
            raise ValueError("Missing numeric profile field: " + name)
        number = int(value) if name in ("jumpstatsMinimumBroadcastTier", "safeguard") else float(value)
        if not math.isfinite(number):
            raise ValueError("Invalid profile number: " + name)
        profile[target] = number

    color = unity.vector(unity.field(block, "paintColor"), "rgba")
    colors = [name for name, rgb in PALETTE.items()
              if abs(color["a"] - 1) < .0001 and all(abs(color[c] - v) < .0001 for c, v in zip("rgb", rgb))]
    if len(colors) != 1:
        raise ValueError("The profile paint color is outside the supported palette.")
    size = float(unity.field(block, "paintSize"))
    sizes = [name for name, value in SIZES.items() if abs(size - value) < .0001]
    if len(sizes) != 1:
        raise ValueError("The profile paint size is outside the supported presets.")
    profile["paintColor"], profile["paintSize"] = colors[0], sizes[0]
    unmapped = {name: unity.field(block, name, "script-default") for name in fields
                if name not in BOOLS and name not in NUMBERS and name not in ("paintColor", "paintSize")}
    report = {
        "scope": "Serialized GOKZ profile defaults for the pinned first-level player. Runtime PlayerPrefs may override them.",
        "scene": reference["scene"], "playerPrefab": reference["prefab"],
        "profileScript": {"path": PROFILE_SCRIPT, "sha256": unity.sha(script)},
        "componentFileId": component_id, "mappedFields": {**BOOLS, **NUMBERS, "paintColor": "paintColor", "paintSize": "paintSize"},
        "scriptDefaultsUsed": defaults, "preservedOnlyFields": list(PRESERVED_ONLY),
        "unmappedSerializedFields": unmapped,
    }
    return profile, report


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    profile, report = export(args.unity_root.resolve())
    for name, value in [("first-level-player-profile.json", profile),
                        ("first-level-player-profile-audit.json", report)]:
        path = GAME / "Content" / name
        output = json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
        if args.check:
            if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
                raise SystemExit("First-level player profile differs: " + str(path))
        else:
            path.write_text(output, encoding="utf-8", newline="\n")
    print("First-level player profile " + ("verified" if args.check else "exported"))


if __name__ == "__main__":
    main()