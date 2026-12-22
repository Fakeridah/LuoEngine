"""Run the sky reprojection and settings checks against a published package."""
import argparse
import hashlib
import json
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


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    for name in ("source-sha", "package-sha"):
        p.add_argument("--" + name, required=True)
    a = p.parse_args()
    stage, package, out = (x.resolve() for x in (a.stage, a.package, a.output))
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

    def check():
        source = Path(str(stage) + ".sources.json")
        manifest = package / "package-manifest.json"
        if sha(source) != a.source_sha.upper() or sha(manifest) != a.package_sha.upper():
            raise ValueError("Manifest mismatch")
        data = load(manifest)
        if data["sourceSnapshotManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Package source mismatch")
        entries = {e["path"].replace("\\", "/"): e["sha256"].upper() for e in data["files"]}
        selected = [n for n in entries if n.startswith("Shaders/")] + ["LuoNative.dll", "Luo.Engine.dll", "Luo.Rendering.dll"]
        for name in selected:
            if sha(package / name) != entries[name]:
                raise ValueError("Package file changed: " + name)
        if sha(stage / "Engine/Shaders/Temporal.hlsl") != entries["Shaders/Temporal.hlsl"]:
            raise ValueError("Temporal shader source mismatch")
        return {name: entries[name] for name in selected}

    try:
        report["sourceManifestSha256"] = a.source_sha.upper()
        report["packageManifestSha256"] = a.package_sha.upper()
        inputs = check()
        tests = ("TemporalSkyReleaseAudit", "TemporalSkySettingsAudit")
        test_sources = {str(path.relative_to(ROOT).as_posix()): sha(path)
                        for test in tests for path in (ROOT / "Tests/Rendering" / test).glob("*")
                        if path.suffix in (".cs", ".csproj")}
        report["testSources"] = test_sources
        run("source-before", verify)
        for test in tests:
            binary = out / (test + "-bin")
            run(test + "-build", ["dotnet", "build", ROOT / "Tests/Rendering" / test / (test + ".csproj"),
                                 "-c", "Release", "--artifacts-path", out / (test + "-obj"), "-o", binary,
                                 "-p:PackageRoot=" + str(package)])
            result_dir = out / (test + "-result")
            run(test + "-run", ["dotnet", binary / (test + ".dll"), package / "LuoNative.dll",
                               package / "Shaders/Lit.hlsl", result_dir])
            result = load(result_dir / "result.json")
            if not result["passed"] or not result["syntheticOnly"]:
                raise ValueError("Sky test failed: " + test)
            fields = ("nativeSha256", "shaderSha256", "renderingSha256", "engineSha256") if test == tests[0] else (
                "native", "temporal", "rendering", "engine")
            for field, name in zip(fields, ("LuoNative.dll", "Shaders/Temporal.hlsl", "Luo.Rendering.dll", "Luo.Engine.dll")):
                if result["inputs"][field].upper() != inputs[name]:
                    raise ValueError("Loaded input mismatch: " + field)
            report[test] = result
        if check() != inputs or any(sha(ROOT / n) != h for n, h in test_sources.items()):
            raise ValueError("Input changed during run")
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
    finally:
        try:
            run("source-after", verify)
        except Exception as error:
            report["passed"] = False
            report["finalVerificationError"] = repr(error)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("passed", "error", "finalVerificationError")}))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
