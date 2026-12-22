"""Compare normal Z reconstruction after sampling using an isolated shader copy."""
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

WIDTH, HEIGHT = 640, 360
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


def rgb(path):
    raw = path.read_bytes()
    if len(raw) != WIDTH * HEIGHT * 4:
        raise ValueError("Unexpected RGBA size")
    return bytes(raw[i + c] for i in range(0, len(raw), 4) for c in range(3))


def regional(reference, baseline, candidate):
    tiles = {}
    counts = {"improved": 0, "worsened": 0, "equal": 0, "changed": 0}
    for y in range(HEIGHT):
        for x in range(WIDTH):
            i = (y * WIDTH + x) * 3
            before = sum(abs(baseline[i + c] - reference[i + c]) for c in range(3))
            after = sum(abs(candidate[i + c] - reference[i + c]) for c in range(3))
            key = (x // 32, y // 32)
            tile = tiles.setdefault(key, [0, 0, 0])
            tile[0] += before
            tile[1] += after
            tile[2] += 1
            counts["improved" if after < before else "worsened" if after > before else "equal"] += 1
            counts["changed"] += baseline[i:i + 3] != candidate[i:i + 3]
    groups = {}
    for parity in (0, 1):
        selected = [v for (x, y), v in tiles.items() if (x + y) % 2 == parity]
        n = sum(v[2] for v in selected) * 3
        groups[str(parity)] = {"pixels": n // 3, "baselineMeanByteError": sum(v[0] for v in selected) / n,
                               "candidateMeanByteError": sum(v[1] for v in selected) / n}
    return {"pixelCounts": counts, "alternating32PixelTiles": groups}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    registration = args.registration.resolve()
    r = load(registration)
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {"completed": False, "productionChanged": False, "steps": [],
              "registrationSha256": sha(registration), "toolSha256": sha(Path(__file__))}

    def check():
        for name, expected in r["inputs"].items():
            if sha(ROOT / name) != expected:
                raise ValueError("Registered input changed: " + name)
        manifest = load(package / "package-manifest.json")
        if manifest["sourceSnapshotManifestSha256"].upper() != sha(Path(str(stage) + ".sources.json")):
            raise ValueError("Package source mismatch")
        for entry in manifest["files"]:
            if sha(package / entry["path"]) != entry["sha256"].upper():
                raise ValueError("Package file changed: " + entry["path"])
        if sha(stage / "Engine/Shaders/Lit.hlsl") != sha(package / "Shaders/Lit.hlsl"):
            raise ValueError("Shader source mismatch")

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"name": name, "arguments": command, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")

    stage, package = ROOT / r["stage"], ROOT / r["package"]
    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
    try:
        check()
        run("source-before", verify)
        binary = out / "bin"
        run("build", ["dotnet", "build", ROOT / "Tests/Rendering/FirstLevelPathAudit/Luo.FirstLevelPathAudit.csproj",
                      "-c", "Release", "-p:LuoRoot=" + str(stage), "--artifacts-path", out / "obj", "-o", binary])
        for name in LIBRARIES:
            shutil.copy2(package / name, binary / name)
        shaders = out / "variant-shaders"
        shutil.copytree(package / "Shaders", shaders)
        lit = shaders / "Lit.hlsl"
        original = lit.read_bytes()
        anchor = b"float3 sampleNormal = NormalMap.Sample(NormalSampler, input.uv).xyz * 2 - 1;"
        if original.count(anchor) != 1:
            raise ValueError("Normal sample anchor changed")
        lit.write_bytes(original.replace(anchor, anchor + chr(10).encode() +
            b"    sampleNormal.z = sqrt(1 - saturate(dot(sampleNormal.xy, sampleNormal.xy)));", 1))
        report["variantShaderSha256"] = sha(lit)
        run("baseline", ["dotnet", binary / "Luo.FirstLevelPathAudit.dll", package / "Games/LUO/LUO.luoproject",
                         package / "LuoNative.dll", package / "Shaders", out / "baseline", "production"])
        run("candidate", ["dotnet", binary / "Luo.FirstLevelPathAudit.dll", package / "Games/LUO/LUO.luoproject",
                          package / "LuoNative.dll", shaders, out / "candidate", "production"])
        sealed = ROOT / "Out/ReleaseR53Rendering-20261221-01/first-level/capture/first-level.rgba"
        if sha(out / "baseline/first-level.rgba") != sha(sealed):
            raise ValueError("Baseline does not match sealed release")
        ref_path = ROOT / "Out/FirstLevelReference-20261220-r05/unity.png"
        batch = load(ref_path.parent / "batch.json")
        if sha(ref_path) != batch["artifacts"]["unity.png"].upper():
            raise ValueError("Unity reference changed")
        reference = read_rgb(ref_path, WIDTH, HEIGHT)
        baseline, candidate = rgb(out / "baseline/first-level.rgba"), rgb(out / "candidate/first-level.rgba")
        bm, bh = compare(baseline, reference, 8)
        cm, ch = compare(candidate, reference, 8)
        write_rgb(out / "baseline-difference.png", WIDTH, HEIGHT, bh)
        write_rgb(out / "candidate-difference.png", WIDTH, HEIGHT, ch)
        report.update(baseline=bm, candidate=cm, regions=regional(reference, baseline, candidate),
                      baselineRgbaSha256=sha(out / "baseline/first-level.rgba"),
                      candidateRgbaSha256=sha(out / "candidate/first-level.rgba"),
                      referenceSha256=sha(ref_path), completed=True)
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
            check()
            if sha(registration) != report["registrationSha256"] or sha(Path(__file__)) != report["toolSha256"]:
                raise ValueError("Audit inputs changed")
        except Exception as error:
            report["completed"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + chr(10), encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("completed", "error", "finalVerificationError")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())