"""Verify rendering inputs and a temporal-view release result."""
import argparse
import hashlib
import json
from pathlib import Path


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "source-manifest", "package", "result", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    source = load(args.source_manifest)
    package_manifest = args.package / "package-manifest.json"
    package = load(package_manifest)
    require(sha(args.source_manifest) == package["sourceSnapshotManifestSha256"].upper(),
            "Package source manifest mismatch")
    source_files = ("Engine/Native/src/renderer.cpp", "Engine/Managed/Luo.Rendering/Renderer.cs",
                    "Engine/Shaders/Lit.hlsl")
    for name in source_files:
        require(sha(args.stage / name) == source["files"][name].upper(), "Source mismatch: " + name)
    package_files = {entry["path"]: entry for entry in package["files"]}
    selected = ("LuoNative.dll", "Luo.Rendering.dll", "Luo.Engine.dll", "Shaders/Lit.hlsl")
    for name in selected:
        entry = package_files[name]
        path = args.package / name
        require(path.stat().st_size == entry["bytes"] and sha(path) == entry["sha256"].upper(),
                "Package file mismatch: " + name)
    result = load(args.result)
    bindings = {"nativeSha256": "LuoNative.dll", "renderingSha256": "Luo.Rendering.dll",
                "engineSha256": "Luo.Engine.dll", "shaderSha256": "Shaders/Lit.hlsl"}
    for field, name in bindings.items():
        require(result["inputs"][field].upper() == sha(args.package / name),
                "Test input mismatch: " + name)
    require(result["passed"] and result["syntheticOnly"], "Test did not pass")
    require(result["scaleChangedPixels"] == result["resizeChangedPixels"] == 0,
            "Offscreen output changed")
    require(result["resetChangedPixels"] > 0, "Reset control did not change")
    require(result["referenceSha256"] == result["scaleSha256"] == result["resizeSha256"]
            and result["referenceSha256"] != result["resetSha256"], "Image hash mismatch")
    report = {
        "passed": True,
        "sourceManifestSha256": sha(args.source_manifest),
        "packageManifestSha256": sha(package_manifest),
        "resultSha256": sha(args.result),
        "testProgramSha256": sha(Path(__file__).with_name("Program.cs")),
        "sourceFiles": {name: sha(args.stage / name) for name in source_files},
        "packageFiles": {name: sha(args.package / name) for name in selected},
        "result": result,
    }
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write("\n")
    print("Rendering release evidence verified.")


if __name__ == "__main__":
    main()
