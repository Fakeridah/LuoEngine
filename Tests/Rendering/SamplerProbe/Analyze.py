"""Validate and compare the synthetic Unity and D3D11 sampler probes."""
import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[3]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--native", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    args.output.resolve().relative_to(ROOT / "Out")
    unity, native = args.unity, args.native
    urun, manifest = read(unity / "run.json"), read(native / "manifest.json")
    if urun["exitCode"] != 0 or manifest["exitCode"] != 0:
        raise ValueError("A probe failed")
    if digest(native / "probe.json") != manifest["resultSha256"]:
        raise ValueError("Native result hash mismatch")
    for name, expected in manifest["inputs"].items():
        if digest(ROOT / name) != expected:
            raise ValueError("Native input changed: " + name)
    for captured, source in (
        ("Assets/Editor/SamplerProbe.cs", "Tests/Rendering/SamplerProbe/Editor/SamplerProbe.cs"),
        ("Assets/SamplerProbe.shader", "Tests/Rendering/SamplerProbe/SamplerProbe.shader"),
    ):
        if digest(unity / captured) != digest(ROOT / source):
            raise ValueError("Unity input changed: " + source)

    u, n = read(unity / "probe.json"), read(native / "probe.json")
    if u["graphicsApi"] != "Direct3D11":
        raise ValueError("Unity did not use D3D11")
    if u["device"].strip().casefold() != n["device"].strip().casefold():
        raise ValueError("Unity and native probes used different adapters")
    qualities = ("Disable", "Enable", "ForceEnable")
    filters = ("Point", "Bilinear", "Trilinear")
    methods = ("level", "grad-isotropic", "grad-4-to-1")
    lods = (0, 0.25, 0.75, 1, 1.25, 1.75, 2)
    native_filters = ("point", "linear-mip-point", "linear-mip-linear",
                      "aniso-1", "aniso-2", "aniso-4", "aniso-8", "aniso-16")
    unity_samples = {}
    for sample in u["samples"]:
        key = tuple(sample[k] for k in ("qualityFiltering", "textureFiltering", "anisotropy", "sampleMethod", "lod"))
        if key in unity_samples or sample["a"] != 255:
            raise ValueError("Invalid or repeated Unity sample")
        unity_samples[key] = [sample[k] for k in ("r", "g", "b")]
    native_samples = {}
    for sample in n["samples"]:
        key = tuple(sample[k] for k in ("filter", "method", "lod"))
        if key in native_samples or sample["rgba"][3] != 255:
            raise ValueError("Invalid or repeated native sample")
        native_samples[key] = sample["rgba"][:3]
    if len(unity_samples) != 3 * 3 * 2 * 3 * 7 or len(native_samples) != 8 * 3 * 7:
        raise ValueError("Incomplete sample matrix")
    for method in methods:
        for lod in lods:
            for f in native_filters:
                if (f, method, lod) not in native_samples:
                    raise ValueError("Missing native sample")
    for q in qualities:
        for f in filters:
            for aniso in (1, 4):
                for method in methods:
                    for lod in lods:
                        if (q, f, aniso, method, lod) not in unity_samples:
                            raise ValueError("Missing Unity sample")

    # The unforced, unit-anisotropy controls verify the mip selection experiment.
    if unity_samples["Disable", "Bilinear", 1, "level", 0.25] != [255, 0, 0]:
        raise ValueError("Bilinear control failed")
    if max(abs(a-b) for a, b in zip(unity_samples["Disable", "Trilinear", 1, "level", 0.25], [191, 64, 0])) > 1:
        raise ValueError("Trilinear control failed")
    if native_samples["linear-mip-point", "level", 0.25] != [255, 0, 0]:
        raise ValueError("Native mip-point control failed")

    comparisons = []
    for q in qualities:
        for f in filters:
            for aniso in (1, 4):
                scores = []
                for native_filter in native_filters:
                    errors = []
                    for method in methods:
                        for lod in lods:
                            a = unity_samples[q, f, aniso, method, lod]
                            b = native_samples[native_filter, method, lod]
                            errors.extend(abs(x-y) for x, y in zip(a, b))
                    scores.append({"filter": native_filter, "meanAbsoluteRgb": sum(errors)/len(errors),
                                   "maxAbsoluteRgb": max(errors), "equalChannels": errors.count(0)})
                comparisons.append({"quality": q, "textureFilter": f, "anisotropy": aniso, "scores": scores})
    result = {
        "schema": 1, "unityVersion": u["unityVersion"], "device": u["device"],
        "unitySamples": len(unity_samples), "nativeSamples": len(native_samples),
        "unityResultSha256": digest(unity / "probe.json"), "nativeResultSha256": digest(native / "probe.json"),
        "unityRunSha256": digest(unity / "run.json"), "unityLogSha256": digest(unity / "editor.log"),
        "unitySourceSha256": digest(unity / "Assets/Editor/SamplerProbe.cs"),
        "unityShaderSha256": digest(unity / "Assets/SamplerProbe.shader"),
        "nativeManifestSha256": digest(native / "manifest.json"), "comparisons": comparisons,
        "limits": [
            "Synthetic solid-color mips isolate mip selection and gradient behavior.",
            "The test does not establish the sampler bound by any production shader.",
            "Solid-color mips cannot distinguish point and linear spatial filtering.",
            "Results apply to this device, driver, Unity version and tested gradients.",
        ],
    }
    args.output.mkdir(parents=True, exist_ok=False)
    (args.output / "analysis.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    for source, name in ((unity / "probe.json", "unity-probe.json"), (unity / "run.json", "unity-run.json"),
                         (native / "probe.json", "native-probe.json"), (native / "manifest.json", "native-manifest.json")):
        shutil.copyfile(source, args.output / name)
    print("analysis SHA-256", digest(args.output / "analysis.json"))


if __name__ == "__main__":
    main()
