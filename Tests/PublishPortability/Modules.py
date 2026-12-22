"""Exercise project-local managed modules and native interop against a release."""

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
    parser.add_argument("--cmake", help="Also build and load the custom C++ fixture with this CMake executable.")
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.evidence))
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    steps, hashes = [], {}

    def run(name, command):
        command = [str(p) for p in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    def build(label, source, assembly, executable=False, extra=()):
        folder = out / label / "source"
        folder.mkdir(parents=True)
        hashes[str(source)] = sha(source)
        shutil.copy2(source, folder / "Program.cs")
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType": "Exe" if executable else "Library", "TargetFramework": "net8.0",
                           "AssemblyName": assembly, "PlatformTarget": "x64", "ImplicitUsings": "enable",
                           "Nullable": "enable", "GenerateDependencyFile": "true"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for name, path in [(name, package / (name + ".dll")) for name in LIBRARIES] + list(extra):
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(path)
        csproj = folder / "Fixture.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        bin_dir = folder.parent / "bin"
        run(label + "-build", ["dotnet", "build", csproj, "-c", "Release", "--nologo", "-o", bin_dir])
        return bin_dir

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
        tests = ROOT / "Tests"
        dep = build("dependency", tests / "ModuleLoadingContract/Dependency/Marker.cs", "Fixture.Dependency")
        mod = build("module", tests / "ModuleLoadingContract/Module/Module.cs", "Fixture.Module",
                    extra=(("Fixture.Dependency", dep / "Fixture.Dependency.dll"),))
        runner = build("managed-runner", tests / "ModuleLoadingContract/Runner/Program.cs", "ManagedRunner", True)
        run("managed-test", [runner / "ManagedRunner.exe", mod, out / "managed-projects"])
        native = build("native-module", tests / "ProjectNativeModuleContract/Module/Module.cs", "Fixture.Native")
        runner = build("native-runner", tests / "ProjectNativeModuleContract/Runner/Program.cs", "NativeRunner", True)
        run("native-test", [runner / "NativeRunner.exe", native / "Fixture.Native.dll", package / "LuoNative.dll",
                            out / "native-project"])
        if args.cmake:
            fixture = tests / "NativeInteropFixture"
            for name in ("CMakeLists.txt", "Add.cpp"):
                hashes[str(fixture / name)] = sha(fixture / name)
            native_build = out / "custom-native-build"
            run("custom-native-configure", [args.cmake, "-S", fixture, "-B", native_build,
                                            "-G", "Visual Studio 17 2022", "-A", "x64"])
            run("custom-native-build", [args.cmake, "--build", native_build, "--config", "Release"])
            module = build("custom-module", fixture / "Module.cs", "Fixture.Custom")
            runner = build("custom-runner", fixture / "Runner.cs", "CustomRunner", True)
            run("custom-test", [runner / "CustomRunner.exe", module / "Fixture.Custom.dll",
                                module / "Fixture.Custom.deps.json", native_build / "Release/FixtureMathNative.dll",
                                out / "自定义项目 空格"])
        run("source-after", verify)
        if before != {"source": sha(source_manifest), "package": sha(manifest)} or any(
                sha(Path(path)) != digest for path, digest in hashes.items()):
            raise ValueError("Sources or manifests changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "steps": steps, "fixtureSources": hashes}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
