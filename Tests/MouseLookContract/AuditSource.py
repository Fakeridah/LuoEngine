"""Check the saved Unity mouse-axis settings and exported project calibration."""
import argparse
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import re

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", type=Path, required=True)
parser.add_argument("--engine-root", type=Path, required=True)
args = parser.parse_args()
game = args.engine_root / "Games/LUO"
spec = importlib.util.spec_from_file_location("luo_export", game / "Tools/export_unity.py")
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
expected = module.read_mouse_radians(args.unity_root)
paths = [
    "ProjectSettings/InputManager.asset",
    "Assets/Ridah/RidahPlayer/PlayerAiming.cs",
    "Assets/Ridah/RidahPlayer/RidahFPS.prefab",
    "Assets/Ridah/GameFramework/LuoProgressAndSettings.cs",
]
prefab = (args.unity_root / paths[2]).read_text(encoding="utf-8-sig")
settings = (args.unity_root / paths[3]).read_text(encoding="utf-8-sig")
assert re.search(r"horizontalSensitivity: 1(?:\.0)?\s*$", prefab, re.M)
assert re.search(r"verticalSensitivity: 1(?:\.0)?\s*$", prefab, re.M)
assert re.search(r"float sensitivity = 0\.3f", settings)
projects = {}
for name in ("LUO.luoproject", "PortalLab.luoproject", "Test1.luoproject"):
    actual = json.loads((game / name).read_text(encoding="utf-8-sig"))["mouseRadiansPerPixel"]
    assert all(math.isclose(actual[axis], expected[axis], rel_tol=1e-9) for axis in ("x", "y")), name
    projects[name] = actual
print(json.dumps({
    "unitySourceSha256": {p: hashlib.sha256((args.unity_root / p).read_bytes()).hexdigest().upper() for p in paths},
    "simulatedRadiansPerPixel": expected,
    "projects": projects,
    "assumption": "One raw WM_INPUT count equals one Unity raw mouse-axis unit. Measured on Unity 6000.6.8f1: 1000 injected counts -> GetAxisRaw 50.0 (0.5*axis sensitivity 0.1)."
}, indent=2))
