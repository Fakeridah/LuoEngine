"""Compare StepMove selection with scripted sweeps against the local Source function."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "Tests/SourceClipParity"))
from Run import sha, read_source


def extract_step(source):
    matches = list(re.finditer(r"void CGameMovement::StepMove\s*\(", source))
    if len(matches) != 1:
        raise ValueError("Expected one Source StepMove definition")
    start = matches[0].start()
    opening = source.index("{", matches[0].end())
    depth = 0
    for index in range(opening, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[start:index + 1] + "\n"
    raise ValueError("Unclosed Source function")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("registration", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    reg = json.loads(args.registration.read_text(encoding="utf-8-sig"))
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    steps, comparison, error = [], None, None

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        return code

    try:
        stage, package, ref = Path(reg["stage"]), Path(reg["package"]), Path(reg["referenceRoot"])
        paths = {"reference": ref / "game/shared/gamemovement.cpp", "constants": ref / "public/coordsize.h",
                 "managed": stage / "Games/LUO/Movement/SourcePlayer.cs",
                 "sourceManifest": stage.with_name(stage.name + ".sources.json"),
                 "packageManifest": package / "package-manifest.json",
                 "clipRunner": ROOT / "Tests/SourceClipParity/Run.py"}
        paths.update({"test/" + name: HERE / name for name in ("CMakeLists.txt", "reference.cpp", "Program.cs", "Run.py")})
        libraries = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")
        paths.update({"library/" + name: package / (name + ".dll") for name in libraries})
        expected = reg["hashes"]
        if {name: sha(path) for name, path in paths.items()} != expected:
            raise ValueError("Registered inputs changed")
        manifest = json.loads(paths["packageManifest"].read_text(encoding="utf-8-sig"))
        if manifest["sourceSnapshotManifestSha256"].upper() != expected["sourceManifest"]:
            raise ValueError("Source and package mismatch")
        entries = {item["path"]: item["sha256"].upper() for item in manifest["files"]}
        if any(entries[name + ".dll"] != expected["library/" + name] for name in libraries):
            raise ValueError("Published library mismatch")
        step = extract_step(read_source(paths["reference"]))
        constants = re.findall(r"^#define\s+DIST_EPSILON\s+[^\r\n]+", read_source(paths["constants"]), re.M)
        if len(constants) != 1:
            raise ValueError("Expected one DIST_EPSILON definition")
        (out / "step_reference.inc").write_text(step, encoding="utf-8")
        (out / "clip_constants.inc").write_text(constants[0] + "\n", encoding="utf-8")
        cmake = reg["cmake"]
        if run("configure", [cmake, "-S", HERE, "-B", out / "native", "-G", "Visual Studio 17 2022",
                             "-A", "x64", "-DREFERENCE_DIR=" + str(out)]):
            raise RuntimeError("Configure failed")
        if run("native-build", [cmake, "--build", out / "native", "--config", "Release"]):
            raise RuntimeError("Native build failed")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(HERE / "Program.cs"))
        for name in libraries:
            reference = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(reference, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "Probe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        if run("managed-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"]):
            raise RuntimeError("Managed build failed")
        code = run("compare", [out / "bin/Probe.exe", out / "native/Release/StepReference.dll"])
        comparison = json.loads((out / "compare.log").read_text(encoding="utf-8-sig"))
        if code:
            raise RuntimeError("Step selection differs")
        if {name: sha(path) for name, path in paths.items()} != expected:
            raise ValueError("Inputs changed during comparison")
    except (OSError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as exc:
        error = repr(exc)
    result = {"status": "failed" if error else "passed", "error": error, "steps": steps, "comparison": comparison,
              "scope": "Scripted step selection and velocity branch only."}
    (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "error": error}))
    return 1 if error else 0


if __name__ == "__main__":
    sys.exit(main())
