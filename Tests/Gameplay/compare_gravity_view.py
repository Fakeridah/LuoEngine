"""Compare LUO's saved gravity/view methods with the standalone camera.

The generated program supplies mouse deltas and fixed-step times to the original
methods using small Unity math adapters. It does not execute Unity or its event loop.
"""
import argparse
import hashlib
import pathlib
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path, default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
player = args.unity_root / "Assets/Ridah/RidahPlayer"
surf = player / "Movement/SurfCharacter.cs"
aim = player / "PlayerAiming.cs"
free = player / "RidahSimpleCameraController.cs"
candidate = args.game_root / "Games/LUO/Movement/SourcePlayer.cs"
template = pathlib.Path(__file__).with_name("GravityViewReference.cs.template")
world = args.game_root / "Tests/Gameplay/BoxTestWorld.cs"


def method(path, signature):
    text = path.read_text(encoding="utf-8-sig")
    start = text.index(signature)
    opening = text.index("{", start)
    depth, cursor = 1, opening + 1
    while depth and cursor < len(text):
        depth += (text[cursor] == "{") - (text[cursor] == "}")
        cursor += 1
    if depth:
        raise ValueError("Unclosed method " + signature)
    return text[start:cursor]


# The free camera explicitly snaps its roll on entry while the player rolls
# toward the target during FixedUpdate.
free_text = free.read_text(encoding="utf-8-sig")
for fragment in ("float gravityRoll = LZM.Player != null", "? -180f", "Quaternion.Euler("):
    if fragment not in free_text:
        raise SystemExit("Free camera assumption changed: " + fragment)
methods = {
    "// GRAVITY_SHIFT": method(surf, "public void ShiftGravityDirection()"),
    "// GRAVITY_EFFECT": method(surf, "private void UpdateGravityEFX()"),
    "// AIM_UPDATE": method(aim, "private void Update()"),
}
body = template.read_text(encoding="utf-8-sig")
for marker, source in methods.items():
    if body.count(marker) != 1:
        raise SystemExit("Invalid template marker " + marker)
    body = body.replace(marker, source)
out = pathlib.Path(tempfile.mkdtemp(prefix="luo-gravity-view-"))
project = (
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
    '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
    '<Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="'
    + escape(str((args.game_root / "Games/LUO/LUO.Game.csproj").resolve()))
    + '" /><Compile Include="' + escape(str(world.resolve()))
    + '" Link="BoxTestWorld.cs" /></ItemGroup></Project>'
)
(out / "compare.csproj").write_text(project, encoding="utf-8")
(out / "Program.cs").write_text(body, encoding="utf-8")
for path in (surf, aim, free, candidate, template, world):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                 "-c", "Release"], check=False).returncode)
