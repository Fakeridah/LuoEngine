"""Check C++/C# layouts and native physics lifetime for a published release."""

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from Movement import LIBRARIES, ROOT, sha


def main():
    parser = argparse.ArgumentParser()
    for name in ("stage", "package", "evidence"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--cmake", default=shutil.which("cmake"))
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == package or package in out.parents or not args.cmake:
        raise ValueError("A new evidence directory and CMake are required")
    out.mkdir(parents=True)
    steps = []

    def run(name, command):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    status, error = "failed", None
    try:
        manifest, source_manifest = package / "package-manifest.json", stage.with_name(stage.name + ".sources.json")
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(source_manifest) != data["sourceSnapshotManifestSha256"]:
            raise ValueError("Source and package do not match")
        before = {"source": sha(source_manifest), "package": sha(manifest)}
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        entries = {f["path"]: f["sha256"].upper() for f in data["files"]}
        for name in LIBRARIES + ("LuoNative",):
            if sha(package / (name + ".dll")) != entries[name + ".dll"]:
                raise ValueError("Package library changed: " + name)
        sources = [ROOT / "Tests/AbiLayoutContract/NativeLayout.cpp", ROOT / "Tests/AbiLayoutContract/Runner/Program.cs",
                   ROOT / "Tests/PhysicsLifetimeContract/Program.cs"]
        source_hashes = {str(p): sha(p) for p in sources}
        native = out / "native-source"
        native.mkdir()
        shutil.copy2(sources[0], native / "NativeLayout.cpp")
        include = (stage / "Engine/Native/include").as_posix()
        (native / "CMakeLists.txt").write_text(
            'cmake_minimum_required(VERSION 3.20)\nproject(AbiProbe LANGUAGES CXX)\n'
            'add_executable(AbiNativeLayout NativeLayout.cpp)\ntarget_compile_features(AbiNativeLayout PRIVATE cxx_std_20)\n'
            f'target_include_directories(AbiNativeLayout PRIVATE "{include}")\n', encoding="utf-8")
        build = out / "native-build"
        run("native-configure", [args.cmake, "-S", native, "-B", build, "-G", "Visual Studio 17 2022", "-A", "x64"])
        run("native-build", [args.cmake, "--build", build, "--config", "Release"])
        run("native-layout", [build / "Release/AbiNativeLayout.exe", out / "layout.tsv"])
        for label, source in (("layout", sources[1]), ("physics", sources[2])):
            folder = out / label / "source"
            folder.mkdir(parents=True)
            shutil.copy2(source, folder / "Program.cs")
            project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
            props = ET.SubElement(project, "PropertyGroup")
            for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "PlatformTarget": "x64",
                               "ImplicitUsings": "enable", "Nullable": "enable"}.items():
                ET.SubElement(props, key).text = value
            items = ET.SubElement(project, "ItemGroup")
            for name in LIBRARIES:
                ref = ET.SubElement(items, "Reference", Include=name)
                ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
            csproj = folder / "Probe.csproj"
            ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
            bin_dir = folder.parent / "bin"
            run(label + "-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", bin_dir])
            shutil.copy2(package / "LuoNative.dll", bin_dir / "LuoNative.dll")
            for name in LIBRARIES + ("LuoNative",):
                if sha(bin_dir / (name + ".dll")) != entries[name + ".dll"]:
                    raise ValueError("Probe library changed: " + name)
            command = [bin_dir / "Probe.exe"]
            if label == "layout":
                command.append(out / "layout.tsv")
            run(label + "-test", command)
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)} or any(
                sha(Path(path)) != digest for path, digest in source_hashes.items()):
            raise ValueError("Sources or manifests changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps,
              "limitations": ["Windows x64 layout and single-threaded physics lifetime"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
