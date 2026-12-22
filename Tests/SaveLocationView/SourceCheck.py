from pathlib import Path
import hashlib
import json
import re
import sys

root = Path(__file__).resolve().parents[2]
source = Path(sys.argv[1]).resolve()
audit = json.loads((root / "Games/LUO/Content/first-level-player-spawn-audit.json").read_text(encoding="utf-8-sig"))
for name, expected in audit["sourceSha256"].items():
    if hashlib.sha256((source / name).read_bytes()).hexdigest() != expected.lower():
        raise SystemExit("Pinned source changed: " + name)

runtime = (source / "Assets/Ridah/RidahPlayer/Movement/GokzRuntime.cs").read_text(encoding="utf-8-sig")
features = (source / "Assets/Ridah/RidahPlayer/Movement/GokzPlayerFeatures.cs").read_text(encoding="utf-8-sig")
aim = (source / "Assets/Ridah/RidahPlayer/PlayerAiming.cs").read_text(encoding="utf-8-sig")
save = re.search(r"public void SaveCurrentLocation\(\)\s*\{(.*?)\n        \}", runtime, re.S)
if not save or "rotation = player.transform.rotation" not in save[1] or "hasViewAngles" in save[1]:
    raise SystemExit("Save location source changed")
if "bodyTransform.eulerAngles = Vector3.Scale(realRotation, new Vector3(0f, 1f, 0f))" not in aim:
    raise SystemExit("Body yaw source changed")
if "!teleportAngleFixEnabled" not in features or "hasViewAngles ? viewAngles : rotation.eulerAngles" not in features:
    raise SystemExit("Teleport view source changed")
print("Pinned save location, body yaw and view synchronization sources verified")
