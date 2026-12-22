"""Compare saved Unity jump-stat methods with the standalone observer.

The generated program supplies scripted movement samples at 128 Hz. It checks
the actual source methods and JumpStatistics, without running Unity physics.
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
movement = args.unity_root / "Assets/Ridah/RidahPlayer/Movement"
source = movement / "GokzPlayerFeatures.cs"
types = movement / "GokzJumpStats.cs"
candidate = args.game_root / "Games/LUO/Gameplay/JumpStatistics.cs"
template = pathlib.Path(__file__).with_name("JumpStatsReference.cs.template")
text = source.read_text(encoding="utf-8-sig")


def method(signature):
    start = text.index(signature)
    opening = text.index("{", start)
    depth = 1
    cursor = opening + 1
    while depth and cursor < len(text):
        depth += (text[cursor] == "{") - (text[cursor] == "}")
        cursor += 1
    if depth:
        raise ValueError("Unclosed method " + signature)
    return text[start:cursor]


methods = "\n\n".join(method(s) for s in (
    "public void RecordMovementTick(Vector3 positionBefore, Vector3 velocityBefore, float viewYawDelta)",
    "private static float GetHorizontalSpeedHu(Vector3 velocity, float gravitySign)",
    "private GokzJumpTier GetJumpTier(GokzJumpType type, float distance)",
))
type_text = types.read_text(encoding="utf-8-sig")
type_text = type_text[type_text.index("public enum GokzJumpType"):type_text.index("/// <summary>")]
body = template.read_text(encoding="utf-8-sig")
if body.count("// UNITY_METHODS") != 1 or body.count("// UNITY_TYPES") != 1:
    raise SystemExit("Invalid comparison template")
out = pathlib.Path(tempfile.mkdtemp(prefix="luo-jumpstats-"))
project = (
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
    '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
    '<Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="'
    + escape(str((args.game_root / "Games/LUO/LUO.Game.csproj").resolve())) + '" /></ItemGroup></Project>'
)
(out / "compare.csproj").write_text(project, encoding="utf-8")
(out / "Program.cs").write_text(body.replace("// UNITY_METHODS", methods).replace("// UNITY_TYPES", type_text),
                               encoding="utf-8")
for path in (source, types, candidate, template):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                 "-c", "Release"], check=False).returncode)
