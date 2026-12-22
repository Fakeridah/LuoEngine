"""Build an isolated timestamp-enabled capture library and measure the r50 first level."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
LIBRARIES = ("Luo.Engine.dll", "Luo.Rendering.dll", "Luo.Runtime.dll", "Luo.Physics.dll",
             "Luo.Audio.dll", "LUO.Game.dll", "LuoNative.dll")


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ("output", "stage", "package", "registration"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    out, stage, package = (v.resolve() for v in (a.output, a.stage, a.package))
    out.relative_to(ROOT / "Out")
    stage.relative_to(ROOT / "Out")
    package.relative_to(ROOT / "Out/release")
    registration = load(a.registration)
    out.mkdir(parents=True, exist_ok=False)
    report = {"success": False, "steps": [], "registrationSha256": sha(a.registration)}
    sources = [HERE / n for n in ("CMakeLists.txt", "GpuTimingNative.cpp", "GpuTimingAudit.csproj", "Program.cs", "Run.py")]

    def check_inputs():
        for name, digest in registration["inputs"].items():
            path = (ROOT / name).resolve()
            path.relative_to(ROOT)
            if sha(path) != digest.upper():
                raise ValueError("Changed input: " + name)
        source_sha = sha(Path(str(stage) + ".sources.json"))
        package_sha = sha(package / "package-manifest.json")
        for path in (Path(str(stage) + ".sources.json"), package / "package-manifest.json"):
            if registration["inputs"].get(path.relative_to(ROOT).as_posix(), "").upper() != sha(path):
                raise ValueError("Unregistered release input: " + str(path))
        info = load(package / "package-manifest.json")
        if info["sourceSnapshotManifestSha256"].upper() != source_sha:
            raise ValueError("Package source mismatch")
        for entry in info["files"]:
            path = (package / entry["path"].replace("\\", "/")).resolve()
            path.relative_to(package)
            if sha(path) != entry["sha256"].upper():
                raise ValueError("Changed package file: " + str(path))
        return {"sourceSha": source_sha, "packageSha": package_sha, "packageFiles": len(info["files"]),
                "testSources": {x.relative_to(ROOT).as_posix(): sha(x) for x in sources}}

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
    try:
        report["inputs"] = check_inputs()
        run("source-before", verify)
        vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
        vs = subprocess.check_output([str(vswhere), "-latest", "-products", "*", "-requires",
                                      "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], text=True).strip()
        if not vs:
            raise RuntimeError("Visual Studio C++ tools required")
        cmake = Path(vs) / "Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe"
        native = out / "native"
        run("configure", [cmake, "-S", HERE, "-B", native, "-G", "Visual Studio 17 2022", "-A", "x64", "-DLUO_STAGE=" + stage.as_posix()])
        run("native-build", [cmake, "--build", native, "--config", "Release", "--parallel", "8"])
        run("managed-build", ["dotnet", "build", HERE / "GpuTimingAudit.csproj", "-c", "Release",
                              "-p:LuoRoot=" + str(stage), "--artifacts-path", out / "obj", "-o", out / "bin"])
        for name in LIBRARIES:
            shutil.copy2(package / name, out / "bin" / name)
            if sha(out / "bin" / name) != sha(package / name):
                raise ValueError("Copied library mismatch: " + name)
        exe = ["dotnet", out / "bin/GpuTimingAudit.dll"]
        common = [package / "Games/LUO/LUO.luoproject", package / "LuoNative.dll", package / "Shaders"]
        reference = native / "Release/LuoTimingReference.dll"
        timed = native / "Release/LuoTimedCapture.dll"
        run("reference", exe + ["reference", *common, reference, out / "reference"])
        run("timed", exe + ["timed", *common, timed, out / "timed"])
        a_hash = load(out / "reference/parity.json")["rgbaSha256"]
        b_hash = load(out / "timed/parity.json")["rgbaSha256"]
        if a_hash != b_hash:
            raise ValueError("Instrumented renderer differs from the reference frame")
        report["parityRgbaSha256"] = a_hash
        report["nativeLibraries"] = {"reference": sha(reference), "timed": sha(timed)}
        report["resultsSha256"] = sha(out / "timed/results.json")
        report["success"] = True
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            if check_inputs() != report.get("inputs"):
                raise ValueError("Inputs changed during measurement")
        except Exception as error:
            report["success"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("success", "error", "finalVerificationError")}))
    return 0 if report["success"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
