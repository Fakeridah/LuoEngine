"""Compare HUD formatting and color rules with the saved Unity source methods."""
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
source = args.unity_root / "Assets/Ridah/RidahPlayer/Movement/GokzHud.cs"
template = pathlib.Path(__file__).with_name("HudReference.cs.template")
text = source.read_text(encoding="utf-8-sig")


def method(signature):
    start = text.index(signature)
    opening = text.index("{", start)
    depth, cursor = 1, opening + 1
    while depth and cursor < len(text):
        depth += (text[cursor] == "{") - (text[cursor] == "}")
        cursor += 1
    if depth:
        raise ValueError("Unclosed method " + signature)
    return text[start:cursor]


for fragment in ("_lastJumpCount != player.GokzJumpCount",
                 "_lastJumpWasPerfect = player.GokzLastJumpWasPerfect"):
    if fragment not in text:
        raise SystemExit("HUD jump state assumption changed: " + fragment)
body = template.read_text(encoding="utf-8-sig")
for marker, signature in {
    "// FORMAT_SECONDS": "private string FormatSeconds(float secondsValue)",
    "// SPEED_COLOR": "private Color GetSpeedColor(bool grounded)",
    "// FORMAT_KEYS": "private string FormatKeys()",
    "// COLORIZE": "private static string Colorize(string value, Color color)",
}.items():
    if body.count(marker) != 1:
        raise SystemExit("Invalid marker " + marker)
    body = body.replace(marker, method(signature))

out = pathlib.Path(tempfile.mkdtemp(prefix="luo-hud-"))
game = (args.game_root / "Games/LUO/LUO.Game.csproj").resolve()
(out / "compare.csproj").write_text(
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
    '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
    '<Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="'
    + escape(str(game)) + '" /></ItemGroup></Project>', encoding="utf-8")
(out / "Program.cs").write_text(body, encoding="utf-8")
for path in (source, template, args.game_root / "Games/LUO/Gameplay/PlayerHud.cs",
             args.game_root / "Games/LUO/Gameplay/HudScreenPresentation.cs"):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                  "-c", "Release"], check=False).returncode)
