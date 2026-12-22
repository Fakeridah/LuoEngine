"""Measure first-level lighting component sensitivity using isolated shader copies."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import compare, read_rgb, write_rgb

W, H = 640, 360


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def rgb(path):
    raw = path.read_bytes()
    if len(raw) != W * H * 4:
        raise ValueError("Unexpected frame size")
    return bytes(raw[i + c] for i in range(0, len(raw), 4) for c in range(3))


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
    stage, package = ROOT / r["stage"], ROOT / r["package"]

    def check():
        for name, digest in r["inputs"].items():
            if sha(ROOT / name) != digest:
                raise ValueError("Registered input changed: " + name)
        manifest = load(package / "package-manifest.json")
        if manifest["sourceSnapshotManifestSha256"].upper() != sha(Path(str(stage) + ".sources.json")):
            raise ValueError("Source mismatch")
        for entry in manifest["files"]:
            if sha(package / entry["path"]) != entry["sha256"].upper():
                raise ValueError("Package changed: " + entry["path"])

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
        binary = ROOT / "Out/FirstLevelNormalReconstructR53-rendering-20261221-01/bin/Luo.FirstLevelPathAudit.dll"
        baseline_path = ROOT / "Out/FirstLevelNormalReconstructR53-rendering-20261221-01/baseline/first-level.rgba"
        sealed = ROOT / "Out/ReleaseR53Rendering-20261221-01/first-level/capture/first-level.rgba"
        if sha(baseline_path) != sha(sealed):
            raise ValueError("Baseline differs from sealed release")
        reference = read_rgb(ROOT / "Out/FirstLevelReference-20261220-r05/unity.png", W, H)
        baseline = rgb(baseline_path)
        baseline_metrics, _ = compare(baseline, reference, 8)
        report["baseline"] = baseline_metrics
        changes = {
            "without-direct-specular": (b"f0 * spec", b"float3(0,0,0)"),
            "without-environment-specular": (b"specular*environmentSpecular", b"float3(0,0,0)"),
            "constant-ambient": (b"(AmbientProbeEnabled>.5 ? EvaluateAmbientProbe(n) : Ambient)", b"Ambient")
        }
        for name, (old, new) in changes.items():
            shaders = out / (name + "-shaders")
            shutil.copytree(package / "Shaders", shaders)
            lit = shaders / "Lit.hlsl"
            source = lit.read_bytes()
            if source.count(old) != 1:
                raise ValueError("Shader anchor mismatch: " + name)
            lit.write_bytes(source.replace(old, new, 1))
            capture = out / name
            run(name, ["dotnet", binary, package / "Games/LUO/LUO.luoproject", package / "LuoNative.dll",
                       shaders, capture, "production"])
            pixels = rgb(capture / "first-level.rgba")
            metrics, heat = compare(pixels, reference, 8)
            write_rgb(out / (name + "-difference.png"), W, H, heat)
            report["variants"][name] = {"shaderSha256": sha(lit), "rgbaSha256": sha(capture / "first-level.rgba"),
                "unity": metrics, "meanAbsSrgbChange": metrics["meanAbsSrgb"] - baseline_metrics["meanAbsSrgb"]}
        run("source-after", verify)
        check()
        if sha(registration) != report["registrationSha256"] or sha(Path(__file__)) != report["toolSha256"]:
            raise ValueError("Audit inputs changed")
        report["completed"] = True
    except Exception as error:
        report["error"] = repr(error)
    (out / "run.json").write_text(json.dumps(report, indent=2) + chr(10), encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("completed", "error")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())