"""Compare Unity-style environment LOD lookup and matched convolution in isolated shaders."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, validate, sha as text_sha


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def rgba_rgb(path, width, height):
    raw = path.read_bytes()
    if len(raw) != width * height * 4:
        raise ValueError("Unexpected RGBA size")
    return bytes(raw[i + c] for i in range(0, len(raw), 4) for c in range(3))


def metrics(a, b):
    if len(a) != len(b) or not a or len(a) % 3:
        raise ValueError("Invalid RGB buffers")
    total = peak = over = 0
    for i in range(0, len(a), 3):
        d = (abs(a[i] - b[i]), abs(a[i + 1] - b[i + 1]), abs(a[i + 2] - b[i + 2]))
        total += sum(d)
        peak = max(peak, *d)
        over += max(d) > 8
    return {"meanAbsSrgb": total / (len(a) * 255), "maxChannelDifference": peak,
            "pixelsOver8": over, "fractionOver8": over / (len(a) // 3)}


def replace_once(path, old, new):
    data = path.read_bytes()
    if data.count(old) != 1:
        raise ValueError("Shader anchor mismatch: " + str(path))
    path.write_bytes(data.replace(old, new, 1))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    registration = args.registration.resolve()
    r = load(registration)
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {"completed": False, "productionChanged": False, "steps": [], "variants": {},
              "registrationSha256": sha(registration), "toolSha256": sha(Path(__file__))}
    stage, package, release = (ROOT / r[k] for k in ("stage", "package", "release"))
    fixed = release / "fixed"
    capture_native = fixed / "native/Release/LuoCaptureNative.dll"
    fixed_binary = fixed / "bin/Luo.Rendering.HostCapture.dll"
    first_binary = ROOT / "Out/FirstLevelNormalReconstructR53-rendering-20261221-01/bin/Luo.FirstLevelPathAudit.dll"

    def check():
        for name, digest in r["inputs"].items():
            if sha(ROOT / name) != digest:
                raise ValueError("Registered input changed: " + name)
        manifest = load(package / "package-manifest.json")
        if manifest["sourceSnapshotManifestSha256"].upper() != sha(Path(str(stage) + ".sources.json")):
            raise ValueError("Package source mismatch")
        for e in manifest["files"]:
            if sha(package / e["path"]) != e["sha256"].upper():
                raise ValueError("Package changed: " + e["path"])
        for name, digest in load(release / "manifest.json")["files"].items():
            if sha(ROOT / name) != digest.upper():
                raise ValueError("Sealed input changed: " + name)
        for p in (stage / "Engine/Shaders").glob("*.hlsl"):
            if sha(p) != sha(package / "Shaders" / p.name):
                raise ValueError("Published shader mismatch: " + p.name)

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"name": name, "arguments": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    try:
        check()
        verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
        run("source-before", verify)
        reference = read_rgb(ROOT / "Out/FirstLevelReference-20261220-r05/unity.png", 640, 360)
        baseline = rgba_rgb(release / "first-level/capture/first-level.rgba", 640, 360)
        report["baselineFirstLevel"] = metrics(baseline, reference)
        reference_json = fixed / "reference/reference.json"
        unity_reference = load(reference_json)
        baseline_capture = load(fixed / "images/capture.json")
        validate(baseline_capture, unity_reference, load(stage / "Games/LUO/Content/export-report.json"))
        def fixed_metrics(images):
            result = {}
            for scene in ("Test_A", "Test_B", "Test_C"):
                for view in ("spawn", "detail"):
                    stem = scene + "-" + view + ".png"
                    result[stem] = metrics(read_rgb(images / stem, 960, 540),
                                           read_rgb(fixed / "reference" / stem, 960, 540))
            return result
        report["baselineFixed"] = fixed_metrics(fixed / "images")
        for mode in ("lookup-remap", "matched-convolution"):
            root = out / mode / "source"
            shaders = root / "Engine/Shaders"
            shutil.copytree(stage / "Engine/Shaders", shaders)
            for name in ("Apps/Player/RendererBridge.cs", "Engine/Managed/Luo.Engine/RenderContracts.cs",
                         "Engine/Native/src/renderer.cpp"):
                dest = root / name
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(stage / name, dest)
            replace_once(shaders / "Lit.hlsl", b"perceptualRoughness*6",
                         b"perceptualRoughness*(1.7-.7*perceptualRoughness)*6")
            if mode == "matched-convolution":
                replace_once(shaders / "Environment.hlsl", b"float a = Roughness*Roughness, a2 = a*a;",
                             b"float perceptual = (1.7-sqrt(max(0,2.89-2.8*Roughness)))/1.4; "
                             b"float a = perceptual*perceptual, a2 = a*a;")
            first = out / mode / "first-level"
            run(mode + "-first", ["dotnet", first_binary, package / "Games/LUO/LUO.luoproject",
                                  package / "LuoNative.dll", shaders, first, "production"])
            views = out / mode / "fixed"
            run(mode + "-fixed", ["dotnet", fixed_binary, stage / "Games/LUO/LUO.luoproject",
                                  reference_json, capture_native, shaders, views, "--strict"])
            validate(load(views / "capture.json"), unity_reference, load(stage / "Games/LUO/Content/export-report.json"))
            report["variants"][mode] = {
                "litSha256": sha(shaders / "Lit.hlsl"), "environmentSha256": sha(shaders / "Environment.hlsl"),
                "firstLevel": metrics(rgba_rgb(first / "first-level.rgba", 640, 360), reference),
                "fixed": fixed_metrics(views)}
        run("source-after", verify)
        check()
        if sha(registration) != report["registrationSha256"] or sha(Path(__file__)) != report["toolSha256"]:
            raise ValueError("Audit input changed")
        report["completed"] = True
    except Exception as error:
        report["error"] = repr(error)
    (out / "run.json").write_text(json.dumps(report, indent=2) + chr(10), encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("completed", "error")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())