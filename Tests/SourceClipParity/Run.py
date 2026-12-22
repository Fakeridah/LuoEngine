"""Compare the KZ default clip calculation with the local Source implementation."""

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
LIBRARIES = ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime", "Luo.Rendering", "LUO.Game")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def read_source(path):
    raw = path.read_bytes()
    try:
        return raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return raw.decode("cp1252")


def extract_function(source):
    matches = list(re.finditer(r"int CGameMovement::ClipVelocity\s*\(", source))
    if len(matches) != 1:
        raise ValueError("Expected one Source ClipVelocity definition")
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
    parser.add_argument("output", type=Path, help="New evidence directory")
    args = parser.parse_args()
    registration = json.loads(args.registration.read_text(encoding="utf-8-sig"))
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    steps, error, comparison = [], None, None

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, timeout=300).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        return code

    def require(name, command):
        if run(name, command):
            raise RuntimeError(name + " failed")

    try:
        stage, package = Path(registration["stage"]), Path(registration["package"])
        reference = Path(registration["referenceRoot"])
        cpp = reference / "game/shared/gamemovement.cpp"
        constants = reference / "public/coordsize.h"
        managed = stage / "Games/LUO/Movement/SourcePlayer.cs"
        source_manifest = stage.with_name(stage.name + ".sources.json")
        package_manifest = package / "package-manifest.json"
        inputs = {"reference": cpp, "constants": constants, "managed": managed,
                  "sourceManifest": source_manifest, "packageManifest": package_manifest}
        inputs.update({"test/" + name: HERE / name for name in
                       ("CMakeLists.txt", "reference.cpp", "Program.cs", "Run.py")})
        for name in LIBRARIES:
            inputs["library/" + name] = package / (name + ".dll")
        expected = registration["hashes"]
        if {name: sha(path) for name, path in inputs.items()} != expected:
            raise ValueError("Registered inputs changed")
        manifest = json.loads(package_manifest.read_text(encoding="utf-8-sig"))
        if manifest["sourceSnapshotManifestSha256"].upper() != expected["sourceManifest"]:
            raise ValueError("Package source mismatch")
        entries = {item["path"]: item["sha256"].upper() for item in manifest["files"]}
        if any(entries[name + ".dll"] != expected["library/" + name] for name in LIBRARIES):
            raise ValueError("Published library mismatch")

        function = extract_function(read_source(cpp))
        definitions = re.findall(r"^#define\s+DIST_EPSILON\s+[^\r\n]+", read_source(constants), re.M)
        if len(definitions) != 1:
            raise ValueError("Expected one DIST_EPSILON definition")
        (out / "clip_reference.inc").write_text(function, encoding="utf-8")
        (out / "clip_constants.inc").write_text(definitions[0] + "\n", encoding="utf-8")
        cmake = registration["cmake"]
        require("configure", [cmake, "-S", HERE, "-B", out / "native", "-G", "Visual Studio 17 2022",
                              "-A", "x64", "-DREFERENCE_DIR=" + str(out)])
        require("native-build", [cmake, "--build", out / "native", "--config", "Release"])

        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                           "ImplicitUsings": "enable", "Nullable": "enable",
                           "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(HERE / "Program.cs"))
        for name in LIBRARIES:
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "Probe.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        require("managed-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", out / "bin"])
        code = run("compare", [out / "bin/Probe.exe", out / "native/Release/ClipReference.dll"])
        comparison = json.loads((out / "compare.log").read_text(encoding="utf-8-sig"))
        if code:
            raise RuntimeError("Numerical comparison failed")
        if {name: sha(path) for name, path in inputs.items()} != expected:
            raise ValueError("Inputs changed during comparison")
    except (OSError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as exc:
        error = repr(exc)
    result = {"status": "failed" if error else "passed", "error": error, "steps": steps,
              "comparison": comparison, "scope": "ClipVelocity output at overbounce 1, normalized planes; no full movement trace."}
    (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "error": error}))
    return 1 if error else 0


if __name__ == "__main__":
    sys.exit(main())
