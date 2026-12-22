"""Compare the saved Unity GokzRuntime methods with the standalone run clock.

The source methods are compiled verbatim with a minimal player/Unity adapter.
The candidate adapter models the run-clock calls made by the game. This does
not run Unity physics, scene triggers, coroutine scheduling, or player movement.
"""
import argparse
import hashlib
import pathlib
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path,
                    default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
folder = args.unity_root / "Assets/Ridah/RidahPlayer/Movement"
runtime = folder / "GokzRuntime.cs"
zone = folder / "GokzZone.cs"
template = pathlib.Path(__file__).with_name("RunClockReference.cs.template")
candidate = args.game_root / "Games/LUO/Gameplay/RunClock.cs"


def block(text, signature):
    start = text.index(signature)
    opening = text.index("{", start)
    depth = 1
    cursor = opening + 1
    while depth and cursor < len(text):
        depth += (text[cursor] == "{") - (text[cursor] == "}")
        cursor += 1
    if depth:
        raise ValueError("Unclosed block " + signature)
    return text[start:cursor]


def expression(text, signature):
    start = text.index(signature)
    return text[start:text.index(";", start) + 1]


source = runtime.read_text(encoding="utf-8-sig")
zone_source = zone.read_text(encoding="utf-8-sig")
types = [block(source, name) for name in (
    "public enum GokzMode", "public enum GokzRunState",
    "public struct GokzSaveLocation", "public struct GokzCheckpoint",
    "public struct GokzRunResult")]
types += [block(zone_source, name) for name in (
    "public enum GokzZoneType", "public enum GokzTeleportType")]
methods = [block(source, name) for name in (
    "public bool CanMakeCheckpoint", "private void FixedUpdate()",
    "public void SetMode(", "public void StartRun()", "public void StartRun(int course)",
    "public void PauseRun()", "public void ResumeRun()", "public void StopRun()",
    "public void ResetRun()", "public void SaveCurrentLocation()",
    "public bool TeleportToSavedLocation()", "public bool ReturnToStart()",
    "public bool RestartRun()", "public bool MakeCheckpoint()",
    "public bool TeleportToCheckpoint(", "public bool PreviousCheckpoint()",
    "public bool NextCheckpoint()", "public void InvalidateRun()",
    "internal void HandleZone(", "internal void HandleZoneExit(",
    "private void ResolvePlayer()", "private GokzSaveLocation CaptureLocation(",
    "private GokzSaveLocation CaptureStartLocation(", "private bool TeleportToLocation(",
    "private void TeleportCheckpoint(", "private Vector3 CaptureViewAngles()",
    "private void TeleportPlayer(", "private void BeginZoneTeleport(",
    "private System.Collections.IEnumerator DelayedZoneTeleport(",
    "private void TeleportFromZone(", "private void FinishRun()")]
methods += [expression(source, name) for name in (
    "public bool CanTeleportToCheckpoint", "public bool CanPreviousCheckpoint",
    "public bool CanNextCheckpoint")]
body = template.read_text(encoding="utf-8-sig")
for marker, value in (("// SOURCE_TYPES", "\n\n".join(types)),
                      ("// SOURCE_METHODS", "\n\n".join(methods))):
    if body.count(marker) != 1:
        raise SystemExit("Invalid template marker " + marker)
    body = body.replace(marker, value)

for path in (runtime, zone, candidate, template):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
with tempfile.TemporaryDirectory(prefix="luo-runclock-") as temp:
    out = pathlib.Path(temp)
    project = (
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
        '<Nullable>disable</Nullable><NoWarn>CS0649</NoWarn></PropertyGroup><ItemGroup><ProjectReference Include="'
        + escape(str((args.game_root / "Games/LUO/LUO.Game.csproj").resolve()))
        + '" /></ItemGroup></Project>')
    (out / "compare.csproj").write_text(project, encoding="utf-8")
    (out / "Program.cs").write_text(body, encoding="utf-8")
    raise SystemExit(subprocess.run(
        ["dotnet", "run", "--project", str(out / "compare.csproj"), "-c", "Release"],
        check=False).returncode)
