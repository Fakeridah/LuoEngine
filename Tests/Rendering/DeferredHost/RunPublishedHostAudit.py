"""Run the named Deferred host and archived scene comparisons on a frozen release."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys


ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "fixed", "fixed-manifest", "reference-report", "output"):
        parser.add_argument("--" + name, required=True, type=Path)
    parser.add_argument("--manifest-sha", required=True)
    args = parser.parse_args()
    stage, package, fixed, fixed_manifest, reference_report, out = (p.resolve() for p in (
        args.stage, args.package, args.fixed, args.fixed_manifest, args.reference_report, args.output))
    out.mkdir(parents=True, exist_ok=False)
    report = {"scope": "Frozen Deferred host and archived scene comparisons",
              "scriptSha256": sha(Path(__file__)), "steps": []}

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"name": name, "command": command, "exitCode": code})
        return code

    def checked(name, command):
        if run(name, command):
            raise RuntimeError(name + " failed")

    prepare = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
    try:
        inputs = [ROOT / name for name in (
            "Tests/Rendering/DeferredHost/VerifyDeferredParity.py",
            "Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py",
            "Tests/Rendering/Capture/CompareCaptures.py",
            "Tests/Rendering/CombinedParity/PrepareProduction.py",
            "Tests/Rendering/DeferredHost/Evidence-2026-12-20-r02/manifest.json",
            "Tests/Rendering/DeferredSceneHost/Evidence-2026-12-20-r01/manifest.json")]
        inputs.append(reference_report)
        report["inputHashes"] = {p.relative_to(ROOT).as_posix(): sha(p) for p in inputs}
        for manifest in inputs[4:6]:
            for name, digest in read(manifest)["files"].items():
                if sha(manifest.parent / name) != digest.upper():
                    raise ValueError("Archived evidence changed: " + name)
        manifest_path = package / "package-manifest.json"
        if sha(manifest_path) != args.manifest_sha.upper():
            raise ValueError("Package manifest mismatch")
        source_hash = sha(Path(str(stage) + ".sources.json"))
        if source_hash != read(manifest_path)["sourceSnapshotManifestSha256"].upper():
            raise ValueError("Source manifest mismatch")
        if read(fixed.parent / "run.json")["sourceManifestSha256"].upper() != source_hash:
            raise ValueError("Fixed capture source mismatch")
        report.update(packageManifestSha256=sha(manifest_path), sourceManifestSha256=source_hash,
                      fixedManifestSha256=sha(fixed_manifest))
        fixed_entries = read(fixed_manifest)["files"]
        for scene in "ABC":
            for view in ("spawn", "detail"):
                image = fixed / f"Test_{scene}-{view}.png"
                key = image.relative_to(ROOT).as_posix()
                if sha(image) != fixed_entries[key].upper():
                    raise ValueError("Fixed image changed: " + key)
        checked("source-before", prepare)
        vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
        vs = subprocess.check_output([str(vswhere), "-latest", "-products", "*", "-requires",
                                      "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], text=True).strip()
        if not vs:
            raise RuntimeError("Visual Studio C++ tools required")
        cmake = Path(vs) / "Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe"
        build = out / "build"
        checked("configure", [cmake, "-S", stage / "Tests/Rendering", "-B", build, "-G", "Visual Studio 17 2022", "-A", "x64"])
        checked("build", [cmake, "--build", build, "--config", "Release", "--target", "LuoDeferredParity", "--parallel", "8"])
        images = out / "images"
        images.mkdir()
        checked("capture", [build / "Release/LuoDeferredParity.exe", stage / "Engine/Shaders", images])
        report["hostPassed"] = run("host-parity", [sys.executable, "-B", ROOT / "Tests/Rendering/DeferredHost/VerifyDeferredParity.py", "--candidate-dir", images]) == 0
        scene_code = run("scene-parity", [sys.executable, "-B", ROOT / "Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py", "--candidate-dir", fixed])
        report["scenePassed"] = scene_code == 0
        report["sceneMetrics"] = read(out / "scene-parity.log")
        references = {r["name"]: r["referenceSha256"].upper() for r in read(reference_report)["sceneMetrics"]}
        observed = {r["name"]: r["referenceSha256"].upper() for r in report["sceneMetrics"]}
        if len(references) != 6 or observed != references:
            raise ValueError("Archived scene reference mismatch")
        if any(sha(ROOT / name) != digest for name, digest in report["inputHashes"].items()):
            raise ValueError("Comparison input changed during audit")
        report["comparisonInputsStable"] = True
    except Exception as exc:
        report["error"] = repr(exc)
    finally:
        try:
            report["sourceAfterPassed"] = run("source-after", prepare) == 0
        except Exception as exc:
            report["sourceAfterPassed"] = False
            report["sourceAfterError"] = repr(exc)
    report["passed"] = not report.get("error") and all(report.get(k, False) for k in ("hostPassed", "scenePassed", "sourceAfterPassed"))
    with (out / "run.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write("\n")
    print(json.dumps({k: report.get(k) for k in ("passed", "hostPassed", "scenePassed", "sourceAfterPassed", "error")}))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
