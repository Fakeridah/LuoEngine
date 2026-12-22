"""Compare a test-only 1x MSAA host with the sealed default and Unity reference."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys

from RunPublishedUnityComparison import ROOT, load, sha

LIBRARIES = ("Luo.Engine.dll", "Luo.Rendering.dll", "Luo.Runtime.dll", "Luo.Physics.dll",
             "Luo.Audio.dll", "LUO.Game.dll", "LuoNative.dll")


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("Expected one source anchor: " + old)
    return source.replace(old, new, 1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "release", "unity-comparison", "registration", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    stage, package, release, unity, registration, out = (p.resolve() for p in (
        args.stage, args.package, args.release, args.unity_comparison, args.registration, args.output))
    out.mkdir(parents=True, exist_ok=False)
    report = {"success": False, "scope": "Test-only 1x samples; production settings unchanged", "steps": []}
    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "arguments": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    def check():
        pins = load(registration)["inputs"]
        for name, expected in pins.items():
            if sha(ROOT / name) != expected.upper():
                raise ValueError("Registered input changed: " + name)
        package_data = load(package / "package-manifest.json")
        release_data = load(release / "run.json")
        source_sha = sha(Path(str(stage) + ".sources.json"))
        if (package_data["sourceSnapshotManifestSha256"].upper() != source_sha
                or release_data["sourceManifestSha256"].upper() != source_sha
                or release_data["packageManifestSha256"].upper() != sha(package / "package-manifest.json")
                or not release_data["success"]):
            raise ValueError("Release provenance mismatch")
        for entry in package_data["files"]:
            path = (package / entry["path"].replace("\\", "/")).resolve()
            path.relative_to(package)
            if sha(path) != entry["sha256"].upper():
                raise ValueError("Package file changed: " + str(path))
        sealed = load(release / "manifest.json")["files"]
        for path in (release / "fixed/run.json", release / "fixed/images/host-diagnostics.json",
                     release / "fixed/images/capture.json", unity / "reference/reference.json"):
            if path.is_relative_to(release) and sha(path) != sealed[path.relative_to(ROOT).as_posix()].upper():
                raise ValueError("Release input changed: " + str(path))
        native = release / "fixed/native/Release/LuoCaptureNative.dll"
        if sha(native) != load(release / "fixed/images/host-diagnostics.json")["captureNativeSha256"].upper():
            raise ValueError("Capture native changed")
        if sha(unity / "reference/reference.json") != load(unity / "run.json")["derivedMetadataSha256"]:
            raise ValueError("Derived Unity metadata changed")
        baseline = load(unity / "comparison/comparison.json")["results"]
        for row in baseline:
            name = row["scene"] + "-" + row["view"] + ".png"
            image = release / "fixed/images" / name
            if sha(image) != sealed[image.relative_to(ROOT).as_posix()].upper() or sha(image).lower() != row["candidateSha256"]:
                raise ValueError("Default capture changed: " + name)
            if sha(unity / "reference" / name).lower() != row["referenceSha256"]:
                raise ValueError("Unity reference changed: " + name)
        if len(baseline) != 6:
            raise ValueError("Expected six baseline views")
        return native, baseline

    try:
        native, baseline = check()
        run("source-before", verify)
        source = stage / "Tests/Rendering/HostCapture"
        host = out / "host-source"
        host.mkdir()
        program = (source / "Program.cs").read_text(encoding="utf-8-sig")
        anchor = "var ctx=game.Context; var plan=ctx.Rendering;"
        program = replace_once(program, anchor, anchor + "\n                int originalSamples=plan.Samples; plan.Samples=1;")
        program = replace_once(program, "new {scene=scene.Scene,plan.Samples,", "new {scene=scene.Scene,originalSamples,plan.Samples,")
        (host / "Program.cs").write_text(program, encoding="utf-8")
        project = host / "Luo.Rendering.HostCapture.csproj"
        shutil.copy2(source / project.name, project)
        report["generatedHostSha256"] = sha(host / "Program.cs")
        binary = out / "bin"
        run("host-build", ["dotnet", "build", project, "-c", "Release", "-p:LuoRoot=" + str(stage),
                           "--artifacts-path", out / "obj", "-o", binary])
        for name in LIBRARIES:
            shutil.copy2(package / name, binary / name)
            if sha(binary / name) != sha(package / name):
                raise ValueError("Library copy changed: " + name)
        capture = out / "capture"
        run("capture", ["dotnet", binary / "Luo.Rendering.HostCapture.dll", stage / "Games/LUO/LUO.luoproject",
                        unity / "reference/reference.json", native, stage / "Engine/Shaders", capture, "--strict"])
        run("capture-verify", [sys.executable, "-B", ROOT / "Tests/Rendering/HostCapture/VerifyHostCapture.py",
                               "--capture", capture, "--root", stage, "--reference", unity / "reference/reference.json",
                               "--export-report", stage / "Games/LUO/Content/export-report.json",
                               "--capture-native", native, "--physics-native", binary / "LuoNative.dll",
                               "--game-assembly", binary / "LUO.Game.dll", "--strict"])
        samples = {r["scene"]: {"original": r["originalSamples"], "experiment": r["samples"]}
                   for r in load(capture / "host-diagnostics.json")["scenes"]}
        if set(samples) != {"Test_A", "Test_B", "Test_C"} or any(x["experiment"] != 1 for x in samples.values()):
            raise ValueError("Sample override not applied")
        run("unity-compare", [sys.executable, "-B", ROOT / "Tests/Rendering/Capture/CompareCaptures.py",
                              "--candidate", capture, "--reference", unity / "reference",
                              "--export-report", stage / "Games/LUO/Content/export-report.json",
                              "--levels", stage / "Games/LUO/Levels", "--out", out / "comparison", "--variant", "default"])
        measured = {(r["scene"], r["view"]): r for r in load(out / "comparison/comparison.json")["results"]}
        report["samples"] = samples
        report["views"] = []
        for old in baseline:
            new = measured[(old["scene"], old["view"])]
            report["views"].append({"scene": old["scene"], "view": old["view"],
                                    "defaultMaeSrgb": old["meanAbsSrgb"], "sample1MaeSrgb": new["meanAbsSrgb"],
                                    "defaultPixelsOver8": old["pixelsOverThreshold"],
                                    "sample1PixelsOver8": new["pixelsOverThreshold"],
                                    "sameImageAsDefault": old["candidateSha256"] == new["candidateSha256"]})
        report["success"] = True
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            check()
        except Exception as error:
            report["success"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("success", "error", "finalVerificationError")}))
    return 0 if report["success"] else 1


if __name__ == "__main__":
    sys.exit(main())
