"""Build and verify the sky-history candidate against a published baseline."""
import argparse
import hashlib
import json
from pathlib import Path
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
    for name in ("package", "stage", "source-manifest"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--manifest-sha", required=True)
    parser.add_argument("--cmake", default="cmake")
    args = parser.parse_args()
    out, package, stage = args.output.resolve(), args.package.resolve(), args.stage.resolve()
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

    changed = {"Engine/Native/src/renderer.cpp", "Engine/Shaders/Temporal.hlsl"}
    checked = {}
    for name, digest in source["files"].items():
        if not (name.startswith(("Engine/Native/", "Engine/ThirdParty/SMAA/", "Engine/Shaders/",
                                 "ThirdParty/JoltPhysics-5.7.0/")) or name == "CMakeLists.txt"):
            continue
        digest = digest.upper()
        require(sha(stage / name) == digest, "Frozen source mismatch: " + name)
        current = sha(ROOT / name)
        require((current != digest) if name in changed else (current == digest),
                "Unexpected source change: " + name)
        checked[name] = current
    require(changed.issubset(checked), "Candidate source missing from snapshot")
    require(sha(package / "Shaders/Temporal.hlsl") ==
            source["files"]["Engine/Shaders/Temporal.hlsl"].upper(), "Baseline shader mismatch")
    out.mkdir(parents=True, exist_ok=False)

    def run(label, command, allowed=(0,)):
        with (out / (label + ".log")).open("wb") as log:
            result = subprocess.run([str(c) for c in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        require(result.returncode in allowed, label + " failed, see log")
        return result.returncode

    native = out / "production"
    run("configure", [args.cmake, "-S", ROOT, "-B", native, "-G", "Visual Studio 17 2022", "-A", "x64"])
    run("native-build", [args.cmake, "--build", native, "--config", "Release", "--target", "LuoNative", "-j", "6"])
    run("managed-build", ["dotnet", "build", ROOT / "Tests/Rendering/TemporalSkySettingsAudit/TemporalSkySettingsAudit.csproj",
                          "-c", "Release", "--artifacts-path", out / "dotnet", "-p:PackageRoot=" + str(package)])
    app = out / "dotnet/bin/TemporalSkySettingsAudit/release/TemporalSkySettingsAudit.dll"
    candidate_native = native / "Release/LuoNative.dll"
    baseline_code = run("baseline", ["dotnet", app, package / "LuoNative.dll",
                        ROOT / "Engine/Shaders/Lit.hlsl", out / "baseline"], (0, 1))
    candidate_code = run("candidate", ["dotnet", app, candidate_native,
                         ROOT / "Engine/Shaders/Lit.hlsl", out / "candidate"])
    baseline, candidate = load(out / "baseline/result.json"), load(out / "candidate/result.json")
    require(baseline_code == 1 and not baseline["passed"] and candidate_code == 0 and candidate["passed"],
            "Expected baseline failure and candidate success")
    for result, lib in [(baseline, package / "LuoNative.dll"), (candidate, candidate_native)]:
        for field, path in [("native", lib), ("temporal", ROOT / "Engine/Shaders/Temporal.hlsl"),
                            ("rendering", package / "Luo.Rendering.dll"), ("engine", package / "Luo.Engine.dll")]:
            require(result["inputs"][field].upper() == sha(path), "Loaded input mismatch: " + field)
    for mode in ("taa", "upscale"):
        require(baseline[mode]["noOp"]["passed"] and not baseline[mode]["change"]["passed"],
                "Baseline did not isolate sky change: " + mode)
        require(candidate[mode]["passed"], "Candidate failed: " + mode)
    for name, digest in checked.items():
        require(sha(ROOT / name) == digest, "Source changed during test: " + name)
    require(sha(manifest_path) == args.manifest_sha.upper(), "Package manifest changed")
    report = {"passed": True, "sourceManifestSha256": sha(args.source_manifest),
              "packageManifestSha256": sha(manifest_path), "checkedSourceFiles": len(checked),
              "candidateSources": {n: checked[n] for n in sorted(changed)},
              "candidateNativeSha256": sha(candidate_native),
              "testProgramSha256": sha(Path(__file__).with_name("Program.cs")),
              "baseline": baseline, "candidate": candidate}
    (out / "audit.json").write_text(json.dumps(report, indent=2) + chr(10), encoding="utf-8")
    print("Published baseline reproduced; production candidate passed.")


if __name__ == "__main__":
    main()
