"""Compare the saved Unity duck methods with the standalone duck transition.

The harness scripts ground, ladder, obstruction and position inputs. It uses
the original methods and the actual SourcePlayer.UpdateDuck, with a minimal
Unity math and collision adapter. It does not run Unity or a physics engine.
"""
import argparse
import hashlib
import pathlib
import re
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path,
                    default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
movement = args.unity_root / "Assets/Ridah/RidahPlayer/Movement"
source = movement / "GokzKzTimerMovement.cs"
settings = movement / "GokzModeSettings.cs"
buttons = movement / "InputButtons.cs"
candidate = args.game_root / "Games/LUO/Movement/SourcePlayer.cs"
template = pathlib.Path(__file__).with_name("DuckReference.cs.template")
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


for label, pattern, body in (
    ("normal speed", r"\bDuckSpeedNormal\s*=\s*8f\s*;", text),
    ("minimum speed", r"\bDuckSpeedMinimum\s*=\s*6\.0234375f\s*;", text),
    ("always minimum", r"\bDuckSpeedAlwaysMinimum\s*=\s*1\.5f\s*;", text),
    ("edge penalty", r"\bDuckSpamPenalty\s*=\s*2f\s*;", text),
    ("vanilla interval", r"timeBetweenDucks\s*=\s*0\.4f", settings.read_text(encoding="utf-8-sig")),
    ("GOKZ interval", r"timeBetweenDucks\s*=\s*0f", settings.read_text(encoding="utf-8-sig")),
):
    if not re.search(pattern, body):
        raise SystemExit("Source assumption changed: " + label)

signatures = (
    "private void PrepareDuckInput()",
    "private void UpdateDuckState()",
    "private void FinishDuckState()",
    "private void FinishUnDuckState()",
    "private bool CanUnduck()",
    "private bool DuckingEnabled()",
    "private static float SimpleSpline(float value)",
    "private void SetDuckedEyeOffset(float duckFraction)",
)
methods = "\n\n".join(method(s) for s in signatures)
body = template.read_text(encoding="utf-8-sig")
if body.count("// UNITY_METHODS") != 1:
    raise SystemExit("Missing method insertion point")
out = pathlib.Path(tempfile.mkdtemp(prefix="luo-duck-"))
project = (
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
    '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
    '<Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="'
    + escape(str((args.game_root / "Games/LUO/LUO.Game.csproj").resolve()))
    + '" /><Compile Include="' + escape(str(buttons.resolve()))
    + '" Link="InputButtons.cs" /></ItemGroup></Project>'
)
(out / "compare.csproj").write_text(project, encoding="utf-8")
(out / "Program.cs").write_text(body.replace("// UNITY_METHODS", methods), encoding="utf-8")
for path in (source, settings, buttons, candidate, template):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                 "-c", "Release"], check=False).returncode)
