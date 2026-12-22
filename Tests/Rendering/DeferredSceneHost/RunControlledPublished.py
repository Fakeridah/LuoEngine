"""Compare fixed scenes with a test-only 2x sampling override on a frozen release."""
import argparse
import hashlib
import json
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
    p = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "release-audit", "historical-audit", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    for name in ("source-sha", "package-sha", "release-manifest-sha", "historical-manifest-sha"):
        p.add_argument("--" + name, required=True)
    a = p.parse_args()
    stage, package, release, history, out = (x.resolve() for x in (
        a.stage, a.package, a.release_audit, a.historical_audit, a.output))
    out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "scriptSha256": sha(Path(__file__)), "steps": []}

    def run(name, command, allow_failure=False):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "arguments": command, "exitCode": code})
        if code and not allow_failure:
            raise RuntimeError(name + " failed")
        return code

    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]

    def check_inputs():
        manifests = ((Path(str(stage) + ".sources.json"), a.source_sha),
                     (package / "package-manifest.json", a.package_sha),
                     (release / "manifest.json", a.release_manifest_sha),
                     (history / "manifest.json", a.historical_manifest_sha))
        for path, digest in manifests:
            if sha(path) != digest.upper():
                raise ValueError("Manifest changed: " + str(path))
        pm = load(package / "package-manifest.json")
        if pm["sourceSnapshotManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Package source mismatch")
        entries = {e["path"].replace("\\", "/"): e["sha256"].upper() for e in pm["files"]}
        for name in LIBRARIES + tuple(n for n in entries if n.startswith("Shaders/")):
            if sha(package / name) != entries[name]:
                raise ValueError("Package input changed: " + name)
        files = load(release / "manifest.json")["files"]
        for path in (release / "fixed/run.json", release / "fixed/reference/reference.json",
                     release / "fixed/images/host-diagnostics.json"):
            if sha(path) != files[path.relative_to(ROOT).as_posix()].upper():
                raise ValueError("Release evidence changed: " + str(path))
        if load(release / "fixed/run.json")["sourceManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Fixed source mismatch")
        native = release / "fixed/native/Release/LuoCaptureNative.dll"
        if sha(native) != load(release / "fixed/images/host-diagnostics.json")["captureNativeSha256"].upper():
            raise ValueError("Capture native mismatch")
        historical = history / "r17-image-hashes.json"
        if sha(historical) != load(history / "manifest.json")["files"][historical.relative_to(ROOT).as_posix()].upper():
            raise ValueError("Historical comparison changed")
        return {str(path.relative_to(ROOT).as_posix()): sha(path) for path, _ in manifests} | {
            native.relative_to(ROOT).as_posix(): sha(native), historical.relative_to(ROOT).as_posix(): sha(historical)}

    try:
        report["inputHashes"] = check_inputs()
        run("source-before", verify)
        host = out / "host-source"
        run("generate-host", [sys.executable, "-B", ROOT / "Tests/Rendering/Tools/PrepareControlledSampleHost.py", stage, host])
        binary = out / "bin"
        run("host-build", ["dotnet", "build", host / "Luo.Rendering.HostCapture.csproj", "-c", "Release",
                           "-p:LuoRoot=" + str(stage), "--artifacts-path", out / "obj", "-o", binary])
        for name in LIBRARIES:
            shutil.copy2(package / name, binary / name)
        native = release / "fixed/native/Release/LuoCaptureNative.dll"
        reference = release / "fixed/reference/reference.json"
        images = out / "images"
        run("capture", ["dotnet", binary / "Luo.Rendering.HostCapture.dll", stage / "Games/LUO/LUO.luoproject",
                        reference, native, stage / "Engine/Shaders", images, "--strict"])
        run("capture-verify", [sys.executable, "-B", ROOT / "Tests/Rendering/HostCapture/VerifyHostCapture.py",
                               "--capture", images, "--root", stage, "--reference", reference,
                               "--export-report", stage / "Games/LUO/Content/export-report.json", "--capture-native", native,
                               "--physics-native", binary / "LuoNative.dll", "--game-assembly", binary / "LUO.Game.dll", "--strict"])
        scenes = load(images / "host-diagnostics.json")["scenes"]
        if len(scenes) != 3 or any(s["samples"] != 2 for s in scenes):
            raise ValueError("2x sample override was not applied to all scenes")
        code = run("legacy-comparison", [sys.executable, "-B", ROOT / "Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py",
                                         "--candidate-dir", images], allow_failure=True)
        rows = load(out / "legacy-comparison.log")
        old = {r["name"]: r["r17Sha256"].upper() for r in load(history / "r17-image-hashes.json")["results"]}
        report["legacyComparison"] = rows
        report["matchesR17"] = {r["name"]: sha(images / r["name"]) == old[r["name"]] for r in rows}
        report["samples"] = {s["scene"]: s["samples"] for s in scenes}
        report["passed"] = code == 0 and len(rows) == 6 and all(report["matchesR17"].values())
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            if check_inputs() != report.get("inputHashes"):
                raise ValueError("Input hashes changed")
        except Exception as error:
            report["passed"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("passed", "error", "finalVerificationError")}))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
