"""Verify the stored Test1 static GPU captures against the Unity reference."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
EVIDENCE = Path(__file__).resolve().parent / "Test1Evidence"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def calculate(rendering):
    spec = importlib.util.spec_from_file_location("compare_captures", rendering / "Capture/CompareCaptures.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    reference = rendering / "Captures/Unity-Test1-2026-12-20"
    scene = json.loads((ROOT / "Games/LUO/Diagnostics/Test1/scene.json").read_text(encoding="utf-8"))
    audit = json.loads((reference / "audit.json").read_text(encoding="utf-8"))
    if scene["sourceSha256"] != audit["sceneSha256"]:
        raise ValueError("Unity scene hashes differ")
    ref = module.read_rgb(reference / "Test1-no-post.png", 960, 540)
    result = {}
    for name in ("unflipped", "flipped"):
        path = EVIDENCE / (name + ".png")
        metrics, _ = module.compare(ref, module.read_rgb(path, 960, 540), 13)
        result[name] = {"sha256": sha(path), "metrics": metrics}
    if result["flipped"]["metrics"]["meanAbsSrgb"] >= result["unflipped"]["metrics"]["meanAbsSrgb"]:
        raise ValueError("The U flip did not improve this capture")
    return {"referenceSha256": sha(reference / "Test1-no-post.png"),
            "unitySceneSha256": scene["sourceSha256"], "thresholdPerChannel8bit": 13, "captures": result}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rendering", type=Path, default=ROOT / "Tests/Rendering")
    parser.add_argument("--record", action="store_true", help="Create a new measurements file")
    args = parser.parse_args()
    measured = calculate(args.rendering)
    report = EVIDENCE / "measurements.json"
    if args.record:
        with report.open("x", encoding="utf-8", newline="\n") as stream:
            json.dump(measured, stream, indent=2, ensure_ascii=False)
            stream.write("\n")
    elif json.loads(report.read_text(encoding="utf-8")) != measured:
        raise ValueError("Stored Test1 measurements differ")
    print("Test1 static capture measurements verified")


if __name__ == "__main__":
    main()
