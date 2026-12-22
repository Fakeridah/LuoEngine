"""Verify the archived temporal GPU and bridge evidence."""
from pathlib import Path
import argparse, hashlib, json, sys
ROOT = Path(__file__).resolve().parents[3]
EV = Path(__file__).resolve().parent / "Evidence-2026-12-20-r01"
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    manifest = json.loads((EV / "manifest.json").read_text(encoding="utf-8-sig"))
    for name, digest in manifest["files"].items():
        if sha(EV / name) != digest:
            raise ValueError("Evidence changed: " + name)
    run = json.loads((EV / "run-manifest.json").read_text(encoding="utf-8-sig"))
    if sha(EV / "source-manifest.json") != run["sourceManifestSha256"]:
        raise ValueError("Source manifest mismatch")
    sources = json.loads((EV / "source-manifest.json").read_text(encoding="utf-8-sig"))["files"]
    for name, digest in run["inputs"].items():
        if name in ("Engine/Managed/Luo.Engine/RenderContracts.cs", "Apps/Player/RendererBridge.cs"):
            continue
        if sources.get(name) != digest:
            raise ValueError("Native input mismatch: " + name)
    for name, filename in (("Engine/Managed/Luo.Engine/RenderContracts.cs", "RenderContracts.cs.txt"),
                           ("Apps/Player/RendererBridge.cs", "RendererBridge.cs.txt")):
        if sha(EV / filename) != run["inputs"][name]:
            raise ValueError("Shared input mismatch: " + name)
    if sha(EV / "BridgeProbe.cs.txt") != run["probeSha256"]:
        raise ValueError("Probe mismatch")
    a = read_rgb(EV / "taa-first.png", 512, 384)
    b = read_rgb(EV / "taa-steady.png", 512, 384)
    c = read_rgb(EV / "taa-moved.png", 512, 384)
    reset = read_rgb(EV / "taa-reset.png", 512, 384)
    def count(x, y):
        return sum(max(abs(x[i+j]-y[i+j]) for j in range(3)) > 8 for i in range(0, len(x), 3))
    result = run["result"]
    if count(a,b) != result["pixelsOver8"] or count(b,c) != result["movedPixelsOver8"] or a != reset:
        raise ValueError("Image result mismatch")
    if not all(result[k] for k in ("explicitReset", "levelReset", "viewIsolation", "nonTemporalReset")):
        raise ValueError("Bridge checks failed")
    log = (EV / "native-test.log").read_text(encoding="utf-8-sig")
    if "All rendering checks passed." not in log or "TAA skinned UV" not in log:
        raise ValueError("Native checks missing")
    if args.check_current:
        for name, digest in run["inputs"].items():
            if name in ("Engine/Managed/Luo.Engine/RenderContracts.cs", "Apps/Player/RendererBridge.cs"):
                continue
            if sha(ROOT / name) != digest:
                raise ValueError("Current input changed: " + name)
        if sha(ROOT / "Tests/Rendering/TemporalHost/BridgeProbe.cs.template") != run["probeSha256"]:
            raise ValueError("Current probe changed")
        for name, filename in (("Engine/Managed/Luo.Engine/RenderContracts.cs", "RenderContracts.cs.txt"),
                               ("Apps/Player/RendererBridge.cs", "RendererBridge.cs.txt")):
            if sha(ROOT / name) not in (sources[name], sha(EV / filename)):
                raise ValueError("Current shared source changed: " + name)
    print("Temporal evidence verified:", result["pixelsOver8"], result["movedPixelsOver8"])

if __name__ == "__main__":
    main()
