"""Inspect the first-level GBuffer and compare its frame to a sealed production capture."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
LIBRARIES = ("Luo.Engine.dll", "Luo.Rendering.dll", "Luo.Runtime.dll", "Luo.Physics.dll",
             "Luo.Audio.dll", "LUO.Game.dll", "LuoNative.dll")


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "release-audit", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    for name in ("source-sha", "package-sha", "release-manifest-sha"):
        parser.add_argument("--" + name, required=True)
    a = parser.parse_args()
    stage, package, release, out = (p.resolve() for p in (a.stage, a.package, a.release_audit, a.output))
    out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "scriptSha256": sha(Path(__file__)), "steps": []}

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "arguments": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]

    def verify_inputs():
        if sha(Path(str(stage) + ".sources.json")) != a.source_sha.upper():
            raise ValueError("Source manifest changed")
        package_manifest = package / "package-manifest.json"
        if sha(package_manifest) != a.package_sha.upper():
            raise ValueError("Package manifest changed")
        manifest = load(package_manifest)
        if manifest["sourceSnapshotManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Package source mismatch")
        entries = {e["path"].replace("\\", "/"): e["sha256"].upper() for e in manifest["files"]}
        paths = set(LIBRARIES) | {"Games/LUO/LUO.luoproject", "Games/LUO/Levels/FirstLevel.json"}
        paths.update(n for n in entries if n.startswith("Shaders/"))
        for obj in load(package / "Games/LUO/Levels/FirstLevel.json")["objects"]:
            material = obj.get("material") or {}
            for key in ("baseTexture", "normalTexture", "metalSmoothTexture", "occlusionTexture"):
                if material.get(key):
                    paths.add("Games/LUO/" + material[key].replace("\\", "/"))
        for name in paths:
            if name not in entries or sha(package / name) != entries[name]:
                raise ValueError("Package file changed: " + name)
        manifest_path = release / "manifest.json"
        if sha(manifest_path) != a.release_manifest_sha.upper():
            raise ValueError("Release manifest changed")
        files = load(manifest_path)["files"]
        for path in (release / "first-level/run.json", release / "first-level/capture/first-level.rgba"):
            if sha(path) != files[path.relative_to(ROOT).as_posix()].upper():
                raise ValueError("Release capture changed: " + str(path))
        if load(release / "first-level/run.json")["sourceManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Release capture source mismatch")
        return len(paths)

    try:
        report["sourceManifestSha256"] = a.source_sha.upper()
        report["packageManifestSha256"] = a.package_sha.upper()
        report["releaseManifestSha256"] = a.release_manifest_sha.upper()
        report["verifiedPackageInputsBefore"] = verify_inputs()
        run("source-before", verify)
        vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
        vs = subprocess.check_output([str(vswhere), "-latest", "-products", "*", "-requires",
                                      "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], text=True).strip()
        if not vs:
            raise RuntimeError("Visual Studio C++ tools required")
        cmake = Path(vs) / "Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe"
        native = out / "native"
        report["testInputs"] = {name: sha(ROOT / name) for name in (
            "Tests/Rendering/FirstLevelPathAudit/Program.cs",
            "Tests/Rendering/FirstLevelPathAudit/Luo.FirstLevelPathAudit.csproj",
            "Tests/Rendering/FirstLevelDeferredHost/CaptureDeferred.cpp",
            "Tests/Rendering/FirstLevelDeferredHost/CMakeLists.txt")}
        run("configure", [cmake, "-S", ROOT / "Tests/Rendering/FirstLevelDeferredHost", "-B", native,
                          "-G", "Visual Studio 17 2022", "-A", "x64", "-DLUO_STAGE=" + stage.as_posix()])
        run("native-build", [cmake, "--build", native, "--config", "Release", "--target", "LuoFirstLevelDeferredCapture", "--parallel", "8"])
        binary = out / "bin"
        run("managed-build", ["dotnet", "build", ROOT / "Tests/Rendering/FirstLevelPathAudit/Luo.FirstLevelPathAudit.csproj",
                              "-c", "Release", "-p:LuoRoot=" + str(stage), "--artifacts-path", out / "obj", "-o", binary])
        for name in LIBRARIES:
            shutil.copy2(package / name, binary / name)
        capture = native / "Release/LuoFirstLevelDeferredCapture.dll"
        report["captureNativeSha256"] = sha(capture)
        run("inspect", ["dotnet", binary / "Luo.FirstLevelPathAudit.dll", package / "Games/LUO/LUO.luoproject",
                        capture, package / "Shaders", out / "capture", "inspect"])
        result = load(out / "capture/results.json")
        report["inspection"] = result
        actual = out / "capture/first-level.rgba"
        reference = release / "first-level/capture/first-level.rgba"
        report["productionRgbaSha256"] = sha(reference)
        report["inspectionRgbaSha256"] = sha(actual)
        measured = result["measured"]
        if not (result["passed"] and measured["inspectionSucceeded"] and measured["fullPrecision"] == 1
                and measured["width"] == result["expected"]["width"] == 640
                and measured["height"] == result["expected"]["height"] == 360
                and measured["samples"] == result["expected"]["samples"] == 1
                and measured["draws"] == result["submitted"] == 9 and sha(actual) == sha(reference)):
            raise ValueError("First-level GBuffer or production frame mismatch")
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            report["verifiedPackageInputsAfter"] = verify_inputs()
            if any(sha(ROOT / name) != digest for name, digest in report.get("testInputs", {}).items()):
                raise ValueError("Inspection test input changed")
        except Exception as error:
            report["passed"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("passed", "error", "finalVerificationError")}))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
