"""Audit temporal reconstruction with supported MSAA counts on a published package."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent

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
    for name in ("stage", "package", "output"):
        p.add_argument("--" + name, type=Path, required=True)
    for name in ("source-sha", "package-sha"):
        p.add_argument("--" + name, required=True)
    a = p.parse_args()
    stage, package, out = (x.resolve() for x in (a.stage, a.package, a.output))
    out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "steps": [], "sourceSha": a.source_sha.upper(),
              "packageSha": a.package_sha.upper()}
    verify = [sys.executable, "-B", ROOT / "Tests/Rendering/CombinedParity/PrepareProduction.py", "verify", stage]
    def run(name, cmd):
        args = [str(x) for x in cmd]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(args, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"step": name, "arguments": args, "exitCode": code})
        if code:
            raise RuntimeError(name + " failed")
    def check():
        if sha(Path(str(stage) + ".sources.json")) != a.source_sha.upper():
            raise ValueError("Source manifest mismatch")
        manifest = package / "package-manifest.json"
        if sha(manifest) != a.package_sha.upper():
            raise ValueError("Package manifest mismatch")
        data = load(manifest)
        if data["sourceSnapshotManifestSha256"].upper() != a.source_sha.upper():
            raise ValueError("Package source mismatch")
        entries = {e["path"].replace(chr(92), "/"): e["sha256"].upper() for e in data["files"]}
        selected = [n for n in entries if n.startswith("Shaders/")] + [
            "LuoNative.dll", "Luo.Engine.dll", "Luo.Rendering.dll"]
        for name in selected:
            if name not in entries or sha(package / name) != entries[name]:
                raise ValueError("Package input mismatch: " + name)
        return {n: entries[n] for n in selected}
    try:
        inputs = check()
        sources = {p.name: sha(p) for p in (HERE / "Program.cs", HERE / "TemporalMsaaAudit.csproj", Path(__file__))}
        report["testSources"] = sources
        run("source-before", verify)
        binary = out / "bin"
        run("build", ["dotnet", "build", HERE / "TemporalMsaaAudit.csproj", "-c", "Release",
                      "--artifacts-path", out / "obj", "-o", binary, "-p:PackageRoot=" + str(package)])
        run("audit", ["dotnet", binary / "TemporalMsaaAudit.dll", package / "LuoNative.dll",
                      package / "Shaders/Lit.hlsl", out / "capture"])
        result = load(out / "capture/result.json")
        expected = {"native": "LuoNative.dll", "temporal": "Shaders/Temporal.hlsl",
                    "rendering": "Luo.Rendering.dll", "engine": "Luo.Engine.dll"}
        if not result["passed"] or not result["syntheticOnly"] or any(
                result["inputs"][k].upper() != inputs[v] for k, v in expected.items()):
            raise ValueError("Result or loaded input mismatch")
        report["result"] = result
        if check() != inputs or any(sha(HERE / n) != h for n, h in sources.items()):
            raise ValueError("Input changed during audit")
        report["passed"] = True
    except Exception as e:
        report["error"] = repr(e)
    finally:
        try:
            run("source-after", verify)
        except Exception as e:
            report["passed"] = False
            report["finalVerificationError"] = repr(e)
        (out / "run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("passed", "error", "finalVerificationError")}))
    return 0 if report["passed"] else 1

if __name__ == "__main__":
    sys.exit(main())
