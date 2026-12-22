"""Check imported shortcut identities against the saved LUO Input System asset."""
import argparse
import hashlib
import json
import pathlib
import re

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path, default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
asset = args.unity_root / "Assets/Ridah/GameFramework/Resources/LuoPlayerActions.inputactions"
candidate = args.game_root / "Games/LUO/Gameplay/UnityBindingOverrides.cs"
data = json.loads(asset.read_text(encoding="utf-8-sig"))
source = candidate.read_text(encoding="utf-8-sig")
definitions = re.findall(r'new\(ShortcutAction\.(\w+),\s*"([^"]+)",\s*new\("([0-9a-f-]+)"\)\)', source)
if not definitions:
    raise SystemExit("No shortcut definitions found")
for shortcut, action, identifier in definitions:
    map_name, action_name = action.split("/", 1)
    matches = [b for m in data["maps"] if m["name"] == map_name
               for b in m["bindings"] if b["id"].lower() == identifier.lower()
               and b["action"].split("/")[-1] == action_name]
    if len(matches) != 1 or matches[0].get("isComposite") or matches[0].get("isPartOfComposite"):
        raise SystemExit(f"Binding identity changed: {shortcut}")
    print(f"{shortcut}: {action} {identifier}")
print(f"Verified {len(definitions)} saved binding identities")
for path in (asset, candidate):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}")
