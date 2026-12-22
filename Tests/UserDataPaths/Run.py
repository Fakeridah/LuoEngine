"""Check default save storage and restart against a published runtime in an isolated profile."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tests/LauncherPrivate"))
from Run import verify  # noqa: E402


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    args = parser.parse_args()
    package, out = args.package.resolve(), args.evidence.resolve()
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be a new directory outside the package")
    out.mkdir(parents=True)
    steps, error = [], None

    def run(name, command, env=None):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    try:
        before = verify(package)
        source = Path(__file__).with_name("Program.cs")
        source_hashes = {p.name: sha(p) for p in (source, Path(__file__))}
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "ImplicitUsings": "enable",
                           "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(source))
        for name in ("Luo.Engine", "Luo.Runtime"):
            reference = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(reference, "HintPath").text = str(package / (name + ".dll"))
        project_file = out / "Probe.csproj"
        ET.ElementTree(project).write(project_file, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", project_file, "-c", "Release", "--nologo", "-o", out / "bin"])
        dotnet = shutil.which("dotnet")
        if not dotnet:
            raise RuntimeError("dotnet not found")
        profile, temp = out / "profile", out / "temp"
        profile.mkdir()
        temp.mkdir()
        windows = os.environ["SystemRoot"]
        env = {"SystemRoot": windows, "WINDIR": windows, "SystemDrive": Path(windows).drive,
               "ComSpec": str(Path(windows) / "System32/cmd.exe"), "PATH": str(Path(windows) / "System32"),
               "TEMP": str(temp), "TMP": str(temp), "USERPROFILE": str(profile),
               "DOTNET_ROOT": str(Path(dotnet).resolve().parent)}
        local = profile / "AppData/Local"
        for mode in ("write-default", "read-default"):
            run(mode, [out / "bin/Probe.exe", mode, local, "isolated-save-probe"], env)
        saves = list((local / "LuoEngine/Saves").rglob("*.json"))
        if len(saves) != 1:
            raise RuntimeError("Expected exactly one isolated save file")
        if before != verify(package) or source_hashes != {p.name: sha(p) for p in (source, Path(__file__))}:
            raise RuntimeError("Package or test source changed")
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        error = repr(exc)
    result = {"status": "failed" if error else "passed", "error": error, "steps": steps,
              "limits": ["Published runtime library with isolated user profile; no physical input."]}
    if not error:
        result.update({"package": before, "sourceSha256": source_hashes, "saveFiles": len(saves)})
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": result["status"], "error": error}))
    return 1 if error else 0


if __name__ == "__main__":
    sys.exit(main())
