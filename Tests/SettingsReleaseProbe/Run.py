from pathlib import Path
from xml.sax.saxutils import escape
import hashlib
import json
import re
import shutil
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
TASK = ROOT / "Out/SettingsReleaseR19-20261221-01"
PACKAGE = ROOT / "Out/release/LuoEngine-preview-20261221-r19"
PROBE = Path(__file__).resolve().parent
NAMES = ["Luo.Engine.dll", "Luo.Physics.dll", "Luo.Audio.dll", "Luo.Runtime.dll",
         "Luo.Rendering.dll", "LUO.Game.dll"]


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest().upper()


def main():
    if len(sys.argv) != 2 or not re.fullmatch(r"run-\d{2}", sys.argv[1]):
        raise ValueError("Specify a new run-NN output name")
    output = TASK / sys.argv[1]
    output.mkdir(exist_ok=False)
    registration = json.loads((TASK / "registration.json").read_text(encoding="utf-8-sig"))
    hashes = registration["packageHashes"]
    codes = {}
    source_hashes = {name: digest(PROBE / name) for name in ("Program.cs", "Run.py")}
    verified_files = 0

    def verify_package():
        nonlocal verified_files
        if any(digest(PACKAGE / name) != value for name, value in hashes.items()):
            raise ValueError("Package identity changed")
        manifest = json.loads((PACKAGE / "package-manifest.json").read_text(encoding="utf-8-sig"))
        for entry in manifest["files"]:
            path = (PACKAGE / entry["path"]).resolve()
            if not path.is_relative_to(PACKAGE.resolve()):
                raise ValueError("Invalid package path")
            if path.stat().st_size != entry["bytes"] or digest(path) != entry["sha256"]:
                raise ValueError("Package file changed: " + entry["path"])
        verified_files = len(manifest["files"])

    def run(name, args):
        with (output / (name + ".log")).open("wb") as log:
            result = subprocess.run([str(a) for a in args], cwd=ROOT, stdout=log,
                                    stderr=subprocess.STDOUT)
        codes[name] = result.returncode
        return result.returncode == 0

    try:
        verify_package()
        codes["package-before"] = 0
        src = output / "source"
        src.mkdir()
        shutil.copy2(PROBE / "Program.cs", src / "Program.cs")
        refs = "".join(
            f'<Reference Include="{name[:-4]}"><HintPath>{escape(str(PACKAGE / name))}</HintPath></Reference>'
            for name in NAMES)
        project = src / "SettingsReleaseProbe.csproj"
        project.write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><PlatformTarget>x64</PlatformTarget>'
            '<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
            '</PropertyGroup><ItemGroup>' + refs + '</ItemGroup></Project>', encoding="utf-8")
        if run("build", ["dotnet", "build", project, "-c", "Release", "--nologo",
                         "--artifacts-path", output / "artifacts", "-o", output / "bin"]):
            shutil.copy2(PACKAGE / "LuoNative.dll", output / "bin/LuoNative.dll")
            if any(digest(output / "bin" / name) != hashes[name] for name in NAMES + ["LuoNative.dll"]):
                raise ValueError("Probe libraries differ from the release package")
            run("settings", ["dotnet", output / "bin/SettingsReleaseProbe.dll",
                             PACKAGE / "Games/LUO/LUO.luoproject", output / "saves"])
    except Exception as exc:
        codes["exception"] = 1
        (output / "exception.log").write_text(repr(exc), encoding="utf-8")
    finally:
        try:
            verify_package()
            codes["package-after"] = 0
        except Exception as exc:
            codes["package-after"] = 1
            (output / "package-after-error.log").write_text(repr(exc), encoding="utf-8")

    stable = all(digest(PROBE / name) == value for name, value in source_hashes.items())
    if (output / "source/Program.cs").exists():
        stable = stable and digest(output / "source/Program.cs") == source_hashes["Program.cs"]
    required = ("package-before", "build", "settings", "package-after")
    passed = stable and all(codes.get(key) == 0 for key in required) and "exception" not in codes
    result = {
        "task": registration["task"], "status": "passed" if passed else "failed",
        "exitCodes": codes, "probeStable": stable, "probeHashes": source_hashes,
        "packageHashes": hashes, "verifiedPackageFiles": verified_files,
        "scope": "Headless graphics and audio settings draft, cancel, apply, save and restart",
        "finished": time.strftime("%Y-%m-%dT%H:%M:%S%z")
    }
    (output / "batch.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result))
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
