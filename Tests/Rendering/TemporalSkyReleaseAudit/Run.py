"""Compare published sky reprojection with a candidate Temporal.hlsl."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(value, message):
    if not value:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--manifest-sha", required=True)
    parser.add_argument("--source-manifest", type=Path, required=True)
    parser.add_argument("--candidate", type=Path, default=ROOT / "Engine/Shaders/Temporal.hlsl")
    args = parser.parse_args()
    out, package = args.output.resolve(), args.package.resolve()
    out.relative_to((ROOT / "Out").resolve())
    manifest_path = package / "package-manifest.json"
    require(sha(manifest_path) == args.manifest_sha.upper(), "Package manifest mismatch")
    manifest, source = load(manifest_path), load(args.source_manifest)
    require(sha(args.source_manifest) == manifest["sourceSnapshotManifestSha256"].upper(),
            "Source manifest mismatch")
    entries = {e["path"]: e for e in manifest["files"]}
    selected = [n for n in entries if n.startswith("Shaders/")] + [
        "LuoNative.dll", "Luo.Engine.dll", "Luo.Rendering.dll"]
    for name in selected:
        path = (package / name).resolve()
        path.relative_to(package)
        require(sha(path) == entries[name]["sha256"].upper(), "Package file mismatch: " + name)
    require(sha(package / "Shaders/Temporal.hlsl") ==
            source["files"]["Engine/Shaders/Temporal.hlsl"].upper(), "Baseline shader source mismatch")
    candidate_sha = sha(args.candidate)
    require(candidate_sha != sha(package / "Shaders/Temporal.hlsl"), "Candidate equals baseline")
    out.mkdir(parents=True, exist_ok=False)
    shaders = out / "candidate-shaders"
    for name in selected:
        if not name.startswith("Shaders/"):
            continue
        dest = shaders / name.removeprefix("Shaders/")
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(package / name, dest)
    shutil.copyfile(args.candidate, shaders / "Temporal.hlsl")
    binary = out / "bin"

    def run(name, command, allowed=(0,)):
        with (out / (name + ".log")).open("wb") as log:
            result = subprocess.run([str(c) for c in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        require(result.returncode in allowed, name + " failed, see log")
        return result.returncode

    run("build", ["dotnet", "build", ROOT / "Tests/Rendering/TemporalSkyReleaseAudit/TemporalSkyReleaseAudit.csproj",
                  "-c", "Release", "--artifacts-path", out / "obj", "-o", binary, "-p:PackageRoot=" + str(package)])
    exe = binary / "TemporalSkyReleaseAudit.dll"
    baseline_code = run("baseline", ["dotnet", exe, package / "LuoNative.dll",
                        package / "Shaders/Lit.hlsl", out / "baseline"], (0, 1))
    candidate_code = run("candidate", ["dotnet", exe, package / "LuoNative.dll",
                         shaders / "Lit.hlsl", out / "candidate"])
    baseline, candidate = load(out / "baseline/result.json"), load(out / "candidate/result.json")
    require(baseline_code == 1 and not baseline["passed"], "Baseline did not reproduce the defect")
    require(candidate_code == 0 and candidate["passed"], "Candidate failed")
    for result, temporal in [(baseline, package / "Shaders/Temporal.hlsl"), (candidate, shaders / "Temporal.hlsl")]:
        inputs = result["inputs"]
        for field, path in [("nativeSha256", package / "LuoNative.dll"), ("shaderSha256", temporal),
                            ("engineSha256", package / "Luo.Engine.dll"),
                            ("renderingSha256", package / "Luo.Rendering.dll")]:
            require(inputs[field].upper() == sha(path), "Loaded input mismatch: " + field)
    require(sha(args.candidate) == candidate_sha and sha(manifest_path) == args.manifest_sha.upper(),
            "Inputs changed during test")
    report = {"passed": True, "packageManifestSha256": sha(manifest_path),
              "sourceManifestSha256": sha(args.source_manifest), "candidateShaderSha256": candidate_sha,
              "testProgramSha256": sha(Path(__file__).with_name("Program.cs")),
              "baseline": baseline, "candidate": candidate}
    (out / "audit.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("Published baseline reproduced; candidate passed.")


if __name__ == "__main__":
    main()
