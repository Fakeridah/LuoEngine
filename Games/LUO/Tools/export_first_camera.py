"""Export the pinned player's nested camera settings from the Unity project."""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import re

import export_unity as unity

GAME = Path(__file__).resolve().parents[1]
REFERENCE = GAME.parents[1] / "Tests/FirstLevelAudit/reference.json"
PLAYER = "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab"
FPS = "Assets/Ridah/RidahPlayer/RidahFPS.prefab"
AIMING = "Assets/Ridah/RidahPlayer/PlayerAiming.cs"
SCENE = "Assets/_Recovery/0.unity"
INPUT = "ProjectSettings/InputManager.asset"
OPTIONS = "Assets/Ridah/GameFramework/LuoProgressAndSettings.cs"
FIELDS = ("lockView", "csgoVerticalFieldOfView", "defaultNearClipPlane", "portalNearClipPlane",
          "horizontalSensitivity", "verticalSensitivity", "minYRotation", "maxYRotation")


def export(root: Path) -> tuple[dict, dict]:
    reference = json.loads(REFERENCE.read_text(encoding="utf-8-sig"))
    for path, expected in ((PLAYER, reference["prefab"]["sha256"]), (SCENE, reference["scene"]["sha256"])):
        if unity.sha(root / path).upper() != expected:
            raise ValueError(f"Pinned source changed: {path}")
    fps_guid = unity.file_guid(root / FPS)
    player_guid = unity.file_guid(root / PLAYER)
    script_guid = unity.file_guid(root / AIMING)
    player = unity.parts(unity.read(root / PLAYER))
    scene = unity.parts(unity.read(root / SCENE))
    for docs, expected, label in ((player, fps_guid, "FPS"), (scene, player_guid, "Player")):
        instances = [b for k, b in docs.values() if k == 1001 and
                     unity.guid(unity.field(b, "m_SourcePrefab", "")) == expected]
        if len(instances) != 1:
            raise ValueError(f"Expected one nested {label} prefab")
        for key in (*FIELDS, "realRotation", "near clip plane", "far clip plane", "field of view", "orthographic"):
            if re.search(r"propertyPath:\s*" + re.escape(key) + r"(?:\.[^\r\n]*)?\s*$", instances[0], re.M):
                raise ValueError(f"{label} camera override needs explicit mapping: {key}")
    fps = unity.parts(unity.read(root / FPS))
    aiming = [b for k, b in fps.values() if k == 114 and
              unity.guid(unity.field(b, "m_Script", "")) == script_guid]
    cameras = [b for k, b in fps.values() if k == 20]
    if len(aiming) != 1 or len(cameras) != 1:
        raise ValueError("Expected one PlayerAiming and one camera in RidahFPS")
    block, camera = aiming[0], cameras[0]
    if unity.field(block, "m_Enabled") != "1" or unity.field(camera, "m_Enabled") != "1":
        raise ValueError("Disabled camera or aiming component needs explicit mapping")
    if unity.field(camera, "orthographic") != "0":
        raise ValueError("Orthographic camera needs explicit mapping")
    lock = unity.unity_bool(block, "lockView", False) == "true"
    numbers = [float(unity.field(block, key)) for key in FIELDS[1:]]
    far = float(unity.field(camera, "far clip plane"))
    if not all(math.isfinite(x) for x in [*numbers, far]):
        raise ValueError("Non-finite camera setting")
    fov, near, portal_near, horizontal, vertical, min_pitch, max_pitch = numbers
    if not (0 < fov < 180 and 0 < near < far and 0 < portal_near < far and min_pitch <= max_pitch):
        raise ValueError("Invalid camera projection or rotation limits")
    initial = unity.vector(unity.field(block, "realRotation"))
    if not all(math.isfinite(v) for v in initial.values()) or initial["z"] != 0:
        raise ValueError("Initial camera roll needs explicit mapping")
    settings = {"verticalFov": fov, "near": near, "portalNear": portal_near, "far": far,
                "initialViewEulerDegrees": initial,
                "horizontalSensitivity": horizontal, "verticalSensitivity": vertical,
                "minYRotation": min_pitch, "maxYRotation": max_pitch, "lockView": lock}
    input_text = unity.read(root / INPUT)
    axes = {}
    for name in ("Mouse X", "Mouse Y"):
        match = re.search(r"^  - serializedVersion: 3\s*\n  +m_Name: " + re.escape(name) +
                          r"\s*\n(.*?)(?=^  - serializedVersion:|\Z)", input_text, re.M | re.S)
        if not match:
            raise ValueError(f"Missing legacy input axis {name}")
        fields = dict(re.findall(r"^    (sensitivity|type|axis):\s*([-\d.]+)\s*$", match[1], re.M))
        if set(fields) != {"sensitivity", "type", "axis"} or int(fields["type"]) != 1:
            raise ValueError(f"Unexpected legacy input axis {name}")
        axes[name] = {"sensitivity": float(fields["sensitivity"]), "axis": int(fields["axis"])}
    option = re.findall(r"public float sensitivity\s*=\s*([-\d.]+)f", unity.read(root / OPTIONS))
    if len(option) != 1:
        raise ValueError("Expected one global sensitivity default")
    report = {"scope": "Pinned first-level PlayerAiming and its nested camera",
              "sourceSha256": {p: unity.sha(root / p) for p in
                               (PLAYER, FPS, AIMING, SCENE, FPS + ".meta", AIMING + ".meta", INPUT, OPTIONS)},
              "settings": settings, "legacyMouseAxes": axes, "globalSensitivityDefault": float(option[0]), "cameraSerializedFov": float(unity.field(camera, "field of view")),
              "effectiveFovSource": "PlayerAiming.ApplySourceCameraSettings",
              "initialViewSource": "PlayerAiming.realRotation, applied to body and view in Update",
              "scrollZoom": "MiddleMouseScrollScale call is commented out",
              "limitations": ["Physical Unity mouse-axis units are not measured.",
                              "Prefab and scene overrides of mapped fields require explicit mapping."]}
    return settings, report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    settings, report = export(args.unity_root.resolve())
    for name, value in (("first-level-camera.json", settings), ("first-level-camera-audit.json", report)):
        path = GAME / "Content" / name
        output = json.dumps(value, indent=2, ensure_ascii=False, allow_nan=False) + "\n"
        if args.check:
            if not path.is_file() or path.read_text(encoding="utf-8-sig") != output:
                raise SystemExit("Camera export differs: " + name)
        else:
            path.write_text(output, encoding="utf-8", newline="\n")
    print("First-level camera " + ("verified" if args.check else "exported"))


if __name__ == "__main__":
    main()
