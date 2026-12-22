"""Verify the integrated environment LOD shaders against fixed Unity references."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
sys.path.insert(0, str(ROOT / "Tests/Rendering"))
from CompareCaptures import read_rgb, validate
from EnvironmentLodAudit.Run import metrics, rgba_rgb


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    stage = ROOT / "Out/EnvironmentLodIntegrationR54-20261221-01-stage"
    previous = ROOT / "Out/PublishSource-39a2c01abbcd45f8afe6633afae2fb01-stage"
    package = ROOT / "Out/release/LuoEngine-preview-20261221-r54"
    fixed = ROOT / "Out/ReleaseR53Rendering-20261221-01/fixed"
    registration = ROOT / "Out/EnvironmentLodIntegrationR54-20261221-01/registration.json"
    report = {"completed": False, "steps": [], "measurements": {},
              "toolSha256": sha(Path(__file__)), "registrationSha256": sha(registration)}

    def run(name, command):
        command = [str(v) for v in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"name": name, "command": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    def check_inputs():
        r = load(registration)
        for name, entry in r["files"].items():
            if sha(stage / name) != entry["candidate"] or sha(ROOT / name) != entry["candidate"]:
                raise ValueError("Integrated shader mismatch: " + name)
            if sha(previous / name) != entry["before"]:
                raise ValueError("Baseline shader mismatch: " + name)
        before = load(Path(str(previous) + ".sources.json"))["files"]
        after = load(Path(str(stage) + ".sources.json"))["files"]
        for name in set(before) | set(after):
            if name.startswith("Engine/Native/") or name.startswith("Engine/Managed/Luo.Rendering/") or name == "Apps/Player/RendererBridge.cs":
                if before.get(name) != after.get(name):
                    raise ValueError("Published renderer source changed: " + name)
        manifest = load(package / "package-manifest.json")
        if manifest["sourceSnapshotManifestSha256"].upper() != sha(Path(str(previous) + ".sources.json")):
            raise ValueError("Published source manifest mismatch")
        for entry in manifest["files"]:
            if sha(package / entry["path"]) != entry["sha256"].upper():
                raise ValueError("Published file changed: " + entry["path"])

    try:
        check_inputs()
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py",
                  "verify", stage, "--check-current"]
        run("source-before", verify)
        for name, project in (("first", "FirstLevelPathAudit/Luo.FirstLevelPathAudit.csproj"),
                              ("fixed", "HostCapture/Luo.Rendering.HostCapture.csproj")):
            run(name + "-build", ["dotnet", "build", ROOT / "Tests/Rendering" / project, "-c", "Release",
                                   "-p:LuoRoot=" + str(stage), "--artifacts-path", out / (name + "-obj"),
                                   "-o", out / (name + "-bin")])
            # The project module is loaded dynamically by the audit host.
            shutil.copy2(package / "LUO.Game.dll", out / (name + "-bin/LUO.Game.dll"))
        for name, shaders in (("baseline", previous / "Engine/Shaders"), ("integrated", stage / "Engine/Shaders")):
            first = out / (name + "-first")
            views = out / (name + "-fixed")
            run(name + "-first", ["dotnet", out / "first-bin/Luo.FirstLevelPathAudit.dll",
                                  package / "Games/LUO/LUO.luoproject", package / "LuoNative.dll", shaders, first, "production"])
            run(name + "-fixed", ["dotnet", out / "fixed-bin/Luo.Rendering.HostCapture.dll",
                                  stage / "Games/LUO/LUO.luoproject", fixed / "reference/reference.json",
                                  fixed / "native/Release/LuoCaptureNative.dll", shaders, views, "--strict"])
            validate(load(views / "capture.json"), load(fixed / "reference/reference.json"),
                     load(stage / "Games/LUO/Content/export-report.json"))
            reference = ROOT / "Out/FirstLevelReference-20261220-r05/unity.png"
            values = {"firstLevel": metrics(rgba_rgb(first / "first-level.rgba", 640, 360), read_rgb(reference, 640, 360)),
                      "fixed": {}}
            for scene in ("Test_A", "Test_B", "Test_C"):
                for view in ("spawn", "detail"):
                    image = scene + "-" + view + ".png"
                    values["fixed"][image] = metrics(read_rgb(views / image, 960, 540),
                                                     read_rgb(fixed / "reference" / image, 960, 540))
            report["measurements"][name] = values
        run("source-after", verify)
        check_inputs()
        report["completed"] = True
    except Exception as error:
        report["error"] = repr(error)
    (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("completed", "error")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())
